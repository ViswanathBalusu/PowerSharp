// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using CfbBuilder = PowerSharp.Testing.Builders.CfbBuilder;
using CfbVersion = PowerSharp.Testing.Builders.CfbVersion;
using FlatOpcBuilder = PowerSharp.Testing.Builders.FlatOpcBuilder;
using OdfBuilder = PowerSharp.Testing.Builders.OdfBuilder;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;
using ZipBuilder = PowerSharp.Testing.Builders.ZipBuilder;
using ZipEntryLayout = PowerSharp.Testing.Builders.ZipEntryLayout;
using ZipEntrySpec = PowerSharp.Testing.Builders.ZipEntrySpec;
using ZipLayout = PowerSharp.Testing.Builders.ZipLayout;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The package inspector (T06.10.01, FR-PKG-460, FR-PKG-461): the format, the conformance class, the parts with sizes and methods, the external
/// relationships, the signature structure, the Zip64 and recovery flags and the diagnostics of ZIP archives, flat OPC documents and compound
/// files, and the proof that no part content is read: a recording source shows which byte ranges of a ZIP archive were touched. Packages are built
/// byte by byte with the independent builders; every expected value is written out in the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-460")]
[Requirement("FR-PKG-461")]
public sealed class PackageInspectorTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string StrictOfficeDocumentType = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";
    private const string CorePropertiesType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string OriginType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string OriginContentType = "application/vnd.openxmlformats-package.digital-signature-origin";
    private const string SignatureContentType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";
    private const string CoreXml = "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>";

    private static readonly string[] s_odfItems = ["mimetype", "content.xml", "META-INF/manifest.xml"];

    // A PNG signature and the start of an IHDR chunk.
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- ZIP: what is reported ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_Zip_ReportsFormatConformancePartsSizesAndMethods()
    {
        ZipLayout layout = Deck(deflateSlide: true).BuildLayout();

        PackageInfo info = Inspect(layout.ToArray());

        Assert.AreEqual(DetectedFormat.Pptx, info.Format);
        Assert.AreEqual(ContainerKind.Zip, info.Container);
        Assert.AreEqual(DetectionConfidence.Certain, info.Confidence);
        Assert.IsFalse(info.IsEncrypted);
        Assert.AreEqual(PackageFormat.Zip, info.OpcFormat);
        Assert.AreEqual(ConformanceClass.Transitional, info.Conformance);
        Assert.AreEqual(PresentationContentType, info.MainPartContentType);
        Assert.AreEqual(
            "/ppt/presentation.xml|/ppt/slides/slide1.xml|/ppt/media/image1.png|/docProps/core.xml",
            string.Join("|", info.Parts.Select(static p => p.Name)));
        Assert.AreEqual(
            PresentationContentType + "|" + SlideContentType + "|image/png|" + CoreContentType,
            string.Join("|", info.Parts.Select(static p => p.ContentType)));

        // Entry 0 is [Content_Types].xml, 1 is /_rels/.rels, 2 the presentation, 3 its relationships, 4 the slide, 5 its relationships, 6 the image, 7 the core part.
        long presentation = Encoding.UTF8.GetByteCount(PresentationXml);
        long slide = Encoding.UTF8.GetByteCount(SlideXml);
        long core = Encoding.UTF8.GetByteCount(CoreXml);
        Assert.AreEqual(new PackagePartInfo("/ppt/presentation.xml", PresentationContentType, presentation, presentation, PackageCompressionMethod.None), info.Parts[0]);
        Assert.AreEqual(new PackagePartInfo("/ppt/slides/slide1.xml", SlideContentType, layout.Entries[4].DataLength, slide, PackageCompressionMethod.Deflate), info.Parts[1]);
        Assert.AreEqual(new PackagePartInfo("/ppt/media/image1.png", "image/png", s_png.Length, s_png.Length, PackageCompressionMethod.None), info.Parts[2]);
        Assert.AreEqual(new PackagePartInfo("/docProps/core.xml", CoreContentType, core, core, PackageCompressionMethod.None), info.Parts[3]);
        Assert.AreEqual(presentation + slide + s_png.Length + core, info.UncompressedBytes);
        Assert.IsEmpty(info.ExternalRelationships);
        Assert.IsFalse(info.HasSignatures);
        Assert.IsFalse(info.UsesZip64);
        Assert.IsFalse(info.WasRecovered);
        Assert.IsEmpty(info.Diagnostics);
    }

    [TestMethod]
    public void Inspect_Zip_ReadsNoPartContent()
    {
        // The archive comment is as long as it can be, so the search for the end record reads only the comment and the record; any other read
        // that overlaps the data of an entry is a read of content.
        ZipLayout layout = Deck().BuildLayout();
        using var source = new RecordingStream(layout.ToArray());

        PackageInfo info = PackageInspector.Inspect(source);

        Assert.AreEqual(4, info.Parts.Count);
        Assert.IsFalse(source.Overlaps(layout.Entries[2]), "The presentation part was read.");
        Assert.IsFalse(source.Overlaps(layout.Entries[4]), "The slide part was read.");
        Assert.IsFalse(source.Overlaps(layout.Entries[6]), "The image part was read.");
        Assert.IsFalse(source.Overlaps(layout.Entries[7]), "The core properties part was read.");
        Assert.IsTrue(source.Overlaps(layout.Entries[3]), "The relationships of the presentation are read for the external relationships.");
        Assert.IsTrue(source.Overlaps(layout.Entries[5]), "The relationships of the slide are read for the external relationships.");
    }

    [TestMethod]
    public void Inspect_Zip_RestoresThePositionAndLeavesTheStreamOpen()
    {
        using var stream = new MemoryStream(Deck().Build());
        stream.Position = 11;

        PackageInfo info = PackageInspector.Inspect(stream);

        Assert.AreEqual(4, info.Parts.Count);
        Assert.AreEqual(11, stream.Position);
        Assert.IsTrue(stream.CanRead);
    }

    [TestMethod]
    public void Inspect_Zip_ListsExternalRelationshipsOfThePackageAndOfTheParts()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(HyperlinkType, "https://example.org/package", OpcTargetMode.External, "rIdPackageLink");
        builder.AddPart(new BuilderPart("/ppt/slides/slide2.xml", SlideContentType, SlideXml).AddRelationship(HyperlinkType, "https://example.org/slide2", OpcTargetMode.External, "rIdLink").AddRelationship(ImageType, "../media/image1.png"));

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(
            "(package)|rIdPackageLink|" + HyperlinkType + "|https://example.org/package;/ppt/slides/slide2.xml|rIdLink|" + HyperlinkType + "|https://example.org/slide2",
            string.Join(";", info.ExternalRelationships.Select(static r => (r.SourcePart ?? "(package)") + "|" + r.Id + "|" + r.Type + "|" + r.TargetUri)));
        Assert.AreEqual(5, info.Parts.Count);
    }

    [TestMethod]
    public void Inspect_Zip_StrictRelationshipTypeIsStrict()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(StrictOfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<p:presentation xmlns:p=\"http://purl.oclc.org/ooxml/presentationml/main\"/>");

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(ConformanceClass.Strict, info.Conformance);
        Assert.AreEqual(DetectedFormat.Pptx, info.Format);
    }

    [TestMethod]
    public void Inspect_Zip_MainPartOfAnotherTypeGivesItsFormat()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "word/document.xml");
        builder.AddPart("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>");

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(DetectedFormat.Docx, info.Format);
        Assert.AreEqual(PackageFormat.Zip, info.OpcFormat);
    }

    // ---- ZIP: signatures, Zip64, recovery ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_Zip_SignatureOriginAndSignaturePartsMeanSigned_WithoutReadingThem()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        builder.AddPart(new BuilderPart("/_xmlsignatures/origin.sigs", OriginContentType, [0x01, 0x02, 0x03]).AddRelationship(SignatureType, "sig1.xml"));
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureContentType, "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>");
        ZipLayout layout = builder.BuildLayout();
        using var source = new RecordingStream(layout.ToArray());

        PackageInfo info = PackageInspector.Inspect(source);

        Assert.IsTrue(info.HasSignatures);
        Assert.AreEqual(6, info.Parts.Count);
        const int OriginEntry = 8;
        const int SignatureEntry = 10;
        Assert.IsFalse(source.Overlaps(layout.Entries[OriginEntry]), "The origin part was read.");
        Assert.IsFalse(source.Overlaps(layout.Entries[SignatureEntry]), "The signature part was read.");
    }

    [TestMethod]
    public void Inspect_Zip_OriginWithoutASignatureIsNotSigned()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        builder.AddPart("/_xmlsignatures/origin.sigs", OriginContentType, [0x01]);

        Assert.IsFalse(Inspect(builder.Build()).HasSignatures);
    }

    [TestMethod]
    public void Inspect_Zip_SignatureRelationshipToAMissingPartIsNotSigned()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        builder.AddPart(new BuilderPart("/_xmlsignatures/origin.sigs", OriginContentType, [0x01]).AddRelationship(SignatureType, "missing.xml"));

        Assert.IsFalse(Inspect(builder.Build()).HasSignatures);
    }

    [TestMethod]
    public void Inspect_Zip_Zip64EndRecordsAreReported()
    {
        OpcBuilder builder = Deck();
        builder.ConfigureZip = static zip => zip.Zip64EndOfCentralDirectory = true;

        PackageInfo info = Inspect(builder.Build());

        Assert.IsTrue(info.UsesZip64);
        Assert.AreEqual(4, info.Parts.Count);
        Assert.IsFalse(info.WasRecovered);
    }

    [TestMethod]
    public void Inspect_Zip_DamagedCentralDirectoryIsRecoveredAndReported()
    {
        OpcBuilder builder = Deck();
        builder.ConfigureZip = static zip => zip.OmitEndOfCentralDirectory = true;

        PackageInfo info = Inspect(builder.Build());

        Assert.IsTrue(info.WasRecovered);
        Assert.AreEqual(DetectedFormat.Pptx, info.Format);
        Assert.AreEqual(4, info.Parts.Count);
        Assert.IsTrue(info.Diagnostics.Any(static d => d.Code.Value == "PS0615"), string.Join(", ", info.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Inspect_Zip_DamagedCentralDirectoryWithRecoveryOffFails()
    {
        OpcBuilder builder = Deck();
        builder.ConfigureZip = static zip => zip.OmitEndOfCentralDirectory = true;
        PackageInspectOptions options = new() { Recovery = ZipRecoveryMode.Off };

        Assert.ThrowsExactly<CorruptDocumentException>(() => Inspect(builder.Build(), options));
    }

    [TestMethod]
    public void Inspect_Zip_DuplicateAndInvalidNamesAreReportedAsDiagnostics()
    {
        OpcBuilder builder = Deck();
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml) { DuplicatePart = true });

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(1, info.Parts.Count(static p => p.Name == "/ppt/slides/slide1.xml"));
        Assert.IsTrue(info.Diagnostics.Any(static d => d.Code.Value == "PS0612"), string.Join(", ", info.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Inspect_Zip_DeliversDiagnosticsToTheCallersSinkToo()
    {
        OpcBuilder builder = Deck();
        builder.ConfigureZip = static zip => zip.OmitEndOfCentralDirectory = true;
        var sink = new CollectingDiagnosticsSink();
        PackageInspectOptions options = new() { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        PackageInfo info = Inspect(builder.Build(), options);

        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0615"));
        Assert.IsTrue(info.Diagnostics.Any(static d => d.Code.Value == "PS0615"));
    }

    // ---- ZIP that is not an OPC package -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_OpenDocumentArchive_ListsItsItemsWithoutOpcFields()
    {
        var builder = new OdfBuilder { MediaType = OdfBuilder.PresentationMediaType };
        builder.AddFile("content.xml", "text/xml", "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>");
        byte[] bytes = builder.Build();

        PackageInfo info = Inspect(bytes);

        Assert.AreEqual(DetectedFormat.Odp, info.Format);
        Assert.AreEqual(ContainerKind.Zip, info.Container);
        Assert.IsNull(info.OpcFormat);
        Assert.IsNull(info.Conformance);
        Assert.IsNull(info.MainPartContentType);
        Assert.IsFalse(info.HasSignatures);
        string[] names = [.. info.Parts.Select(static p => p.Name)];
        CollectionAssert.IsSubsetOf(s_odfItems, names);
        Assert.IsTrue(info.Parts.All(static p => p.ContentType is null));
        PackagePartInfo mimetype = info.Parts.Single(static p => p.Name == "mimetype");
        Assert.AreEqual(Encoding.ASCII.GetByteCount(OdfBuilder.PresentationMediaType), mimetype.UncompressedSize);
        Assert.AreEqual(PackageCompressionMethod.None, mimetype.Method);
    }

    [TestMethod]
    public void Inspect_PlainZipArchive_IsOtherZipWithItsItems()
    {
        var builder = new ZipBuilder();
        builder.Add("readme.txt", Encoding.ASCII.GetBytes("hello"));
        builder.Add("data/more.bin", [1, 2, 3, 4, 5, 6, 7]);

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherZip, info.Format);
        Assert.AreEqual(ContainerKind.Zip, info.Container);
        Assert.IsNull(info.OpcFormat);
        Assert.AreEqual("readme.txt|data/more.bin", string.Join("|", info.Parts.Select(static p => p.Name)));
        Assert.AreEqual(12, info.UncompressedBytes);
    }

    // ---- compound files --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_EncryptedOoxmlCompoundFile_ListsItsStreams()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(4, 4));
        builder.Root.AddStream("EncryptedPackage", new byte[9000]);

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(DetectedFormat.EncryptedOoxml, info.Format);
        Assert.AreEqual(ContainerKind.Cfb, info.Container);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsNull(info.OpcFormat);
        Assert.IsNull(info.Conformance);
        Assert.IsFalse(info.UsesZip64);
        Assert.AreEqual(
            "/EncryptedPackage:9000:None|/EncryptionInfo:64:None",
            string.Join("|", info.Parts.OrderBy(static p => p.Name, StringComparer.Ordinal).Select(static p => p.Name + ":" + p.UncompressedSize + ":" + p.Method)));
        Assert.IsTrue(info.Parts.All(static p => p.CompressedSize == p.UncompressedSize && p.ContentType is null));
        Assert.AreEqual(9064, info.UncompressedBytes);
    }

    [TestMethod]
    public void Inspect_CompoundFileWithStorages_ListsStreamsWithTheirPaths()
    {
        var builder = new CfbBuilder(CfbVersion.V4);
        builder.Root.AddStream("PowerPoint Document", new byte[5000]);
        Testing.Builders.CfbEntrySpec pool = builder.Root.AddStorage("ObjectPool");
        Testing.Builders.CfbEntrySpec inner = pool.AddStorage("_1234");
        inner.AddStream("Ole", new byte[20]);
        pool.AddStream("Index", new byte[7]);

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(ContainerKind.Cfb, info.Container);
        Assert.AreEqual(
            "/ObjectPool/Index:7|/ObjectPool/_1234/Ole:20|/PowerPoint Document:5000",
            string.Join("|", info.Parts.OrderBy(static p => p.Name, StringComparer.Ordinal).Select(static p => p.Name + ":" + p.UncompressedSize)));
    }

    // ---- flat OPC --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_FlatOpc_ReportsPartsSizesExternalRelationshipsAndConformance()
    {
        // Text without empty elements, so that the compact serialization equals the literal text; the é is two bytes in UTF-8.
        const string Text = "<a:t xmlns:a=\"urn:test\">héllo</a:t>";
        byte[] blob = new byte[200];
        for (int i = 0; i < blob.Length; i++)
        {
            blob[i] = (byte)(i * 7);
        }

        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPackageRelationship(HyperlinkType, "https://example.org/", OpcTargetMode.External, "rIdOut");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", PresentationContentType, Text).AddRelationship(SlideType, "slides/slide1.xml").AddRelationship(HyperlinkType, "https://example.org/deck", OpcTargetMode.External, "rIdDeck"));
        builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, Text);
        builder.AddPart(new BuilderPart("/ppt/media/image1.bin", "application/octet-stream", blob) { Registration = OpcContentTypeRegistration.Default });

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, info.Format);
        Assert.AreEqual(ContainerKind.Xml, info.Container);
        Assert.AreEqual(PackageFormat.FlatOpc, info.OpcFormat);
        Assert.AreEqual(ConformanceClass.Transitional, info.Conformance);
        Assert.AreEqual(PresentationContentType, info.MainPartContentType);
        Assert.IsFalse(info.UsesZip64);
        Assert.IsFalse(info.WasRecovered);
        Assert.IsFalse(info.HasSignatures);

        // The model of a flat OPC package stores an xml part as a standalone document: the XML declaration and a line break (FR-PKG-383), then the
        // element, which is the literal text here because it has no empty element and no namespace declaration beyond its own.
        long textSize = Encoding.UTF8.GetByteCount("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" + Text);
        Assert.AreEqual(
            new PackagePartInfo("/ppt/presentation.xml", PresentationContentType, textSize, textSize, PackageCompressionMethod.None),
            info.Parts.Single(static p => p.Name == "/ppt/presentation.xml"));
        Assert.AreEqual(
            new PackagePartInfo("/ppt/slides/slide1.xml", SlideContentType, textSize, textSize, PackageCompressionMethod.None),
            info.Parts.Single(static p => p.Name == "/ppt/slides/slide1.xml"));
        Assert.AreEqual(
            new PackagePartInfo("/ppt/media/image1.bin", "application/octet-stream", 200, 200, PackageCompressionMethod.None),
            info.Parts.Single(static p => p.Name == "/ppt/media/image1.bin"));
        Assert.AreEqual(3, info.Parts.Count, "Relationships parts are not listed.");
        Assert.AreEqual(
            "(package)|rIdOut|https://example.org/;/ppt/presentation.xml|rIdDeck|https://example.org/deck",
            string.Join(";", info.ExternalRelationships.Select(static r => (r.SourcePart ?? "(package)") + "|" + r.Id + "|" + r.TargetUri)));
    }

    [TestMethod]
    public void Inspect_FlatOpc_BinaryPartSizesAreTheDecodedSizes()
    {
        // 0, 1, 2 and 3 bytes of base64 padding cases: 3 bytes need no padding, 4 bytes need two characters, 5 bytes one.
        foreach (int length in new[] { 0, 1, 2, 3, 4, 5, 57, 58, 59 })
        {
            var builder = new FlatOpcBuilder();
            builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
            builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<a:t xmlns:a=\"urn:test\">x</a:t>");
            builder.AddPart(new BuilderPart("/ppt/media/blob.bin", "application/octet-stream", new byte[length]) { Registration = OpcContentTypeRegistration.Default });

            PackageInfo info = Inspect(builder.Build());

            PackagePartInfo blob = info.Parts.Single(static p => p.Name == "/ppt/media/blob.bin");
            Assert.AreEqual(length, blob.UncompressedSize, "A part of " + length + " bytes.");
        }
    }

    [TestMethod]
    public void Inspect_FlatOpc_SignatureStructureIsRecognized()
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<a:t xmlns:a=\"urn:test\">x</a:t>");
        builder.AddPart(new BuilderPart("/_xmlsignatures/origin.sigs", OriginContentType, [1, 2, 3]).AddRelationship(SignatureType, "sig1.xml"));
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureContentType, "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>");

        PackageInfo info = Inspect(builder.Build());

        Assert.IsTrue(info.HasSignatures);
        Assert.AreEqual(3, info.Parts.Count, "The presentation, the origin part and the signature part; relationships parts are not listed.");
    }

    [TestMethod]
    public void Inspect_FlatOpc_DuplicatePartsKeepTheFirstAndReport()
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", PresentationContentType, "<a:t xmlns:a=\"urn:test\">x</a:t>") { DuplicatePart = true });

        PackageInfo info = Inspect(builder.Build());

        Assert.AreEqual(1, info.Parts.Count);
        Assert.IsTrue(info.Diagnostics.Any(static d => d.Code.Value == "PS0612"), string.Join(", ", info.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Inspect_FlatOpc_StrictRelationshipTypeIsStrict()
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(StrictOfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<a:t xmlns:a=\"urn:test\">x</a:t>");

        Assert.AreEqual(ConformanceClass.Strict, Inspect(builder.Build()).Conformance);
    }

    [TestMethod]
    public void Inspect_FlatOpcThatEndsInTheMiddle_IsCorrupt()
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<a:t xmlns:a=\"urn:test\">x</a:t>");
        builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, "<a:t xmlns:a=\"urn:test\">y</a:t>");
        byte[] whole = builder.Build();
        string text = Encoding.UTF8.GetString(whole);
        int cut = text.LastIndexOf("<pkg:part", StringComparison.Ordinal);
        byte[] damaged = Encoding.UTF8.GetBytes(text[..(cut + 12)]);

        Assert.ThrowsExactly<CorruptDocumentException>(() => Inspect(damaged));
    }

    // ---- other inputs ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_Pdf_NamesTheFormatWithoutParts()
    {
        PackageInfo info = Inspect(Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"));

        Assert.AreEqual(DetectedFormat.Pdf, info.Format);
        Assert.AreEqual(ContainerKind.Pdf, info.Container);
        Assert.IsNull(info.OpcFormat);
        Assert.IsEmpty(info.Parts);
        Assert.AreEqual(0, info.UncompressedBytes);
    }

    [TestMethod]
    public void Inspect_EmptyAndUnknownInput_AreNotFailures()
    {
        PackageInfo empty = Inspect([]);
        PackageInfo unknown = Inspect(Encoding.ASCII.GetBytes("nothing that a format would own"));

        Assert.AreEqual(DetectedFormat.Unknown, empty.Format);
        Assert.IsEmpty(empty.Parts);
        Assert.AreEqual(DetectedFormat.Unknown, unknown.Format);
        Assert.IsEmpty(unknown.Parts);
    }

    // ---- limits, failures and arguments ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_Zip_TooManyEntriesIsALimitFailure()
    {
        PackageInspectOptions options = new() { Limits = ResourceLimits.Server with { MaxPackageEntries = 3 } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Inspect(Deck().Build(), options));
    }

    [TestMethod]
    public void Inspect_FlatOpc_AboveTheFlatOpcLimitIsALimitFailure()
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<a:t xmlns:a=\"urn:test\">x</a:t>");
        PackageInspectOptions options = new() { Limits = ResourceLimits.Server with { MaxFlatOpcBytes = 200 } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Inspect(builder.Build(), options));
    }

    [TestMethod]
    public void Inspect_CorruptCompoundFile_Throws()
    {
        byte[] bytes = new CfbBuilder().Build();
        bytes[0x30] = 0xFF;
        bytes[0x31] = 0xFF;
        bytes[0x32] = 0xFF;
        bytes[0x33] = 0x7F;

        Assert.ThrowsExactly<CorruptDocumentException>(() => Inspect(bytes));
    }

    [TestMethod]
    public void Inspect_CancelledToken_Throws()
    {
        using var stream = new MemoryStream(Deck().Build());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => PackageInspector.Inspect(stream, null, cancellation.Token));
    }

    [TestMethod]
    public void Inspect_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageInspector.Inspect(null!));
        using var unseekable = new UnseekableStream(Deck().Build());
        Assert.ThrowsExactly<ArgumentException>(() => PackageInspector.Inspect(unseekable));
        using var closed = new MemoryStream([1, 2, 3]);
        closed.Dispose();
        Assert.ThrowsExactly<ArgumentException>(() => PackageInspector.Inspect(closed));
        using var stream = new MemoryStream(Deck().Build());
        Assert.ThrowsExactly<ArgumentException>(() => PackageInspector.Inspect(stream, new PackageInspectOptions { Recovery = (ZipRecoveryMode)99 }));
    }

    [TestMethod]
    public void Options_DefaultsAndValidation()
    {
        PackageInspectOptions options = PackageInspectOptions.Default;

        Assert.AreSame(ResourceLimits.Server, options.Limits);
        Assert.AreEqual(ZipRecoveryMode.OnFailure, options.Recovery);
        Assert.IsNull(options.SourceName);
        options.Validate();
        Assert.ThrowsExactly<ArgumentException>(() => (options with { Limits = null! }).Validate());
        Assert.ThrowsExactly<ArgumentException>(() => (options with { Limits = ResourceLimits.Server with { MaxPackageEntries = 0 } }).Validate());
    }

    [TestMethod]
    public void PackageInfo_UncompressedBytesSaturates()
    {
        var info = new PackageInfo
        {
            Format = DetectedFormat.Unknown,
            Container = ContainerKind.None,
            Parts =
            [
                new PackagePartInfo("a", null, 1, long.MaxValue, PackageCompressionMethod.None),
                new PackagePartInfo("b", null, 1, 5, PackageCompressionMethod.None),
            ],
        };

        Assert.AreEqual(long.MaxValue, info.UncompressedBytes);
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------

    private static PackageInfo Inspect(byte[] bytes, PackageInspectOptions? options = null)
    {
        using var stream = new MemoryStream(bytes);
        return PackageInspector.Inspect(stream, options);
    }

    private static byte[] EncryptionInfo(ushort major, ushort minor)
    {
        byte[] bytes = new byte[64];
        bytes[0] = (byte)(major & 0xFF);
        bytes[1] = (byte)(major >> 8);
        bytes[2] = (byte)(minor & 0xFF);
        bytes[3] = (byte)(minor >> 8);
        return bytes;
    }

    // The archive comment is as long as it can be, so that the backward search for the end record reads nothing but the comment and the record.
    private static OpcBuilder Deck(bool deflateSlide = false)
    {
        var builder = new OpcBuilder { ConfigureZip = static zip => zip.Comment = new byte[ushort.MaxValue] };
        if (deflateSlide)
        {
            builder.ConfigureEntry = static entry =>
            {
                if (Encoding.ASCII.GetString(entry.NameBytes) == "ppt/slides/slide1.xml")
                {
                    entry.Method = ZipEntrySpec.MethodDeflate;
                }
            };
        }

        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPackageRelationship(CorePropertiesType, "docProps/core.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        presentation.AddRelationship(SlideType, "slides/slide1.xml");
        var slide = new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        slide.AddRelationship(ImageType, "../media/image1.png");
        builder.AddPart(presentation);
        builder.AddPart(slide);
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", s_png) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart("/docProps/core.xml", CoreContentType, CoreXml);
        return builder;
    }

    private sealed class UnseekableStream : MemoryStream
    {
        public UnseekableStream(byte[] data)
            : base(data)
        {
        }

        public override bool CanSeek => false;
    }

    /// <summary>A read-only memory stream that records the byte range of every read, so a test can prove which parts of a package were read.</summary>
    private sealed class RecordingStream : MemoryStream
    {
        private readonly Lock _gate = new();
        private readonly List<(long Start, long End)> _reads = [];

        public RecordingStream(byte[] data)
            : base(data, writable: false)
        {
        }

        public bool Overlaps(ZipEntryLayout entry)
        {
            long start = entry.DataOffset;
            long end = start + entry.DataLength;
            lock (_gate)
            {
                return _reads.Any(read => read.Start < end && start < read.End);
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            Record(start, read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            long start = Position;
            int read = base.Read(buffer);
            Record(start, read);
            return read;
        }

        public override int ReadByte()
        {
            long start = Position;
            int value = base.ReadByte();
            Record(start, value < 0 ? 0 : 1);
            return value;
        }

        private void Record(long start, int count)
        {
            if (count <= 0)
            {
                return;
            }

            lock (_gate)
            {
                _reads.Add((start, start + count));
            }
        }
    }
}
