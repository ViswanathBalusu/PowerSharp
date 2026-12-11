using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the corpus feature scanner (T36.02.05, FR-TST-044). The fixtures are built byte by byte with
/// <see cref="ZipBuilder"/> and <see cref="CfbBuilder"/>, so the scanner is not tested against its own helpers, and
/// each test asserts the exact tag set.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ScannerTests
{
    private const string PkgRels = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string PkgTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string PresentationNs = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string DrawingNs = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string PptxMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string OdfPresentation = "application/vnd.oasis.opendocument.presentation";
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string DrawNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_TransitionalPptx_HasTheExactTagSet()
    {
        byte[] file = Pptx(Transitional());

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        Assert.AreEqual("pptx", result.Format);
        AssertTags(
            result,
            "conformance:ooxml-transitional",
            "container:zip",
            "ct:" + RelationshipsContentType,
            "ct:" + PptxMain,
            "ct:" + SlideType,
            "el:a:bodyPr",
            "el:a:p",
            "el:a:r",
            "el:a:t",
            "el:ctypes:Default",
            "el:ctypes:Override",
            "el:ctypes:Types",
            "el:p:cSld",
            "el:p:presentation",
            "el:p:sld",
            "el:p:sldId",
            "el:p:sldIdLst",
            "el:p:sp",
            "el:p:spTree",
            "el:p:txBody",
            "el:pr:Relationship",
            "el:pr:Relationships",
            "format:pptx",
            "ns:" + DrawingNs,
            "ns:" + PkgRels,
            "ns:" + PkgTypes,
            "ns:" + PresentationNs,
            "ns:" + RelNs,
            "part:/_rels/.rels",
            "part:/ppt/_rels/presentation.xml.rels",
            "part:/ppt/presentation.xml",
            "part:/ppt/slides/slide#.xml",
            "rel-external:" + RelNs + "/hyperlink",
            "rel:" + RelNs + "/officeDocument",
            "rel:" + RelNs + "/slide");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_StrictPptx_IsStrictAndUsesTheSameElementNames()
    {
        const string StrictPresentation = "http://purl.oclc.org/ooxml/presentationml/main";
        const string StrictRel = "http://purl.oclc.org/ooxml/officeDocument/relationships";
        byte[] file = Pptx(Transitional()
            .Replace(PresentationNs, StrictPresentation, StringComparison.Ordinal)
            .Replace(RelNs, StrictRel, StringComparison.Ordinal));

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        Assert.AreEqual("pptx", result.Format);
        CollectionAssert.Contains(result.Tags.ToList(), "conformance:ooxml-strict");
        CollectionAssert.Contains(result.Tags.ToList(), "ns:" + StrictPresentation);
        CollectionAssert.Contains(result.Tags.ToList(), "el:p:sldId");
        CollectionAssert.DoesNotContain(result.Tags.ToList(), "conformance:ooxml-transitional");
        CollectionAssert.Contains(result.Tags.ToList(), "rel:" + StrictRel + "/officeDocument");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_MacroEnabledPresentationWithVbaAndOleObject_TagsMacrosAndEmbeddedObjects()
    {
        const string VbaType = "application/vnd.ms-office.vbaProject";
        string presentation = $"""<p:presentation xmlns:p="{PresentationNs}"/>""";
        byte[] file = new ZipBuilder()
            .Add("[Content_Types].xml", Utf8($"""
                <Types xmlns="{PkgTypes}"><Default Extension="rels" ContentType="{RelationshipsContentType}"/><Default Extension="bin" ContentType="{VbaType}"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/ppt/presentation.xml" ContentType="application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml"/><Override PartName="/ppt/embeddings/oleObject1.bin" ContentType="application/vnd.openxmlformats-officedocument.oleObject"/></Types>
                """))
            .Add("_rels/.rels", Utf8($"""
                <Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{RelNs}/officeDocument" Target="ppt/presentation.xml"/></Relationships>
                """))
            .Add("ppt/presentation.xml", Utf8(presentation))
            .Add("ppt/_rels/presentation.xml.rels", Utf8($"""
                <Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="http://schemas.microsoft.com/office/2006/relationships/vbaProject" Target="vbaProject.bin"/><Relationship Id="rId2" Type="{RelNs}/package" Target="embeddings/book.xlsx"/><Relationship Id="rId3" Type="{RelNs}/oleObject" Target="file:///c:/x.xls" TargetMode="External"/></Relationships>
                """))
            .Add("ppt/vbaProject.bin", [1, 2, 3])
            .Add("ppt/embeddings/oleObject1.bin", [4, 5, 6])
            .Build();

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        Assert.AreEqual("pptm", result.Format);
        string[] tags = [.. result.Tags];
        CollectionAssert.IsSubsetOf(
            new[]
            {
                "embedded", "embedded:ole", "embedded:ole-link", "embedded:package", "macro:vba", "macros",
                "ct:" + VbaType, "part:/ppt/embeddings/oleObject#.bin", "part:/ppt/vbaProject.bin",
                "ct:application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", "conformance:ooxml-transitional",
            },
            tags);
        CollectionAssert.DoesNotContain(tags, "encrypted");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_ContentTypeOverrideDecidesTheFormatOfATemplateAndASlideShow()
    {
        Assert.AreEqual("potx", FormatOfMain("application/vnd.openxmlformats-officedocument.presentationml.template.main+xml"));
        Assert.AreEqual("ppsx", FormatOfMain("application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml"));
        Assert.AreEqual("ppam", FormatOfMain("application/vnd.ms-powerpoint.addin.macroEnabled.main+xml"));
        Assert.AreEqual("unknown", FormatOfMain("application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"));
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_OdpPackage_HasTheExactTagSet()
    {
        byte[] file = new ZipBuilder()
            .Add("mimetype", Utf8(OdfPresentation))
            .Add("META-INF/manifest.xml", Utf8($"""
                <manifest:manifest xmlns:manifest="{ManifestNs}" manifest:version="1.3"><manifest:file-entry manifest:full-path="/" manifest:version="1.3" manifest:media-type="{OdfPresentation}"/><manifest:file-entry manifest:full-path="content.xml" manifest:media-type="text/xml"/><manifest:file-entry manifest:full-path="Object 1/" manifest:media-type="application/vnd.oasis.opendocument.chart"/></manifest:manifest>
                """))
            .Add("content.xml", Utf8($"""
                <office:document-content xmlns:office="{OfficeNs}" xmlns:draw="{DrawNs}" office:version="1.3"><office:body><office:presentation><draw:page><draw:frame><draw:object/></draw:frame></draw:page></office:presentation></office:body></office:document-content>
                """))
            .Build();

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        Assert.AreEqual("odp", result.Format);
        AssertTags(
            result,
            "conformance:odf-1.3",
            "container:zip",
            "ct:application/vnd.oasis.opendocument.chart",
            "ct:text/xml",
            "el:draw:frame",
            "el:draw:object",
            "el:draw:page",
            "el:manifest:file-entry",
            "el:manifest:manifest",
            "el:office:body",
            "el:office:document-content",
            "el:office:presentation",
            "embedded",
            "embedded:odf-object",
            "format:odp",
            "mimetype:" + OdfPresentation,
            "ns:" + DrawNs,
            "ns:" + ManifestNs,
            "ns:" + OfficeNs,
            "part:/META-INF/manifest.xml",
            "part:/content.xml",
            "part:/mimetype");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_OdpWithBasicLibraryAndEncryptedContent_TagsMacrosAndEncryptionWithoutReadingTheCipherText()
    {
        byte[] file = new ZipBuilder()
            .Add("mimetype", Utf8("application/vnd.oasis.opendocument.presentation-template"))
            .Add("META-INF/manifest.xml", Utf8($"""
                <manifest:manifest xmlns:manifest="{ManifestNs}" manifest:version="1.2"><manifest:file-entry manifest:full-path="/" manifest:media-type="application/vnd.oasis.opendocument.presentation-template"/><manifest:file-entry manifest:full-path="content.xml" manifest:media-type="text/xml"><manifest:encryption-data manifest:checksum-type="SHA1/1K" manifest:checksum="AAAA"><manifest:algorithm manifest:algorithm-name="http://www.w3.org/2001/04/xmlenc#aes256-cbc" manifest:initialisation-vector="AAAA"/></manifest:encryption-data></manifest:file-entry></manifest:manifest>
                """))
            .Add("content.xml", [0xFF, 0x00, 0x13, 0x37, 0xFE])
            .Add("Basic/script-lc.xml", Utf8("<library:libraries xmlns:library=\"http://openoffice.org/2000/library\"/>"))
            .Build();

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        Assert.AreEqual("otp", result.Format);
        string[] tags = [.. result.Tags];
        AssertHasTags(tags, "conformance:odf-1.2", "encrypted", "encrypted:odf", "macro:basic", "macros", "part:/Basic/script-lc.xml", "ns:http://openoffice.org/2000/library");
        Assert.IsFalse(tags.Any(t => t.StartsWith("scan:", StringComparison.Ordinal)), string.Join(' ', tags));
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_FlatOdp_HasTheExactTagSet()
    {
        byte[] file = Utf8($"""
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="{OfficeNs}" xmlns:draw="{DrawNs}" office:version="1.2" office:mimetype="{OdfPresentation}"><office:body><office:presentation><draw:page><draw:frame><draw:object-ole/></draw:frame></draw:page></office:presentation></office:body></office:document>
            """);

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        Assert.AreEqual("fodp", result.Format);
        AssertTags(
            result,
            "conformance:odf-1.2",
            "container:xml",
            "el:draw:frame",
            "el:draw:object-ole",
            "el:draw:page",
            "el:office:body",
            "el:office:document",
            "el:office:presentation",
            "embedded",
            "embedded:ole",
            "format:fodp",
            "mimetype:" + OdfPresentation,
            "ns:" + DrawNs,
            "ns:" + OfficeNs);
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_PptCompoundFile_FindsFormatMacrosEmbeddedObjectsAndEncryption()
    {
        byte[] vbaInfo = Record(0xF, 0x03FF, Record(0, 0x0400, UInt32s(1, 1, 2)));
        byte[] exObjList = Record(0xF, 0x0409, [.. Record(0xF, 0x0FCC, Record(0, 0x0FCD, UInt32s(0, 0))), .. Record(0xF, 0x0FCE, []), .. Record(0xF, 0x0FEE, [])]);
        byte[] document = Record(0xF, 0x03E8, [.. vbaInfo, .. exObjList]);
        byte[] currentUser = [.. Record(0, 0x0FF6, UInt32s(0x14, 0xF3D1C4DF)), 0, 0, 0, 0];
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", document);
        builder.Root.AddStream("Current User", currentUser);
        builder.Root.AddStream("\u0005SummaryInformation", [1, 2, 3]);

        ScanResult result = Scanner.Scan(new MemoryStream(builder.Build()));

        Assert.AreEqual("ppt", result.Format);
        AssertTags(
            result,
            "cfb:/Current%20User",
            "cfb:/PowerPoint%20Document",
            "cfb:/%05SummaryInformation",
            "container:cfb",
            "embedded",
            "embedded:activex",
            "embedded:ole",
            "embedded:ole-link",
            "encrypted",
            "encrypted:ppt",
            "format:ppt",
            "macro:vba",
            "macros");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_PptWithoutMacrosOrEncryption_HasOnlyContainerTags_AndAVbaStorageIsAMacro()
    {
        byte[] vbaInfo = Record(0xF, 0x03FF, Record(0, 0x0400, UInt32s(1, 0, 2)));
        CfbBuilder plain = new();

        // Only the document container is entered: an OLE record inside a slide container is not counted.
        plain.Root.AddStream("PowerPoint Document", [.. Record(0xF, 0x03E8, vbaInfo), .. Record(0xF, 0x03EE, Record(0xF, 0x0FCC, []))]);
        plain.Root.AddStream("Current User", [.. Record(0, 0x0FF6, UInt32s(0x14, 0xE391C05F)), 0, 0, 0, 0]);

        AssertTags(
            Scanner.Scan(new MemoryStream(plain.Build())),
            "cfb:/Current%20User",
            "cfb:/PowerPoint%20Document",
            "container:cfb",
            "format:ppt");

        CfbBuilder withStorage = new();
        withStorage.Root.AddStream("PowerPoint Document", []);
        CfbEntrySpec vba = withStorage.Root.AddStorage("Macros").AddStorage("VBA");
        vba.AddStream("_VBA_PROJECT", [1]);

        ScanResult result = Scanner.Scan(new MemoryStream(withStorage.Build()));

        AssertHasTags(result.Tags, "macro:vba", "macros", "cfb:/Macros/VBA/_VBA_PROJECT");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    [DataRow(4, 4, "agile")]
    [DataRow(3, 3, "extensible")]
    [DataRow(4, 2, "standard")]
    [DataRow(9, 9, "unknown")]
    public void Scan_EncryptedOoxmlPackage_IsEncryptedAndNamesTheScheme(int major, int minor, string scheme)
    {
        CfbBuilder builder = new(CfbVersion.V4);
        byte[] info = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(info, (ushort)major);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), (ushort)minor);
        builder.Root.AddStream("EncryptionInfo", info);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);

        ScanResult result = Scanner.Scan(new MemoryStream(builder.Build()));

        Assert.AreEqual("ooxml", result.Format);
        AssertTags(
            result,
            "cfb:/EncryptedPackage",
            "cfb:/EncryptionInfo",
            "container:cfb",
            "encrypted",
            "encrypted:ooxml",
            "encryption:ooxml-" + scheme,
            "format:ooxml");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_UnrecognizedInput_IsUnknownWithoutThrowing()
    {
        AssertTags(Scanner.Scan(new MemoryStream([])), "container:empty", "format:unknown");
        AssertTags(Scanner.Scan(new MemoryStream(Utf8("plain text, not a presentation"))), "container:unrecognized", "format:unknown");
        AssertTags(Scanner.Scan(new MemoryStream(new ZipBuilder().Add("readme.txt", [65]).Build())), "container:zip", "format:unknown");
        AssertTags(Scanner.Scan(new MemoryStream(Utf8("<html/>"))), "container:xml", "el:-:html", "format:unknown");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_RunTwice_GivesIdenticalTags()
    {
        byte[][] files = [Pptx(Transitional()), SmallPpt(), SmallOdp()];
        foreach (byte[] file in files)
        {
            ScanResult first = Scanner.Scan(new MemoryStream(file));
            ScanResult second = Scanner.Scan(new MemoryStream(file));

            CollectionAssert.AreEqual(first.Tags.ToList(), second.Tags.ToList());
            Assert.AreEqual(first.Format, second.Format);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    [Requirement("NFR-TST-007")]
    public void Scan_CultureDoesNotChangeTheTags()
    {
        TestGlobalization.RequireCultureData();
        byte[] file = Pptx(Transitional());
        IReadOnlyList<string> expected = Scanner.Scan(new MemoryStream(file)).Tags;
        System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "tr-TR", "de-DE", "ja-JP" })
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);
                CollectionAssert.AreEqual(expected.ToList(), Scanner.Scan(new MemoryStream(file)).Tags.ToList(), name);
            }
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_EveryTagIsSortedUniqueAndValidForTheManifestSchema()
    {
        byte[][] files = [Pptx(Transitional()), SmallPpt(), SmallOdp(), Utf8("<a/>")];
        foreach (byte[] file in files)
        {
            IReadOnlyList<string> tags = Scanner.Scan(new MemoryStream(file)).Tags;

            CollectionAssert.AreEqual(tags.Distinct(StringComparer.Ordinal).OrderBy(t => t, StringComparer.Ordinal).ToList(), tags.ToList());
            foreach (string tag in tags)
            {
                Assert.IsTrue(Regex.IsMatch(tag, @"^[^\s()]+$") && tag.Length <= 300, tag);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void TagEncode_EscapesWhitespaceParenthesesControlCharactersAndPercent()
    {
        Assert.AreEqual("plain-text", TagSet.Encode("plain-text"));
        Assert.AreEqual("a%20b%28c%29%25%0A", TagSet.Encode("a b(c)%\n"));
        Assert.AreEqual("\u00E4%E2%80%83x", TagSet.Encode("\u00E4\u2003x"));
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_LongTag_IsCutAtTheSchemaLimit()
    {
        string longType = "application/" + new string('x', 400);
        byte[] file = new ZipBuilder()
            .Add("[Content_Types].xml", Utf8($"""<Types xmlns="{PkgTypes}"><Default Extension="bin" ContentType="{longType}"/></Types>"""))
            .Add("a.bin", [1])
            .Build();

        IReadOnlyList<string> tags = Scanner.Scan(new MemoryStream(file)).Tags;

        Assert.IsTrue(tags.Any(t => t.StartsWith("ct:application/xxx", StringComparison.Ordinal) && t.Length == 300));
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_XmlPartOverTheSizeLimit_StopsReadingAndTagsTheLimit()
    {
        byte[] file = Pptx(Transitional(), padSlide: new string('x', 5000));
        ScanLimits limits = new() { MaxPartBytes = 2000 };

        ScanResult result = Scanner.Scan(new MemoryStream(file), limits);

        CollectionAssert.Contains(result.Tags.ToList(), "scan:limit:part-bytes");
        CollectionAssert.Contains(result.Tags.ToList(), "el:p:presentation", "the other parts are still scanned");
        Assert.AreEqual("pptx", result.Format);
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_TotalDecompressedBytesOverTheLimit_TagsTheLimit()
    {
        ScanLimits limits = new() { MaxTotalBytes = 300 };

        ScanResult result = Scanner.Scan(new MemoryStream(Pptx(Transitional())), limits);

        CollectionAssert.Contains(result.Tags.ToList(), "scan:limit:total-bytes");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_DeeplyNestedXml_TagsTheDepthLimit()
    {
        string deep = $"<p:sld xmlns:p=\"{PresentationNs}\">" + string.Concat(Enumerable.Repeat("<p:grpSp>", 300)) + string.Concat(Enumerable.Repeat("</p:grpSp>", 300)) + "</p:sld>";
        byte[] file = Pptx(Transitional(), slide: deep);

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        CollectionAssert.Contains(result.Tags.ToList(), "scan:limit:xml-depth");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_PartWithDoctype_IsNotExpandedAndTagsAnXmlError()
    {
        string slide = "<!DOCTYPE p:sld [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]>" + $"<p:sld xmlns:p=\"{PresentationNs}\">&b;</p:sld>";
        byte[] file = Pptx(Transitional(), slide: slide);

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        CollectionAssert.Contains(result.Tags.ToList(), "scan:xml-error");
        CollectionAssert.DoesNotContain(result.Tags.ToList(), "el:p:sld");
        Assert.AreEqual("pptx", result.Format);
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_MoreZipEntriesThanTheLimit_TagsTheLimit()
    {
        ZipBuilder builder = new();
        for (int i = 0; i < 20; i++)
        {
            builder.Add($"f{i}.bin", [1]);
        }

        ScanResult result = Scanner.Scan(new MemoryStream(builder.Build()), new ScanLimits { MaxEntries = 5 });

        CollectionAssert.Contains(result.Tags.ToList(), "scan:limit:entries");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_MalformedXmlPart_TagsAnErrorAndKeepsTheOtherTags()
    {
        byte[] file = Pptx(Transitional(), slide: $"<p:sld xmlns:p=\"{PresentationNs}\"><p:cSld></p:sld>");

        ScanResult result = Scanner.Scan(new MemoryStream(file));

        CollectionAssert.Contains(result.Tags.ToList(), "scan:xml-error");
        CollectionAssert.Contains(result.Tags.ToList(), "el:p:presentation");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_CompoundFileWithAFatLoop_IsACfbErrorNotAHang()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        CfbLayout layout = builder.BuildLayout();
        uint start = layout.GetStartSector(builder.Root.Children[0]);
        builder.FatOverrides[start] = start;

        ScanResult result = Scanner.Scan(new MemoryStream(builder.Build()));

        CollectionAssert.Contains(result.Tags.ToList(), "scan:cfb-error");
        CollectionAssert.Contains(result.Tags.ToList(), "container:cfb");
        Assert.AreEqual("ppt", result.Format);
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_CompoundFileWithADirectoryLoop_StopsAndKeepsTheEntriesFound()
    {
        CfbBuilder builder = new();
        CfbEntrySpec first = builder.Root.AddStream("A", [1]);
        CfbEntrySpec second = builder.Root.AddStream("B", [2]);
        first.RightSibling = (uint)builder.GetDirectoryId(second);
        second.RightSibling = (uint)builder.GetDirectoryId(first);
        second.LeftSibling = 0;

        ScanResult result = Scanner.Scan(new MemoryStream(builder.Build()));

        AssertHasTags(result.Tags, "cfb:/A", "cfb:/B", "container:cfb");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_CompoundFileWithBadHeaderValues_IsACfbError()
    {
        CfbBuilder builder = new() { ByteOrder = 0x1234 };
        builder.Root.AddStream("PowerPoint Document", [1]);

        AssertTags(Scanner.Scan(new MemoryStream(builder.Build())), "container:cfb", "format:unknown", "scan:cfb-error");
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_HugeStreamSize_IsRejectedBeforeAllocating()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", new byte[5000]).Size = 0x7FFFFFFFFFFF;

        ScanResult result = Scanner.Scan(new MemoryStream(builder.Build()));

        CollectionAssert.Contains(result.Tags.ToList(), "scan:limit:stream-bytes");
        Assert.AreEqual("ppt", result.Format);
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_EveryPrefixOfEachKindOfFile_NeverThrows()
    {
        byte[][] files = [Pptx(Transitional()), SmallPpt(), SmallOdp(), Utf8($"<office:document xmlns:office=\"{OfficeNs}\"><office:body/></office:document>")];
        foreach (byte[] file in files)
        {
            int step = Math.Max(1, file.Length / 300);
            for (int length = 0; length <= file.Length; length += step)
            {
                ScanResult result = Scanner.Scan(new MemoryStream(file, 0, length));

                Assert.IsTrue(result.Tags.Contains("format:" + result.Format), $"length {length}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_RandomMutationsOfEachKindOfFile_NeverThrow()
    {
        Random random = new(12345);
        byte[][] files = [Pptx(Transitional()), SmallPpt(), SmallOdp()];
        foreach (byte[] original in files)
        {
            for (int round = 0; round < 200; round++)
            {
                byte[] file = (byte[])original.Clone();
                for (int k = 0; k < 1 + (round % 6); k++)
                {
                    file[random.Next(file.Length)] = (byte)random.Next(256);
                }

                ScanResult result = Scanner.Scan(new MemoryStream(file));

                Assert.IsTrue(result.Tags.Contains("format:" + result.Format));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-044")]
    public void Scan_NonSeekableStream_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => Scanner.Scan(TestStreams.NonSeekable(new MemoryStream([1, 2, 3]))));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Command_Scan_PrintsTheTagsOfAFileAndOfEveryFileInADirectory()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllBytes("decks/a.pptx", Pptx(Transitional()));
        directory.WriteAllBytes("decks/sub/b.fodp", Utf8($"<office:document xmlns:office=\"{OfficeNs}\" office:mimetype=\"{OdfPresentation}\" office:version=\"1.3\"/>"));
        directory.WriteAllBytes("decks/Aspose.Slides/never.pptx", Pptx(Transitional()));
        directory.WriteAllBytes("decks/.git/ignored.txt", [1]);

        (int fileCode, string fileOutput, _) = Run(directory.Path, "scan", directory.GetPath("decks", "a.pptx"));
        (int dirCode, string dirOutput, _) = Run(directory.Path, "scan", "decks");

        Assert.AreEqual(Cli.Success, fileCode, fileOutput);
        Assert.StartsWith(directory.GetPath("decks", "a.pptx").Replace('\\', '/') + "\n  conformance:ooxml-transitional\n", fileOutput);
        Assert.EndsWith("corpus scan: 1 files, 0 errors.\n", fileOutput);
        Assert.AreEqual(Cli.Success, dirCode, dirOutput);
        Assert.StartsWith("a.pptx\n", dirOutput);
        Assert.Contains("\nsub/b.fodp\n  conformance:odf-1.3\n", dirOutput);
        Assert.Contains("  format:fodp\n", dirOutput);
        Assert.DoesNotContain("Aspose", dirOutput);
        Assert.DoesNotContain("ignored", dirOutput);
        Assert.EndsWith("corpus scan: 2 files, 0 errors.\n", dirOutput);
        Assert.AreEqual(dirOutput, Run(directory.Path, "scan", "decks").Output, "running twice gives identical output");
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Command_Scan_MissingTarget_IsAUsageError()
    {
        using TestTempDirectory directory = new();

        (int code, string output, string error) = Run(directory.Path, "scan", "nothing-here.pptx");

        Assert.AreEqual(Cli.UsageError, code);
        Assert.AreEqual(string.Empty, output);
        Assert.Contains("scan target not found: 'nothing-here.pptx'", error);
    }

    private static (int ExitCode, string Output, string Error) Run(string currentDirectory, params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        int code = Cli.Run(args, output, error, currentDirectory);
        return (code, output.ToString(), error.ToString());
    }

    private static void AssertTags(ScanResult result, params string[] expected)
    {
        string[] sorted = [.. expected.OrderBy(t => t, StringComparer.Ordinal)];
        string[] actual = [.. result.Tags];
        if (!sorted.SequenceEqual(actual, StringComparer.Ordinal))
        {
            string missing = string.Join(Environment.NewLine, sorted.Except(actual, StringComparer.Ordinal));
            string extra = string.Join(Environment.NewLine, actual.Except(sorted, StringComparer.Ordinal));
            Assert.Fail($"The tags differ.{Environment.NewLine}Missing:{Environment.NewLine}{missing}{Environment.NewLine}Unexpected:{Environment.NewLine}{extra}");
        }
    }

    private static void AssertHasTags(IEnumerable<string> actual, params string[] expected)
    {
        string[] missing = [.. expected.Except(actual, StringComparer.Ordinal)];
        Assert.IsEmpty(missing, "Missing tags: " + string.Join(" ", missing));
    }

    private static byte[] Utf8(string text)
    {
        return new UTF8Encoding(false).GetBytes(text);
    }

    /// <summary>The presentation part and the slide of the fixture, as Transitional XML.</summary>
    private static string Transitional()
    {
        return $"""<p:presentation xmlns:p="{PresentationNs}" xmlns:r="{RelNs}"><p:sldIdLst><p:sldId id="256" r:id="rId1"/></p:sldIdLst></p:presentation>""";
    }

    private static byte[] Pptx(string presentation, string? slide = null, string? padSlide = null)
    {
        string presentationNs = presentation.Contains("purl.oclc.org", StringComparison.Ordinal) ? "http://purl.oclc.org/ooxml/presentationml/main" : PresentationNs;
        string drawingNs = presentation.Contains("purl.oclc.org", StringComparison.Ordinal) ? "http://purl.oclc.org/ooxml/drawingml/main" : DrawingNs;
        string relNs = presentation.Contains("purl.oclc.org", StringComparison.Ordinal) ? "http://purl.oclc.org/ooxml/officeDocument/relationships" : RelNs;
        slide ??= $"""<p:sld xmlns:p="{presentationNs}" xmlns:a="{drawingNs}"><p:cSld><p:spTree><p:sp><p:txBody><a:bodyPr/><a:p><a:r><a:t>x{padSlide}</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>""";
        return new ZipBuilder()
            .Add("[Content_Types].xml", Utf8($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{PkgTypes}"><Default Extension="rels" ContentType="{RelationshipsContentType}"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/ppt/presentation.xml" ContentType="{PptxMain}"/><Override PartName="/ppt/slides/slide1.xml" ContentType="{SlideType}"/></Types>"""))
            .Add("_rels/.rels", Utf8($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{relNs}/officeDocument" Target="ppt/presentation.xml"/></Relationships>"""))
            .Add("ppt/presentation.xml", Utf8(presentation))
            .Add("ppt/_rels/presentation.xml.rels", Utf8($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{relNs}/slide" Target="slides/slide1.xml"/><Relationship Id="rId2" Type="{relNs}/hyperlink" Target="http://example.com/" TargetMode="External"/></Relationships>"""))
            .Add("ppt/slides/slide1.xml", Utf8(slide))
            .Build();
    }

    private static string FormatOfMain(string mainContentType)
    {
        byte[] file = new ZipBuilder()
            .Add("[Content_Types].xml", Utf8($"""<Types xmlns="{PkgTypes}"><Default Extension="rels" ContentType="{RelationshipsContentType}"/><Override PartName="/main.xml" ContentType="{mainContentType}"/></Types>"""))
            .Add("_rels/.rels", Utf8($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{RelNs}/officeDocument" Target="/main.xml"/></Relationships>"""))
            .Add("main.xml", Utf8("<x/>"))
            .Build();
        return Scanner.Scan(new MemoryStream(file)).Format;
    }

    private static byte[] SmallPpt()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", Record(0xF, 0x03E8, Record(0xF, 0x03FF, Record(0, 0x0400, UInt32s(1, 1, 2)))));
        builder.Root.AddStream("Current User", [.. Record(0, 0x0FF6, UInt32s(0x14, 0xE391C05F)), 0, 0, 0, 0]);
        builder.Root.AddStorage("Pictures").AddStream("Data", new byte[5000]);
        return builder.Build();
    }

    private static byte[] SmallOdp()
    {
        return new ZipBuilder()
            .Add("mimetype", Utf8(OdfPresentation))
            .Add("META-INF/manifest.xml", Utf8($"""<manifest:manifest xmlns:manifest="{ManifestNs}" manifest:version="1.3"><manifest:file-entry manifest:full-path="/" manifest:media-type="{OdfPresentation}"/></manifest:manifest>"""))
            .Add("content.xml", Utf8($"""<office:document-content xmlns:office="{OfficeNs}" office:version="1.3"/>"""))
            .Build();
    }

    private static byte[] Record(ushort versionInstance, ushort type, byte[] payload)
    {
        byte[] record = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(record, versionInstance);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(record, 8);
        return record;
    }

    private static byte[] UInt32s(params uint[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), values[i]);
        }

        return bytes;
    }
}
