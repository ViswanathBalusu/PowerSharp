// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Packaging.Tests.Detection;

/// <summary>
/// Tests of the ZIP classifier of <see cref="FormatDetector"/> (T06.06.02, FR-PKG-401, FR-PKG-403, FR-PKG-404, FR-PKG-405, FR-PKG-408,
/// FR-PKG-410): OPC packages by the content type of the main part (Transitional and Strict), OpenDocument packages by <c>mimetype</c> or
/// the manifest, Keynote, other archives, the path for inputs that cannot seek, the read budget and damaged archives.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-404")]
[Requirement("FR-PKG-405")]
[Requirement("FR-PKG-408")]
[Requirement("FR-PKG-410")]
[Requirement("FR-PKG-401")]
[Requirement("FR-PKG-403")]
public sealed class ZipClassifierTests
{
    private const string PptxMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string PptmMain = "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml";
    private const string PpsxMain = "application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml";
    private const string PpsmMain = "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml";
    private const string PotxMain = "application/vnd.openxmlformats-officedocument.presentationml.template.main+xml";
    private const string PotmMain = "application/vnd.ms-powerpoint.template.macroEnabled.main+xml";
    private const string DocxMain = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    private const string DocmMain = "application/vnd.ms-word.document.macroEnabled.main+xml";
    private const string DotxMain = "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml";
    private const string XlsxMain = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string XlsmMain = "application/vnd.ms-excel.sheet.macroEnabled.main+xml";
    private const string XltxMain = "application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml";
    private const string PpamMain = "application/vnd.ms-powerpoint.addin.macroEnabled.main+xml";

    private const string TransitionalOfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string StrictOfficeDocument = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";

    private const string OdpType = "application/vnd.oasis.opendocument.presentation";
    private const string OtpType = "application/vnd.oasis.opendocument.presentation-template";
    private const string OdtType = "application/vnd.oasis.opendocument.text";

    // ------------------------------------------------------------------ builders

