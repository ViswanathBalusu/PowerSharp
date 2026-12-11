// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The content-types stream reader and the inference of missing content types (T06.02.04, FR-PKG-130 to FR-PKG-136, FR-PKG-139, SR-PKG-001, spec 06
/// section 6.5). The expected content types are written out from the table of section 6.5 and from the signatures of the formats, not computed by the
/// code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-130")]
[Requirement("FR-PKG-131")]
[Requirement("FR-PKG-132")]
[Requirement("FR-PKG-133")]
[Requirement("FR-PKG-134")]
[Requirement("FR-PKG-135")]
[Requirement("FR-PKG-136")]
[Requirement("FR-PKG-139")]
[Requirement("SR-PKG-001")]
public sealed class ContentTypesReaderTests
{
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Octet = "application/octet-stream";
    private const string Rels = "application/vnd.openxmlformats-package.relationships+xml";
    private const string Slide = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0];

    private static readonly byte[] s_cfb = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0, 0, 0, 0, 0];

    private static readonly byte[] s_zip = [0x50, 0x4B, 0x03, 0x04, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private sealed class Run : IDisposable
    {
        public Run(bool recover = true)
        {
            Recover = recover;
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public bool Recover { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public int Count(string code)
        {
            return Sink.Diagnostics.Where(d => d.Code.Value == code).Sum(static d => d.Occurrences);
        }

        public ContentTypesReadResult Read(string? xml, string[] parts, Dictionary<string, byte[]>? headers = null)
        {
            return Read(xml is null ? null : Encoding.UTF8.GetBytes(xml), parts, headers);
        }

        public ContentTypesReadResult Read(byte[]? stream, string[] parts, Dictionary<string, byte[]>? headers = null)
        {
            Func<Stream>? open = stream is null ? null : () => new MemoryStream(stream, writable: false);
            PartName[] names = [.. parts.Select(static p => PartName.Parse(p))];
            PartHeaderReader? reader = headers is null
                ? null
                : (PartName part, Span<byte> buffer) =>
                {
                    if (!headers.TryGetValue(part.Value, out byte[]? bytes))
                    {
                        return 0;
                    }

                    int length = Math.Min(bytes.Length, buffer.Length);
                    bytes.AsSpan(0, length).CopyTo(buffer);
                    return length;
                };
            return ContentTypesReader.Read(open, names, reader, Recover, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string Types(params string[] children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"" + Ns + "\">" + string.Concat(children) + "</Types>";
    }

    private static string Default(string extension, string contentType)
    {
        return "<Default Extension=\"" + extension + "\" ContentType=\"" + contentType + "\"/>";
    }

    private static string Override(string partName, string contentType)
    {
        return "<Override PartName=\"" + partName + "\" ContentType=\"" + contentType + "\"/>";
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static PartName Part(string name)
    {
        return PartName.Parse(name);
    }

    // ----- FR-PKG-130, FR-PKG-131: entries and lookup -----

    [TestMethod]
    public void Read_DefaultsAndOverrides_AreTheMapInDocumentOrder()
    {
        using var run = new Run();
        string xml = Types(Default("rels", Rels), Default("xml", "application/xml"), Override("/ppt/slides/slide1.xml", Slide), Override("/ppt/presentation.xml", "a/pres"));

        ContentTypesReadResult result = run.Read(xml, ["/_rels/.rels", "/ppt/slides/slide1.xml", "/ppt/presentation.xml"]);

        Assert.AreEqual(ContentTypesStreamState.Read, result.State);
        Assert.AreEqual(0, result.InferredCount);
        AssertSequence(result.Map.Defaults.Keys.ToArray(), "rels", "xml");
        AssertSequence(result.Map.Overrides.Keys.Select(static k => k.Value).ToArray(), "/ppt/slides/slide1.xml", "/ppt/presentation.xml");
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void GetContentType_OverrideBeforeDefault_AndNoneWithout()
    {
        using var run = new Run();
        string xml = Types(Default("xml", "application/xml"), Override("/a/b.xml", "x/override"));
        ContentTypesReadResult result = run.Read(xml, ["/a/b.xml", "/a/c.xml", "/a/noext"]);

        Assert.AreEqual("x/override", result.Map.GetContentType(Part("/a/b.xml")));
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/a/c.xml")));
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/A/C.XML")), "Names and extensions are compared up to ASCII case.");
        Assert.AreEqual("x/override", result.Map.GetContentType(Part("/A/B.xml")));
        Assert.IsNull(result.Map.GetContentType(Part("/a/other.png")));
        Assert.AreEqual(Octet, result.Map.GetContentType(Part("/a/noext")), "A part without a type got one inferred.");
    }

    [TestMethod]
    public void Read_DefaultExtension_IsComparedAsciiCaseInsensitively()
    {
        using var run = new Run();
        ContentTypesReadResult result = run.Read(Types(Default("png", "image/png")), ["/m/a.PNG", "/m/b.Png"]);

        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/m/a.PNG")));
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/m/b.Png")));
        Assert.AreEqual("image/png", result.Map.Defaults["PNG"]);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Read_ContentTypesWithParametersAndCase_AreKeptAsRead()
    {
        using var run = new Run();
        string xml = Types(Default("txt", "Text/Plain; Charset=&quot;UTF-8&quot;"), Override("/a.bin", "Application/X-Thing;v=1"));

        ContentTypesReadResult result = run.Read(xml, ["/a.bin", "/b.txt"]);

        Assert.AreEqual("Text/Plain; Charset=\"UTF-8\"", result.Map.GetContentType(Part("/b.txt")));
        Assert.AreEqual("Application/X-Thing;v=1", result.Map.GetContentType(Part("/a.bin")));
        Assert.IsTrue(ContentType.TryParse(result.Map.GetContentType(Part("/b.txt"))!, out ContentType parsed));
        Assert.AreEqual("UTF-8", parsed.Parameters.Single().Value);
    }

    [TestMethod]
    public void Read_EmptyTypes_GivesEveryPartAnInferredType()
    {
        using var run = new Run();

        ContentTypesReadResult result = run.Read("<Types xmlns=\"" + Ns + "\"/>", ["/a.png"]);

        Assert.AreEqual(ContentTypesStreamState.Read, result.State);
        Assert.AreEqual(1, result.InferredCount);
        AssertSequence(run.Codes, "PS0623");
    }

    [TestMethod]
    public void Read_ForeignElementsAndComments_AreSkipped()
    {
        using var run = new Run();
        string xml = "<!-- c --><Types xmlns=\"" + Ns + "\" xmlns:x=\"urn:x\"><x:Default Extension=\"png\" ContentType=\"x/y\"/>"
            + "<Other><Default Extension=\"jpg\" ContentType=\"x/y\"/></Other><!-- c --><Default Extension=\"gif\" ContentType=\"image/gif\"><Default Extension=\"bmp\" ContentType=\"x/y\"/></Default></Types><!-- tail -->";

        ContentTypesReadResult result = run.Read(xml, ["/a.png"]);

        // Only the direct children in the namespace count.
        AssertSequence(result.Map.Defaults.Keys, "gif");
    }

    // ----- SR-PKG-001: attributes of the entries -----

    [TestMethod]
    public void Read_EntriesMissingAnAttribute_AreIgnored()
    {
        using var run = new Run();
        string xml = Types(
            "<Default ContentType=\"image/png\"/>",
            "<Default Extension=\"jpg\"/>",
            "<Override ContentType=\"x/y\"/>",
            "<Override PartName=\"/a.xml\"/>",
            Default("gif", "image/gif"));

        ContentTypesReadResult result = run.Read(xml, ["/a.xml", "/b.jpg"]);

        AssertSequence(result.Map.Defaults.Keys.ToArray(), "gif");
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/a.xml")));
        Assert.AreEqual("image/jpeg", result.Map.GetContentType(Part("/b.jpg")));
        Assert.AreEqual(2, result.InferredCount, "Both parts had no usable entry.");
    }

    [TestMethod]
    public void Read_ContentTypeThatIsNoMediaType_IsIgnoredAndTheTypeInferred()
    {
        using var run = new Run();
        string xml = Types(Default("png", "not a media type"), Override("/a.xml", ""));

        ContentTypesReadResult result = run.Read(xml, ["/m/a.png", "/a.xml"]);

        Assert.IsEmpty(result.Map.Defaults);
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/m/a.png")), "The type of the table, since the entry is no media type.");
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/a.xml")));
        Assert.AreEqual(2, result.InferredCount);
    }

    // ----- FR-PKG-132 and section 6.5: inference -----

    [TestMethod]
    public void Read_PartWithoutType_IsInferredFromTheExtensionTable_AndReportedPs0623()
    {
        using var run = new Run();
        string[] parts = ["/_rels/.rels", "/ppt/a.xml", "/m/a.png", "/m/b.JPG", "/m/c.jpeg", "/m/d.gif", "/m/e.emf", "/m/f.svg", "/e/o.bin", "/e/v.vml", "/e/s.xlsx", "/f/x.fntdata", "/m/a.mp3", "/m/b.wma", "/m/c.glb", "/m/d.tiff", "/m/e.wdp", "/x/unknown.zzz", "/x/noextension"];
        string[] expected =
        [
            Rels, "application/xml", "image/png", "image/jpeg", "image/jpeg", "image/gif", "image/x-emf", "image/svg+xml",
            "application/vnd.openxmlformats-officedocument.oleObject", "application/vnd.openxmlformats-officedocument.vmlDrawing",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/x-fontdata", "audio/mpeg", "audio/x-ms-wma",
            "model/gltf-binary", "image/tiff", "image/vnd.ms-photo", Octet, Octet,
        ];

        ContentTypesReadResult result = run.Read(Types(), parts);

        Assert.AreEqual(parts.Length, result.InferredCount);
        for (int i = 0; i < parts.Length; i++)
        {
            Assert.AreEqual(expected[i], result.Map.GetContentType(Part(parts[i])), parts[i]);
        }

        Assert.HasCount(parts.Length, run.Codes);
        Assert.IsTrue(run.Codes.All(static code => code == "PS0623"));
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual("/_rels/.rels", run.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void Read_PartWithoutType_SignatureComesBeforeTheExtension()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]>
        {
            ["/m/real.dat"] = s_png,
            ["/m/mislabelled.jpg"] = s_png,
            ["/e/object.bin"] = s_cfb,
            ["/e/sheet.xlsx"] = s_zip,
            ["/e/nothing.dat"] = [1, 2, 3, 4, 5],
        };

        ContentTypesReadResult result = run.Read(Types(), ["/m/real.dat", "/m/mislabelled.jpg", "/e/object.bin", "/e/sheet.xlsx", "/e/nothing.dat", "/e/unread.png"], headers);

        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/m/real.dat")), "A signature names the type of a part whose extension is unknown.");
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/m/mislabelled.jpg")), "The signature wins over a table entry for an image.");
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.oleObject", result.Map.GetContentType(Part("/e/object.bin")), "A compound file signature says less than the extension.");
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", result.Map.GetContentType(Part("/e/sheet.xlsx")), "A ZIP signature says less than the extension.");
        Assert.AreEqual(Octet, result.Map.GetContentType(Part("/e/nothing.dat")));
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/e/unread.png")), "A part that cannot be read falls back to the table.");
    }

    [TestMethod]
    public void Read_PartWithAZipSignatureAndNoTableEntry_GetsTheSniffedType()
    {
        using var run = new Run();

        ContentTypesReadResult result = run.Read(Types(), ["/e/inner.pack"], new Dictionary<string, byte[]> { ["/e/inner.pack"] = s_zip });

        Assert.AreEqual("application/zip", result.Map.GetContentType(Part("/e/inner.pack")));
    }

    [TestMethod]
    public void Read_PartsThatHaveATypeThatIsNotAMediaFamilyAreNotSniffedOrReported()
    {
        using var run = new Run();
        int calls = 0;
        string xml = Types(Default("xml", "application/xml"), Override("/a/b.dat", "x/y"));
        Func<Stream> open = () => new MemoryStream(Encoding.UTF8.GetBytes(xml));
        PartHeaderReader counting = (PartName _, Span<byte> _) =>
        {
            calls++;
            return 0;
        };

        ContentTypesReadResult result = ContentTypesReader.Read(open, [Part("/a/b.dat"), Part("/m/a.xml")], counting, allowRecovery: true, run.Scope);

        Assert.AreEqual(0, calls);
        Assert.AreEqual(0, result.InferredCount);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Read_InferredType_IsRecordedAsAnOverrideOfThePart()
    {
        using var run = new Run();

        ContentTypesReadResult result = run.Read(Types(Default("xml", "application/xml")), ["/a.xml", "/b.png"]);

        AssertSequence(result.Map.Overrides.Keys.Select(static k => k.Value).ToArray(), "/b.png");
        Assert.AreEqual("image/png", result.Map.Overrides[Part("/b.png")]);
    }

    // ----- FR-PKG-133: duplicates -----

    [TestMethod]
    public void Read_DuplicateDefaultExtension_KeepsTheFirstAndReportsPs0624()
    {
        using var run = new Run();
        string xml = Types(Default("png", "image/first"), Default("jpg", "image/jpg"), Default("png", "image/second"), Default("PNG", "image/third"));

        ContentTypesReadResult result = run.Read(xml, ["/a.png"]);

        Assert.AreEqual("image/first", result.Map.Defaults["png"]);
        Assert.AreEqual("image/first", result.Map.GetContentType(Part("/a.png")));
        Assert.AreEqual(2, run.Count("PS0624"), "Both repeats are reported.");
        Assert.AreEqual(1, run.Count("PS0627"), "The uppercase extension is reported as well.");
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics.First(static d => d.Code.Value == "PS0624").Severity);
    }

    [TestMethod]
    public void Read_DuplicateOverride_KeepsTheFirstAndReportsPs0624()
    {
        using var run = new Run();
        string xml = Types(Override("/a.xml", "x/first"), Override("/A.XML", "x/second"), Override("/a.xml", "x/third"));

        ContentTypesReadResult result = run.Read(xml, ["/a.xml"]);

        Assert.AreEqual("x/first", result.Map.GetContentType(Part("/a.xml")));
        Assert.HasCount(1, result.Map.Overrides);
        AssertSequence(run.Codes, "PS0624", "PS0624");
    }

    // ----- FR-PKG-134: overrides for parts that do not exist -----

    [TestMethod]
    public void Read_OverrideForMissingPart_IsIgnoredAndReportedPs0625()
    {
        using var run = new Run();
        string xml = Types(Override("/ppt/slides/slide9.xml", Slide), Override("/ppt/slides/slide1.xml", Slide), Override("no-slash.xml", "x/y"), Override("/a/../b.xml", "x/y"));

        ContentTypesReadResult result = run.Read(xml, ["/ppt/slides/slide1.xml"]);

        AssertSequence(result.Map.Overrides.Keys.Select(static k => k.Value).ToArray(), "/ppt/slides/slide1.xml");
        Assert.AreEqual(3, run.Count("PS0625"));
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual("[Content_Types].xml", run.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void Read_OverrideForPartNameThatDiffersInCase_AppliesToThePart()
    {
        using var run = new Run();

        ContentTypesReadResult result = run.Read(Types(Override("/PPT/Slides/Slide1.XML", Slide)), ["/ppt/slides/slide1.xml"]);

        Assert.AreEqual(Slide, result.Map.GetContentType(Part("/ppt/slides/slide1.xml")));
        Assert.IsEmpty(run.Codes);
    }

    // ----- FR-PKG-139: non-canonical extensions -----

    [TestMethod]
    public void Read_ExtensionWithADotOrUppercase_IsAcceptedAndNormalized()
    {
        using var run = new Run();
        string xml = Types(Default(".png", "image/png"), Default("JPG", "image/jpeg"), Default(".Gif", "image/gif"), Default("bmp", "image/bmp"));

        ContentTypesReadResult result = run.Read(xml, ["/a.png", "/b.jpg", "/c.gif", "/d.bmp"]);

        AssertSequence(result.Map.Defaults.Keys.ToArray(), "png", "jpg", "gif", "bmp");
        AssertSequence(run.Codes, "PS0627", "PS0627", "PS0627");
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual(0, result.InferredCount);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("..png")]
    [DataRow("a.b")]
    [DataRow("a/b")]
    [DataRow("a b")]
    public void Read_ExtensionThatCannotBeAnExtension_IsIgnoredSilently(string extension)
    {
        using var run = new Run();

        ContentTypesReadResult result = run.Read(Types(Default(extension, "x/y")), ["/a.png"]);

        Assert.IsEmpty(result.Map.Defaults);
        Assert.IsFalse(run.Codes.Contains("PS0627"));
    }

    // ----- FR-PKG-136: a missing or unreadable stream -----

    [TestMethod]
    public void Read_MissingStream_WithRecovery_InfersEveryTypeAndReportsPs0626AsWarning()
    {
        using var run = new Run(recover: true);

        ContentTypesReadResult result = run.Read((string?)null, ["/_rels/.rels", "/ppt/presentation.xml", "/ppt/media/image1.png"]);

        Assert.AreEqual(ContentTypesStreamState.Missing, result.State);
        Assert.AreEqual(3, result.InferredCount);
        Assert.AreEqual(Rels, result.Map.GetContentType(Part("/_rels/.rels")));
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/ppt/presentation.xml")));
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/ppt/media/image1.png")));
        AssertSequence(run.Codes, "PS0626", "PS0623", "PS0623", "PS0623");
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Read_MissingStream_WithoutRecovery_IsCorruptWithPs0626AsError()
    {
        using var run = new Run(recover: false);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read((string?)null, ["/a.xml"]));

        Assert.AreEqual("PS0626", exception.Code.Value);
        AssertSequence(run.Codes, "PS0626");
        Assert.AreEqual(DiagnosticSeverity.Error, run.Sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Read_PackageWithoutPartsAndWithoutStream_StillReports()
    {
        using var run = new Run(recover: true);

        ContentTypesReadResult result = run.Read((string?)null, []);

        Assert.AreEqual(ContentTypesStreamState.Missing, result.State);
        AssertSequence(run.Codes, "PS0626");
    }

    [TestMethod]
    [DataRow("<Types xmlns=\"" + Ns + "\"><Default Extension=\"png\" ContentType=\"image/png\"/>", DisplayName = "unclosed root")]
    [DataRow("<Types xmlns=\"" + Ns + "\"><Default Extension=\"png\" ContentType=\"image/png\"></Types>", DisplayName = "mismatched end tag")]
    [DataRow("not xml at all", DisplayName = "text")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("<Types xmlns=\"urn:other\"><Default Extension=\"png\" ContentType=\"image/png\"/></Types>", DisplayName = "wrong namespace")]
    [DataRow("<Types><Default Extension=\"png\" ContentType=\"image/png\"/></Types>", DisplayName = "no namespace")]
    [DataRow("<Package xmlns=\"" + Ns + "\"><Default Extension=\"png\" ContentType=\"image/png\"/></Package>", DisplayName = "wrong root")]
    [DataRow("<!DOCTYPE Types [<!ENTITY a \"b\">]><Types xmlns=\"" + Ns + "\"><Default Extension=\"png\" ContentType=\"image/png\"/></Types>", DisplayName = "document type declaration")]
    [DataRow("<Types xmlns=\"" + Ns + "\"><Default Extension=\"png\" ContentType=\"image/png\"/></Types><Types xmlns=\"" + Ns + "\"/>", DisplayName = "two roots")]
    public void Read_UnreadableStream_WithRecovery_DiscardsItAndInfers(string xml)
    {
        using var run = new Run(recover: true);

        ContentTypesReadResult result = run.Read(xml, ["/m/a.png"]);

        Assert.AreEqual(ContentTypesStreamState.Unreadable, result.State);
        Assert.IsEmpty(result.Map.Defaults, "Nothing of a damaged stream is trusted, not even the entries before the damage.");
        Assert.AreEqual(1, result.InferredCount);
        AssertSequence(run.Codes, "PS0626", "PS0623");
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Read_UnreadableStream_WithoutRecovery_IsCorruptWithPs0626()
    {
        using var run = new Run(recover: false);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read("<Types xmlns=\"" + Ns + "\"><oops", ["/a.xml"]));

        Assert.AreEqual("PS0626", exception.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual("[Content_Types].xml", run.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void Read_StreamWithAByteOrderMarkAndUtf16_IsRead()
    {
        using var run = new Run();
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Types(Default("png", "image/png")).Replace("UTF-8", "UTF-16", StringComparison.Ordinal))];

        ContentTypesReadResult result = run.Read(utf16, ["/a.png"]);

        Assert.AreEqual(ContentTypesStreamState.Read, result.State);
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/a.png")));
    }

    [TestMethod]
    public void Read_ManyOverridesForMissingParts_DoNotGrowTheMap()
    {
        using var run = new Run();
        string xml = Types([.. Enumerable.Range(0, 2000).Select(static i => Override("/missing/part" + i + ".xml", "x/y")), Override("/a.xml", "x/z")]);

        ContentTypesReadResult result = run.Read(xml, ["/a.xml"]);

        Assert.HasCount(1, result.Map.Overrides);
        Assert.IsTrue(run.Codes.Contains("PS0625"));
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => ContentTypesReader.Read(null, null!, null, true, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentTypesReader.Read(null, [], null, true, null!));
    }

    // ----- the ZIP overload -----

    private sealed class ZipRun : IDisposable
    {
        private readonly MemoryStream _source;

        public ZipRun(ZipBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Directory = ZipDirectory.Read(_source, Scope);
            Validity = ZipEntryValidity.Evaluate(_source, Scope, Directory);
            Reader = new ZipReader(_source, Directory, Validity, Scope);
            Mappings = ZipPartMapper.Map(Directory.Entries, Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ZipDirectory Directory { get; }

        public ZipEntryValidity Validity { get; }

        public ZipReader Reader { get; }

        public ImmutableArray<ZipItemMapping> Mappings { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public ContentTypesReadResult Read(bool recover = true)
        {
            return ContentTypesReader.Read(Reader, Mappings, recover, Scope);
        }

        public void Dispose()
        {
            Reader.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }

    private static ZipEntrySpec Deflated(string name, byte[] data)
    {
        return new ZipEntrySpec(name, data) { Method = ZipEntrySpec.MethodDeflate };
    }

    [TestMethod]
    public void ReadZip_ReadsTheStreamAndSniffsPartsThatHaveNoType()
    {
        string xml = Types(Default("rels", Rels), Default("xml", "application/xml"), Override("/ppt/presentation.xml", "x/main"));
        ZipBuilder builder = new ZipBuilder()
            .Add(Deflated("[Content_Types].xml", Encoding.UTF8.GetBytes(xml)))
            .Add("_rels/.rels", Encoding.UTF8.GetBytes("<Relationships/>"))
            .Add("ppt/presentation.xml", Encoding.UTF8.GetBytes("<p/>"))
            .Add(Deflated("ppt/media/image1.dat", s_png))
            .Add("ppt/media/folder/", [])
            .Add("ppt/embeddings/oleObject1.bin", s_cfb)
            .Add("ppt/media/short.dat", [1]);
        using var run = new ZipRun(builder);

        ContentTypesReadResult result = run.Read();

        Assert.AreEqual(ContentTypesStreamState.Read, result.State);
        Assert.AreEqual(Rels, result.Map.GetContentType(Part("/_rels/.rels")));
        Assert.AreEqual("x/main", result.Map.GetContentType(Part("/ppt/presentation.xml")));
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/ppt/media/image1.dat")), "The first bytes of a deflated entry are sniffed.");
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.oleObject", result.Map.GetContentType(Part("/ppt/embeddings/oleObject1.bin")));
        Assert.AreEqual(Octet, result.Map.GetContentType(Part("/ppt/media/short.dat")));
        Assert.AreEqual(3, result.InferredCount);
        AssertSequence(run.Codes, "PS0623", "PS0623", "PS0623");
    }

    [TestMethod]
    public void ReadZip_ContentTypesItemNameIsMatchedWithoutRegardToCase_AndTheFirstOneIsUsed()
    {
        ZipBuilder builder = new ZipBuilder()
            .Add("a.xml", Encoding.UTF8.GetBytes("<a/>"))
            .Add("[content_types].XML", Encoding.UTF8.GetBytes(Types(Default("xml", "x/first"))))
            .Add("[Content_Types].xml", Encoding.UTF8.GetBytes(Types(Default("xml", "x/second"))));
        using var run = new ZipRun(builder);

        ContentTypesReadResult result = run.Read();

        Assert.AreEqual("x/first", result.Map.GetContentType(Part("/a.xml")));
        Assert.IsTrue(run.Codes.Length > 0 && run.Codes.All(static code => code == "PS0612"), "Only the zip layer reports, for the second item.");
    }

    [TestMethod]
    public void ReadZip_NoContentTypesItem_RecoversOrIsCorrupt()
    {
        ZipBuilder builder = new ZipBuilder()
            .Add("_rels/.rels", Encoding.UTF8.GetBytes("<Relationships/>"))
            .Add("ppt/slides/slide1.xml", Encoding.UTF8.GetBytes("<sld/>"));
        using var run = new ZipRun(builder);

        ContentTypesReadResult result = run.Read(recover: true);
        Assert.AreEqual(ContentTypesStreamState.Missing, result.State);
        Assert.AreEqual(Rels, result.Map.GetContentType(Part("/_rels/.rels")));
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/ppt/slides/slide1.xml")));
        AssertSequence(run.Codes, "PS0626", "PS0623", "PS0623");

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(recover: false));
        Assert.AreEqual("PS0626", exception.Code.Value);
    }

    [TestMethod]
    public void ReadZip_OverrideForAPartThatTheArchiveHasOnlyAsAFolderOrAnInvalidItem_IsReportedMissing()
    {
        string xml = Types(Override("/a/b.xml", "x/y"), Override("/c.xml", "x/y"));
        ZipBuilder builder = new ZipBuilder()
            .Add("[Content_Types].xml", Encoding.UTF8.GetBytes(xml))
            .Add("a/b.xml/", [])
            .Add("c.xml", Encoding.UTF8.GetBytes("<c/>"));
        using var run = new ZipRun(builder);

        ContentTypesReadResult result = run.Read();

        AssertSequence(result.Map.Overrides.Keys.Select(static k => k.Value).ToArray(), "/c.xml");
        AssertSequence(run.Codes, "PS0625");
    }

    [TestMethod]
    public void ReadZip_MappingsOfAnotherArchive_Throw()
    {
        using var run = new ZipRun(new ZipBuilder().Add("a.xml", [1]));

        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesReader.Read(run.Reader, [], true, run.Scope));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesReader.Read(run.Reader, default, true, run.Scope));
    }

    // ----- ConventionalContentTypes -----

    [TestMethod]
    [DataRow("rels", Rels)]
    [DataRow("xml", "application/xml")]
    [DataRow("png", "image/png")]
    [DataRow("jpg", "image/jpeg")]
    [DataRow("wmv", "video/x-ms-wmv")]
    public void IsConventional_ExtensionWithItsTableType_IsTrue_EvenWithDifferentCaseAndParameters(string extension, string contentType)
    {
        Assert.IsTrue(ConventionalContentTypes.IsConventional(extension, contentType));
        Assert.IsTrue(ConventionalContentTypes.IsConventional(extension, contentType.ToUpperInvariant()));
        Assert.IsFalse(ConventionalContentTypes.IsConventional(extension, contentType + "; a=b"), "A parameter makes it another media type.");
    }

    [TestMethod]
    [DataRow("png", "image/jpeg")]
    [DataRow("unknown", "image/png")]
    [DataRow("png", "garbage")]
    public void IsConventional_OtherTypeOrUnknownExtension_IsFalse(string extension, string contentType)
    {
        Assert.IsFalse(ConventionalContentTypes.IsConventional(extension, contentType));
    }
}
