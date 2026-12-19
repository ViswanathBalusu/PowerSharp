// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime;
using System.Text;
using PowerSharp.Localization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>
/// XLIFF import against hostile documents (T40.37.04, FR-ENH-404, FR-ENH-407): entity expansion, external entities, external DTDs and deep
/// nesting are refused, the deck keeps its text and its history, and the work does not grow with what the document threatens.
/// </summary>
/// <remarks>
/// Memory is measured as the bytes that the thread allocates (<see cref="GC.GetAllocatedBytesForCurrentThread"/>), which does not depend on
/// other tests or on the collector. The entity documents would expand to gigabytes and may allocate at most <see cref="MaxRefusalBytes"/>.
/// A document that is refused at its start is also measured with a long tail, and may not cost more for it. Documents of many small elements
/// are read, and there the growth is measured: ten times the input may not cost what quadratic work would, in time or in memory.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-404")]
[Requirement("FR-ENH-407")]
[DoNotParallelize]
public sealed class XliffHostileInputTests
{
    // What refusing a document may allocate: the buffers of the XML reader, an exception and its message (23 to 117 KB when written). The
    // documents with entities below would expand to 1 GB and more.
    private const long MaxRefusalBytes = 256 * 1024;

    // Linear work grows about tenfold, quadratic work a hundredfold. The documents no longer fit the caches of the processor at the larger
    // size, which alone brings linear cases close to 20 on a busy machine.
    private const double MaxGrowth = 40;
    private const double MinMeasurableMilliseconds = 20;
    private const double MinSmallMilliseconds = 1;
    private const double MaxLargeMilliseconds = 10_000;
    private const int RunsPerRound = 3;
    private const int MaxRounds = 3;

    // Ten times the input may allocate at most this many times as much; tables that double in size make it more than ten.
    private const long MaxAllocationGrowth = 16;

    private static readonly Guid s_seed = new("8d3f60a1-2b74-4c19-95e8-d07a1c6b3f52");

    public TestContext TestContext { get; set; } = null!;

    private static (Presentation Deck, TextShape Shape, string UnitId) NewDeck()
    {
        var deck = Presentation.Create(new CreateOptions { IdSeed = s_seed, EnableHistory = true });
        var slide = new Slide(deck) { PageId = 256 };
        Assert.IsTrue(deck.PageIds.TryReserve(PageKind.Slide, 256));
        deck.Slides.AttachLast(slide);
        var shape = new TextShape();
        slide.Shapes.Shapes.Add(shape);
        _ = shape.EnsureTextBody().Paragraphs[0].AppendRun("One");
        return (deck, shape, string.Create(CultureInfo.InvariantCulture, $"s256-sh{shape.Id}-p0"));
    }

    // A document with one unit of the deck, after the given prolog.
    private static string Document(string unitId, string target, string prolog = "", string beforeUnit = "", string afterSource = "")
    {
        return "<?xml version=\"1.0\"?>" + prolog
            + "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\" trgLang=\"de\"><file id=\"f1\">"
            + beforeUnit + "<unit id=\"" + unitId + "\">" + "<segment><source>One</source>" + afterSource + "<target>" + target + "</target></segment></unit></file></xliff>";
    }

    private static XliffImportResult Import(Presentation deck, byte[] xliff)
    {
        using var stream = new MemoryStream(xliff, writable: false);
        return deck.ImportXliff(stream);
    }

