// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the entry of the text scanner that takes a stream and load options (<see cref="PptxTextScanner.ScanStream"/>, T21.13.05): the items with the slide
/// number, id and hidden flag of each slide and the document title, the input shapes (seekable, not seekable, not at its start), the limits and the
/// cancellation of the operation it owns, the inputs it declines, and the visibility of the scanner to <c>PowerSharp.Conversion</c>. Packages are
/// built with the independent <see cref="OpcBuilder"/>; every expected value is written by hand from the description of the deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-262")]
[Requirement("FR-LOW-127")]
public sealed class PptxTextScannerEntryTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string CoreType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string CoreNamespace = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string DcNamespace = "http://purl.org/dc/elements/1.1/";
    private const string PresentationContentType = Pml + "presentation.main+xml";

    // ---- the facts of the slides and of the document -------------------------------------------------------------------------------

    [TestMethod]
    public void ScanStream_AStream_ReturnsTheItemsWithNumberIdHiddenFlagAndTheTitle()
    {
        // The list is rId2, rId1, rId3, rId4 (the slide ids 300, 100, 200 and 400); the first slide number is 5. Slide 0 is hidden by show="0", slide 1 by
        // show="false", slide 2 is shown by show="1" and slide 3 has no show attribute and no text.
        byte[] package = Package(
            "firstSlideNum=\"5\"",
            [("rId2", 300, Slide(Text(2, "two"), "show=\"0\"")), ("rId1", 100, Slide(Text(2, "one"), "show=\"false\"")), ("rId3", 200, Slide(Text(2, "three"), "show=\"1\"")), ("rId4", 400, Slide(string.Empty))],
            notes: "rId3",
            title: "Quarterly Review");

        PptxTextScan scan = Scan(package);

        Assert.AreEqual(5, scan.FirstSlideNumber);
        Assert.AreEqual("Quarterly Review", scan.Title);
        AssertSequence(
            scan.Slides.Select(static s => string.Create(CultureInfo.InvariantCulture, $"{s.Index}|{s.Number}|{s.SlideId}|{s.Hidden}")),
            "0|5|300|True",
            "1|6|100|True",
            "2|7|200|False",
            "3|8|400|False");
        AssertSequence(
            scan.Items.Select(static i => string.Create(CultureInfo.InvariantCulture, $"{i.PartKind}|{i.SlideIndex}|{i.SlideId}|{i.Text}")),
            "Slide|0|300|two",
            "Slide|1|100|one",
            "Slide|2|200|three",
            "NotesSlide|2|200|a note");
    }

    [TestMethod]
    public void ScanStream_AnEmptyDeck_HasNoSlidesAndTheDefaults()
    {
        PptxTextScan scan = Scan(Package(null, []));

        Assert.AreEqual(1, scan.FirstSlideNumber);
        Assert.IsNull(scan.Title);
        Assert.AreEqual(0, scan.Slides.Count);
        Assert.AreEqual(0, scan.Items.Count);
    }

    [TestMethod]
    public void ScanStream_NoFirstSlideNumberAndNoTitle_GivesOneAndNull()
    {
        PptxTextScan scan = Scan(Package(null, [("rId1", 256, Slide(Text(2, "x"))), ("rId2", 257, Slide(Text(2, "y")))]));

        Assert.AreEqual(1, scan.FirstSlideNumber);
        Assert.IsNull(scan.Title);
        AssertSequence(scan.Slides.Select(static s => s.Number), 1, 2);
        Assert.IsFalse(scan.Slides.Any(static s => s.Hidden));
    }

    [TestMethod]
    public void ScanStream_AFirstSlideNumberOutsideTheModelRange_IsKeptAsRead()
    {
        PptxTextScan scan = Scan(Package("firstSlideNum=\"-3\"", [("rId1", 256, Slide(Text(2, "x"))), ("rId2", 257, Slide(Text(2, "y")))]));

        Assert.AreEqual(-3, scan.FirstSlideNumber);
        AssertSequence(scan.Slides.Select(static s => s.Number), -3, -2);
    }

    [TestMethod]
    public void ScanStream_ASlideNumberThatOverflows_IsHeldAtTheLargestInteger()
    {
        PptxTextScan scan = Scan(Package("firstSlideNum=\"2147483647\"", [("rId1", 256, Slide(Text(2, "x"))), ("rId2", 257, Slide(Text(2, "y")))]));

        AssertSequence(scan.Slides.Select(static s => s.Number), int.MaxValue, int.MaxValue);
    }

    [TestMethod]
    public void ScanStream_AFirstSlideNumberThatIsNotANumber_IsOneAndIsReported()
    {
        var sink = new RecordingDiagnosticsSink();

        PptxTextScan scan = Scan(Package("firstSlideNum=\"abc\"", [("rId1", 256, Slide(Text(2, "x")))]), Options(sink));

        Assert.AreEqual(1, scan.FirstSlideNumber);
        AssertSequence(scan.Slides.Select(static s => s.Number), 1);
        sink.AssertCodes("PS0410");
    }

    [TestMethod]
    public void ScanStream_AShowValueThatIsNotABoolean_LeavesTheSlideShownAndIsReported()
    {
        var sink = new RecordingDiagnosticsSink();

        PptxTextScan scan = Scan(Package(null, [("rId1", 256, Slide(Text(2, "x"), "show=\"maybe\""))]), Options(sink));

        Assert.IsFalse(scan.Slides[0].Hidden);
        sink.AssertCodes("PS0414");
    }

    [TestMethod]
    public void ScanStream_TheOptionsOfTheScan_ChooseWhatIsEnumerated()
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "body")))], notes: "rId1");

        PptxTextScan withoutNotes = Scan(package, scanOptions: new PptxTextScanOptions(IncludeNotes: false));

        AssertSequence(withoutNotes.Items.Select(static i => i.Text), "body");
        Assert.AreEqual(1, withoutNotes.Slides.Count);
    }

    // ---- the title -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ScanStream_ADamagedCoreProperties_HaveNoTitleAndAreReportedAsAnUnreadablePart()
    {
        var sink = new RecordingDiagnosticsSink();

        PptxTextScan scan = Scan(Package(null, [("rId1", 256, Slide(Text(2, "x")))], rawCore: "<cp:coreProperties xmlns:cp=\"" + CoreNamespace + "\"><<<broken"), Options(sink));

        Assert.IsNull(scan.Title);
        AssertSequence(scan.Items.Select(static i => i.Text), "x");
        sink.AssertCount("PS2103", 1);
        sink.AssertPart("PS2103", "/docProps/core.xml");
    }

    [TestMethod]
    public void ScanStream_AnEmptyTitle_IsNull()
    {
        PptxTextScan scan = Scan(Package(null, [("rId1", 256, Slide(Text(2, "x")))], title: string.Empty));

        Assert.IsNull(scan.Title);
    }

    // ---- the input -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ScanStream_ASeekableStreamAtItsStart_IsReadInPlaceAndLeftOpenAtItsStart()
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))]);
        using var stream = new MemoryStream(package);

        PptxTextScan? scan = PptxTextScanner.ScanStream(stream);

        Assert.IsNotNull(scan);
        Assert.IsTrue(stream.CanRead, "The stream of the caller is not disposed.");
        Assert.AreEqual(0, stream.Position);
        AssertSequence(scan.Items.Select(static i => i.Text), "x");
    }

    [TestMethod]
    public void ScanStream_ANonSeekableStream_GivesTheSameScanAndIsNotDisposed()
    {
        byte[] package = Package("firstSlideNum=\"2\"", [("rId1", 256, Slide(Text(2, "x"), "show=\"0\""))], notes: "rId1", title: "T");
        PptxTextScan expected = Scan(package);
        using var inner = new TrackingStream(package);
        Stream stream = TestStreams.NonSeekable(inner);

        PptxTextScan? scan = PptxTextScanner.ScanStream(stream);

        Assert.IsNotNull(scan);
        Assert.AreEqual(expected.FirstSlideNumber, scan.FirstSlideNumber);
        Assert.AreEqual(expected.Title, scan.Title);
        AssertSequence(scan.Slides, [.. expected.Slides]);
        AssertSequence(scan.Items.Select(Describe), [.. expected.Items.Select(Describe)]);
        Assert.IsFalse(inner.Disposed);
    }

    [TestMethod]
    public void ScanStream_AStreamThatIsNotAtItsStart_IsReadFromItsPosition()
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))]);
        byte[] bytes = [.. new byte[10], .. package];
        using var stream = new MemoryStream(bytes) { Position = 10 };

        PptxTextScan? scan = PptxTextScanner.ScanStream(stream);

        Assert.IsNotNull(scan);
        AssertSequence(scan.Items.Select(static i => i.Text), "x");
    }

    [TestMethod]
    [DataRow("presentation.main+xml")]
    [DataRow("slideshow.main+xml")]
    [DataRow("template.main+xml")]
    public void ScanStream_ThePptxFamilyOfTheOpenXmlContentTypes_IsScanned(string mainType)
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))], mainContentType: Pml + mainType);

        AssertSequence(Scan(package).Items.Select(static i => i.Text), "x");
    }

    [TestMethod]
    [DataRow("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml")]
    [DataRow("application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml")]
    [DataRow("application/vnd.ms-powerpoint.template.macroEnabled.main+xml")]
    public void ScanStream_ThePptxFamilyOfTheMacroEnabledContentTypes_IsScanned(string mainType)
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))], mainContentType: mainType);

        AssertSequence(Scan(package).Items.Select(static i => i.Text), "x");
    }

    [TestMethod]
    public void ScanStream_AFormatOfAnotherFamily_IsDeclinedWithoutReadingTheStream()
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))]);
        using var stream = new TrackingStream(package);

        PptxTextScan? scan = PptxTextScanner.ScanStream(stream, new LoadOptions { Format = DocumentFormat.Odp });

        Assert.IsNull(scan);
        Assert.AreEqual(0, stream.BytesRead);
    }

    [TestMethod]
    public void ScanStream_AFormatOfTheFamilyInTheOptions_IsScanned()
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))]);
        using var stream = new MemoryStream(package);

        PptxTextScan? scan = PptxTextScanner.ScanStream(stream, new LoadOptions { Format = DocumentFormat.Pptx });

        Assert.IsNotNull(scan);
        Assert.AreEqual(1, scan.Items.Count);
    }

    [TestMethod]
    public void ScanStream_ContentThatIsNotAPptxPackage_IsDeclined()
    {
        using var text = new MemoryStream(Encoding.UTF8.GetBytes("not a presentation, just text"));
        using var empty = new MemoryStream();
        var word = new OpcBuilder();
        word.AddPackageRelationship(Odr + "officeDocument", "word/document.xml");
        word.AddPart("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>");
        using var document = new MemoryStream(word.Build());

        Assert.IsNull(PptxTextScanner.ScanStream(text));
        Assert.IsNull(PptxTextScanner.ScanStream(empty));
        Assert.IsNull(PptxTextScanner.ScanStream(document));
    }

    [TestMethod]
    public void ScanStream_NullAndUnusableArguments_Throw()
    {
        using var writeOnly = new WriteOnlyStream();
        using var stream = new MemoryStream(Package(null, [("rId1", 256, Slide(Text(2, "x")))]));

        Assert.ThrowsExactly<ArgumentNullException>(() => PptxTextScanner.ScanStream(null!));
        Assert.ThrowsExactly<ArgumentException>(() => PptxTextScanner.ScanStream(writeOnly));
        Assert.ThrowsExactly<ArgumentException>(() => PptxTextScanner.ScanStream(stream, new LoadOptions { MaxPasswordAttempts = 0 }));
    }

    // ---- the operation it owns ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ScanStream_APackageOverTheInputLimit_FailsWithTheLimit()
    {
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "x")))]);
        var sink = new RecordingDiagnosticsSink();
        LoadOptions options = Options(sink) with { Limits = ResourceLimits.Server with { MaxInputBytes = 200 } };
        using var seekable = new MemoryStream(package);
        using Stream notSeekable = TestStreams.NonSeekable(new MemoryStream(package));

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => PptxTextScanner.ScanStream(seekable, options));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => PptxTextScanner.ScanStream(notSeekable, options));
        Assert.Contains("PS0511", sink.Codes);
    }

    [TestMethod]
    public void ScanStream_APartOverTheXmlLimit_FailsWithTheLimit()
    {
        string many = string.Concat(Enumerable.Range(2, 400).Select(static i => Text(i, "t")));
        byte[] package = Package(null, [("rId1", 256, Slide(many))]);
        var sink = new RecordingDiagnosticsSink();
        LoadOptions options = Options(sink) with { Limits = ResourceLimits.Server with { MaxXmlPartBytes = 4000 } };
        using var stream = new MemoryStream(package);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => PptxTextScanner.ScanStream(stream, options));
        Assert.Contains("PS0511", sink.Codes);
    }

    [TestMethod]
    public void ScanStream_ACancelledToken_CancelsTheOperation()
    {
        using var stream = new MemoryStream(Package(null, [("rId1", 256, Slide(Text(2, "x")))]));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => PptxTextScanner.ScanStream(stream, cancellationToken: cancellation.Token));
    }

    [TestMethod]
    public void ScanStream_ADamagedSlide_IsReportedToTheSinkOfTheOptionsAndScansTheOthers()
    {
        // The broken slide has show="0" before the damage; a slide that cannot be read is not hidden.
        string broken = "<p:sld xmlns:p=\"" + P + "\" show=\"0\"><p:cSld><<<broken";
        byte[] package = Package(null, [("rId1", 256, Slide(Text(2, "before"))), ("rId2", 257, broken), ("rId3", 258, Slide(Text(2, "after")))]);
        var sink = new RecordingDiagnosticsSink();

        PptxTextScan scan = Scan(package, Options(sink));

        AssertSequence(scan.Items.Select(static i => i.Text), "before", "after");
        AssertSequence(scan.Slides.Select(static s => string.Create(CultureInfo.InvariantCulture, $"{s.Index}|{s.Number}|{s.SlideId}|{s.Hidden}")), "0|1|256|False", "1|2|257|False", "2|3|258|False");
        sink.AssertCount("PS2103", 1);
        sink.AssertPart("PS2103", "/ppt/slides/slide2.xml");
    }

    // ---- reachability ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheScanner_IsVisibleToTheConversionAssembly()
    {
        string?[] visibleTo = [.. typeof(PptxTextScanner).Assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Select(static a => a.AssemblyName)];

        Assert.Contains("PowerSharp.Conversion", visibleTo);
        Assert.IsFalse(typeof(PptxTextScanner).IsVisible, "The scanner stays internal; the Conversion assembly sees it through InternalsVisibleTo.");
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private static PptxTextScan Scan(byte[] package, LoadOptions? options = null, PptxTextScanOptions? scanOptions = null)
    {
        using var stream = new MemoryStream(package);
        PptxTextScan? scan = PptxTextScanner.ScanStream(stream, options, scanOptions);
        Assert.IsNotNull(scan);
        return scan;
    }

    private static LoadOptions Options(RecordingDiagnosticsSink sink)
    {
        return new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] values = [.. actual];
        Assert.IsTrue(
            expected.SequenceEqual(values),
            "Expected: " + string.Join(", ", expected) + Environment.NewLine + "Actual: " + string.Join(", ", values));
    }

    private static string Describe(ScannedText item)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{item.Kind}|{item.Text}|{item.PartKind}|{item.PartName}|{item.SlideIndex}|{item.SlideId}|{item.ShapeId}|{item.ParagraphIndex}");
    }

    private static string Text(long id, string text)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"s\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></p:txBody></p:sp>";
    }

    private static string Slide(string shapes, string? rootAttributes = null)
    {
        return "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + rootAttributes + "><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + shapes
            + "</p:spTree></p:cSld></p:sld>";
    }

    // A package: the slides in list order as (relationship id, slide id, XML), with slide k in /ppt/slides/slide{k+1}.xml; the notes of the slide with the given
    // relationship id; the title of the core properties (or the raw XML of a core part); the attributes of p:presentation.
    private static byte[] Package(
        string? presentationAttributes,
        (string RelationshipId, long SlideId, string Xml)[] slides,
        string? notes = null,
        string? title = null,
        string? rawCore = null,
        string mainContentType = PresentationContentType)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        if (title is not null || rawCore is not null)
        {
            builder.AddPackageRelationship(CoreType, "docProps/core.xml");
            string core = rawCore ?? "<cp:coreProperties xmlns:cp=\"" + CoreNamespace + "\" xmlns:dc=\"" + DcNamespace + "\"><dc:title>" + title + "</dc:title></cp:coreProperties>";
            builder.AddPart(new BuilderPart("/docProps/core.xml", CoreContentType, core));
        }

        var ids = new StringBuilder();
        foreach ((string relationshipId, long slideId, _) in slides)
        {
            ids.Append("<p:sldId id=\"").Append(slideId.ToString(CultureInfo.InvariantCulture)).Append("\" r:id=\"").Append(relationshipId).Append("\"/>");
        }

        string xml = "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + presentationAttributes + "><p:sldIdLst>" + ids + "</p:sldIdLst></p:presentation>";
        var presentation = new BuilderPart("/ppt/presentation.xml", mainContentType, xml);
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int k = 0; k < slides.Length; k++)
        {
            (string relationshipId, _, string slideXml) = slides[k];
            string target = "slides/slide" + (k + 1).ToString(CultureInfo.InvariantCulture) + ".xml";
            targets[relationshipId] = target;
            presentation.AddRelationship(Odr + "slide", target, id: relationshipId);
            var slide = new BuilderPart("/ppt/" + target, Pml + "slide+xml", slideXml);
            if (relationshipId == notes)
            {
                slide.AddRelationship(Odr + "notesSlide", "../notesSlides/notesSlide1.xml", id: "rIdNotes");
                string body = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"n\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr/>"
                    + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>a note</a:t></a:r></a:p></p:txBody></p:sp>";
                string notesXml = Slide(body).Replace("p:sld", "p:notes", StringComparison.Ordinal);
                builder.AddPart(new BuilderPart("/ppt/notesSlides/notesSlide1.xml", Pml + "notesSlide+xml", notesXml));
            }

            builder.AddPart(slide);
        }

        builder.AddPart(presentation);
        return builder.Build();
    }

    // A stream over bytes that remembers whether it was disposed and how many bytes were read from it.
    private sealed class TrackingStream(byte[] content) : MemoryStream(content)
    {
        public bool Disposed { get; private set; }

        public int BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    // A stream that cannot be read.
    private sealed class WriteOnlyStream : MemoryStream
    {
        public override bool CanRead => false;
    }
}
