// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcPart = PowerSharp.Packaging.Opc.OpcPart;

namespace PowerSharp.Packaging.Tests.FlatOpc;

/// <summary>
/// The flat OPC reader (T06.05.01; FR-PKG-380 to FR-PKG-383, FR-PKG-386, FR-PKG-387): <c>pkg:part</c> elements become parts with names, content
/// types and relationships, <c>pkg:xmlData</c> is serialized with the namespaces in scope, <c>pkg:binaryData</c> is decoded into blobs, and
/// duplicates and limits are handled. Documents are made by the independent <see cref="FlatOpcBuilder"/> or written out by hand in the form
/// Office saves, and every expected name, type, byte and diagnostic is written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-380")]
[Requirement("FR-PKG-381")]
[Requirement("FR-PKG-382")]
[Requirement("FR-PKG-383")]
[Requirement("FR-PKG-386")]
[Requirement("FR-PKG-387")]
public sealed class FlatOpcReaderTests
{
    private const string FlatNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CorePropertiesType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";
    private const string CoreXml = "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>";

    // The 8-byte PNG signature and an IHDR chunk, as the media sniffer wants them.
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- The mapping ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_BuilderMadeDeck_MapsPartsContentTypesAndRelationships()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual(PackageFormat.FlatOpc, package.Format);
        Assert.AreEqual(
            "/ppt/presentation.xml|/ppt/slides/slide1.xml|/ppt/media/image1.png|/docProps/core.xml",
            string.Join("|", package.Parts.Select(static p => p.Name.Value)),
            "Parts are in document order and relationships parts are not parts.");
        Assert.AreEqual(PresentationContentType, Part(package, "/ppt/presentation.xml").ContentType);
        Assert.AreEqual(SlideContentType, Part(package, "/ppt/slides/slide1.xml").ContentType);
        Assert.AreEqual("image/png", Part(package, "/ppt/media/image1.png").ContentType);
        Assert.AreEqual(CoreContentType, Part(package, "/docProps/core.xml").ContentType);
        Assert.AreEqual(SlideContentType, package.ContentTypes.GetContentType(PartName.Parse("/ppt/slides/slide1.xml")), "The map follows the parts.");
        Assert.AreEqual(0, package.ContentTypes.Defaults.Count, "A flat package has no Default entries.");

        Assert.AreEqual(2, package.Relationships.Count);
        Relationship officeDocument = package.Relationships.GetById("rId1")!;
        Assert.AreEqual(OfficeDocumentType, officeDocument.Type);
        Assert.AreEqual("ppt/presentation.xml", officeDocument.Target);
        Assert.AreEqual("/ppt/presentation.xml", officeDocument.ResolvedTarget!.Value.Value);
        Assert.AreEqual(CorePropertiesType, package.Relationships.GetById("rId2")!.Type);

        RelationshipCollection presentation = Part(package, "/ppt/presentation.xml").Relationships;
        Assert.AreEqual(1, presentation.Count);
        Assert.AreEqual(SlideType, presentation[0].Type);
        Assert.AreEqual("slides/slide1.xml", presentation[0].Target);
        Assert.AreEqual("/ppt/presentation.xml", presentation.Source!.Value.Value);

        RelationshipCollection slide = Part(package, "/ppt/slides/slide1.xml").Relationships;
        Assert.AreEqual(2, slide.Count);
        Assert.AreEqual("/ppt/media/image1.png", slide.GetById("rId1")!.ResolvedTarget!.Value.Value);
        Assert.AreEqual(ImageType, slide.GetById("rId1")!.Type);
        Assert.AreEqual(TargetMode.External, slide.GetById("rId2")!.TargetMode);
        Assert.AreEqual("https://example.com/", slide.GetById("rId2")!.Target);
        Assert.AreEqual(HyperlinkType, slide.GetById("rId2")!.Type);
        Assert.AreEqual(0, Part(package, "/docProps/core.xml").Relationships.Count);

        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Read_Content_IsStandaloneUtf8XmlOrTheDecodedBytes()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Read();

        string presentation = Encoding.UTF8.GetString(ReadAll(Part(package, "/ppt/presentation.xml")));
        Assert.AreEqual(Declaration + "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" />", presentation);
        string slide = Encoding.UTF8.GetString(ReadAll(Part(package, "/ppt/slides/slide1.xml")));
        Assert.AreEqual(Declaration + "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld /></p:sld>", slide);
        CollectionAssert.AreEqual(s_png, ReadAll(Part(package, "/ppt/media/image1.png")));
        Assert.AreEqual(s_png.Length, Part(package, "/ppt/media/image1.png").Length);
    }

    [TestMethod]
    public void Read_APackageThatWasOnlyRead_IsNotModified()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Read();