    // Imports a document that must be refused; returns the exception and what the refusal allocated.
    private (T Exception, long Allocated) Refuse<T>(Func<string, string> build)
        where T : Exception
    {
        (Presentation deck, TextShape shape, string unitId) = NewDeck();
        byte[] xliff = Encoding.UTF8.GetBytes(build(unitId));
        int changeSets = deck.History!.ChangeSets.Count;

        // The first import pays for the code and tables that are loaded once.
        _ = Assert.ThrowsExactly<T>(() => Import(deck, xliff));
        long before = GC.GetAllocatedBytesForCurrentThread();
        T exception = Assert.ThrowsExactly<T>(() => Import(deck, xliff));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{xliff.Length} bytes of XLIFF refused with {allocated} bytes allocated: {exception.Message}"));
        Assert.AreEqual("One", ((Run)Assert.ContainsSingle(shape.TextBody!.Paragraphs[0].Items)).Text, "A refused document changes nothing.");
        Assert.IsNull(((Run)shape.TextBody.Paragraphs[0].Items[0]).Properties.Language);
        Assert.AreEqual(changeSets, deck.History.ChangeSets.Count);
        return (exception, allocated);
    }

    private long RefuseAsMalformed(Func<string, string> build)
    {
        (CorruptDocumentException exception, long allocated) = Refuse<CorruptDocumentException>(build);
        Assert.AreEqual("PSA4008", exception.Code.ToString());
        Assert.IsLessThan(MaxRefusalBytes, allocated);
        return allocated;
    }

    private long RefuseAsTooDeep(Func<string, string> build, string limit)
    {
        (ResourceLimitExceededException exception, long allocated) = Refuse<ResourceLimitExceededException>(build);
        Assert.AreEqual("PS0511", exception.Code.ToString());
        Assert.AreEqual(limit, exception.LimitId.Name);
        Assert.AreEqual(exception.ConfiguredValue + 1, exception.ObservedValue, "The reader stops at the first level that is too deep.");
        Assert.IsLessThan(MaxRefusalBytes, allocated);
        return allocated;
    }

    private static string Repeat(string text, int count)
    {
        return new StringBuilder(text.Length * count).Insert(0, text, count).ToString();
    }

    // ------------------------------------------------------------------ entities

    // Entity number i is ten references to number i - 1, so the last stands for 10^(levels - 1) copies of three characters.
    private static string BillionLaughs(int levels)
    {
        var dtd = new StringBuilder("<!DOCTYPE xliff [<!ENTITY lol0 \"lol\">");
        for (int i = 1; i < levels; i++)
        {
            string reference = string.Create(CultureInfo.InvariantCulture, $"&lol{i - 1};");
            _ = dtd.Append(CultureInfo.InvariantCulture, $"<!ENTITY lol{i} \"{Repeat(reference, 10)}\">");
        }

        return dtd.Append("]>").ToString();
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(100)]
    public void BillionLaughs_IsRefusedWithoutExpansion(int levels)
    {
        _ = RefuseAsMalformed(id => Document(id, string.Create(CultureInfo.InvariantCulture, $"&lol{levels - 1};"), BillionLaughs(levels)));
    }

    [TestMethod]
    public void BillionLaughs_InAnAttributeIsRefusedWithoutExpansion()
    {
        _ = RefuseAsMalformed(id => Document(id, "<ph id=\"&lol9;\"/>", BillionLaughs(10)));
    }

    [TestMethod]
    public void QuadraticBlowup_IsRefusedWithoutExpansion()
    {
        // One entity of 50,000 characters, 20,000 times: 1 GB from a document of 130 KB.
        string dtd = "<!DOCTYPE xliff [<!ENTITY a \"" + new string('a', 50_000) + "\">]>";

        _ = RefuseAsMalformed(id => Document(id, Repeat("&a;", 20_000), dtd));
    }