    private static byte[] Filler(int length, int seed = 1)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 31) + seed) % 251);
        }

        return bytes;
    }

    private static OpcBuilder PackageBuilder(string mainType, string relationshipType = TransitionalOfficeDocument, string mainPart = "/ppt/presentation.xml")
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(relationshipType, mainPart[1..]);
        builder.AddPart(mainPart, mainType, "<root/>");
        return builder;
    }

    private static byte[] Package(string mainType, string relationshipType = TransitionalOfficeDocument, string mainPart = "/ppt/presentation.xml")
    {
        return PackageBuilder(mainType, relationshipType, mainPart).Build();
    }

    private static byte[] Odf(string mediaType, Action<OdfBuilder>? configure = null)
    {
        var builder = new OdfBuilder { MediaType = mediaType };
        builder.AddFile("content.xml", "text/xml", "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>");
        configure?.Invoke(builder);
        return builder.Build();
    }

    private static byte[] ContentTypes(params (string PartName, string ContentType)[] overrides)
    {
        var text = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        text.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
        foreach ((string partName, string contentType) in overrides)
        {
            text.Append("<Override PartName=\"").Append(partName).Append("\" ContentType=\"").Append(contentType).Append("\"/>");
        }

        return Encoding.UTF8.GetBytes(text.Append("</Types>").ToString());
    }

    // ------------------------------------------------------------------ detection helpers

    private static DetectionResult Detect(byte[] bytes, string? fileName = null, OperationScope? scope = null)
    {
        using var stream = new MemoryStream(bytes);
        return FormatDetector.Detect(stream, fileName, scope);
    }

    private static DetectionResult DetectForward(byte[] bytes)
    {
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(bytes));
        return FormatDetector.Detect(stream);
    }

    private static bool HasEvidence(DetectionResult result, string part)
    {
        return result.Evidence.Any(fact => fact.Contains(part, StringComparison.Ordinal));
    }

    private static string Evidence(DetectionResult result)
    {
        return string.Join("; ", result.Evidence);
    }

    // The three paths: a seekable stream (central directory), a span (prefix) and a stream that cannot seek (prefix).
    private static (DetectionResult Seekable, DetectionResult Span, DetectionResult Forward) DetectOnEveryPath(byte[] bytes)
    {
        return (Detect(bytes), FormatDetector.Detect(bytes), DetectForward(bytes));
    }

    private static void AssertFormatOnEveryPath(DetectedFormat expected, byte[] bytes, string? contentType = null)
    {
        (DetectionResult seekable, DetectionResult span, DetectionResult forward) = DetectOnEveryPath(bytes);
        foreach ((string name, DetectionResult result) in new[] { ("seekable", seekable), ("span", span), ("forward", forward) })
        {
            Assert.AreEqual(expected, result.Format, name + ": " + Evidence(result));
            Assert.AreEqual(ContainerKind.Zip, result.Container, name);
            Assert.IsFalse(result.IsEncrypted, name);
            Assert.AreEqual(contentType, result.MainPartContentType, name);
        }
    }

    // ------------------------------------------------------------------ OPC: the main part content type

    [TestMethod]
    [DataRow(PptxMain, DetectedFormat.Pptx)]
    [DataRow(PptmMain, DetectedFormat.Pptm)]
    [DataRow(PpsxMain, DetectedFormat.Ppsx)]
    [DataRow(PpsmMain, DetectedFormat.Ppsm)]
    [DataRow(PotxMain, DetectedFormat.Potx)]
    [DataRow(PotmMain, DetectedFormat.Potm)]
    public void Detect_PresentationPackage_IsClassifiedByTheMainPartContentType(string contentType, DetectedFormat expected)
    {
        byte[] bytes = Package(contentType);

        AssertFormatOnEveryPath(expected, bytes, contentType);
        DetectionResult seekable = Detect(bytes);
        Assert.AreEqual(DetectionConfidence.Certain, seekable.Confidence);
        Assert.IsTrue(HasEvidence(seekable, "Transitional officeDocument"), Evidence(seekable));
        Assert.IsTrue(HasEvidence(seekable, "/ppt/presentation.xml"), Evidence(seekable));
    }

    [TestMethod]
    [DataRow(PptxMain, DetectedFormat.Pptx)]
    [DataRow(PotmMain, DetectedFormat.Potm)]
    public void Detect_PresentationPackageFromTheLocalHeaders_HasHighConfidence(string contentType, DetectedFormat expected)
    {
        byte[] bytes = Package(contentType);

        DetectionResult forward = DetectForward(bytes);

        Assert.AreEqual(expected, forward.Format);
        Assert.AreEqual(DetectionConfidence.High, forward.Confidence);
        Assert.IsTrue(HasEvidence(forward, "[Content_Types].xml"), Evidence(forward));
    }

    [TestMethod]
    [DataRow(DocxMain, DetectedFormat.Docx)]
    [DataRow(DocmMain, DetectedFormat.Docx)]
    [DataRow(DotxMain, DetectedFormat.Docx)]
    [DataRow(XlsxMain, DetectedFormat.Xlsx)]
    [DataRow(XlsmMain, DetectedFormat.Xlsx)]
    [DataRow(XltxMain, DetectedFormat.Xlsx)]
    public void Detect_WordAndExcelPackages_AreNotPresentations(string contentType, DetectedFormat expected)
    {
        string mainPart = expected == DetectedFormat.Docx ? "/word/document.xml" : "/xl/workbook.xml";

        AssertFormatOnEveryPath(expected, Package(contentType, mainPart: mainPart), contentType);
    }

    [TestMethod]
    public void Detect_ContentTypeOfTheMainPart_IsComparedWithoutCaseAndParameters()
    {
        string declared = PptxMain.ToUpperInvariant() + "; charset=utf-8";

        DetectionResult result = Detect(Package(declared));

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(declared, result.MainPartContentType);
    }

    [TestMethod]
    public void Detect_PackageWithAnotherMainPartType_IsOtherOoxmlFromTheDirectory()
    {
        byte[] bytes = Package(PpamMain);

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.OtherOoxml, seekable.Format, Evidence(seekable));
        Assert.AreEqual(DetectionConfidence.Certain, seekable.Confidence);
        Assert.AreEqual(PpamMain, seekable.MainPartContentType);

        // Without the package relationships the local headers cannot tell a main part from any other part: no opinion.
        DetectionResult forward = DetectForward(bytes);
        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format);
        Assert.AreEqual(DetectionConfidence.Low, forward.Confidence);
    }

    [TestMethod]
    public void Detect_StrictPackage_IsClassifiedThroughTheStrictRelationshipType()
    {
        byte[] bytes = Package(PptxMain, StrictOfficeDocument);

        AssertFormatOnEveryPath(DetectedFormat.Pptx, bytes, PptxMain);
        DetectionResult seekable = Detect(bytes);
        Assert.AreEqual(DetectionConfidence.Certain, seekable.Confidence);
        Assert.IsTrue(HasEvidence(seekable, "Strict officeDocument"), Evidence(seekable));
    }

    [TestMethod]
    public void Detect_MinimalPresentationsOfBothClasses_ArePptx()
    {
        foreach (byte[] bytes in new[] { MinimalPptx.Transitional(), MinimalPptx.Strict() })
        {
            AssertFormatOnEveryPath(DetectedFormat.Pptx, bytes, PptxMain);
            Assert.AreEqual(DetectionConfidence.Certain, Detect(bytes).Confidence);
        }
    }

    [TestMethod]
    public void Detect_MainPartOutsideTheUsualFolder_IsFoundThroughTheRelationship()
    {
        byte[] bytes = Package(PptxMain, mainPart: "/docs/deck/main.xml");

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.Pptx, seekable.Format, Evidence(seekable));
        Assert.IsTrue(HasEvidence(seekable, "/docs/deck/main.xml"), Evidence(seekable));
    }

    [TestMethod]
    public void Detect_MainPartWhoseTypeComesFromADefaultEntry_IsClassifiedFromTheDirectory()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.Parts[0].Registration = OpcContentTypeRegistration.Default;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(PptxMain, result.MainPartContentType);
    }

    [TestMethod]
    public void Detect_MainPartWithoutAContentType_IsOtherOoxml()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.Parts[0].Registration = OpcContentTypeRegistration.None;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherOoxml, result.Format, Evidence(result));
        Assert.IsNull(result.MainPartContentType);
        Assert.IsTrue(HasEvidence(result, "has no content type"), Evidence(result));
    }

    [TestMethod]
    public void Detect_PackageWithoutAnOfficeDocumentRelationship_IsOtherZip()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");
        builder.AddPart("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", "<root/>");

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherZip, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "no internal relationship of the officeDocument type"), Evidence(result));
    }

    [TestMethod]
    public void Detect_OfficeDocumentRelationshipToAnExternalTarget_IsNotAMainPart()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.PackageRelationships.Clear();
        builder.AddPackageRelationship(TransitionalOfficeDocument, "https://example.com/deck.xml", OpcTargetMode.External);

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherZip, result.Format, Evidence(result));
    }

    [TestMethod]
    public void Detect_PackageWithoutRelationshipsPart_IsOtherZip()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.OmitPackageRelationships = true;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherZip, result.Format, Evidence(result));
        Assert.IsTrue(HasEvidence(result, "no readable '_rels/.rels' item"), Evidence(result));
    }

    [TestMethod]
    public void Detect_ContentTypesAndRelationshipsInOtherCase_AreStillFound()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.ContentTypesItemName = "[CONTENT_TYPES].XML";
        builder.PackageRelationshipsNameOverride = "_RELS/.RELS";

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
    }

    [TestMethod]
    public void Detect_ContentTypesAfterTheParts_AreFoundFromTheDirectoryAndTheLocalHeaders()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.ContentTypesLast = true;
        byte[] bytes = builder.Build();

        AssertFormatOnEveryPath(DetectedFormat.Pptx, bytes, PptxMain);
    }

    [TestMethod]
    public void Detect_ContentTypesBehindALargePart_AreOutOfReachOfTheLocalHeaders()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.AddPart("/ppt/media/big.bin", "application/octet-stream", Filler(200_000));
        builder.ContentTypesLast = true;
        byte[] bytes = builder.Build();

        DetectionResult seekable = Detect(bytes);
        Assert.AreEqual(DetectedFormat.Pptx, seekable.Format, Evidence(seekable));
        Assert.AreEqual(DetectionConfidence.Certain, seekable.Confidence);

        // The walk of the local headers ends at the first item that is longer than the prefix.
        DetectionResult forward = DetectForward(bytes);
        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format);
        Assert.AreEqual(DetectionConfidence.Low, forward.Confidence);
    }

    [TestMethod]
    public void Detect_DeflatedContentTypes_AreReadOnEveryPath()
    {
        OpcBuilder builder = PackageBuilder(PotxMain);
        builder.ConfigureEntry = static entry => entry.Method = ZipEntrySpec.MethodDeflate;

        AssertFormatOnEveryPath(DetectedFormat.Potx, builder.Build(), PotxMain);
    }

    [TestMethod]
    public void Detect_DeflatedContentTypesWithADataDescriptor_AreReadFromTheLocalHeaders()
    {
        // A streaming writer: the local header holds no size, Deflate ends by itself, the descriptor follows the data.
        OpcBuilder builder = PackageBuilder(PpsxMain);
        builder.ConfigureEntry = static entry =>
        {
            entry.Method = ZipEntrySpec.MethodDeflate;
            entry.DataDescriptor = true;
        };
        byte[] bytes = builder.Build();

        AssertFormatOnEveryPath(DetectedFormat.Ppsx, bytes, PpsxMain);
    }

    [TestMethod]
    public void Detect_ContentTypesCutOffByThePrefix_AreReadAsFarAsTheyGo()
    {
        // The main override comes early, then there are more entries than the prefix holds.
        var xml = new StringBuilder("<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        xml.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"").Append(PptxMain).Append("\"/>");
        for (int i = 0; i < 4000; i++)
        {
            xml.Append("<Override PartName=\"/ppt/slides/slide").Append(i.ToString(CultureInfo.InvariantCulture)).Append(".xml\" ContentType=\"application/x\"/>");
        }

        xml.Append("</Types>");
        byte[] bytes = new ZipBuilder().Add("[Content_Types].xml", Encoding.UTF8.GetBytes(xml.ToString())).Build();
        Assert.IsGreaterThan(FormatDetector.MaxPrefixBytes, bytes.Length);

        DetectionResult forward = DetectForward(bytes);

        Assert.AreEqual(DetectedFormat.Pptx, forward.Format, Evidence(forward));
        Assert.AreEqual(DetectionConfidence.High, forward.Confidence);
    }

    [TestMethod]
    public void Detect_MainOverrideBeyondThePrefix_IsNotFoundFromTheLocalHeaders()
    {
        var xml = new StringBuilder("<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        for (int i = 0; i < 4000; i++)
        {
            xml.Append("<Override PartName=\"/ppt/slides/slide").Append(i.ToString(CultureInfo.InvariantCulture)).Append(".xml\" ContentType=\"application/x\"/>");
        }

        xml.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"").Append(PptxMain).Append("\"/></Types>");
        byte[] bytes = new ZipBuilder().Add("[Content_Types].xml", Encoding.UTF8.GetBytes(xml.ToString())).Build();

        DetectionResult forward = DetectForward(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format);
        Assert.AreEqual(DetectionConfidence.Low, forward.Confidence);
        Assert.IsTrue(HasEvidence(forward, "cut off or damaged"), Evidence(forward));
    }

    [TestMethod]
    public void Detect_ContentTypesWithADocumentTypeDeclaration_AreRefusedNotExpanded()
    {
        string xml = "<?xml version=\"1.0\"?><!DOCTYPE Types [<!ENTITY a \"aaaaaaaaaaaaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]>"
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/x.xml\" ContentType=\"&b;\"/></Types>";
        byte[] bytes = new ZipBuilder().Add("[Content_Types].xml", Encoding.UTF8.GetBytes(xml)).Build();

        DetectionResult forward = DetectForward(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format);
        Assert.IsTrue(HasEvidence(forward, "cut off or damaged"), Evidence(forward));
    }

    // ------------------------------------------------------------------ OpenDocument

    [TestMethod]
    [DataRow(OdpType, DetectedFormat.Odp)]
    [DataRow(OtpType, DetectedFormat.Otp)]
    [DataRow(OdtType, DetectedFormat.OtherOdf)]
    [DataRow("application/vnd.oasis.opendocument.spreadsheet", DetectedFormat.OtherOdf)]
    [DataRow("application/vnd.oasis.opendocument.graphics", DetectedFormat.OtherOdf)]
    public void Detect_OdfPackage_IsClassifiedByItsMimetypeItem(string mediaType, DetectedFormat expected)
    {
        byte[] bytes = Odf(mediaType);

        AssertFormatOnEveryPath(expected, bytes);
        foreach (DetectionResult result in new[] { Detect(bytes), DetectForward(bytes) })
        {
            Assert.AreEqual(DetectionConfidence.Certain, result.Confidence, Evidence(result));
            Assert.IsTrue(HasEvidence(result, "'mimetype' with the media type " + mediaType), Evidence(result));
        }
    }

    [TestMethod]
    public void Detect_MimetypeWithATrailingNewlineAndExtraField_IsStillRead()
    {
        byte[] bytes = Odf(OdpType, builder =>
        {
            builder.MimetypeContent = OdpType + "\n";
            builder.MimetypeExtraField = new ZipExtraField(0xCAFE, [1, 2, 3, 4]);
        });

        AssertFormatOnEveryPath(DetectedFormat.Odp, bytes);
    }

    [TestMethod]
    public void Detect_DeflatedMimetype_IsStillRead()
    {
        byte[] bytes = Odf(OtpType, builder => builder.MimetypeCompressed = true);

        AssertFormatOnEveryPath(DetectedFormat.Otp, bytes);
    }

    [TestMethod]
    public void Detect_OdfPackageWithoutMimetype_IsClassifiedByTheManifestOfADirectory()
    {
        byte[] bytes = Odf(OdpType, builder => builder.OmitMimetype = true);

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.Odp, seekable.Format, Evidence(seekable));
        Assert.AreEqual(DetectionConfidence.High, seekable.Confidence);
        Assert.IsTrue(HasEvidence(seekable, "root file entry of the manifest has the media type " + OdpType), Evidence(seekable));

        // The manifest is not among the first items; the local headers of the prefix do not lead to it.
        DetectionResult forward = DetectForward(bytes);
        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format);
        Assert.AreEqual(DetectionConfidence.Low, forward.Confidence);
    }

    [TestMethod]
    [DataRow(OtpType, DetectedFormat.Otp)]
    [DataRow(OdtType, DetectedFormat.OtherOdf)]
    public void Detect_MimetypeThatIsNotTheFirstItem_FallsBackToTheManifest(string mediaType, DetectedFormat expected)
    {
        byte[] bytes = Odf(mediaType, builder => builder.MimetypeNotFirst = true);

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(expected, seekable.Format, Evidence(seekable));
        Assert.AreEqual(DetectionConfidence.High, seekable.Confidence);
    }

    [TestMethod]
    public void Detect_MimetypeAndManifestThatDisagree_FollowTheMimetype()
    {
        byte[] bytes = Odf(OdpType, builder => builder.RootMediaType = OdtType);

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.Odp, seekable.Format);
        Assert.AreEqual(DetectionConfidence.Certain, seekable.Confidence);
    }

    [TestMethod]
    public void Detect_FirstItemThatIsMimetypeButNotAnOdfType_IsOtherZipAndTheManifestIsNotConsulted()
    {
        byte[] bytes = Odf(OdpType, builder => builder.MimetypeContent = "application/epub+zip");

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format, Evidence(seekable));
        Assert.IsTrue(HasEvidence(seekable, "not an OpenDocument media type"), Evidence(seekable));
        Assert.IsFalse(HasEvidence(seekable, "manifest"), Evidence(seekable));
        Assert.AreEqual(DetectedFormat.OtherZip, DetectForward(bytes).Format);
    }

    [TestMethod]
    public void Detect_ManifestWithoutARootEntry_IsOtherZip()
    {
        byte[] bytes = Odf(OdpType, builder =>
        {
            builder.OmitMimetype = true;
            builder.OmitRootEntry = true;
        });

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format, Evidence(seekable));
        Assert.IsTrue(HasEvidence(seekable, "no root file entry"), Evidence(seekable));
    }

    [TestMethod]
    public void Detect_ManifestInAnotherNamespace_IsNotRead()
    {
        byte[] bytes = Odf(OdpType, builder =>
        {
            builder.OmitMimetype = true;
            builder.ManifestNamespaceOverride = "urn:example:not-the-manifest";
        });

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format, Evidence(seekable));
    }

    [TestMethod]
    public void Detect_ManifestWithAMediaTypeThatIsNotOdf_IsOtherZip()
    {
        byte[] bytes = Odf(OdpType, builder =>
        {
            builder.OmitMimetype = true;
            builder.RootMediaType = "application/zip";
        });

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format, Evidence(seekable));
    }

    // ------------------------------------------------------------------ Keynote and other archives

    [TestMethod]
    [DataRow("Index.zip")]
    [DataRow("Index/Document.iwa")]
    public void Detect_KeynotePackage_IsRecognizedByItsIndexItem(string indexItem)
    {
        byte[] bytes = new ZipBuilder()
            .Add("Metadata/Properties.plist", Filler(100))
            .Add(indexItem, Filler(300))
            .Add("Data/image-1.png", Filler(500))
            .Build();

        AssertFormatOnEveryPath(DetectedFormat.Keynote, bytes);
        Assert.AreEqual(DetectionConfidence.High, Detect(bytes).Confidence);
        Assert.IsTrue(HasEvidence(Detect(bytes), indexItem), Evidence(Detect(bytes)));
    }

    [TestMethod]
    public void Detect_ItemThatOnlyLooksLikeAKeynoteIndex_IsOtherZip()
    {
        byte[] bytes = new ZipBuilder().Add("Index/Other.iwa", Filler(100)).Add("index.zip", Filler(100)).Build();

        AssertFormatOnEveryPath(DetectedFormat.OtherZip, bytes);
    }

    [TestMethod]
    public void Detect_PlainArchive_IsOtherZip()
    {
        byte[] bytes = new ZipBuilder().Add("readme.txt", Encoding.ASCII.GetBytes("hello")).Add("data/a.bin", Filler(1000)).Build();

        DetectionResult seekable = Detect(bytes);
        DetectionResult forward = DetectForward(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format);
        Assert.AreEqual(ContainerKind.Zip, seekable.Container);
        Assert.AreEqual(DetectionConfidence.High, seekable.Confidence);
        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format);
        Assert.AreEqual(DetectionConfidence.Low, forward.Confidence);
    }

    [TestMethod]
    public void Detect_EmptyArchive_IsOtherZip()
    {
        byte[] bytes = new ZipBuilder().Build();

        DetectionResult seekable = Detect(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format);
        Assert.AreEqual(ContainerKind.Zip, seekable.Container);
        Assert.AreEqual(DetectionConfidence.High, seekable.Confidence);
        Assert.IsTrue(HasEvidence(seekable, "the archive is empty"), Evidence(seekable));
        Assert.AreEqual(DetectedFormat.OtherZip, DetectForward(bytes).Format);
    }

    // ------------------------------------------------------------------ stream handling

    [TestMethod]
    public void Detect_ArchiveThatStartsInsideTheStream_IsReadFromWhereItStarts()
    {
        byte[] package = Package(PptxMain);
        byte[] bytes = [.. Filler(1234), .. package, .. Filler(77)];
        using var stream = new MemoryStream(bytes);
        stream.Position = 1234;

        DetectionResult result = FormatDetector.Detect(stream);

        // The length of the stream beyond the package is part of the archive for a reader that searches the end record from the end, so the
        // archive may not be found; the prefix of the local headers still classifies it.
        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(1234, stream.Position);
    }

    [TestMethod]
    public void Detect_ArchiveThatEndsTheStreamAndStartsInsideIt_IsClassifiedFromTheDirectory()
    {
        byte[] package = Package(PptxMain);
        byte[] bytes = [.. Filler(1234), .. package];
        using var stream = new MemoryStream(bytes);
        stream.Position = 1234;

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.AreEqual(1234, stream.Position);
    }

    [TestMethod]
    public void Detect_SeekableStream_IsLeftAtItsPosition()
    {
        using var stream = new MemoryStream(Package(PptxMain));

        _ = FormatDetector.Detect(stream);

        Assert.AreEqual(0, stream.Position);
    }

    [TestMethod]
    public void Detect_StreamThatCannotSeek_ReplaysEveryByte()
    {
        byte[] bytes = Package(PptxMain);
        using Stream source = TestStreams.NonSeekable(new MemoryStream(bytes));

        DetectionResult result = FormatDetector.Detect(source);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format);
        Assert.IsNotNull(result.Replay);
        using var copy = new MemoryStream();
        result.Replay.CopyTo(copy);
        CollectionAssert.AreEqual(bytes, copy.ToArray());
    }

    [TestMethod]
    public void Detect_OnlyThePrefixOfALargeArchive_IsNeededFromAStreamThatCannotSeek()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.AddPart("/ppt/media/big.bin", "application/octet-stream", Filler(3_000_000));
        using var counting = new CountingStream(new MemoryStream(builder.Build()), seekable: false);

        DetectionResult result = FormatDetector.Detect(counting);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.IsLessThanOrEqualTo(FormatDetector.MaxPrefixBytes, counting.BytesRead);
    }

    // ------------------------------------------------------------------ the read budget

    [TestMethod]
    public void Detect_LargeSeekableArchive_ReadsThePrefixTheDirectoryAndAtMostOneMebibyteOfItems()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.AddPart("/ppt/media/big1.bin", "application/octet-stream", Filler(4_000_000, 3));
        builder.AddPart("/ppt/media/big2.bin", "application/octet-stream", Filler(4_000_000, 5));
        builder.ContentTypesLast = true;
        using var counting = new CountingStream(new MemoryStream(builder.Build()), seekable: true);

        DetectionResult result = FormatDetector.Detect(counting);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.IsLessThanOrEqualTo(FormatDetector.MaxPrefixBytes + ZipClassifier.MaxItemBytes, counting.BytesRead);
    }

    [TestMethod]
    public void Detect_ContentTypesLargerThanOneMebibyte_AreNotReadBeyondTheBudget()
    {
        var xml = new StringBuilder("<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        for (int i = 0; i < 16_000; i++)
        {
            xml.Append("<Override PartName=\"/ppt/slides/slide").Append(i.ToString(CultureInfo.InvariantCulture)).Append(".xml\" ContentType=\"application/x\"/>");
        }

        xml.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"").Append(PptxMain).Append("\"/></Types>");
        ZipBuilder zip = new ZipBuilder().Add("[Content_Types].xml", Encoding.UTF8.GetBytes(xml.ToString()));
        zip.Add("_rels/.rels", Encoding.UTF8.GetBytes(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\""
            + TransitionalOfficeDocument + "\" Target=\"ppt/presentation.xml\"/></Relationships>"));
        zip.Add("ppt/presentation.xml", "<root/>"u8.ToArray());
        byte[] bytes = zip.Build();
        Assert.IsGreaterThan(ZipClassifier.MaxItemBytes, bytes.Length);
        using var counting = new CountingStream(new MemoryStream(bytes), seekable: true);

        DetectionResult result = FormatDetector.Detect(counting);

        // The 1 MiB budget does not allow the whole content-types stream, and its main override is beyond the prefix.
        Assert.AreEqual(DetectedFormat.OtherZip, result.Format, Evidence(result));
        Assert.AreEqual(ContainerKind.Zip, result.Container);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
        Assert.IsLessThanOrEqualTo(FormatDetector.MaxPrefixBytes + ZipClassifier.MaxItemBytes + (128 * 1024), counting.BytesRead);
    }

    [TestMethod]
    public void Detect_ArchiveWithMoreEntriesThanDetectionAccepts_IsClassifiedFromTheLocalHeaders()
    {
        ZipBuilder zip = new ZipBuilder().Add("[Content_Types].xml", ContentTypes(("/ppt/presentation.xml", PptxMain)));
        for (int i = 0; i < ZipClassifier.MaxDetectionEntries + 10; i++)
        {
            zip.Add("f/" + i.ToString(CultureInfo.InvariantCulture), []);
        }

        DetectionResult result = Detect(zip.Build());

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "central directory could not be used"), Evidence(result));
    }

    [TestMethod]
    public void Detect_DeflateBombInTheContentTypes_StopsAtTheBudget()
    {
        byte[] header = Encoding.ASCII.GetBytes("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        byte[] bomb = new byte[header.Length + 40_000_000];
        header.CopyTo(bomb, 0);
        Array.Fill(bomb, (byte)' ', header.Length, 40_000_000);
        var zip = new ZipBuilder();
        var entry = new ZipEntrySpec("[Content_Types].xml", bomb) { Method = ZipEntrySpec.MethodDeflate };
        zip.Add(entry);
        byte[] bytes = zip.Build();
        Assert.IsLessThan(200_000, bytes.Length, "The sample must be small enough to be a bomb.");

        DetectionResult seekable = Detect(bytes);
        DetectionResult forward = DetectForward(bytes);

        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format, Evidence(seekable));
        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format, Evidence(forward));
    }

    // ------------------------------------------------------------------ damage

    [TestMethod]
    public void Detect_ArchiveCutBeforeItsDirectory_IsClassifiedFromTheLocalHeaders()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.AddPart("/ppt/media/big.bin", "application/octet-stream", Filler(5000));
        byte[] bytes = builder.Build();
        ZipLayout layout = builder.BuildLayout();
        byte[] cut = bytes[..(int)layout.CentralDirectoryOffset];

        DetectionResult result = Detect(cut);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "central directory could not be used"), Evidence(result));
    }

    [TestMethod]
    public void Detect_ArchiveWithAnEndRecordThatPointsNowhere_IsClassifiedFromTheLocalHeaders()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.ConfigureZip = static zip => zip.EndCentralDirectoryOffset = 0x00FFFFFF;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    public void Detect_EntryThatIsEncrypted_DoesNotFailTheDetection()
    {
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.ConfigureEntry = static entry =>
        {
            if (Encoding.UTF8.GetString(entry.NameBytes) == "[Content_Types].xml")
            {
                entry.Flags = 0x0001;
            }
        };

        DetectionResult seekable = Detect(builder.Build());
        DetectionResult forward = DetectForward(builder.Build());

        Assert.AreEqual(ContainerKind.Zip, seekable.Container);
        Assert.AreEqual(DetectedFormat.OtherZip, seekable.Format, Evidence(seekable));
        Assert.AreEqual(DetectedFormat.OtherZip, forward.Format, Evidence(forward));
    }

    [TestMethod]
    public void Detect_SignatureWithoutAHeader_IsOtherZipWithLowConfidence()
    {
        foreach (int length in new[] { 4, 10, 29 })
        {
            byte[] bytes = Package(PptxMain)[..length];

            (DetectionResult seekable, DetectionResult span, DetectionResult forward) = DetectOnEveryPath(bytes);

            foreach (DetectionResult result in new[] { seekable, span, forward })
            {
                Assert.AreEqual(DetectedFormat.OtherZip, result.Format, length.ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
            }
        }
    }

    [TestMethod]
    public void Detect_RandomBytesBehindTheZipSignature_NeverThrow()
    {
        var random = new Random(20260102);
        for (int i = 0; i < 300; i++)
        {
            byte[] bytes = new byte[40 + random.Next(0, 3000)];
            random.NextBytes(bytes);
            bytes[0] = 0x50;
            bytes[1] = 0x4B;
            bytes[2] = 0x03;
            bytes[3] = 0x04;

            (DetectionResult seekable, DetectionResult span, DetectionResult forward) = DetectOnEveryPath(bytes);

            Assert.AreEqual(ContainerKind.Zip, seekable.Container, "case " + i.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(ContainerKind.Zip, span.Container);
            Assert.AreEqual(ContainerKind.Zip, forward.Container);
        }
    }

    [TestMethod]
    public void Detect_DamagedPackages_NeverThrow()
    {
        byte[][] samples = [Package(PptxMain), Odf(OdpType), Odf(OdpType, builder => builder.OmitMimetype = true), MinimalPptx.Strict()];
        var random = new Random(20260103);
        foreach (byte[] sample in samples)
        {
            for (int i = 0; i < 150; i++)
            {
                byte[] bytes = (byte[])sample.Clone();
                int damages = 1 + random.Next(0, 6);
                for (int d = 0; d < damages; d++)
                {
                    bytes[random.Next(0, bytes.Length)] = (byte)random.Next(0, 256);
                }

                if (i % 3 == 0)
                {
                    bytes = bytes[..random.Next(4, bytes.Length)];
                }

                (DetectionResult seekable, DetectionResult span, DetectionResult forward) = DetectOnEveryPath(bytes);

                Assert.IsNotNull(seekable);
                Assert.IsNotNull(span);
                Assert.IsNotNull(forward);
            }
        }
    }

    // ------------------------------------------------------------------ the callers scope, extensions

    [TestMethod]
    public void Detect_PackageThatTheReaderWouldReport_ReportsNothingToTheCallersScope()
    {
        // Two parts with one name are PS0612 for the reader; detection is not the reader.
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.Parts[0].DuplicatePart = true;

        DetectionResult result = Detect(builder.Build(), "deck.pptx", scope);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        sink.AssertNone();
    }

    [TestMethod]
    public void Detect_CancelledScope_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()), cancellation: source.Token);

        _ = Assert.Throws<OperationCanceledException>(() => Detect(Package(PptxMain), null, scope));
    }

    [TestMethod]
    public void Detect_CallersLimits_AreNotAppliedToTheInputSize()
    {
        // The reader reports a file above MaxInputBytes when it opens it; detection still says what it is.
        using var scope = new OperationScope(ResourceLimits.Server with { MaxInputBytes = 1000 }, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        OpcBuilder builder = PackageBuilder(PptxMain);
        builder.AddPart("/ppt/media/big.bin", "application/octet-stream", Filler(5000));
        byte[] bytes = builder.Build();
        Assert.IsGreaterThan(1000, bytes.Length);

        DetectionResult result = Detect(bytes, null, scope);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format, Evidence(result));
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
    }

    [TestMethod]
    public void Detect_ExtensionThatContradictsTheContent_IsReportedAndTheContentWins()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        DetectionResult result = Detect(Package(PptxMain), "book.xlsx", scope);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format);
        sink.AssertCodes("PS0680");
    }

    // ------------------------------------------------------------------ helpers

    // A stream that counts the bytes that were read from it and can hide that it can seek.
    private sealed class CountingStream : Stream
    {
        private readonly Stream _inner;
        private readonly bool _seekable;

        public CountingStream(Stream inner, bool seekable)
        {
            _inner = inner;
            _seekable = seekable;
        }

        public long BytesRead { get; private set; }

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _seekable;

        public override bool CanWrite => false;

        public override long Length => _seekable ? _inner.Length : throw new NotSupportedException();

        public override long Position
        {
            get => _seekable ? _inner.Position : throw new NotSupportedException();
            set => _inner.Position = _seekable ? value : throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = _inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = _inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _seekable ? _inner.Seek(offset, origin) : throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