        Assert.IsFalse(package.IsModified);
        foreach (OpcPart part in package.Parts)
        {
            Assert.IsFalse(part.IsModified, part.Name.Value);
            _ = part.Relationships;
            Assert.IsFalse(part.IsModified, part.Name.Value + " after its relationships were read");
        }
    }

    [TestMethod]
    public void Read_FromANonSeekableStream_ReadsTheSamePackage()
    {
        byte[] document = Deck().Build();
        using var run = new Run(document);
        using OpcPackage seekable = run.Read();

        using var other = new Run(document);
        using OpcPackage package = other.Read(source: TestStreams.NonSeekable(new MemoryStream(document, writable: false)));

        Assert.AreEqual(string.Join("|", seekable.Parts.Select(static p => p.Name.Value)), string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        CollectionAssert.AreEqual(ReadAll(Part(seekable, "/ppt/slides/slide1.xml")), ReadAll(Part(package, "/ppt/slides/slide1.xml")));
    }

    [TestMethod]
    public void Read_FromAPackageSource_ReadsAndTheSourceMayBeDisposedAfterwards()
    {
        byte[] document = Deck().Build();
        using var run = new Run(document);
        using var store = new BlobStore();
        OpcPackage package;
        using (var source = PackageSource.Open(new MemoryStream(document, writable: false), SourceAccess.CopyToTemp, store))
        {
            package = FlatOpcReader.Read(source, PackageReadOptions.Default, run.Scope);
        }

        using (package)
        {
            Assert.AreEqual(PackageFormat.FlatOpc, package.Format);
            CollectionAssert.AreEqual(s_png, ReadAll(Part(package, "/ppt/media/image1.png")));
            Assert.AreEqual("slides/slide1.xml", Part(package, "/ppt/presentation.xml").Relationships[0].Target);
        }
    }

    [TestMethod]
    public void Read_TheSameDocumentTwice_GivesTheSameBytes()
    {
        byte[] document = Deck().Build();
        using var first = new Run(document);
        using var second = new Run(document);
        using OpcPackage one = first.Read();
        using OpcPackage two = second.Read();

        foreach (OpcPart part in one.Parts)
        {
            CollectionAssert.AreEqual(ReadAll(part), ReadAll(Part(two, part.Name.Value)), part.Name.Value);
        }
    }

    // ---- A document as Office writes it -----------------------------------------------------------------------------------------------------

    // Modelled on what PowerPoint saves as "PowerPoint XML Presentation": the declaration with standalone, the mso-application instruction, parts
    // with pkg:padding and pkg:compression, namespaces declared on the content, a default-namespace relationships part, and base64 in lines of 76.
    private const string OfficeStyleDocument =
        "<?xml version=\"1.0\" standalone=\"yes\"?>\n" +
        "<?mso-application progid=\"PowerPoint.Show\"?>\n" +
        "<pkg:package xmlns:pkg=\"http://schemas.microsoft.com/office/2006/xmlPackage\">\n" +
        "  <pkg:part pkg:name=\"/_rels/.rels\" pkg:contentType=\"application/vnd.openxmlformats-package.relationships+xml\" pkg:padding=\"512\">\n" +
        "    <pkg:xmlData>\n" +
        "      <Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
        "        <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>\n" +
        "      </Relationships>\n" +
        "    </pkg:xmlData>\n" +
        "  </pkg:part>\n" +
        "  <pkg:part pkg:name=\"/ppt/_rels/presentation.xml.rels\" pkg:contentType=\"application/vnd.openxmlformats-package.relationships+xml\" pkg:padding=\"256\">\n" +
        "    <pkg:xmlData>\n" +
        "      <Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
        "        <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\"/>\n" +
        "        <Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"media/image1.png\"/>\n" +
        "      </Relationships>\n" +
        "    </pkg:xmlData>\n" +
        "  </pkg:part>\n" +
        "  <pkg:part pkg:name=\"/ppt/presentation.xml\" pkg:contentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\">\n" +
        "    <pkg:xmlData>\n" +
        "      <p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" saveSubsetFonts=\"1\">\n" +
        "        <p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/></p:sldIdLst>\n" +
        "      </p:presentation>\n" +
        "    </pkg:xmlData>\n" +
        "  </pkg:part>\n" +
        "  <pkg:part pkg:name=\"/ppt/slides/slide1.xml\" pkg:contentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\">\n" +
        "    <pkg:xmlData><p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/></pkg:xmlData>\n" +
        "  </pkg:part>\n" +
        "  <pkg:part pkg:name=\"/ppt/media/image1.png\" pkg:contentType=\"image/png\" pkg:compression=\"store\">\n" +
        "    <pkg:binaryData>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGD4DwABBAEAwS2OUAAA\n" +
        "AEVORK5CYII=</pkg:binaryData>\n" +
        "  </pkg:part>\n" +
        "</pkg:package>";

    [TestMethod]
    public void Read_ADocumentInTheFormOfficeSaves_LoadsLikeItsZipForm()
    {
        using var run = new Run(Encoding.UTF8.GetBytes(OfficeStyleDocument));
        using OpcPackage package = run.Read();

        Assert.AreEqual("/ppt/presentation.xml|/ppt/slides/slide1.xml|/ppt/media/image1.png", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual("ppt/presentation.xml", package.Relationships.GetById("rId1")!.Target);
        OpcPart presentation = Part(package, "/ppt/presentation.xml");
        Assert.AreEqual(2, presentation.Relationships.Count);
        Assert.AreEqual("/ppt/media/image1.png", presentation.Relationships.GetById("rId2")!.ResolvedTarget!.Value.Value);

        // The declarations of the prefixes come first, in the order of the prefix, then the attributes of the element as they were written.
        Assert.AreEqual(
            Declaration + "<p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" saveSubsetFonts=\"1\">"
            + "\n        <p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\" /></p:sldIdLst>\n      </p:presentation>",
            Encoding.UTF8.GetString(ReadAll(presentation)));

        // The image is the 1 x 1 PNG that the base64 text encodes; its signature and IHDR chunk are checked, not only its length.
        byte[] image = ReadAll(Part(package, "/ppt/media/image1.png"));
        Assert.AreEqual(68, image.Length);
        CollectionAssert.AreEqual(s_png[..16], image[..16]);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Read_PaddingAndCompression_AreKeptOnTheirPartsForTheWriter()
    {
        using var run = new Run(Encoding.UTF8.GetBytes(OfficeStyleDocument));
        using OpcPackage package = run.Read();

        FlatPartAttributes image = Part(package, "/ppt/media/image1.png").FlatAttributes!;
        Assert.AreEqual("store", image.Compression);
        Assert.IsNull(image.Padding);
        Assert.IsNull(Part(package, "/ppt/presentation.xml").FlatAttributes);
    }

    // ---- pkg:xmlData ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_XmlData_IsSerializedWithTheNamespacesInScope()
    {
        // r and zz are declared on the package, mc on pkg:xmlData, p on the element: the part keeps all four, although zz is only named by the
        // value of mc:Ignorable, and the flat OPC namespace stays out.
        string document =
            "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\" xmlns:r=\"urn:test:r\" xmlns:zz=\"urn:test:zz\">" +
            "<pkg:part pkg:name=\"/ppt/slides/slide1.xml\" pkg:contentType=\"" + SlideContentType + "\">" +
            "<pkg:xmlData xmlns:mc=\"urn:test:mc\"><p:sld xmlns:p=\"urn:test:p\" mc:Ignorable=\"zz\" r:id=\"x\"><p:cSld/></p:sld></pkg:xmlData>" +
            "</pkg:part></pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));
        using OpcPackage package = run.Read();

        Assert.AreEqual(
            Declaration + "<p:sld xmlns:mc=\"urn:test:mc\" xmlns:p=\"urn:test:p\" xmlns:r=\"urn:test:r\" xmlns:zz=\"urn:test:zz\" mc:Ignorable=\"zz\" r:id=\"x\"><p:cSld /></p:sld>",
            Encoding.UTF8.GetString(ReadAll(Part(package, "/ppt/slides/slide1.xml"))));
    }

    [TestMethod]
    public void Read_XmlData_KeepsADefaultNamespaceThatAnAncestorDeclared()
    {
        string document =
            "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\" xmlns=\"urn:test:d\">" +
            "<pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData><sld a=\"1\"><child/></sld></pkg:xmlData></pkg:part>" +
            "</pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));
        using OpcPackage package = run.Read();

        Assert.AreEqual(Declaration + "<sld xmlns=\"urn:test:d\" a=\"1\"><child /></sld>", Encoding.UTF8.GetString(ReadAll(Part(package, "/a.xml"))));
    }

    [TestMethod]
    public void Read_XmlData_KeepsTextCommentsInstructionsAndEscapes()
    {
        string document =
            "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\">" +
            "<pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData>" +
            "<!-- before --><a x=\"&lt;1&amp;2&gt;\">t &amp; &lt;u&gt;<![CDATA[<raw>]]><?pi data?><!--c--> café</a><!-- after -->" +
            "</pkg:xmlData></pkg:part></pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));
        using OpcPackage package = run.Read();

        // Comments outside the element are not part of the content; everything inside it is, CDATA sections as CDATA.
        Assert.AreEqual(
            Declaration + "<a x=\"&lt;1&amp;2&gt;\">t &amp; &lt;u&gt;<![CDATA[<raw>]]><?pi data?><!--c--> café</a>",
            Encoding.UTF8.GetString(ReadAll(Part(package, "/a.xml"))));
    }

    [TestMethod]
    public void Read_XmlData_KeepsOnlyTheFirstElementAndAnEmptyOneGivesAnEmptyPart()
    {
        string document =
            "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\">" +
            "<pkg:part pkg:name=\"/two.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData><first/><second/></pkg:xmlData></pkg:part>" +
            "<pkg:part pkg:name=\"/none.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData/></pkg:part>" +
            "<pkg:part pkg:name=\"/blank.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData>  <!--only--> </pkg:xmlData></pkg:part>" +
            "<pkg:part pkg:name=\"/nodata.bin\" pkg:contentType=\"application/octet-stream\"/>" +
            "</pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));
        using OpcPackage package = run.Read();

        Assert.AreEqual(Declaration + "<first />", Encoding.UTF8.GetString(ReadAll(Part(package, "/two.xml"))));
        Assert.AreEqual(0, ReadAll(Part(package, "/none.xml")).Length);
        Assert.AreEqual(0, ReadAll(Part(package, "/blank.xml")).Length);
        Assert.AreEqual(0, ReadAll(Part(package, "/nodata.bin")).Length);
        Assert.AreEqual(4, package.Parts.Count);
    }

    [TestMethod]
    public void Read_ADocumentInUtf16_GivesUtf8Parts()
    {
        string document = "<?xml version=\"1.0\" encoding=\"utf-16\"?><pkg:package xmlns:pkg=\"" + FlatNamespace + "\">" +
            "<pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData><a>café 中</a></pkg:xmlData></pkg:part></pkg:package>";
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(document)];
        using var run = new Run(bytes);
        using OpcPackage package = run.Read();

        // 0xC3 0xA9 is "é" and 0xE4 0xB8 0xAD is "中" in UTF-8; the part has no byte order mark.
        byte[] content = ReadAll(Part(package, "/a.xml"));
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes(Declaration + "<a>caf"), content[..(Declaration.Length + 6)]);
        CollectionAssert.AreEqual(new byte[] { 0xC3, 0xA9, 0x20, 0xE4, 0xB8, 0xAD }, content[(Declaration.Length + 6)..^4]);
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("</a>"), content[^4..]);
    }

    // ---- pkg:binaryData ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_BinaryData_DecodesLinesOfAnySizeAcrossTheChunksOfTheReader()
    {
        // 30,000 bytes are 40,000 base64 characters, so the text spans several chunks of the decoder, and the lines of 76 characters end inside
        // groups of four.
        byte[] data = new byte[30_000];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 31) + (i / 251));
        }

        using var run = new Run(new FlatOpcBuilder().AddPart("/ppt/media/big.bin", "application/octet-stream", data).Build());
        using OpcPackage package = run.Read();

        CollectionAssert.AreEqual(data, ReadAll(Part(package, "/ppt/media/big.bin")));
    }

    [TestMethod]
    public void Read_BinaryData_IgnoresWhitespaceCommentsAndCdata()
    {
        string document =
            "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\">" +
            "<pkg:part pkg:name=\"/a.bin\" pkg:contentType=\"application/octet-stream\"><pkg:binaryData>\r\n  AAEC\tAw==  <!-- c --> </pkg:binaryData></pkg:part>" +
            "<pkg:part pkg:name=\"/b.bin\" pkg:contentType=\"application/octet-stream\"><pkg:binaryData><![CDATA[BAUG]]>BwgJ</pkg:binaryData></pkg:part>" +
            "<pkg:part pkg:name=\"/c.bin\" pkg:contentType=\"application/octet-stream\"><pkg:binaryData/></pkg:part>" +
            "<pkg:part pkg:name=\"/d.bin\" pkg:contentType=\"application/octet-stream\"><pkg:binaryData>  </pkg:binaryData></pkg:part>" +
            "</pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));
        using OpcPackage package = run.Read();

        CollectionAssert.AreEqual(new byte[] { 0, 1, 2, 3 }, ReadAll(Part(package, "/a.bin")));
        CollectionAssert.AreEqual(new byte[] { 4, 5, 6, 7, 8, 9 }, ReadAll(Part(package, "/b.bin")));
        Assert.AreEqual(0, ReadAll(Part(package, "/c.bin")).Length);
        Assert.AreEqual(0, ReadAll(Part(package, "/d.bin")).Length);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    [DataRow("AAE", DisplayName = "incomplete group")]
    [DataRow("AA!A", DisplayName = "character outside the alphabet")]
    [DataRow("AA==AAAA", DisplayName = "data after padding")]
    [DataRow("AAAA<x/>", DisplayName = "element inside")]
    public void Read_BinaryDataThatIsNotBase64_IgnoresThePartAndReportsPS0410(string text)
    {
        string document =
            "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\">" +
            "<pkg:part pkg:name=\"/bad.bin\" pkg:contentType=\"application/octet-stream\"><pkg:binaryData>" + text + "</pkg:binaryData></pkg:part>" +
            "<pkg:part pkg:name=\"/good.bin\" pkg:contentType=\"application/octet-stream\"><pkg:binaryData>AQID</pkg:binaryData></pkg:part>" +
            "</pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));
        using OpcPackage package = run.Read();

        Assert.IsNull(package.GetPart(PartName.Parse("/bad.bin")));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ReadAll(Part(package, "/good.bin")));
        Assert.AreEqual(1, run.Count("PS0410"));
        Assert.AreEqual("/bad.bin", run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0410").Location!.PartName);
    }

    // ---- Names, duplicates, content types ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ADuplicatePartName_KeepsTheFirstAndReportsPS0612()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart("/ppt/a.xml", "application/xml", "<first/>");
        _ = builder.AddPart("/ppt/B.xml", "application/xml", "<other/>");
        _ = builder.AddPart("/PPT/A.XML", "text/xml", "<second/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("/ppt/a.xml|/ppt/B.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(Declaration + "<first />", Encoding.UTF8.GetString(ReadAll(Part(package, "/ppt/a.xml"))));
        Assert.AreEqual("application/xml", Part(package, "/ppt/a.xml").ContentType);
        Assert.AreEqual(1, run.Count("PS0612"));
        Assert.AreEqual("/PPT/A.XML", run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0612").Location!.PartName);
    }

    [TestMethod]
    public void Read_ADuplicateRelationshipsPart_KeepsTheFirst()
    {
        var builder = new FlatOpcBuilder();
        BuilderPart presentation = new("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = presentation.AddRelationship(SlideType, "slides/slide1.xml");
        presentation.DuplicatePart = true;
        _ = builder.AddPart(presentation);
        _ = builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual(2, package.Parts.Count);
        Assert.AreEqual(1, Part(package, "/ppt/presentation.xml").Relationships.Count);
        Assert.AreEqual(1, run.Count("PS0612"), "The part was written twice, and so was its relationships part would be if the builder repeated it; only the part repeats.");
    }

    [TestMethod]
    public void Read_NamesThatAreNotPartNames_AreIgnoredWithPS0613()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart(new BuilderPart("/ok.xml", "application/xml", "<ok/>"));
        _ = builder.AddPart(new BuilderPart("/x1.xml", "application/xml", "<x/>") { ItemNameOverride = "no-leading-slash.xml" });
        _ = builder.AddPart(new BuilderPart("/x2.xml", "application/xml", "<x/>") { ItemNameOverride = "/a/../b.xml" });
        _ = builder.AddPart(new BuilderPart("/x3.xml", "application/xml", "<x/>") { ItemNameOverride = "/a\\b.xml" });
        _ = builder.AddPart(new BuilderPart("/x4.xml", "application/xml", "<x/>") { ItemNameOverride = "/folder/" });
        _ = builder.AddPart(new BuilderPart("/x5.xml", "application/xml", "<x/>") { Flat = { OmitName = true } });
        _ = builder.AddPart(new BuilderPart("/x6.xml", "application/xml", "<x/>") { ItemNameOverride = "/" + new string('a', 1030) + ".xml" });
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("/ok.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(6, run.Count("PS0613"));
    }

    [TestMethod]
    public void Read_APartNameThatIsTheFolderOfAnother_KeepsTheFirstAndReportsPS0621()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart("/a/b", "application/xml", "<first/>");
        _ = builder.AddPart("/a/b/c.xml", "application/xml", "<second/>");
        _ = builder.AddPart("/d/e.xml", "application/xml", "<third/>");
        _ = builder.AddPart("/d", "application/xml", "<fourth/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("/a/b|/d/e.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(2, run.Count("PS0621"));
    }

    [TestMethod]
    public void Read_APartWithoutAUsableContentType_GetsAnInferredOneWithPS0623()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart(new BuilderPart("/media/signature.dat", "x/y", s_png) { Registration = OpcContentTypeRegistration.None });
        _ = builder.AddPart(new BuilderPart("/ppt/plain.xml", "x/y", "<a/>") { Registration = OpcContentTypeRegistration.None });
        _ = builder.AddPart(new BuilderPart("/ppt/unknown.zzz", "x/y", [1, 2, 3]) { Registration = OpcContentTypeRegistration.None });
        _ = builder.AddPart(new BuilderPart("/ppt/garbled.xml", "not a media type", "<a/>"));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("image/png", Part(package, "/media/signature.dat").ContentType, "The signature wins over an unknown extension.");
        Assert.AreEqual("application/xml", Part(package, "/ppt/plain.xml").ContentType, "The table gives the type of the extension.");
        Assert.AreEqual("application/octet-stream", Part(package, "/ppt/unknown.zzz").ContentType);
        Assert.AreEqual("application/xml", Part(package, "/ppt/garbled.xml").ContentType, "A declared type that is no media type counts as none.");
        Assert.AreEqual(4, run.Count("PS0623"));
        Assert.AreEqual("image/png", package.ContentTypes.GetContentType(PartName.Parse("/media/signature.dat")));
    }

    [TestMethod]
    public void Read_ADeclaredTypeThatContradictsTheSignature_IsKeptAndReportedWithPS0681()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart(new BuilderPart("/media/photo.jpg", "image/jpeg", s_png));
        _ = builder.AddPart(new BuilderPart("/media/real.png", "image/png", s_png));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("image/jpeg", Part(package, "/media/photo.jpg").ContentType);
        Assert.AreEqual(1, run.Count("PS0681"));
        Assert.AreEqual("/media/photo.jpg", run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0681").Location!.PartName);
    }

    [TestMethod]
    public void Read_ContentTypes_AreKeptAsWritten()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart("/ppt/a.xml", "Application/VND.Custom+XML; Charset=UTF-8", "<a/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("Application/VND.Custom+XML; Charset=UTF-8", Part(package, "/ppt/a.xml").ContentType);
    }

    // ---- Relationships ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ARelationshipsPartWhoseSourceDoesNotExist_StaysAnOrdinaryPart()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart("/ppt/_rels/ghost.xml.rels", RelationshipsContentType, "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>");
        _ = builder.AddPart("/ppt/real.xml", "application/xml", "<r/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("/ppt/_rels/ghost.xml.rels|/ppt/real.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(RelationshipsContentType, Part(package, "/ppt/_rels/ghost.xml.rels").ContentType);
        Assert.AreEqual(0, package.Relationships.Count);
    }

    [TestMethod]
    public void Read_ARelationshipsPartOfARelationshipsPart_IsIgnoredWithPS0635()
    {
        var builder = new FlatOpcBuilder();
        BuilderPart presentation = new("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = presentation.AddRelationship(SlideType, "slides/slide1.xml");
        _ = builder.AddPart(presentation);
        _ = builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        _ = builder.AddPart("/ppt/_rels/_rels/presentation.xml.rels.rels", RelationshipsContentType, "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual("/ppt/presentation.xml|/ppt/slides/slide1.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(1, run.Count("PS0635"));
    }

    [TestMethod]
    public void Read_RelationshipsThatPointNowhere_AreKeptAndReportedAsInTheZipForm()
    {
        var builder = new FlatOpcBuilder();
        BuilderPart presentation = new("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = presentation.AddRelationship(SlideType, "slides/missing.xml");
        _ = presentation.AddRelationship(ImageType, "https://example.com/i.png", OpcTargetMode.External);
        _ = builder.AddPart(presentation);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        RelationshipCollection relationships = Part(package, "/ppt/presentation.xml").Relationships;
        Assert.AreEqual(2, relationships.Count);
        Assert.AreEqual("slides/missing.xml", relationships[0].Target);
        Assert.AreEqual(1, run.Count("PS0633"));
    }

    [TestMethod]
    public void Read_ARelationshipsPartThatIsNotRelationships_GivesAnEmptyCollectionWithPS0636()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = builder.AddPart("/ppt/_rels/presentation.xml.rels", RelationshipsContentType, "<Wrong xmlns=\"urn:wrong\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        Assert.AreEqual(0, Part(package, "/ppt/presentation.xml").Relationships.Count);
        Assert.AreEqual(1, run.Count("PS0636"));
    }

    // ---- Attributes the model has no place for ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_APartWithPaddingAndCompression_KeepsThemOnThePart()
    {
        var builder = new FlatOpcBuilder();
        BuilderPart padded = new("/ppt/a.xml", "application/xml", "<a/>");
        padded.Flat.Padding = 512;
        padded.Flat.Compression = "normal";
        _ = builder.AddPart(padded);
        _ = builder.AddPart("/ppt/b.xml", "application/xml", "<b/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Read();

        FlatPartAttributes kept = Part(package, "/ppt/a.xml").FlatAttributes!;
        Assert.AreEqual("normal", kept.Compression);
        Assert.AreEqual("512", kept.Padding);
        Assert.IsNull(Part(package, "/ppt/b.xml").FlatAttributes);
    }

    // ---- The package is a package ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_ThePackageThatWasRead_IsTheSamePackageInItsFlatForm()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Read();
        using var output = new MemoryStream();
        package.Save(output, new PackageWriteOptions(), null, run.Scope);

        using var again = new Run([]);
        output.Position = 0;
        using OpcPackage zip = FlatOpcReader.Read(output, PackageReadOptions.Default, again.Scope);
        Assert.AreEqual(PackageFormat.FlatOpc, zip.Format, "A package that was read from a flat document is saved in that form (T06.05.02).");
        Assert.AreEqual(string.Join("|", package.Parts.Select(static p => p.Name.Value)), string.Join("|", zip.Parts.Select(static p => p.Name.Value)));
        foreach (OpcPart part in package.Parts)
        {
            OpcPart other = Part(zip, part.Name.Value);
            Assert.AreEqual(part.ContentType, other.ContentType, part.Name.Value);
            CollectionAssert.AreEqual(ReadAll(part), ReadAll(other), part.Name.Value);
            Assert.AreEqual(part.Relationships.Count, other.Relationships.Count, part.Name.Value);
        }

        Assert.AreEqual(package.Relationships.Count, zip.Relationships.Count);
        Assert.AreEqual("slides/slide1.xml", Part(zip, "/ppt/presentation.xml").Relationships[0].Target);
    }

    [TestMethod]
    public void Edit_ThePackageThatWasRead_WorksLikeAnyPackage()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Read();

        package.RenamePart(PartName.Parse("/ppt/media/image1.png"), PartName.Parse("/ppt/pictures/photo.png"));
        OpcPart added = package.AddPart(PartName.Parse("/ppt/notes.xml"), "application/xml");
        using (Stream write = added.OpenWrite())
        {
            write.Write("<n/>"u8);
        }

        Assert.IsTrue(package.IsModified);
        Assert.AreEqual("../pictures/photo.png", Part(package, "/ppt/slides/slide1.xml").Relationships.GetById("rId1")!.Target);
        CollectionAssert.AreEqual(s_png, ReadAll(Part(package, "/ppt/pictures/photo.png")));
        CollectionAssert.AreEqual("<n/>"u8.ToArray(), ReadAll(added));
        Assert.IsFalse(Part(package, "/docProps/core.xml").IsModified);
    }

    // ---- Failures ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ADocumentThatIsNotWellFormed_FailsWithCorruptDocument()
    {
        byte[] document = Encoding.UTF8.GetBytes("<pkg:package xmlns:pkg=\"" + FlatNamespace + "\"><pkg:part pkg:name=\"/a.xml\"><pkg:xmlData><a></b></pkg:xmlData></pkg:part></pkg:package>");
        using var run = new Run(document);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read());

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(1, run.Count("PS0610"));
    }

    [TestMethod]
    public void Read_ATruncatedDocument_FailsWithCorruptDocument()
    {
        byte[] whole = Deck().Build();
        using var run = new Run(whole[..(whole.Length / 2)]);

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read());
    }

    [TestMethod]
    [DataRow("<other xmlns=\"http://schemas.microsoft.com/office/2006/xmlPackage\"/>", DisplayName = "another root element")]
    [DataRow("<pkg:package xmlns:pkg=\"urn:somebody-else\"/>", DisplayName = "another namespace")]
    [DataRow("<package/>", DisplayName = "no namespace")]
    public void Read_ADocumentThatIsNotAFlatPackage_FailsWithUnsupportedFormat(string document)
    {
        using var run = new Run(Encoding.UTF8.GetBytes(document));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Read());

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    [TestMethod]
    public void Read_ADocumentWithADocumentTypeDeclaration_IsRefusedAndFetchesNothing()
    {
        string document = "<!DOCTYPE pkg:package [<!ENTITY e SYSTEM \"file:///nonexistent\">]><pkg:package xmlns:pkg=\"" + FlatNamespace + "\"/>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read());
    }

    // The reader of the .NET runtime accepts names that Namespaces in XML reserves (found by the flat-opc fuzz target, T06.13.05); the XML writer
    // that serializes the part refuses them with an ArgumentException or an InvalidOperationException, which must not escape.
    [TestMethod]
    [DataRow("<xmlns:x/>", DisplayName = "an element with the prefix xmlns")]
    [DataRow("<xmlns:x>text</xmlns:x>", DisplayName = "an element with the prefix xmlns and content")]
    [DataRow("<a><xmlns:x/></a>", DisplayName = "a child element with the prefix xmlns")]
    [DataRow("<a><b><xmlns:x attr=\"1\"/></b></a>", DisplayName = "a grandchild element with the prefix xmlns")]
    [DataRow("<a xmlns:p=\"urn:p\"><p:b/><xmlns:c/></a>", DisplayName = "a prefix xmlns after a declared prefix")]
    [DataRow("<xmlns:x xmlns:x=\"urn:x\"/>", DisplayName = "the prefix xmlns declared by an element that uses it")]
    [DataRow("<a xmlns:xmlns=\"urn:x\"/>", DisplayName = "a declaration of the prefix xmlns")]
    [DataRow("<a xmlns:xml=\"urn:x\"/>", DisplayName = "the prefix xml bound to another namespace")]
    [DataRow("<a xmlns:p=\"http://www.w3.org/XML/1998/namespace\"/>", DisplayName = "the XML namespace bound to another prefix")]
    [DataRow("<a xmlns:p=\"http://www.w3.org/2000/xmlns/\"/>", DisplayName = "the xmlns namespace bound to a prefix")]
    [DataRow("<a xmlns=\"http://www.w3.org/2000/xmlns/\"/>", DisplayName = "the xmlns namespace as the default namespace")]
    public void Read_XmlDataThatUsesAReservedPrefix_FailsWithCorruptDocumentAndNeverARawException(string content)
    {
        string document = "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\"><pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData>" + content + "</pkg:xmlData></pkg:part></pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read());

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(1, run.Count("PS0610"));
    }

    [TestMethod]
    public void Read_XmlDataThatUsesAReservedPrefix_NamesThePartInTheFailure()
    {
        string document = "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\"><pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData><xmlns:x/></pkg:xmlData></pkg:part></pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read());

        Assert.AreEqual("/a.xml", exception.PartName);
        Assert.IsNotNull(exception.InnerException);
        Assert.AreEqual("/a.xml", run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0610").Location?.PartName);
    }

    [TestMethod]
    public void Read_XmlDataThatUsesTheXmlPrefixAsXmlDefines_StoresThePart()
    {
        string document = "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\"><pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData><a xml:lang=\"en\"><xml:b/></a></pkg:xmlData></pkg:part></pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));

        using OpcPackage package = run.Read();

        Assert.AreEqual(Declaration + "<a xml:lang=\"en\"><xml:b /></a>", Encoding.UTF8.GetString(ReadAll(Part(package, "/a.xml"))));
    }

    [TestMethod]
    public void Read_ACharacterThatXmlForbids_FailsWithCorruptDocument()
    {
        string document = "<pkg:package xmlns:pkg=\"" + FlatNamespace + "\"><pkg:part pkg:name=\"/a.xml\"><pkg:xmlData><a>x\u0001y</a></pkg:xmlData></pkg:part></pkg:package>";
        using var run = new Run(Encoding.UTF8.GetBytes(document));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read());

        Assert.AreEqual("PS0692", exception.Code.Value);
    }

    [TestMethod]
    public void Read_ADisposedScope_Throws()
    {
        using var run = new Run(Deck().Build());
        run.Scope.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => run.Read());
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        using var run = new Run(Deck().Build());

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FlatOpcReader.Read((Stream)null!, PackageReadOptions.Default, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FlatOpcReader.Read((PackageSource)null!, PackageReadOptions.Default, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FlatOpcReader.Read(run.Source, null!, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FlatOpcReader.Read(run.Source, PackageReadOptions.Default, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => FlatOpcReader.Read(new MemoryStream([], writable: false).Also(static s => s.Dispose()), PackageReadOptions.Default, run.Scope));
    }

    // ---- Limits -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MorePartsThanTheLimit_FailsBeforeThePartIsRead()
    {
        var builder = new FlatOpcBuilder();
        for (int i = 0; i < 5; i++)
        {
            _ = builder.AddPart("/p" + i.ToString(CultureInfo.InvariantCulture) + ".xml", "application/xml", "<a/>");
        }

        // The package relationships part is a pkg:part too, so the document has six of them.
        using var run = new Run(builder.Build(), ResourceLimits.Server with { MaxPackageEntries = 5 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Read());

        Assert.AreEqual("MaxPackageEntries", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ConfiguredValue);
        Assert.AreEqual(6, exception.ObservedValue);
        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Read_ExactlyTheNumberOfPartsOfTheLimit_Succeeds()
    {
        var builder = new FlatOpcBuilder();
        for (int i = 0; i < 4; i++)
        {
            _ = builder.AddPart("/p" + i.ToString(CultureInfo.InvariantCulture) + ".xml", "application/xml", "<a/>");
        }

        using var run = new Run(builder.Build(), ResourceLimits.Server with { MaxPackageEntries = 5 });
        using OpcPackage package = run.Read();

        Assert.AreEqual(4, package.Parts.Count);
    }

    [TestMethod]
    public void Read_AnXmlDataElementLargerThanMaxXmlPartBytes_Fails()
    {
        string big = "<a>" + new string('x', 3000) + "</a>";
        using var run = new Run(new FlatOpcBuilder().AddPart("/ppt/big.xml", "application/xml", big).Build(), ResourceLimits.Server with { MaxXmlPartBytes = 2000 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Read());

        Assert.AreEqual("MaxXmlPartBytes", exception.LimitId.Name);
        Assert.AreEqual(2000, exception.ConfiguredValue);
        Assert.IsTrue(exception.ObservedValue > 2000);
        Assert.AreEqual("/ppt/big.xml", exception.Location!.PartName);
    }

    [TestMethod]
    public void Read_ADocumentLargerThanMaxXmlPartBytesButWithinTheFlatLimit_Succeeds()
    {
        // Twenty parts of about 600 bytes each: no part, but the document, is over the XML limit of a part.
        var builder = new FlatOpcBuilder();
        for (int i = 0; i < 20; i++)
        {
            _ = builder.AddPart("/p" + i.ToString(CultureInfo.InvariantCulture) + ".xml", "application/xml", "<a>" + new string('y', 600) + "</a>");
        }

        byte[] document = builder.Build();
        Assert.IsTrue(document.Length > 12_000);
        using var run = new Run(document, ResourceLimits.Server with { MaxXmlPartBytes = 4000, MaxFlatOpcBytes = 100_000 });
        using OpcPackage package = run.Read();

        Assert.AreEqual(20, package.Parts.Count);
    }

    [TestMethod]
    public void Read_ABinaryDataElementLargerThanMaxEntryUncompressedBytes_Fails()
    {
        using var run = new Run(
            new FlatOpcBuilder().AddPart("/ppt/media/big.bin", "application/octet-stream", new byte[3000]).Build(),
            ResourceLimits.Server with { MaxEntryUncompressedBytes = 2999 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Read());

        Assert.AreEqual("MaxEntryUncompressedBytes", exception.LimitId.Name);
        Assert.AreEqual(2999, exception.ConfiguredValue);
        Assert.IsTrue(exception.ObservedValue > 2999);
    }

    [TestMethod]
    public void Read_ABinaryDataElementExactlyAtTheLimit_Succeeds()
    {
        using var run = new Run(
            new FlatOpcBuilder().AddPart("/ppt/media/big.bin", "application/octet-stream", new byte[3000]).Build(),
            ResourceLimits.Server with { MaxEntryUncompressedBytes = 3000 });
        using OpcPackage package = run.Read();

        Assert.AreEqual(3000, ReadAll(Part(package, "/ppt/media/big.bin")).Length);
    }

    [TestMethod]
    public void Read_ADocumentLargerThanMaxFlatOpcBytes_Fails()
    {
        byte[] document = Deck().Build();
        using var seekable = new Run(document, ResourceLimits.Server with { MaxFlatOpcBytes = document.Length - 1 });
        ResourceLimitExceededException before = Assert.ThrowsExactly<ResourceLimitExceededException>(() => seekable.Read());
        Assert.AreEqual("MaxFlatOpcBytes", before.LimitId.Name);
        Assert.AreEqual(document.Length, before.ObservedValue, "A seekable document is refused by its length before it is read.");

        using var unseekable = new Run(document, ResourceLimits.Server with { MaxFlatOpcBytes = document.Length - 1 });
        ResourceLimitExceededException during = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => unseekable.Read(TestStreams.NonSeekable(new MemoryStream(document, writable: false))));
        Assert.AreEqual("MaxFlatOpcBytes", during.LimitId.Name);
        Assert.AreEqual(document.Length - 1, during.ConfiguredValue);
    }

    [TestMethod]
    public void Read_ADocumentLargerThanMaxInputBytes_Fails()
    {
        byte[] document = Deck().Build();
        using var run = new Run(document, ResourceLimits.Server with { MaxInputBytes = document.Length - 1 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Read());

        Assert.AreEqual("MaxInputBytes", exception.LimitId.Name);
    }

    [TestMethod]
    public void Read_XmlNestingBeyondTheDepthLimit_Fails()
    {
        string nested = string.Concat(Enumerable.Repeat("<a>", 40)) + string.Concat(Enumerable.Repeat("</a>", 40));
        using var run = new Run(new FlatOpcBuilder().AddPart("/ppt/deep.xml", "application/xml", nested).Build(), ResourceLimits.Server with { MaxXmlDepth = 20 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Read());

        Assert.AreEqual("MaxXmlDepth", exception.LimitId.Name);
    }

    [TestMethod]
    public void Read_MoreRelationshipsThanTheLimit_Fails()
    {
        var builder = new FlatOpcBuilder();
        BuilderPart presentation = new("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        for (int i = 0; i < 4; i++)
        {
            _ = presentation.AddRelationship(SlideType, "slides/s" + i.ToString(CultureInfo.InvariantCulture) + ".xml");
        }

        _ = builder.AddPart(presentation);
        using var run = new Run(builder.Build(), ResourceLimits.Server with { MaxRelationshipsPerPart = 3 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Read());

        Assert.AreEqual("MaxRelationshipsPerPart", exception.LimitId.Name);
    }

    [TestMethod]
    public void Read_AFailedRead_ReleasesWhatItBuilt()
    {
        // A temporary directory that no file is left in after the failure proves the blob store of the half-built package was disposed.
        using var directory = new TestTempDirectory();
        var blobs = new BlobStoreOptions { MaxInMemoryBytes = 1, AllowTemporaryFiles = true, TemporaryDirectory = directory.Path };
        byte[] document = Deck().Build();
        using var run = new Run(document[..(document.Length - 20)]);

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(options: PackageReadOptions.Default with { Blobs = blobs }));

        Assert.AreEqual(0, Directory.GetFileSystemEntries(directory.Path).Length);
    }

    [TestMethod]
    public void Read_ACancelledOperation_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(Deck().Build(), cancellation: cancellation.Token);
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => run.Read());
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------------------------------

    private static FlatOpcBuilder Deck()
    {
        var builder = new FlatOpcBuilder();
        _ = builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        _ = builder.AddPackageRelationship(CorePropertiesType, "docProps/core.xml");
        BuilderPart presentation = new("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = presentation.AddRelationship(SlideType, "slides/slide1.xml");
        BuilderPart slide = new("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        _ = slide.AddRelationship(ImageType, "../media/image1.png");
        _ = slide.AddRelationship(HyperlinkType, "https://example.com/", OpcTargetMode.External);
        _ = builder.AddPart(presentation);
        _ = builder.AddPart(slide);
        _ = builder.AddPart("/ppt/media/image1.png", "image/png", s_png);
        _ = builder.AddPart("/docProps/core.xml", CoreContentType, CoreXml);
        return builder;
    }

    private static OpcPart Part(OpcPackage package, string name)
    {
        return package.GetPart(PartName.Parse(name)) ?? throw new AssertFailedException("The package has no part " + name + ".");
    }

    private static byte[] ReadAll(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class Run : IDisposable
    {
        public Run(byte[] document, ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            Source = new MemoryStream(document, writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        public OpcPackage Read(Stream? source = null, PackageReadOptions? options = null)
        {
            return FlatOpcReader.Read(source ?? Source, options ?? PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Source.Dispose();
        }
    }
}

internal static class FlatOpcReaderTestExtensions
{
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