    [TestMethod]
    [DataRow("<!DOCTYPE xliff>", DisplayName = "No subset")]
    [DataRow("<!DOCTYPE xliff [<!ELEMENT xliff ANY>]>", DisplayName = "No entity")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY a \"&b;\"><!ENTITY b \"&a;\">]>", DisplayName = "Entities that refer to each other")]
    public void DocumentTypeDeclaration_IsRefusedEvenWhenNothingUsesIt(string dtd)
    {
        _ = RefuseAsMalformed(id => Document(id, "Eins", dtd));
    }

    [TestMethod]
    public void UndeclaredEntity_IsRefused()
    {
        _ = RefuseAsMalformed(static id => Document(id, "&eins;"));
    }

    [TestMethod]
    public void RefusalAtTheStart_DoesNotReadTheRest()
    {
        long small = RefuseAsMalformed(id => Document(id, "Eins", BillionLaughs(10)));
        long large = RefuseAsMalformed(id => Document(id, new string('x', 8_000_000), BillionLaughs(10)));

        Assert.IsLessThan(small + (64 * 1024), large, "Eight million more characters behind the declaration cost nothing.");
    }

    // ------------------------------------------------------------------ external entities and DTDs

    [TestMethod]
    [DataRow("<!DOCTYPE xliff [<!ENTITY e SYSTEM \"{file}\">]>", "&e;", DisplayName = "External entity, file")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY e SYSTEM \"{http}/e.txt\">]>", "&e;", DisplayName = "External entity, HTTP")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY e PUBLIC \"-//X//E//EN\" \"{http}/e.txt\">]>", "&e;", DisplayName = "External entity, public ID")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY % p SYSTEM \"{http}/p.dtd\"> %p;]>", "Eins", DisplayName = "External parameter entity")]
    [DataRow("<!DOCTYPE xliff SYSTEM \"{file}\">", "Eins", DisplayName = "External DTD, file")]
    [DataRow("<!DOCTYPE xliff SYSTEM \"{http}/xliff.dtd\">", "Eins", DisplayName = "External DTD, HTTP")]
    [DataRow("<!DOCTYPE xliff PUBLIC \"-//OASIS//DTD XLIFF//EN\" \"{http}/xliff.dtd\">", "Eins", DisplayName = "External DTD, public ID")]
    public void ExternalEntityOrDtd_IsRefusedAndNeverFetched(string dtd, string target)
    {
        using var directory = new TestTempDirectory();
        string marker = "SECRET-" + Guid.NewGuid().ToString("N");
        string secretFile = directory.WriteAllText("secret.txt", marker);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        string http = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        string prolog = dtd.Replace("{file}", new Uri(secretFile).AbsoluteUri, StringComparison.Ordinal).Replace("{http}", http, StringComparison.Ordinal);

        (CorruptDocumentException exception, long allocated) = Refuse<CorruptDocumentException>(id => Document(id, target, prolog));

        Assert.AreEqual("PSA4008", exception.Code.ToString());
        Assert.IsFalse(listener.Pending(), "The import must not connect to a server.");
        Assert.DoesNotContain(marker, exception.ToString());
        Assert.IsLessThan(MaxRefusalBytes, allocated);
    }

    [TestMethod]
    public void SchemaLocation_IsNeverFetched()
    {
        (Presentation deck, TextShape shape, string unitId) = NewDeck();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        string hint = string.Create(
            CultureInfo.InvariantCulture,
            $"<xliff xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:schemaLocation=\"urn:oasis:names:tc:xliff:document:2.0 http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/x.xsd\" ");
        string xliff = Document(unitId, "Eins").Replace("<xliff ", hint, StringComparison.Ordinal);

        XliffImportResult result = Import(deck, Encoding.UTF8.GetBytes(xliff));

        Assert.AreEqual(1, result.UpdatedUnitCount);
        Assert.AreEqual("Eins", ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Text);
        Assert.IsFalse(listener.Pending(), "The import must not connect to a server.");
    }

    // ------------------------------------------------------------------ deep nesting

    [TestMethod]
    [DataRow("<pc id=\"1\">", "</pc>", DisplayName = "pc")]
    [DataRow("<mrk id=\"1\">", "</mrk>", DisplayName = "mrk")]
    [DataRow("<pc id=\"1\"><mrk id=\"2\">", "</mrk></pc>", DisplayName = "pc and mrk")]
    public void DeeplyNestedInlineCodes_AreRefusedAtTheLimit(string open, string close)
    {
        long small = RefuseAsTooDeep(id => Document(id, Repeat(open, 1_000) + "x" + Repeat(close, 1_000)), "MaxXliffInlineNestingDepth");
        long large = RefuseAsTooDeep(id => Document(id, Repeat(open, 100_000) + "x" + Repeat(close, 100_000)), "MaxXliffInlineNestingDepth");

        Assert.IsLessThan(small + (64 * 1024), large, "A hundred times the depth costs nothing.");
    }

    [TestMethod]
    public void DeeplyNestedInlineCodes_InASourceAreRefusedToo()
    {
        _ = RefuseAsTooDeep(
            static id => Document(id, "Eins").Replace("<source>One</source>", "<source>" + Repeat("<pc id=\"1\">", 100_000) + "One" + Repeat("</pc>", 100_000) + "</source>", StringComparison.Ordinal),
            "MaxXliffInlineNestingDepth");
    }

    [TestMethod]
    public void InlineCodesAtTheLimit_AreRead()
    {
        // The limit is 32: annotations to that depth leave the text, one more is refused.
        (Presentation deck, TextShape shape, string unitId) = NewDeck();

        XliffImportResult result = Import(deck, Encoding.UTF8.GetBytes(Document(unitId, Repeat("<mrk id=\"1\">", 32) + "Eins" + Repeat("</mrk>", 32))));

        Assert.AreEqual(1, result.UpdatedUnitCount);
        Assert.AreEqual("Eins", ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Text);
        _ = RefuseAsTooDeep(static id => Document(id, Repeat("<mrk id=\"1\">", 33) + "Eins" + Repeat("</mrk>", 33)), "MaxXliffInlineNestingDepth");
    }

    [TestMethod]
    [DataRow("<group id=\"g\">", "</group>", DisplayName = "Groups")]
    [DataRow("<x:a xmlns:x=\"urn:x\">", "</x:a>", DisplayName = "Elements of another namespace")]
    public void DeeplyNestedStructure_IsRefusedByTheXmlLimit(string open, string close)
    {
        (ResourceLimitExceededException small, long smallBytes) = Refuse<ResourceLimitExceededException>(id => Document(id, "Eins", beforeUnit: Repeat(open, 10_000) + Repeat(close, 10_000)));
        (_, long largeBytes) = Refuse<ResourceLimitExceededException>(id => Document(id, "Eins", beforeUnit: Repeat(open, 100_000) + Repeat(close, 100_000)));

        Assert.AreEqual("PS0511", small.Code.ToString());
        Assert.IsLessThan(MaxRefusalBytes, smallBytes);
        Assert.IsLessThan(smallBytes + (64 * 1024), largeBytes, "Ten times the depth costs nothing.");
    }

    // ------------------------------------------------------------------ many small things

    public static IEnumerable<object[]> ManyCases
    {
        get
        {
            // Codes that are never closed do not nest, so only the size of the document bounds them.
            yield return ["start codes", (Func<string, int, string>)((id, n) => Document(id, Numbered("<sc id=\"{0}\"/>", n) + "x"))];
            yield return ["placeholders", (Func<string, int, string>)((id, n) => Document(id, Numbered("<ph id=\"{0}\"/>", n) + "x"))];
            yield return ["annotations between letters", (Func<string, int, string>)((id, n) => Document(id, Repeat("a<mrk id=\"1\">b</mrk>", n)))];
            yield return ["cp elements", (Func<string, int, string>)((id, n) => Document(id, Repeat("<cp hex=\"0041\"/>", n)))];
            yield return ["original data", (Func<string, int, string>)((id, n) => Document(id, "Eins")
                .Replace("<segment>", "<originalData>" + Numbered("<data id=\"d{0}\">rPr;b=1</data>", n) + "</originalData><segment>", StringComparison.Ordinal))];
            yield return ["segments", (Func<string, int, string>)((id, n) => Document(id, "Eins")
                .Replace("</segment>", "</segment>" + Repeat("<segment><source/><target/></segment>", n), StringComparison.Ordinal))];
            yield return ["units", (Func<string, int, string>)((id, n) => Document(id, "Eins", beforeUnit: Numbered("<unit id=\"u{0}\"><segment><source>x</source><target>y</target></segment></unit>", n)))];
            yield return ["files with the same unit", (Func<string, int, string>)((id, n) => Document(id, "Eins")
                .Replace("</file>", "</file>" + Repeat("<file id=\"f\"><unit id=\"" + id + "\"><segment><source>One</source><target>y</target></segment></unit></file>", n), StringComparison.Ordinal))];
        }
    }

    private static string Numbered(string format, int count)
    {
        var text = new StringBuilder();
        var composite = CompositeFormat.Parse(format);
        for (int i = 0; i < count; i++)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture, composite, i);
        }

        return text.ToString();
    }

    public static string CaseName(System.Reflection.MethodInfo method, object[] data)
    {
        return (string)data[0];
    }

    [TestMethod]
    [DynamicData(nameof(ManyCases), DynamicDataDisplayName = nameof(CaseName))]
    public void ManyElements_CostTimeInProportion(string name, Func<string, int, string> build)
    {
        (Presentation deck, _, string unitId) = NewDeck();
        byte[] small = Encoding.UTF8.GetBytes(build(unitId, 4_000));
        byte[] large = Encoding.UTF8.GetBytes(build(unitId, 40_000));

        _ = Allocation(deck, small);
        long smallAllocation = Allocation(deck, small);
        long largeAllocation = Allocation(deck, large);
        double smallTime = double.MaxValue;
        double largeTime = double.MaxValue;
        double growth = double.MaxValue;
        for (int round = 0; round < MaxRounds && growth >= MaxGrowth && largeTime >= MinMeasurableMilliseconds; round++)
        {
            for (int run = 0; run < RunsPerRound; run++)
            {
                smallTime = Math.Min(smallTime, Time(deck, small, smallAllocation));
                largeTime = Math.Min(largeTime, Time(deck, large, largeAllocation));
            }

            growth = largeTime / Math.Max(smallTime, MinSmallMilliseconds);
        }

        string report = string.Create(
            CultureInfo.InvariantCulture,
            $"{name}: {small.Length} bytes {smallTime:F1} ms {smallAllocation} allocated, {large.Length} bytes {largeTime:F1} ms {largeAllocation} allocated, growth {growth:F1}");
        TestContext.WriteLine(report);
        if (largeTime >= MinMeasurableMilliseconds)
        {
            Assert.IsLessThan(MaxGrowth, growth, report);
        }

        Assert.IsLessThan(MaxLargeMilliseconds, largeTime, report);
        Assert.IsLessThan(MaxAllocationGrowth * smallAllocation, largeAllocation, report);
    }

    private static long Allocation(Presentation deck, byte[] xliff)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        XliffImportResult result = Import(deck, xliff);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TakeBack(deck, result);
        return allocated;
    }

    // The time of one import without the collector, as in the pathological cases of the Markdown parser: collections that mark the growing
    // document add a cost that grows faster than the input and has nothing to do with the import. When the runtime refuses the region, the
    // run is timed as it is.
    private static double Time(Presentation deck, byte[] xliff, long allocation)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        bool region = false;
        try
        {
            region = GC.TryStartNoGCRegion(allocation + (allocation / 2) + 8_000_000);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The runtime allows no region of that size.
        }

        long start = Stopwatch.GetTimestamp();
        XliffImportResult result = Import(deck, xliff);
        double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        // A collection inside the region has already ended it.
        if (region && GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
        {
            GC.EndNoGCRegion();
        }

        TakeBack(deck, result);
        return milliseconds;
    }

    // Undoes an import, so that every run finds the same deck.
    private static void TakeBack(Presentation deck, XliffImportResult result)
    {
        if (result.UpdatedUnitCount > 0)
        {
            _ = deck.History!.Undo();
        }
    }
    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
