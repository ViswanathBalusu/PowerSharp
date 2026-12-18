// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcPart = PowerSharp.Packaging.Opc.OpcPart;

namespace PowerSharp.Packaging.Tests.FlatOpc;

/// <summary>
/// The flat OPC writer (T06.05.02; FR-PKG-384, FR-PKG-385, SR-PKG-011, SR-PKG-016): the envelope, the order of the parts, XML parts as
/// <c>pkg:xmlData</c>, other parts as base64 lines of 76 characters, preserved attributes, and the document read back as the same package. Packages
/// are made by the independent <see cref="OpcBuilder"/> and <see cref="FlatOpcBuilder"/>, the golden documents are written out by hand, and the
/// documents that are written are parsed with <see cref="XDocument"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-384")]
[Requirement("FR-PKG-385")]
[Requirement("SR-PKG-011")]
[Requirement("SR-PKG-016")]
public sealed class FlatOpcWriterTests
{
    private const string FlatNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string TestXmlContentType = "application/vnd.powersharp.test+xml";

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";

    private static readonly XNamespace s_flat = FlatNamespace;

    // The 8-byte PNG signature and an IHDR chunk, as the media sniffer wants them.
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- The document -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_Package_GivesTheDocumentThatOfficeSavesInTheOrderOfTheZipWriter()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        string document = Text(Run.Write(package));

