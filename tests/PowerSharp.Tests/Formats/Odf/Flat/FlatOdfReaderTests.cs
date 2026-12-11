// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Flat;

/// <summary>
/// Tests of <see cref="FlatOdfReader"/> and <see cref="Base64BlobDecoder"/> (T23.01.04, FR-ODP-020, FR-ODP-021, FR-ODP-022): the split of the
/// <c>office:document</c> root into virtual parts, inline base64 data decoded into blobs, inline subdocuments, equality with the package twin, and the
/// memory a 100 MB file takes. Expected values are literals from the specification or are computed with the framework (SHA-256, base64, XML) and not with
/// the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-020")]
public sealed class FlatOdfReaderTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string Template = "application/vnd.oasis.opendocument.presentation-template";
    private const string OfficeUri = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string DrawUri = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string XlinkUri = "http://www.w3.org/1999/xlink";
    private const string Namespaces =
        " xmlns:office=\"" + OfficeUri + "\""
        + " xmlns:draw=\"" + DrawUri + "\""
        + " xmlns:xlink=\"" + XlinkUri + "\""
        + " xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\""
        + " xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\""
        + " xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\""
        + " xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\""
        + " xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\"";

    private const string Body = "<office:body><office:presentation><draw:page draw:name=\"page1\"/></office:presentation></office:body>";

    private static readonly XNamespace s_office = OfficeUri;
    private static readonly XNamespace s_draw = DrawUri;
    private static readonly XNamespace s_xlink = XlinkUri;

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    private sealed class Run : IDisposable
    {
        public Run(BlobStoreOptions? storage = null, ResourceLimits? limits = null)
        {
            Blobs = new BlobStore(storage);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public BlobStore Blobs { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public FlatOdfDocument Read(string xml)
        {
            using var source = new MemoryStream(new UTF8Encoding(false).GetBytes(xml));
            return FlatOdfReader.Read(source, Blobs, Scope);
        }

        public FlatOdfDocument Read(Stream source)
        {
            return FlatOdfReader.Read(source, Blobs, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    private static string Flat(string children, string? mimetype = Presentation, string version = "1.3")
    {
        string mime = mimetype is null ? string.Empty : " office:mimetype=\"" + mimetype + "\"";
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<office:document" + Namespaces + " office:version=\"" + version + "\"" + mime + ">" + children + "</office:document>";
    }

    private static XElement Parse(FlatOdfDocument document, FlatOdfPart part)
    {
        using XmlReader reader = document.CreateXmlReader(part);
        return XDocument.Load(reader).Root!;
    }

    private static string Text(FlatOdfPart part)
    {
        using Stream stream = part.OpenRead();
        return new StreamReader(stream, new UTF8Encoding(false)).ReadToEnd();
    }

    private static void AssertSequence(string[] expected, IEnumerable<string> actual)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] ChildNames(XElement element)
    {
        return [.. element.Elements().Select(static e => e.Name.LocalName)];
    }

    private static string Base64(byte[] data)
    {
        return Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks);
    }

    private static string HashName(byte[] data, string folder, string extension)
    {
        return folder + Convert.ToHexString(SHA256.HashData(data))[..16].ToLowerInvariant() + "." + extension;
    }

    private static byte[] Pseudo(int length, int seed)
    {
        byte[] data = new byte[length];
        uint state = (uint)seed * 2654435761u + 1;
        for (int i = 0; i < data.Length; i++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            data[i] = (byte)state;
        }

        return data;
    }

    private static byte[] ReadBlob(Run run, BlobId id)
    {
        using Stream stream = run.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // ------------------------------------------------------------------ the split into virtual parts

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_FlatDocument_SplitsTheRootChildrenIntoTheFourParts()
    {
        const string Children =
            "<office:meta><meta:generator>Test/1.0</meta:generator></office:meta>"
            + "<office:settings><draw:marker/></office:settings>"
            + "<office:scripts/>"
            + "<office:font-face-decls><style:font-face style:name=\"Arial\"/></office:font-face-decls>"
            + "<office:styles><style:style style:name=\"Default\" style:family=\"graphic\"/></office:styles>"
            + "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>"
            + "<office:master-styles><style:master-page style:name=\"Default\"/></office:master-styles>"
            + Body;
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat(Children));

        Assert.AreEqual(DocumentFormat.Fodp, document.Format);
        Assert.AreEqual(OdfMediaKind.Presentation, document.MediaKind);
        Assert.IsFalse(document.IsTemplate);
        Assert.AreEqual(Presentation, document.MediaType);
        Assert.AreEqual("1.3", document.Version);
        AssertSequence(["styles.xml", "content.xml", "meta.xml", "settings.xml"], document.CoreParts.Select(static p => p.Name).ToArray());
        Assert.AreEqual("styles.xml", document.Styles?.Name);
        Assert.AreEqual("content.xml", document.Content?.Name);
        Assert.AreEqual("meta.xml", document.Meta?.Name);
        Assert.AreEqual("settings.xml", document.Settings?.Name);

        XElement styles = Parse(document, document.Styles!);
        XElement content = Parse(document, document.Content!);
        XElement meta = Parse(document, document.Meta!);
        XElement settings = Parse(document, document.Settings!);
        Assert.AreEqual(s_office + "document-styles", styles.Name);
        Assert.AreEqual(s_office + "document-content", content.Name);
        Assert.AreEqual(s_office + "document-meta", meta.Name);
        Assert.AreEqual(s_office + "document-settings", settings.Name);
        AssertSequence(["font-face-decls", "styles", "automatic-styles", "master-styles"], ChildNames(styles));
        AssertSequence(["scripts", "font-face-decls", "automatic-styles", "body"], ChildNames(content));
        AssertSequence(["meta"], ChildNames(meta));
        AssertSequence(["settings"], ChildNames(settings));
        Assert.AreEqual("Test/1.0", meta.Descendants().First(static e => e.Name.LocalName == "generator").Value);

        // Every part keeps the version and the namespace declarations of the root and not its media type.
        foreach (XElement part in new[] { styles, content, meta, settings })
        {
            Assert.AreEqual("1.3", (string?)part.Attribute(s_office + "version"));
            Assert.IsNull(part.Attribute(s_office + "mimetype"));
            Assert.AreEqual(DrawUri, part.GetNamespaceOfPrefix("draw")?.NamespaceName);
            Assert.AreEqual(XlinkUri, part.GetNamespaceOfPrefix("xlink")?.NamespaceName);
        }

        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_MinimalDocument_WritesExactlyTheExpectedPartBytes()
    {
        const string Root = "<?xml version=\"1.0\"?><office:document xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\" office:version=\"1.2\" office:mimetype=\"" + Presentation + "\">";
        using var run = new Run();

        FlatOdfDocument document = run.Read(Root + "<!-- gone --><office:body><office:presentation><draw:page draw:name=\"a &amp; b\"> <![CDATA[x < y]]></draw:page></office:presentation></office:body></office:document>");

        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<office:document-content xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\" office:version=\"1.2\">"
            + "<office:body><office:presentation><draw:page draw:name=\"a &amp; b\"> x &lt; y</draw:page></office:presentation></office:body>"
            + "</office:document-content>",
            Text(document.Content!));
        AssertSequence(["content.xml"], document.CoreParts.Select(static p => p.Name).ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_FontFacesAndAutomaticStyles_GoToBothTheStylesAndTheContentPart()
    {
        // A package scopes them per file; the flat document has one of each, so each part gets the same element.
        const string Children =
            "<office:font-face-decls><style:font-face style:name=\"Arial\"/></office:font-face-decls>"
            + "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>"
            + Body;
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat(Children));

        foreach (FlatOdfPart part in new[] { document.Styles!, document.Content! })
        {
            XElement root = Parse(document, part);
            Assert.AreEqual("Arial", (string?)root.Element(s_office + "font-face-decls")?.Elements().Single().Attributes().Single(static a => a.Name.LocalName == "name"));
            Assert.AreEqual("P1", (string?)root.Element(s_office + "automatic-styles")?.Elements().Single().Attributes().Single(static a => a.Name.LocalName == "name"));
        }

        Assert.IsNull(document.Meta);
        Assert.IsNull(document.Settings);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_ForeignRootChild_IsKeptInTheContentPart()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<x:extra xmlns:x=\"urn:example:ext\" x:a=\"1\"/>" + Body));

        XElement content = Parse(document, document.Content!);
        Assert.AreEqual("extra", content.Elements().First().Name.LocalName);
        Assert.AreEqual("urn:example:ext", content.Elements().First().Name.NamespaceName);
        Assert.AreEqual("1", (string?)content.Elements().First().Attribute(XName.Get("a", "urn:example:ext")));
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_TemplateMimetype_IsATemplate()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat(Body, Template));

        Assert.AreEqual(DocumentFormat.Fodp, document.Format);
        Assert.AreEqual(OdfMediaKind.PresentationTemplate, document.MediaKind);
        Assert.IsTrue(document.IsTemplate);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_MissingMimetypeWithAPresentationBody_IsAccepted()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat(Body, mimetype: null, version: "1.1"));

        Assert.AreEqual(OdfMediaKind.Presentation, document.MediaKind);
        Assert.IsNull(document.MediaType);
        Assert.AreEqual("1.1", document.Version);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_MissingMimetypeAndMissingVersion_ReportTheyAreMissing()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read("<office:document xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\">" + Body + "</office:document>");

        Assert.IsNull(document.Version);
        Assert.IsNull(document.MediaType);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_MissingMimetypeWithoutAPresentationBody_IsUnsupported()
    {
        using var run = new Run();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => run.Read(Flat("<office:body><office:text/></office:body>", mimetype: null)));

        StringAssert.Contains(exception.Message, "not a presentation", StringComparison.Ordinal);
        AssertSequence(["PSA3102"], run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    [DataRow("application/vnd.oasis.opendocument.text", "not a presentation")]
    [DataRow("application/vnd.sun.xml.impress", "OpenOffice.org 1.x")]
    [DataRow("text/plain", "not an OpenDocument presentation")]
    public void Read_OtherMediaType_IsUnsupported(string mediaType, string expected)
    {
        using var run = new Run();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Read(Flat(Body, mediaType)));

        StringAssert.Contains(exception.Message, expected, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-ODP-032")]
    public void Read_OpenOfficeOneDotXRoot_IsUnsupported()
    {
        using var run = new Run();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => run.Read("<office:document xmlns:office=\"http://openoffice.org/2000/office\"><office:body/></office:document>"));

        StringAssert.Contains(exception.Message, "OpenOffice.org 1.x", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    [DataRow("<html xmlns=\"http://www.w3.org/1999/xhtml\"/>")]
    [DataRow("<office:document-content xmlns:office=\"" + OfficeUri + "\"/>")]
    public void Read_RootThatIsNotOfficeDocument_IsUnsupported(string xml)
    {
        using var run = new Run();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Read(xml));
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_DocumentWithoutBody_IsCorrupt()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => run.Read(Flat("<office:styles/>")));

        StringAssert.Contains(exception.Message, "office:body", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-ODP-030")]
    public void Read_MalformedXml_IsCorruptWithTheLineOfTheError()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => run.Read(Flat("<office:body>\n<office:presentation></office:body>")));

        Assert.AreEqual(3, exception.Location?.Line, "Line 1 is the declaration, line 2 the start of the body, line 3 the mismatched end tag.");
        Assert.IsFalse(exception.Message.Contains("presentation", StringComparison.Ordinal), "The message does not repeat document text.");
    }

    [TestMethod]
    [Requirement("FR-ODP-030")]
    public void Read_DocumentTypeDeclaration_IsIgnoredAndNothingIsFetched()
    {
        using var run = new Run();
        string xml = Flat(Body).Replace("<office:document", "<!DOCTYPE office:document [<!ENTITY x SYSTEM \"http://127.0.0.1:1/evil\">]>\n<office:document", StringComparison.Ordinal);

        FlatOdfDocument document = run.Read(xml);

        Assert.AreEqual(OdfMediaKind.Presentation, document.MediaKind);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_NonSeekableSource_Works()
    {
        using var run = new Run();
        using Stream source = TestStreams.NonSeekable(new MemoryStream(new UTF8Encoding(false).GetBytes(Flat(Body))));

        FlatOdfDocument document = run.Read(source);

        Assert.IsNotNull(document.Content);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_TextAndSurrogatePairsLongerThanAChunk_AreCopiedUnchanged()
    {
        // Every offset of an emoji (a surrogate pair) against the chunk size of the copy occurs in this text.
        var builder = new StringBuilder();
        for (int i = 0; i < 9000; i++)
        {
            builder.Append((char)('a' + (i % 26)));
            if (i % 7 == 0)
            {
                builder.Append("\U0001F600");
            }
        }

        string text = builder.ToString();
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><text:p>" + text + "</text:p></draw:page></office:presentation></office:body>"));

        XElement paragraph = Parse(document, document.Content!).Descendants().Single(static e => e.Name.LocalName == "p");
        Assert.AreEqual(text, paragraph.Value);
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_AttributesWithPrefixes_KeepTheirNamespaces()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page draw:name=\"p\" xml:space=\"preserve\" xml:lang=\"de\" xlink:href=\"#x\"/></office:presentation></office:body>"));

        XElement page = Parse(document, document.Content!).Descendants(s_draw + "page").Single();
        Assert.AreEqual("p", (string?)page.Attribute(s_draw + "name"));
        Assert.AreEqual("preserve", (string?)page.Attribute(XNamespace.Xml + "space"));
        Assert.AreEqual("de", (string?)page.Attribute(XNamespace.Xml + "lang"));
        Assert.AreEqual("#x", (string?)page.Attribute(s_xlink + "href"));
    }

    [TestMethod]
    [Requirement("FR-ODP-020")]
    public void Read_WhenTheMemoryBudgetForTheXmlIsTooSmall_FailsWithPs0511()
    {
        using var run = new Run(new BlobStoreOptions { MaxInMemoryBytes = 2_000, AllowTemporaryFiles = false });
        string longText = new('x', 20_000);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => run.Read(Flat("<office:body><office:presentation><draw:page><text:p>" + longText + "</text:p></draw:page></office:presentation></office:body>")));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MemoryBudgetBytes", exception.LimitId.Name);
    }

    // ------------------------------------------------------------------ inline base64 data

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_InlineImage_IsDecodedIntoABlobAndLinkedFromTheImageElement()
    {
        using var run = new Run();
        string children = "<office:body><office:presentation><draw:page><draw:frame draw:name=\"F\"><draw:image xlink:type=\"simple\" xlink:show=\"embed\" xlink:actuate=\"onLoad\">\n"
            + "  <office:binary-data>" + Base64(s_png) + "</office:binary-data>\n"
            + "  <text:p>alt</text:p></draw:image></draw:frame></draw:page></office:presentation></office:body>";

        FlatOdfDocument document = run.Read(Flat(children));

        string expectedPath = HashName(s_png, "Pictures/", "png");
        XElement image = Parse(document, document.Content!).Descendants(s_draw + "image").Single();
        Assert.AreEqual(expectedPath, (string?)image.Attribute(s_xlink + "href"));
        Assert.AreEqual("simple", (string?)image.Attribute(s_xlink + "type"));
        Assert.AreEqual("embed", (string?)image.Attribute(s_xlink + "show"));
        Assert.AreEqual("onLoad", (string?)image.Attribute(s_xlink + "actuate"));
        Assert.IsFalse(Text(document.Content!).Contains("binary-data", StringComparison.Ordinal));
        Assert.AreEqual("alt", image.Elements().Single().Value);

        FlatOdfResource resource = document.Resources.Single();
        Assert.AreEqual(expectedPath, resource.Path);
        Assert.AreEqual(s_png.Length, resource.Length);
        Assert.AreEqual(new BlobId(SHA256.HashData(s_png)), resource.Id);
        CollectionAssert.AreEqual(s_png, ReadBlob(run, resource.Id));
        Assert.AreSame(resource, document.FindResource(expectedPath));
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_ImageLargerThanTheDecodeChunks_IsDecodedExactly()
    {
        // 200,003 bytes: the base64 text crosses the 8,192-character chunks of the decoder and every kind of group boundary.
        byte[] data = Pseudo(200_003, 5);
        data[0] = 0xFF;
        data[1] = 0xD8;
        data[2] = 0xFF;
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:image><office:binary-data>" + Base64(data) + "</office:binary-data></draw:image></draw:frame></draw:page></office:presentation></office:body>"));

        FlatOdfResource resource = document.Resources.Single();
        Assert.AreEqual(HashName(data, "Pictures/", "jpg"), resource.Path);
        CollectionAssert.AreEqual(data, ReadBlob(run, resource.Id));
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_SameImageTwice_IsOneResourceAndTheSameLink()
    {
        using var run = new Run();
        string image = "<draw:frame><draw:image><office:binary-data>" + Base64(s_png) + "</office:binary-data></draw:image></draw:frame>";

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page>" + image + image + "</draw:page></office:presentation></office:body>"));

        Assert.HasCount(1, document.Resources);
        string[] hrefs = [.. Parse(document, document.Content!).Descendants(s_draw + "image").Select(static e => (string)e.Attribute(s_xlink + "href")!)];
        AssertSequence([document.Resources[0].Path, document.Resources[0].Path], hrefs);
        Assert.AreEqual(1, run.Blobs.Count);
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_BinaryDataOfEveryParentKind_IsLinkedWithTheMatchingPath()
    {
        byte[] picture = Pseudo(50, 1);
        byte[] ole = Pseudo(60, 2);
        byte[] font = [0x00, 0x01, 0x00, 0x00, 9, 9, 9, 9];
        byte[] svg = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        byte[] emf = new byte[64];
        emf[0] = 1;
        " EMF"u8.CopyTo(emf.AsSpan(40));
        static string Binary(byte[] bytes)
        {
            return "<office:binary-data>" + Base64(bytes) + "</office:binary-data>";
        }
        string children =
            "<office:font-face-decls><style:font-face style:name=\"F\"><svg:font-face-src><svg:font-face-uri xlink:type=\"simple\">" + Binary(font) + "</svg:font-face-uri></svg:font-face-src></style:font-face></office:font-face-decls>"
            + "<office:styles><draw:fill-image draw:name=\"fi\">" + Binary(picture) + "</draw:fill-image>"
            + "<text:list-level-style-image text:level=\"1\">" + Binary(svg) + "</text:list-level-style-image>"
            + "<style:style style:name=\"S\"><style:graphic-properties><style:background-image>" + Binary(emf) + "</style:background-image></style:graphic-properties></style:style></office:styles>"
            + "<office:body><office:presentation><draw:page><draw:frame><draw:object-ole>" + Binary(ole) + "</draw:object-ole></draw:frame></draw:page></office:presentation></office:body>";
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat(children));

        XElement styles = Parse(document, document.Styles!);
        XElement content = Parse(document, document.Content!);
        Assert.AreEqual(HashName(font, "Fonts/", "ttf"), (string?)styles.Descendants().Single(static e => e.Name.LocalName == "font-face-uri").Attribute(s_xlink + "href"));
        Assert.AreEqual(HashName(picture, "Pictures/", "bin"), (string?)styles.Descendants(s_draw + "fill-image").Single().Attribute(s_xlink + "href"));
        Assert.AreEqual(HashName(svg, "Pictures/", "svg"), (string?)styles.Descendants().Single(static e => e.Name.LocalName == "list-level-style-image").Attribute(s_xlink + "href"));
        Assert.AreEqual(HashName(emf, "Pictures/", "emf"), (string?)styles.Descendants().Single(static e => e.Name.LocalName == "background-image").Attribute(s_xlink + "href"));
        Assert.AreEqual("./Object 1", (string?)content.Descendants(s_draw + "object-ole").Single().Attribute(s_xlink + "href"));
        Assert.AreEqual("Object 1", document.Resources.Single(static r => r.Path.StartsWith("Object", StringComparison.Ordinal)).Path);
        Assert.HasCount(5, document.Resources);
        CollectionAssert.AreEqual(ole, ReadBlob(run, document.FindResource("Object 1")!.Id));
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_ImageWithAnExistingHref_GetsTheBlobPathInstead()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:image xlink:href=\"old.png\"><office:binary-data>" + Base64(s_png) + "</office:binary-data></draw:image></draw:frame></draw:page></office:presentation></office:body>"));

        XElement image = Parse(document, document.Content!).Descendants(s_draw + "image").Single();
        Assert.AreEqual(HashName(s_png, "Pictures/", "png"), (string?)image.Attribute(s_xlink + "href"));
        Assert.AreEqual(1, image.Attributes(s_xlink + "href").Count());
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_ImageNotInTheFirstChildPosition_StillGetsItsLink()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:image> <office:binary-data>" + Base64(s_png) + "</office:binary-data> <!-- c --> </draw:image></draw:frame></draw:page></office:presentation></office:body>"));

        XElement image = Parse(document, document.Content!).Descendants(s_draw + "image").Single();
        Assert.AreEqual(HashName(s_png, "Pictures/", "png"), (string?)image.Attribute(s_xlink + "href"));
        Assert.IsFalse(image.HasElements);
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_EmptyBinaryData_StoresNothingAndReportsNothing()
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:image><office:binary-data/></draw:image><draw:image><office:binary-data>  \n </office:binary-data></draw:image></draw:frame></draw:page></office:presentation></office:body>"));

        Assert.IsEmpty(document.Resources);
        Assert.AreEqual(0, run.Blobs.Count);
        Assert.AreEqual(0, run.Codes.Length);
        Assert.IsTrue(Parse(document, document.Content!).Descendants(s_draw + "image").All(static e => e.Attribute(s_xlink + "href") is null));
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    [DataRow("AAAA*AAA", DisplayName = "character outside the alphabet")]
    [DataRow("AAAAA", DisplayName = "incomplete group")]
    [DataRow("AA=A", DisplayName = "padding in the middle")]
    [DataRow("AAAA<b/>AAAA", DisplayName = "element inside")]
    public void Read_InvalidBase64_IsReportedWithPs0410AndTheRestOfTheDocumentIsRead(string content)
    {
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:image><office:binary-data>" + content + "</office:binary-data><text:p>kept</text:p></draw:image></draw:frame><draw:frame><draw:image><office:binary-data>" + Base64(s_png) + "</office:binary-data></draw:image></draw:frame></draw:page></office:presentation></office:body>"));

        AssertSequence(["PS0410"], run.Codes);
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Diagnostics[0].Severity);
        Assert.IsNotNull(run.Sink.Diagnostics[0].Location?.Line);
        XElement[] images = [.. Parse(document, document.Content!).Descendants(s_draw + "image")];
        Assert.IsNull(images[0].Attribute(s_xlink + "href"));
        Assert.AreEqual("kept", images[0].Elements().Single().Value);
        Assert.AreEqual(HashName(s_png, "Pictures/", "png"), (string?)images[1].Attribute(s_xlink + "href"));
        Assert.HasCount(1, document.Resources);
        Assert.AreEqual(1, run.Blobs.Count, "The invalid content leaves no blob behind.");
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Read_ImagesBeyondTheMemoryBudget_GoToTemporaryFilesAndReadBack()
    {
        using var temp = new TestTempDirectory();
        byte[] data = Pseudo(300_000, 9);
        using var run = new Run(new BlobStoreOptions { MaxInMemoryBytes = 10_000, TemporaryDirectory = temp.Path });

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:image><office:binary-data>" + Base64(data) + "</office:binary-data></draw:image></draw:frame></draw:page></office:presentation></office:body>"));

        Assert.AreEqual(1, run.Blobs.TemporaryFileCount);
        CollectionAssert.AreEqual(data, ReadBlob(run, document.Resources.Single().Id));
    }

    [TestMethod]
    [Requirement("FR-ODP-021")]
    public void Decode_ContentBeyondTheEntryLimit_FailsWithPs0511BeforeStoringIt()
    {
        // The decoder checks the size while it decodes: 3,000 decoded bytes against a limit of 1,000.
        byte[] data = Pseudo(3_000, 3);
        using var run = new Run();
        using var limited = new OperationScope(ResourceLimits.Server with { MaxXmlPartBytes = 1_000, MaxEntryUncompressedBytes = 1_000 }, new DiagnosticsReporter(run.Sink));
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("<office:binary-data xmlns:office=\"" + OfficeUri + "\">" + Base64(data) + "</office:binary-data>"));
        using XmlReader reader = SafeXml.CreateReader(source, SafeXmlReaderOptions.Default, run.Scope);
        _ = reader.MoveToContent();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Base64BlobDecoder.Decode(reader, run.Blobs, limited));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxEntryUncompressedBytes", exception.LimitId.Name);
        Assert.AreEqual(0, run.Blobs.Count);
    }

    // ------------------------------------------------------------------ inline subdocuments

    private const string ChartMime = "application/vnd.oasis.opendocument.chart";

    private static string Subdocument(string mimetype, string children)
    {
        return "<office:document office:mimetype=\"" + mimetype + "\" office:version=\"1.3\">" + children + "</office:document>";
    }

    [TestMethod]
    [Requirement("FR-ODP-022")]
    public void Read_InlineSubdocument_ReadsLikeAPackageSubdocument()
    {
        string chart = Subdocument(
            ChartMime,
            "<office:styles><style:style style:name=\"ch1\"/></office:styles><office:automatic-styles/><office:body><office:chart><draw:image><office:binary-data>" + Base64(s_png) + "</office:binary-data></draw:image></office:chart></office:body>");
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat("<office:body><office:presentation><draw:page><draw:frame><draw:object>" + chart + "</draw:object></draw:frame></draw:page></office:presentation></office:body>"));

        XElement obj = Parse(document, document.Content!).Descendants(s_draw + "object").Single();
        Assert.AreEqual("./Object 1", (string?)obj.Attribute(s_xlink + "href"));
        Assert.IsFalse(obj.HasElements, "The inline document moved out of the content part.");
        FlatOdfSubdocument subdocument = document.Subdocuments.Single();
        Assert.AreEqual("Object 1", subdocument.Path);
        Assert.AreEqual(ChartMime, subdocument.MediaType);
        Assert.AreSame(subdocument, document.FindSubdocument("./Object 1"));
        Assert.AreSame(subdocument, document.FindSubdocument("./Object 1/"));
        Assert.IsNull(document.FindSubdocument("Object 2"));

        FlatOdfDocument inner = subdocument.Document;
        Assert.IsNull(inner.Format);
        Assert.AreEqual("1.3", inner.Version);
        AssertSequence(["styles.xml", "content.xml"], inner.CoreParts.Select(static p => p.Name).ToArray());
        XElement innerContent = Parse(inner, inner.Content!);
        Assert.AreEqual(s_office + "document-content", innerContent.Name);
        AssertSequence(["automatic-styles", "body"], ChildNames(innerContent));

        // Its own resources are relative to it, and the blob store is shared.
        Assert.AreEqual(HashName(s_png, "Pictures/", "png"), (string?)innerContent.Descendants(s_draw + "image").Single().Attribute(s_xlink + "href"));
        Assert.IsEmpty(document.Resources);
        Assert.HasCount(1, inner.Resources);
        CollectionAssert.AreEqual(s_png, ReadBlob(run, inner.Resources[0].Id));
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-022")]
    public void Read_SeveralObjects_AreNumberedInDocumentOrderAcrossOleAndSubdocuments()
    {
        byte[] ole = Pseudo(30, 8);
        string first = Subdocument(ChartMime, "<office:body><office:chart/></office:body>");
        string third = Subdocument("application/vnd.oasis.opendocument.formula", "<office:body><office:chart/></office:body>");
        using var run = new Run();

        FlatOdfDocument document = run.Read(Flat(
            "<office:body><office:presentation><draw:page>"
            + "<draw:frame><draw:object>" + first + "</draw:object></draw:frame>"
            + "<draw:frame><draw:object-ole><office:binary-data>" + Base64(ole) + "</office:binary-data></draw:object-ole></draw:frame>"
            + "<draw:frame><draw:object>" + third + "</draw:object></draw:frame>"
            + "</draw:page></office:presentation></office:body>"));

        string[] links = [.. Parse(document, document.Content!).Descendants().Where(static e => e.Name.LocalName is "object" or "object-ole").Select(static e => (string)e.Attribute(s_xlink + "href")!)];
        AssertSequence(["./Object 1", "./Object 2", "./Object 3"], links);
        AssertSequence(["Object 1", "Object 3"], document.Subdocuments.Select(static s => s.Path).ToArray());
        Assert.AreEqual("Object 2", document.Resources.Single().Path);
    }

    [TestMethod]
    [Requirement("FR-ODP-022")]
    public void Read_SubdocumentInsideASubdocument_ReadsAndTheDepthIsLimited()
    {
        string level3 = Subdocument(ChartMime, "<office:body><office:chart/></office:body>");
        string level2 = Subdocument(ChartMime, "<office:body><draw:object>" + level3 + "</draw:object></office:body>");
        string level1 = Subdocument(ChartMime, "<office:body><draw:object>" + level2 + "</draw:object></office:body>");
        string document = Flat("<office:body><office:presentation><draw:page><draw:frame><draw:object>" + level1 + "</draw:object></draw:frame></draw:page></office:presentation></office:body>");

        // The default limit is two levels of embedded documents: the third level is refused.
        using (var limited = new Run())
        {
            ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => limited.Read(document));
            Assert.AreEqual("PS0511", exception.Code.Value);
            Assert.AreEqual("MaxEmbeddedPackageDepth", exception.LimitId.Name);
        }

        using var wide = new Run(limits: ResourceLimits.Server with { MaxEmbeddedPackageDepth = 3 });
        FlatOdfDocument read = wide.Read(document);
        FlatOdfDocument one = read.Subdocuments.Single().Document;
        FlatOdfDocument two = one.Subdocuments.Single().Document;
        FlatOdfDocument three = two.Subdocuments.Single().Document;
        Assert.AreEqual("Object 1", one.Subdocuments.Single().Path);
        Assert.IsNotNull(three.Content);
    }

    // ------------------------------------------------------------------ package twin

    private const string PackageContent =
        "<office:document-content xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\" xmlns:xlink=\"" + XlinkUri + "\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\">"
        + "<office:font-face-decls><style:font-face xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" style:name=\"Arial\"/></office:font-face-decls>"
        + "<office:automatic-styles><style:style xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>"
        + "<office:body><office:presentation><draw:page draw:name=\"page1\"><draw:frame draw:name=\"Pic\"><draw:image xlink:href=\"Pictures/image1.png\" xlink:type=\"simple\"/></draw:frame>"
        + "<draw:frame><draw:object xlink:href=\"./Object 1\"/></draw:frame><draw:frame><text:p text:style-name=\"P1\">Hello &amp; goodbye</text:p></draw:frame></draw:page></office:presentation></office:body>"
        + "</office:document-content>";

    private const string PackageStyles =
        "<office:document-styles xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\" xmlns:xlink=\"" + XlinkUri + "\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\">"
        + "<office:font-face-decls><style:font-face xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" style:name=\"Arial\"/></office:font-face-decls>"
        + "<office:styles><style:style xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" style:name=\"Default\" style:family=\"graphic\"/></office:styles>"
        + "<office:automatic-styles><style:style xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>"
        + "<office:master-styles><style:master-page xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" style:name=\"Default\"/></office:master-styles>"
        + "</office:document-styles>";

    private const string PackageMeta =
        "<office:document-meta xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\" xmlns:xlink=\"" + XlinkUri + "\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\">"
        + "<office:meta><meta:generator xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\">Twin</meta:generator></office:meta></office:document-meta>";

    private const string ChartContent =
        "<office:document-content xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"" + DrawUri + "\" xmlns:xlink=\"" + XlinkUri + "\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\">"
        + "<office:body><office:chart><text:p>chart</text:p></office:chart></office:body></office:document-content>";

    [TestMethod]
    [Requirement("FR-ODP-020")]
    [Requirement("FR-ODP-021")]
    [Requirement("FR-ODP-022")]
    public void Read_FlatTwinOfAPackage_HasTheSamePartsResourcesAndSubdocuments()
    {
        byte[] picture = Pseudo(1_000, 11);
        picture[0] = 0x89;
        picture[1] = 0x50;
        picture[2] = 0x4E;
        picture[3] = 0x47;
        picture[4] = 0x0D;
        picture[5] = 0x0A;
        picture[6] = 0x1A;
        picture[7] = 0x0A;
        byte[] archive = new OdfBuilder()
            .AddFile("content.xml", "text/xml", PackageContent)
            .AddFile("styles.xml", "text/xml", PackageStyles)
            .AddFile("meta.xml", "text/xml", PackageMeta)
            .AddFile("Pictures/image1.png", "image/png", picture)
            .AddFile("Object 1/content.xml", "text/xml", ChartContent)
            .Build();

        string flat = Flat(
            "<office:meta><meta:generator>Twin</meta:generator></office:meta>"
            + "<office:font-face-decls><style:font-face style:name=\"Arial\"/></office:font-face-decls>"
            + "<office:styles><style:style style:name=\"Default\" style:family=\"graphic\"/></office:styles>"
            + "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>"
            + "<office:master-styles><style:master-page style:name=\"Default\"/></office:master-styles>"
            + "<office:body><office:presentation><draw:page draw:name=\"page1\"><draw:frame draw:name=\"Pic\"><draw:image xlink:type=\"simple\"><office:binary-data>" + Base64(picture) + "</office:binary-data></draw:image></draw:frame>"
            + "<draw:frame><draw:object><office:document office:mimetype=\"" + ChartMime + "\" office:version=\"1.3\"><office:body><office:chart><text:p>chart</text:p></office:chart></office:body></office:document></draw:object></draw:frame>"
            + "<draw:frame><text:p text:style-name=\"P1\">Hello &amp; goodbye</text:p></draw:frame></draw:page></office:presentation></office:body>");
        // The package refers to its picture with attributes in the order href, type; the flat file added the link last. Compare by content, not by order.
        using var opened = new Run();
        using var source = new MemoryStream(archive);
        using var package = OdfPackage.Open(source, opened.Scope);
        FlatOdfDocument twin = opened.Read(flat);

        // Same parts.
        CollectionAssert.AreEqual(package.CoreParts.Select(static p => p.Name).ToArray(), twin.CoreParts.Select(static p => p.Name).ToArray());
        string pictureHash = Convert.ToHexString(SHA256.HashData(picture));
        foreach (OdfPart part in package.CoreParts)
        {
            XElement fromPackage;
            using (XmlReader reader = package.CreateXmlReader(part))
            {
                fromPackage = XDocument.Load(reader).Root!;
            }

            XElement fromTwin = Parse(twin, twin.CoreParts.Single(p => p.Name == part.Name));
            AssertSameXml(Normalize(fromPackage, hrefs: new Dictionary<string, string> { ["Pictures/image1.png"] = pictureHash }), Normalize(fromTwin, hrefs: new Dictionary<string, string> { [twin.Resources.Single().Path] = pictureHash }), part.Name);
        }

        // Same resource.
        Assert.IsTrue(package.TryGetEntry("Pictures/image1.png", out ZipPackageEntry? entry));
        Assert.AreEqual(entry!.UncompressedSize, twin.Resources.Single().Length);
        CollectionAssert.AreEqual(picture, ReadBlob(opened, twin.Resources.Single().Id));
        Assert.AreEqual(pictureHash, twin.Resources.Single().Id.ToString("N", CultureInfo.InvariantCulture).ToUpperInvariant());

        // Same subdocument: its content part equals the package's Object 1/content.xml.
        Assert.IsTrue(package.TryGetEntry("Object 1/content.xml", out ZipPackageEntry? chartEntry));
        XElement chartFromPackage;
        using (Stream chartStream = package.Zip.OpenEntry(chartEntry!))
        {
            chartFromPackage = XDocument.Load(chartStream).Root!;
        }

        FlatOdfDocument chart = twin.FindSubdocument("./Object 1")!.Document;
        AssertSameXml(Normalize(chartFromPackage, hrefs: []), Normalize(Parse(chart, chart.Content!), hrefs: []), "Object 1/content.xml");
        Assert.AreEqual(0, opened.Codes.Length);
    }

    private static XElement Normalize(XElement root, Dictionary<string, string> hrefs)
    {
        var copy = new XElement(root);
        foreach (XElement element in copy.DescendantsAndSelf())
        {
            // The namespace declarations that an element carries are not data; the parts compare by names and values.
            element.Attributes().Where(static a => a.IsNamespaceDeclaration).Remove();
            XAttribute? href = element.Attribute(s_xlink + "href");
            if (href is not null && hrefs.TryGetValue(href.Value, out string? hash))
            {
                href.Value = "blob:" + hash;
            }

            // Attribute order is not data either.
            XAttribute[] attributes = [.. element.Attributes().OrderBy(static a => a.Name.NamespaceName, StringComparer.Ordinal).ThenBy(static a => a.Name.LocalName, StringComparer.Ordinal)];
            element.RemoveAttributes();
            element.Add(attributes);
        }

        return copy;
    }

    private static void AssertSameXml(XElement expected, XElement actual, string part)
    {
        Assert.IsTrue(XNode.DeepEquals(expected, actual), $"The parts {part} differ.{Environment.NewLine}package: {expected}{Environment.NewLine}flat:    {actual}");
    }

    // ------------------------------------------------------------------ memory

    // A flat file of the requested size that is generated while it is read: the images are pseudo-random, their base64 is wrapped in lines, and
    // the live managed memory is sampled while the reader pulls the bytes.
    private sealed class GeneratedFlatFile : Stream
    {
        private const int RawBlock = 57 * 512;

        private readonly IEnumerator<byte[]> _pieces;
        private readonly long _sampleEvery;
        private byte[] _current = [];
        private int _position;
        private long _produced;
        private long _nextSample;

        public GeneratedFlatFile(int imageCount, long rawBytesPerImage, long sampleEvery)
        {
            _pieces = Pieces(imageCount, rawBytesPerImage).GetEnumerator();
            _sampleEvery = sampleEvery;
            _nextSample = sampleEvery;
        }

        public List<byte[]> Digests { get; } = [];

        public long PeakLiveBytes { get; private set; }

        public long Baseline { get; set; }

        public long Produced => _produced;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            while (_position >= _current.Length)
            {
                if (!_pieces.MoveNext())
                {
                    return 0;
                }

                _current = _pieces.Current;
                _position = 0;
            }

            int take = Math.Min(count, _current.Length - _position);
            Buffer.BlockCopy(_current, _position, buffer, offset, take);
            _position += take;
            _produced += take;
            if (_produced >= _nextSample)
            {
                _nextSample += _sampleEvery;
                PeakLiveBytes = Math.Max(PeakLiveBytes, GC.GetTotalMemory(forceFullCollection: true));
            }

            return take;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        private IEnumerable<byte[]> Pieces(int imageCount, long rawBytesPerImage)
        {
            yield return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<office:document" + Namespaces + " office:version=\"1.3\" office:mimetype=\"" + Presentation + "\">"
                + "<office:meta><meta:generator>Generated</meta:generator></office:meta><office:body><office:presentation><draw:page draw:name=\"page1\">\n");
            for (int image = 0; image < imageCount; image++)
            {
                yield return Encoding.UTF8.GetBytes("<draw:frame draw:name=\"F" + image.ToString(CultureInfo.InvariantCulture) + "\"><draw:image xlink:type=\"simple\">\n<office:binary-data>\n");
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                uint state = (uint)(image + 1) * 2654435761u;
                byte[] block = new byte[RawBlock];
                long remaining = rawBytesPerImage;
                bool first = true;
                while (remaining > 0)
                {
                    int length = (int)Math.Min(remaining, RawBlock);
                    byte[] raw = length == RawBlock ? block : new byte[length];
                    for (int i = 0; i < raw.Length; i++)
                    {
                        state ^= state << 13;
                        state ^= state >> 17;
                        state ^= state << 5;
                        raw[i] = (byte)state;
                    }

                    if (first)
                    {
                        // The signature of a PNG file, so that the path of the resource has an extension.
                        raw[0] = 0x89;
                        raw[1] = 0x50;
                        raw[2] = 0x4E;
                        raw[3] = 0x47;
                        raw[4] = 0x0D;
                        raw[5] = 0x0A;
                        raw[6] = 0x1A;
                        raw[7] = 0x0A;
                        first = false;
                    }

                    hash.AppendData(raw);
                    remaining -= length;
                    yield return Encoding.ASCII.GetBytes(Convert.ToBase64String(raw, Base64FormattingOptions.InsertLineBreaks) + "\n");
                }

                Digests.Add(hash.GetHashAndReset());
                yield return Encoding.UTF8.GetBytes("</office:binary-data>\n</draw:image></draw:frame>\n");
            }

            yield return Encoding.UTF8.GetBytes("</draw:page></office:presentation></office:body></office:document>");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DoNotParallelize] // GC.GetTotalMemory is process-wide: tests running beside this one would count against its bound.
    [Requirement("FR-ODP-021")]
    public void Read_HundredMegabyteFlatFile_StaysUnderSixtyFourMegabytesOfManagedMemory()
    {
        // Two images of 50 million base64 characters each: a reader that builds the text of one binary-data element as a string needs 100 MB for it
        // alone. The blobs go to temporary files because the store may keep one megabyte in memory.
        const int Images = 2;
        const long RawBytes = 37_500_000;
        using var temp = new TestTempDirectory();
        using var run = new Run(new BlobStoreOptions { MaxInMemoryBytes = 1_048_576, TemporaryDirectory = temp.Path });
        using var source = new GeneratedFlatFile(Images, RawBytes, sampleEvery: 8 * 1024 * 1024);
        source.Baseline = GC.GetTotalMemory(forceFullCollection: true);

        FlatOdfDocument document = run.Read(source);

        Assert.IsGreaterThan(100_000_000, source.Produced, "The generated file is at least 100 MB.");
        Assert.IsGreaterThan(0L, source.PeakLiveBytes, "The memory was sampled while the file was read.");
        long peak = source.PeakLiveBytes - source.Baseline;
        Assert.IsLessThan(64L * 1024 * 1024, peak, $"The live managed memory grew by {peak:N0} bytes.");
        Assert.HasCount(Images, source.Digests);
        Assert.HasCount(Images, document.Resources);
        for (int i = 0; i < Images; i++)
        {
            BlobId expected = new(source.Digests[i]);
            FlatOdfResource resource = document.Resources[i];
            Assert.AreEqual(expected, resource.Id);
            Assert.AreEqual(RawBytes, resource.Length);
            Assert.AreEqual("Pictures/" + expected.ToHexPrefix(16) + ".png", resource.Path);
        }

        Assert.AreEqual(Images, run.Blobs.TemporaryFileCount);
        Assert.IsLessThanOrEqualTo(1_048_576L, run.Blobs.MemoryBytes);
        Assert.IsLessThan(100_000, document.Content!.Length, "The content part holds no binary data.");
        GC.KeepAlive(document);
    }
}