        const string Expected =
            "<?xml version=\"1.0\" standalone=\"yes\"?>\n" +
            "<?mso-application progid=\"PowerPoint.Show\"?>\n" +
            "<pkg:package xmlns:pkg=\"http://schemas.microsoft.com/office/2006/xmlPackage\">\n" +
            "  <pkg:part pkg:name=\"/_rels/.rels\" pkg:contentType=\"application/vnd.openxmlformats-package.relationships+xml\">\n" +
            "    <pkg:xmlData><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\" /></Relationships></pkg:xmlData>\n" +
            "  </pkg:part>\n" +
            "  <pkg:part pkg:name=\"/ppt/presentation.xml\" pkg:contentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\">\n" +
            "    <pkg:xmlData><p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" /></pkg:xmlData>\n" +
            "  </pkg:part>\n" +
            "  <pkg:part pkg:name=\"/ppt/_rels/presentation.xml.rels\" pkg:contentType=\"application/vnd.openxmlformats-package.relationships+xml\">\n" +
            "    <pkg:xmlData><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\" /></Relationships></pkg:xmlData>\n" +
            "  </pkg:part>\n" +
            "  <pkg:part pkg:name=\"/ppt/slides/slide1.xml\" pkg:contentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\">\n" +
            "    <pkg:xmlData><p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld /></p:sld></pkg:xmlData>\n" +
            "  </pkg:part>\n" +
            "  <pkg:part pkg:name=\"/ppt/slides/_rels/slide1.xml.rels\" pkg:contentType=\"application/vnd.openxmlformats-package.relationships+xml\">\n" +
            "    <pkg:xmlData><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/image1.png\" /><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\" Target=\"https://example.com/\" TargetMode=\"External\" /></Relationships></pkg:xmlData>\n" +
            "  </pkg:part>\n" +
            "  <pkg:part pkg:name=\"/ppt/media/image1.png\" pkg:contentType=\"image/png\">\n" +
            "    <pkg:binaryData>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJ</pkg:binaryData>\n" +
            "  </pkg:part>\n" +
            "</pkg:package>";
        Assert.AreEqual(Expected, document);
    }

    [TestMethod]
    public void Write_Package_EqualsTheDocumentOfTheIndependentBuilder()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        string written = Text(Run.Write(package));

        string built = Text(Describe(new FlatOpcBuilder()).Build());
        Assert.AreEqual(built.Replace(" />", "/>", StringComparison.Ordinal), written.Replace(" />", "/>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Write_Document_UsesTheFlatNamespaceWithPrefixPkgForEveryEnvelopeNameAndOneElementPerXmlData()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        string document = Text(Run.Write(package));

        var parsed = XDocument.Parse(document);

        XElement root = parsed.Root!;
        Assert.AreEqual(s_flat + "package", root.Name);
        Assert.AreEqual("pkg", root.GetPrefixOfNamespace(s_flat));
        foreach (XElement part in root.Elements())
        {
            Assert.AreEqual(s_flat + "part", part.Name);
            Assert.IsTrue(part.Attributes().All(static a => a.IsNamespaceDeclaration || a.Name.Namespace == XNamespace.None || a.Name.Namespace == FlatNamespace));
            Assert.IsNotNull(part.Attribute(s_flat + "name"));
            Assert.IsNotNull(part.Attribute(s_flat + "contentType"));
            XElement data = part.Elements().Single();
            Assert.IsTrue(data.Name == s_flat + "xmlData" || data.Name == s_flat + "binaryData");
            if (data.Name == s_flat + "xmlData")
            {
                Assert.AreEqual(1, data.Elements().Count(), "SR-PKG-016: exactly one element.");
                Assert.IsFalse(data.Nodes().Any(static n => n is XText { Value: { Length: > 0 } } text && !string.IsNullOrWhiteSpace(text.Value)));
            }
        }

        Assert.AreEqual(1, CountOf(document, "<?xml"), "Only the declaration of the document: no part declaration inside xmlData (SR-PKG-016).");
        Assert.AreEqual(1, CountOf(document, "<?mso-application"));
    }

    [TestMethod]
    public void Write_Document_StartsWithTheDeclarationAndTheInstructionAndHasNoByteOrderMark()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        byte[] bytes = Run.Write(package);

        string head = "<?xml version=\"1.0\" standalone=\"yes\"?>\n<?mso-application progid=\"PowerPoint.Show\"?>\n<pkg:package ";
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(head), bytes[..head.Length]);
    }

    [TestMethod]
    public void Write_TheSamePackageTwice_GivesTheSameBytes()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        CollectionAssert.AreEqual(Run.Write(package), Run.Write(package));
    }

    [TestMethod]
    public void Write_Package_IsNotModifiedByTheWrite()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        _ = Run.Write(package);

        Assert.IsFalse(package.IsModified);
    }

    // ---- Order ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_WithOrder_PutsTheCallersPartsFirstEachFollowedByItsRelationshipsPart()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        byte[] document = Run.Write(package, [PartName.Parse("/ppt/media/image1.png"), PartName.Parse("/ppt/slides/slide1.xml")]);

        Assert.AreEqual("/_rels/.rels|/ppt/media/image1.png|/ppt/slides/slide1.xml|/ppt/slides/_rels/slide1.xml.rels|/ppt/presentation.xml|/ppt/_rels/presentation.xml.rels", string.Join("|", PartNames(document)));
    }

    [TestMethod]
    public void Write_PartWithoutRelationships_HasNoRelationshipsPartAndAPackageWithoutThemHasNoPackageRelationshipsPart()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        RelationshipCollection presentation = Part(package, "/ppt/presentation.xml").Relationships;
        Assert.IsTrue(presentation.Remove("rId1"));
        Assert.IsTrue(package.Relationships.Remove("rId1"));

        byte[] document = Run.Write(package);

        Assert.AreEqual("/ppt/presentation.xml|/ppt/slides/slide1.xml|/ppt/slides/_rels/slide1.xml.rels|/ppt/media/image1.png", string.Join("|", PartNames(document)));
    }

    [TestMethod]
    public void Write_AfterEdits_WritesTheNewContentTheAddedPartAndTheRenamedPart()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using (Stream stream = Part(package, "/ppt/slides/slide1.xml").OpenWrite())
        {
            stream.Write(Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"urn:p\"><p:cSld name=\"edited\"/></p:sld>"));
        }

        OpcPart added = package.AddPart(PartName.Parse("/ppt/notes/note1.xml"), TestXmlContentType);
        using (Stream stream = added.OpenWrite())
        {
            stream.Write("<note/>"u8);
        }

        _ = added.Relationships.Add(SlideType, "../slides/slide1.xml");
        package.RenamePart(PartName.Parse("/ppt/media/image1.png"), PartName.Parse("/ppt/media/picture.png"));

        byte[] document = Run.Write(package);

        Assert.AreEqual("/_rels/.rels|/ppt/presentation.xml|/ppt/_rels/presentation.xml.rels|/ppt/slides/slide1.xml|/ppt/slides/_rels/slide1.xml.rels|/ppt/media/picture.png|/ppt/notes/note1.xml|/ppt/notes/_rels/note1.xml.rels", string.Join("|", PartNames(document)));
        XElement slide = Element(document, "/ppt/slides/slide1.xml").Elements().Single().Elements().Single();
        Assert.AreEqual("<p:sld xmlns:p=\"urn:p\"><p:cSld name=\"edited\" /></p:sld>", slide.ToString(SaveOptions.DisableFormatting));
        Assert.AreEqual("<note />", Element(document, "/ppt/notes/note1.xml").Elements().Single().Elements().Single().ToString(SaveOptions.DisableFormatting));
    }

    // ---- pkg:binaryData ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_BinaryPart_IsBase64InLinesOf76CharactersSeparatedByLineFeeds()
    {
        byte[] data = Pattern(200);
        using var run = new Run(new OpcBuilder().AddPart("/ppt/media/data.bin", "application/octet-stream", data).Build());
        using OpcPackage package = run.Open();

        string text = Element(Run.Write(package), "/ppt/media/data.bin").Elements().Single().Value;

        string[] lines = text.Split('\n');
        Assert.HasCount(3 + 1, lines);
        Assert.IsTrue(lines.Take(3).All(static line => line.Length == 76));
        Assert.AreEqual(Convert.ToBase64String(data).Length - (3 * 76), lines[3].Length);
        CollectionAssert.AreEqual(data, Convert.FromBase64String(string.Concat(lines)));
        Assert.AreEqual(Convert.ToBase64String(data), string.Concat(lines));
    }

    [TestMethod]
    public void Write_BinaryPartLongerThanOneChunk_KeepsEveryLineAt76AndEveryByte()
    {
        // 57 * 256 = 14,592 bytes is one chunk; the part crosses two chunk borders and ends inside a line.
        byte[] data = Pattern((57 * 256 * 2) + 100);
        using var run = new Run(new OpcBuilder().AddPart("/ppt/media/data.bin", "application/octet-stream", data).Build());
        using OpcPackage package = run.Open();

        string text = Element(Run.Write(package), "/ppt/media/data.bin").Elements().Single().Value;

        string[] lines = text.Split('\n');
        Assert.IsTrue(lines.Take(lines.Length - 1).All(static line => line.Length == 76));
        Assert.IsTrue(lines[^1].Length is > 0 and <= 76);
        Assert.AreEqual(Convert.ToBase64String(data), string.Concat(lines));
    }

    [TestMethod]
    public void Write_BinaryPartOfExactlyOneChunk_EndsWithoutALineFeed()
    {
        byte[] data = Pattern(57 * 256);
        using var run = new Run(new OpcBuilder().AddPart("/ppt/media/data.bin", "application/octet-stream", data).Build());
        using OpcPackage package = run.Open();

        string text = Element(Run.Write(package), "/ppt/media/data.bin").Elements().Single().Value;

        Assert.IsFalse(text.EndsWith('\n'));
        Assert.HasCount(256, text.Split('\n'));
        Assert.AreEqual(Convert.ToBase64String(data), text.Replace("\n", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    public void Write_EmptyBinaryPart_HasAnEmptyBinaryDataElement()
    {
        using var run = new Run(new OpcBuilder().AddPart("/ppt/media/empty.bin", "application/octet-stream", []).Build());
        using OpcPackage package = run.Open();

        string document = Text(Run.Write(package));

        StringAssert.Contains(document, "<pkg:binaryData></pkg:binaryData>");
    }

    // ---- pkg:xmlData ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_XmlPartWithDeclarationAndCommentsOutsideItsRoot_KeepsTheRootAndEverythingUnderIt()
    {
        const string Content =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<!-- before -->" +
            "<a:r xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" b:x=\"1 &amp; 2\">text<![CDATA[ <cd> ]]><!-- inside --><a:c xml:space=\"preserve\">  </a:c><?pi data?></a:r><!-- after -->";
        using var run = new Run(new OpcBuilder().AddPart("/ppt/data.xml", TestXmlContentType, Encoding.UTF8.GetBytes(Content)).Build());
        using OpcPackage package = run.Open();
        string document = Text(Run.Write(package));

        XElement root = Element(Encoding.UTF8.GetBytes(document), "/ppt/data.xml").Elements().Single().Elements().Single();
        Assert.IsTrue(XNode.DeepEquals(XElement.Parse("<a:r xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" b:x=\"1 &amp; 2\">text<![CDATA[ <cd> ]]><!-- inside --><a:c xml:space=\"preserve\">  </a:c><?pi data?></a:r>"), root));
        Assert.AreEqual(1, CountOf(document, "<?xml"));
        Assert.DoesNotContain("before", document);
        Assert.DoesNotContain("after", document);
    }

    [TestMethod]
    public void Write_XmlPartThatDeclaresAnIgnorablePrefix_KeepsTheDeclarationsSoThePrefixStaysBound()
    {
        const string Content = "<p:sld xmlns:p=\"urn:p\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:p14=\"urn:p14\" mc:Ignorable=\"p14\"/>";
        using var run = new Run(new OpcBuilder().AddPart("/ppt/slides/slide1.xml", SlideContentType, Encoding.UTF8.GetBytes(Content)).Build());
        using OpcPackage package = run.Open();

        XElement root = Element(Run.Write(package), "/ppt/slides/slide1.xml").Elements().Single().Elements().Single();

        Assert.AreEqual("p14", (string?)root.Attribute(XNamespace.Get("http://schemas.openxmlformats.org/markup-compatibility/2006") + "Ignorable"));
        Assert.AreEqual("urn:p14", root.GetNamespaceOfPrefix("p14")?.NamespaceName);
    }

    [TestMethod]
    public void Write_XmlPartInUtf16WithAByteOrderMark_IsWrittenAsTheSameElement()
    {
        byte[] content = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"utf-16\"?><r xmlns=\"urn:r\"><s>\u00E4\u4E2D</s></r>")];
        using var run = new Run(new OpcBuilder().AddPart("/ppt/data.xml", TestXmlContentType, content).Build());
        using OpcPackage package = run.Open();

        XElement root = Element(Run.Write(package), "/ppt/data.xml").Elements().Single().Elements().Single();

        Assert.AreEqual("\u00E4\u4E2D", root.Descendants().Single().Value);
    }

    [TestMethod]
    [DataRow("application/xml", true)]
    [DataRow("text/xml", true)]
    [DataRow("TEXT/XML; charset=utf-8", true)]
    [DataRow("application/vnd.powersharp.test+xml", true)]
    [DataRow("text/vnd.powersharp+xml", true)]
    [DataRow("image/svg+xml", false)]
    [DataRow("application/octet-stream", false)]
    [DataRow("text/plain", false)]
    [DataRow("application/xmlx", false)]
    [DataRow("application/vnd.openxmlformats-officedocument.oleObject", false)]
    public void Write_PartWellFormedXml_IsXmlDataExactlyForXmlMediaTypes(string contentType, bool xmlData)
    {
        using var run = new Run(new OpcBuilder().AddPart("/ppt/data.dat", contentType, Encoding.UTF8.GetBytes("<r/>")).Build());
        using OpcPackage package = run.Open();

        XElement data = Element(Run.Write(package), "/ppt/data.dat").Elements().Single();

        Assert.AreEqual(xmlData ? s_flat + "xmlData" : s_flat + "binaryData", data.Name);
        Assert.AreEqual(contentType, (string?)data.Parent!.Attribute(s_flat + "contentType"));
    }

    [TestMethod]
    [DataRow("<a><b></a>", DisplayName = "not well-formed")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("hello", DisplayName = "text only")]
    [DataRow("<a/><b/>", DisplayName = "two root elements")]
    [DataRow("<!DOCTYPE a [<!ENTITY e \"x\">]><a>&e;</a>", DisplayName = "a document type declaration")]
    [DataRow("<a>\u0001</a>", DisplayName = "a character that XML forbids")]
    [DataRow("<?xml version=\"1.0\"?><!-- only a comment -->", DisplayName = "no root element")]
    public void Write_XmlTypedPartThatIsNotOneXmlDocument_IsBinaryDataWithEveryByteAndNoDiagnostic(string content)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        using var run = new Run(new OpcBuilder().AddPart("/ppt/data.xml", "application/xml", bytes).Build());
        using OpcPackage package = run.Open();
        var sink = new CollectingDiagnosticsSink();

        byte[] document = Run.Write(package, sink: sink);

        XElement data = Element(document, "/ppt/data.xml").Elements().Single();
        Assert.AreEqual(s_flat + "binaryData", data.Name);
        CollectionAssert.AreEqual(bytes, Convert.FromBase64String(data.Value.Replace("\n", string.Empty, StringComparison.Ordinal)));
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join(", ", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Write_XmlTypedPartThatIsNotXml_IsReadBackWithItsBytes()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("<a><b></a>");
        using var run = new Run(new OpcBuilder().AddPart("/ppt/data.xml", "application/xml", bytes).Build());
        using OpcPackage package = run.Open();
        byte[] document = Run.Write(package);

        using var again = new Run(document);
        using OpcPackage read = again.ReadFlat();

        CollectionAssert.AreEqual(bytes, ReadAll(Part(read, "/ppt/data.xml")));
        Assert.AreEqual("application/xml", Part(read, "/ppt/data.xml").ContentType);
    }

    // ---- pkg:compression and pkg:padding ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_PackageReadFromFlatOpc_WritesCompressionAndPaddingOnlyForThePartsThatHadThem()
    {
        FlatOpcBuilder builder = Describe(new FlatOpcBuilder());
        BuilderPart extra = new("/ppt/notes.xml", TestXmlContentType, "<n/>");
        extra.Flat.Compression = "store";
        _ = builder.AddPart(extra);
        BuilderPart padded = new("/ppt/data.bin", "application/octet-stream", [1, 2, 3]);
        padded.Flat.Padding = 512;
        padded.Flat.Compression = "normal";
        _ = builder.AddPart(padded);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.ReadFlat();

        XDocument document = Parse(Run.Write(package));

        Dictionary<string, (string? Compression, string? Padding)> attributes = document.Root!.Elements().ToDictionary(
            static p => (string)p.Attribute(s_flat + "name")!,
            static p => ((string?)p.Attribute(s_flat + "compression"), (string?)p.Attribute(s_flat + "padding")));
        Assert.AreEqual((null, null), attributes["/ppt/presentation.xml"]);
        Assert.AreEqual((null, null), attributes["/ppt/media/image1.png"]);
        Assert.AreEqual(("store", null), attributes["/ppt/notes.xml"]);
        Assert.AreEqual(("normal", "512"), attributes["/ppt/data.bin"]);
    }

    [TestMethod]
    public void Write_PackageReadFromZip_WritesNeitherCompressionNorPadding()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();

        string document = Text(Run.Write(package));

        Assert.DoesNotContain("pkg:compression", document);
        Assert.DoesNotContain("pkg:padding", document);
    }

    // ---- Read back --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_ThenRead_GivesTheSamePackageModelAsTheZipPackage()
    {
        using var zip = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = zip.Open();
        byte[] document = Run.Write(package);

        using var flat = new Run(document);
        using OpcPackage read = flat.ReadFlat();

        Assert.AreEqual(PackageFormat.FlatOpc, read.Format);
        Assert.AreEqual(Canonical(package), Canonical(read));
        Assert.AreEqual(0, flat.Sink.Diagnostics.Count, string.Join(", ", flat.Sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Write_FlatPackageReadAndWritten_IsAFixedPointAndKeepsTheModel()
    {
        FlatOpcBuilder builder = Describe(new FlatOpcBuilder());
        BuilderPart padded = new("/ppt/data.bin", "application/octet-stream", Pattern(1000));
        padded.Flat.Padding = 256;
        _ = builder.AddPart(padded);
        using var first = new Run(builder.Build());
        using OpcPackage original = first.ReadFlat();
        byte[] once = Run.Write(original);

        using var second = new Run(once);
        using OpcPackage reread = second.ReadFlat();
        byte[] twice = Run.Write(reread);

        Assert.AreEqual(Canonical(original), Canonical(reread));
        CollectionAssert.AreEqual(once, twice);
    }

    [TestMethod]
    public void Write_PackageWithAnExternalRelationshipAndAnUnusualPartOrder_ReadsBackWithTheSameRelationships()
    {
        using var zip = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = zip.Open();
        byte[] document = Run.Write(package, [PartName.Parse("/ppt/slides/slide1.xml")]);

        using var flat = new Run(document);
        using OpcPackage read = flat.ReadFlat();

        Relationship external = Part(read, "/ppt/slides/slide1.xml").Relationships.GetById("rId2")!;
        Assert.AreEqual(TargetMode.External, external.TargetMode);
        Assert.AreEqual("https://example.com/", external.Target);
        Assert.AreEqual("/ppt/media/image1.png", Part(read, "/ppt/slides/slide1.xml").Relationships.GetById("rId1")!.ResolvedTarget!.Value.Value);
    }

    [TestMethod]
    public void Write_RelationshipsPartWhoseSourcePartDoesNotExist_IsAnOrdinaryXmlPart()
    {
        FlatOpcBuilder builder = Describe(new FlatOpcBuilder());
        _ = builder.AddPart("/ppt/_rels/gone.xml.rels", "application/vnd.openxmlformats-package.relationships+xml", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.ReadFlat();
        Assert.IsNotNull(package.GetPart(PartName.Parse("/ppt/_rels/gone.xml.rels")));

        XElement data = Element(Run.Write(package), "/ppt/_rels/gone.xml.rels").Elements().Single();

        Assert.AreEqual(s_flat + "xmlData", data.Name);
        Assert.AreEqual(XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships") + "Relationships", data.Elements().Single().Name);
    }
    // ---- OpcPackage.Save of a flat package -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_PackageOpenedFromFlatOpc_WritesFlatOpcAndReopensAsTheSamePackage()
    {
        FlatOpcBuilder builder = Describe(new FlatOpcBuilder());
        BuilderPart padded = new("/ppt/data.bin", "application/octet-stream", Pattern(500));
        padded.Flat.Padding = 128;
        _ = builder.AddPart(padded);
        using var first = new Run(builder.Build());
        using OpcPackage original = first.Open();
        Assert.AreEqual(PackageFormat.FlatOpc, original.Format);

        using var output = new MemoryStream();
        original.Save(output, new PackageWriteOptions(), null, first.Scope);
        byte[] saved = output.ToArray();

        StringAssert.StartsWith(Text(saved), "<?xml version=\"1.0\" standalone=\"yes\"?>\n<?mso-application progid=\"PowerPoint.Show\"?>\n<pkg:package ");
        using var second = new Run(saved);
        using OpcPackage reopened = second.Open();
        Assert.AreEqual(PackageFormat.FlatOpc, reopened.Format);
        Assert.AreEqual(Canonical(original), Canonical(reopened));
        Assert.AreEqual("128", (string?)Element(saved, "/ppt/data.bin").Attribute(s_flat + "padding"));
        CollectionAssert.AreEqual(saved, Run.Write(reopened), "Saving again gives the same document.");
    }

    [TestMethod]
    public void Save_PackageOpenedFromFlatOpc_GivesTheBytesOfTheFlatWriter()
    {
        using var run = new Run(Describe(new FlatOpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();

        package.Save(output, new PackageWriteOptions(), [PartName.Parse("/ppt/slides/slide1.xml")], run.Scope);

        CollectionAssert.AreEqual(Run.Write(package, [PartName.Parse("/ppt/slides/slide1.xml")]), output.ToArray());
    }

    [TestMethod]
    public void Save_PackageOpenedFromZip_StillWritesAnArchive()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();

        package.Save(output, new PackageWriteOptions(), null, run.Scope);

        Assert.AreEqual(PackageFormat.Zip, package.Format);
        Assert.AreEqual("PK\u0003\u0004", Encoding.Latin1.GetString(output.ToArray(), 0, 4));
    }

    // ---- Arguments and failures ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_NullArguments_Throw()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();
        var options = new PackageWriteOptions();

        _ = Assert.Throws<ArgumentNullException>(() => FlatOpcWriter.Write(null!, output, options, null, run.Scope));
        _ = Assert.Throws<ArgumentNullException>(() => FlatOpcWriter.Write(package, null!, options, null, run.Scope));
        _ = Assert.Throws<ArgumentNullException>(() => FlatOpcWriter.Write(package, output, null!, null, run.Scope));
        _ = Assert.Throws<ArgumentNullException>(() => FlatOpcWriter.Write(package, output, options, null, null!));
    }

    [TestMethod]
    public void Write_ToAStreamThatCannotBeWritten_Throws()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream([], writable: false);

        _ = Assert.Throws<ArgumentException>(() => FlatOpcWriter.Write(package, output, new PackageWriteOptions(), null, run.Scope));
    }

    [TestMethod]
    public void Write_ToTheStreamThePackageReadsFrom_ThrowsAndWritesNothing()
    {
        using var source = new MemoryStream();
        source.Write(Describe(new OpcBuilder()).Build());
        source.Position = 0;
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        long length = source.Length;

        _ = Assert.Throws<ArgumentException>(() => FlatOpcWriter.Write(package, source, new PackageWriteOptions(), null, scope));
        Assert.AreEqual(length, source.Length);
    }

    [TestMethod]
    public void Write_InvalidOptions_Throw()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();

        _ = Assert.Throws<ArgumentException>(() => FlatOpcWriter.Write(package, output, new PackageWriteOptions { CompressionLevel = 10 }, null, run.Scope));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_BadPartOrder_ThrowsBeforeAnythingIsWritten()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();
        var options = new PackageWriteOptions();

        _ = Assert.Throws<ArgumentException>(() => FlatOpcWriter.Write(package, output, options, [PartName.Parse("/ppt/missing.xml")], run.Scope));
        _ = Assert.Throws<ArgumentException>(() => FlatOpcWriter.Write(package, output, options, [PartName.Parse("/ppt/presentation.xml"), PartName.Parse("/ppt/presentation.xml")], run.Scope));
        _ = Assert.Throws<ArgumentException>(() => FlatOpcWriter.Write(package, output, options, [default], run.Scope));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_DisposedPackage_Throws()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        OpcPackage package = run.Open();
        package.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => FlatOpcWriter.Write(package, new MemoryStream(), new PackageWriteOptions(), null, run.Scope));
    }

    [TestMethod]
    public void Write_PackageWhoseOpeningOperationHasEnded_Throws()
    {
        using var source = new MemoryStream(Describe(new OpcBuilder()).Build(), writable: false);
        var opening = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, opening);
        opening.Dispose();
        using var saving = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();

        _ = Assert.Throws<ObjectDisposedException>(() => FlatOpcWriter.Write(package, output, new PackageWriteOptions(), null, saving));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_Cancelled_Throws()
    {
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var cancellation = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);
        cancellation.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => FlatOpcWriter.Write(package, new MemoryStream(), new PackageWriteOptions(), null, scope));
    }

    [TestMethod]
    [Requirement("FR-PKG-387")]
    public void Write_XmlPartLargerThanMaxXmlPartBytes_FailsWithTheLimitAndThePartName()
    {
        string big = "<r>" + new string('x', 5000) + "</r>";
        using var run = new Run(new OpcBuilder().AddPart("/ppt/big.xml", "application/xml", Encoding.UTF8.GetBytes(big)).Build());
        using OpcPackage package = run.Open();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server with { MaxXmlPartBytes = 2000 }, new DiagnosticsReporter(sink));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => FlatOpcWriter.Write(package, new MemoryStream(), new PackageWriteOptions(), null, scope));

        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        Assert.AreEqual("/ppt/big.xml", exception.Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-PKG-065")]
    public void Write_ReportsWritingProgressInBytes()
    {
        var reports = new List<ProgressInfo>();
        using var run = new Run(Describe(new OpcBuilder()).Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), new SynchronousProgress(reports.Add)))
        {
            scope.Run(s => FlatOpcWriter.Write(package, output, new PackageWriteOptions(), null, s));
        }

        Assert.IsNotEmpty(reports);
        Assert.IsTrue(reports.All(static report => report.Phase == ProgressPhase.Writing && report.Unit == ProgressUnit.Bytes));
        Assert.AreEqual(output.Length, reports[^1].Completed);
        Assert.AreEqual(1.0, reports[^1].Fraction);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------------------------------

    // One description of a package for both builders, so that the ZIP form and the flat form that the independent builders make are the same package.
    private static TBuilder Describe<TBuilder>(TBuilder builder)
        where TBuilder : OpcPackageBuilder<TBuilder>
    {
        _ = builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml", id: "rId1");
        BuilderPart presentation = new("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = presentation.AddRelationship(SlideType, "slides/slide1.xml", id: "rId1");
        BuilderPart slide = new("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        _ = slide.AddRelationship(ImageType, "../media/image1.png", id: "rId1");
        _ = slide.AddRelationship(HyperlinkType, "https://example.com/", OpcTargetMode.External, id: "rId2");
        _ = builder.AddPart(presentation);
        _ = builder.AddPart(slide);
        _ = builder.AddPart("/ppt/media/image1.png", "image/png", s_png);
        return builder;
    }

    private static byte[] Pattern(int length)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = (byte)((i * 7) + 3);
        }

        return data;
    }

    private static string Text(byte[] document)
    {
        return Encoding.UTF8.GetString(document);
    }

    private static XDocument Parse(byte[] document)
    {
        return XDocument.Parse(Text(document));
    }

    private static string[] PartNames(byte[] document)
    {
        return [.. Parse(document).Root!.Elements(s_flat + "part").Select(static p => (string)p.Attribute(s_flat + "name")!)];
    }

    // The pkg:part element of a part of a document, whose single child is its pkg:xmlData or pkg:binaryData.
    private static XElement Element(byte[] document, string name)
    {
        return Parse(document).Root!.Elements(s_flat + "part").Single(p => (string?)p.Attribute(s_flat + "name") == name);
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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

    // The package model, written out as text: parts in order with content type, relationships and content (XML as its root element, binary as base64).
    private static string Canonical(OpcPackage package)
    {
        var text = new StringBuilder();
        AppendRelationships(text, package.Relationships);
        foreach (OpcPart part in package.Parts)
        {
            text.Append('\n').Append(part.Name.Value).Append('|').Append(part.ContentType).Append('|');
            AppendRelationships(text, part.Relationships);
            byte[] content = ReadAll(part);
            text.Append(part.ContentType.EndsWith("xml", StringComparison.Ordinal)
                ? XDocument.Parse(Encoding.UTF8.GetString(content)).Root!.ToString(SaveOptions.DisableFormatting)
                : Convert.ToBase64String(content));
        }

        return text.ToString();
    }

    private static void AppendRelationships(StringBuilder text, RelationshipCollection relationships)
    {
        foreach (Relationship relationship in relationships)
        {
            text.Append('[').Append(relationship.Id).Append(',').Append(relationship.Type).Append(',').Append(relationship.Target).Append(',').Append(relationship.TargetMode).Append(']');
        }
    }

    private sealed class Run : IDisposable
    {
        public Run(byte[] package)
        {
            Source = new MemoryStream(package, writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Open()
        {
            return OpcPackage.Open(Source, PackageReadOptions.Default, Scope);
        }

        public OpcPackage ReadFlat()
        {
            return FlatOpcReader.Read(Source, PackageReadOptions.Default, Scope);
        }

        // Each write is an operation of its own (its progress is one Writing phase); the package keeps reading in the operation it was opened in.
        public static byte[] Write(OpcPackage package, IReadOnlyList<PartName>? order = null, CollectingDiagnosticsSink? sink = null)
        {
            using var output = new MemoryStream();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
            FlatOpcWriter.Write(package, output, new PackageWriteOptions(), order, scope);
            return output.ToArray();
        }

        public void Dispose()
        {
            Scope.Dispose();
            Source.Dispose();
        }
    }

    /// <summary>A progress handler that runs on the reporting thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SynchronousProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            handler(value);
        }
    }
}
