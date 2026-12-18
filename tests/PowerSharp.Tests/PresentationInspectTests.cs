// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests;

/// <summary>
/// <c>Presentation.Inspect</c> takes its package-level facts from the package inspector (T06.10.02, spec 06 FR-PKG-462): the container, the parts,
/// the external relationships, the signature structure and the recovery flag are those of <see cref="PackageInspector"/> and are exposed as
/// <see cref="PresentationInfo.Package"/>; the format maps from the detected format to <see cref="DocumentFormat"/>; the conformance class and the
/// signature flag fall back to what the package says when the inspector of the format reports none. The inspectors are fakes that report no
/// facts; the documents are built byte by byte, and the expected values are literals of the spec or sums over the builders' own data.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-462")]
[Requirement("FR-DOM-305")]
public sealed class PresentationInspectTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string OriginType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string OriginContentType = "application/vnd.openxmlformats-package.digital-signature-origin";
    private const string SignatureContentType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";
    private const string OdpType = "application/vnd.oasis.opendocument.presentation";
    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";

    private static readonly DocumentFormat[] s_allFormats =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx, DocumentFormat.Potm,
        DocumentFormat.PptxFlatXml, DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot, DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp,
    ];

    // ---- fakes ----

    private sealed class FakeInspector(PresentationFacts? facts = null) : IPresentationInspector
    {
        public IReadOnlyList<DocumentFormat> Formats => s_allFormats;

        public int InspectCalls { get; private set; }

        public PresentationFacts Inspect(InspectionContext context)
        {
            InspectCalls++;
            return facts ?? PresentationFacts.None;
        }

        public DocumentProperties ReadProperties(InspectionContext context)
        {
            return new DocumentProperties();
        }
    }

    private sealed class FakeSecurity : IInspectionSecurity
    {
        public InspectionSecurityFacts Inspect(InspectionContext context)
        {
            return InspectionSecurityFacts.FromContainer(context.Encryption);
        }

        public bool CheckPassword(InspectionContext context, SecretValue password)
        {
            return false;
        }

        public bool CheckWriteProtection(InspectionContext context, SecretValue password)
        {
            return false;
        }

        public Stream OpenDecryptedPackage(InspectionContext context)
        {
            throw new NotSupportedException();
        }
    }

    private static InspectorTable Table(FakeInspector inspector)
    {
        return new InspectorTable([inspector], new FakeSecurity());
    }

    private static PresentationInfo Inspect(byte[] content, FakeInspector? inspector = null, InspectOptions? options = null)
    {
        return Presentation.Inspect(new MemoryStream(content, writable: false), options, Table(inspector ?? new FakeInspector()));
    }

    // ---- documents ----

    private static OpcBuilder Deck(string slideContent = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>")
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml).AddRelationship(SlideType, "slides/slide1.xml"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, slideContent).AddRelationship(HyperlinkType, "https://example.org/x", OpcTargetMode.External, "rIdLink"));
        return builder;
    }

    private static byte[] Odp()
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + OdpType + "\"/>\n"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>\n"
            + "</manifest:manifest>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(OdpType));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("content.xml", Encoding.ASCII.GetBytes("<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>"));
        return builder.Build();
    }

    // An encrypted OOXML package ([MS-OFFCRYPTO] 2.3.4.1): agile is version 4.4 with the reserved value 0x40.
    private static byte[] EncryptedOoxml()
    {
        byte[] info = new byte[256];
        info[0] = 4;
        info[2] = 4;
        info[4] = 0x40;
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", info);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // ---- the format mapping ----

    [TestMethod]
    public void ToDocumentFormat_MapsEveryDetectedFormatAsTheSpecSays()
    {
        Dictionary<DetectedFormat, DocumentFormat> expected = new()
        {
            [DetectedFormat.Unknown] = DocumentFormat.Unknown,
            [DetectedFormat.Pptx] = DocumentFormat.Pptx,
            [DetectedFormat.Pptm] = DocumentFormat.Pptm,
            [DetectedFormat.Ppsx] = DocumentFormat.Ppsx,
            [DetectedFormat.Ppsm] = DocumentFormat.Ppsm,
            [DetectedFormat.Potx] = DocumentFormat.Potx,
            [DetectedFormat.Potm] = DocumentFormat.Potm,
            [DetectedFormat.FlatOpcPresentation] = DocumentFormat.PptxFlatXml,
            [DetectedFormat.Ppt] = DocumentFormat.Ppt,
            [DetectedFormat.Pps] = DocumentFormat.Pps,
            [DetectedFormat.Pot] = DocumentFormat.Pot,
            [DetectedFormat.Ppt95] = DocumentFormat.Ppt95,
            [DetectedFormat.Odp] = DocumentFormat.Odp,
            [DetectedFormat.Otp] = DocumentFormat.Otp,
            [DetectedFormat.Fodp] = DocumentFormat.Fodp,
            [DetectedFormat.EncryptedOoxml] = DocumentFormat.Pptx,
            [DetectedFormat.EncryptedPpt] = DocumentFormat.Ppt,
            [DetectedFormat.Docx] = DocumentFormat.Unknown,
            [DetectedFormat.Xlsx] = DocumentFormat.Unknown,
            [DetectedFormat.OtherOoxml] = DocumentFormat.Unknown,
            [DetectedFormat.Doc] = DocumentFormat.Unknown,
            [DetectedFormat.Xls] = DocumentFormat.Unknown,
            [DetectedFormat.OtherCfb] = DocumentFormat.Unknown,
            [DetectedFormat.OtherOdf] = DocumentFormat.Unknown,
            [DetectedFormat.Pdf] = DocumentFormat.Unknown,
            [DetectedFormat.Html] = DocumentFormat.Unknown,
            [DetectedFormat.Rtf] = DocumentFormat.Unknown,
            [DetectedFormat.Keynote] = DocumentFormat.Unknown,
            [DetectedFormat.Image] = DocumentFormat.Unknown,
            [DetectedFormat.OtherZip] = DocumentFormat.Unknown,
        };

        DetectedFormat[] all = Enum.GetValues<DetectedFormat>();

        CollectionAssert.AreEquivalent(expected.Keys.ToArray(), all, "A detected format was added or removed: decide what it maps to.");
        foreach (DetectedFormat detected in all)
        {
            Assert.AreEqual(expected[detected], PresentationInspection.ToDocumentFormat(detected, EncryptedContainerInfo.NotEncrypted), detected.ToString());
        }
    }

    // ---- the package fields ----

    [TestMethod]
    public void Inspect_Pptx_FillsThePackageFromThePackageInspector()
    {
        byte[] bytes = Deck().Build();

        PresentationInfo info = Inspect(bytes);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        PackageInfo package = info.Package;
        Assert.AreEqual(DetectedFormat.Pptx, package.Format);
        Assert.AreEqual(ContainerKind.Zip, package.Container);
        Assert.AreEqual(PackageFormat.Zip, package.OpcFormat);
        Assert.AreEqual(PresentationContentType, package.MainPartContentType);
        Assert.AreEqual("/ppt/presentation.xml|/ppt/slides/slide1.xml", string.Join("|", package.Parts.Select(static p => p.Name)));
        Assert.AreEqual(Encoding.UTF8.GetByteCount(PresentationXml), package.Parts[0].UncompressedSize);
        Assert.AreEqual(PackageCompressionMethod.None, package.Parts[0].Method);
        PackageExternalRelationship external = Assert.ContainsSingle(package.ExternalRelationships);
        Assert.AreEqual(new PackageExternalRelationship("/ppt/slides/slide1.xml", "rIdLink", HyperlinkType, "https://example.org/x"), external);
        Assert.IsFalse(package.UsesZip64);
        Assert.IsFalse(package.WasRecovered);
        Assert.IsFalse(info.HasDigitalSignatures);
    }

    [TestMethod]
    public void Inspect_PackageWhoseSlideIsNotXml_StillInspects_BecauseNoPartContentIsParsed()
    {
        byte[] bytes = Deck(slideContent: "\u0000\u0001 this is not <xml").Build();

        PresentationInfo info = Inspect(bytes);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(Encoding.UTF8.GetByteCount("\u0000\u0001 this is not <xml"), info.Package.Parts[1].UncompressedSize);
    }

    [TestMethod]
    public void Inspect_Odp_HasNoOpcFieldsAndNoConformance()
    {
        PresentationInfo info = Inspect(Odp());

        Assert.AreEqual(DocumentFormat.Odp, info.Format);
        Assert.AreEqual(DetectedFormat.Odp, info.Package.Format);
        Assert.AreEqual(ContainerKind.Zip, info.Package.Container);
        Assert.IsNull(info.Package.OpcFormat);
        Assert.IsNull(info.Package.Conformance);
        Assert.AreEqual("mimetype|META-INF/manifest.xml|content.xml", string.Join("|", info.Package.Parts.Select(static p => p.Name)));
        Assert.IsNull(info.Conformance);
    }

    [TestMethod]
    public void Inspect_FlatOpcDocument_IsPptxFlatXmlWithItsPackageFields()
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml));

        PresentationInfo info = Inspect(builder.Build());

        Assert.AreEqual(DocumentFormat.PptxFlatXml, info.Format);
        Assert.AreEqual(ContainerKind.Xml, info.Package.Container);
        Assert.AreEqual(PackageFormat.FlatOpc, info.Package.OpcFormat);
        Assert.AreEqual("/ppt/presentation.xml", Assert.ContainsSingle(info.Package.Parts).Name);
        Assert.AreEqual(OoxmlConformance.Transitional, info.Conformance);
    }

    [TestMethod]
    public void Inspect_EncryptedOoxml_ReportsTheWrappingCompoundFileAndNoConformanceOrSignatures()
    {
        PresentationInfo info = Inspect(EncryptedOoxml());

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.IsTrue(info.IsEncrypted);
        Assert.AreEqual(ContainerKind.Cfb, info.Package.Container);
        Assert.AreEqual("/EncryptionInfo|/EncryptedPackage", string.Join("|", info.Package.Parts.Select(static p => p.Name)));
        Assert.AreEqual(5000, info.Package.Parts[1].UncompressedSize);
        Assert.IsNull(info.Conformance);
        Assert.IsFalse(info.HasDigitalSignatures);
    }

    // ---- the fallbacks ----

    [TestMethod]
    public void Inspect_InspectorThatReportsNoConformance_TakesItFromThePackage()
    {
        Assert.AreEqual(OoxmlConformance.Transitional, Inspect(MinimalPptx.Transitional()).Conformance);
        Assert.AreEqual(OoxmlConformance.Strict, Inspect(MinimalPptx.Strict()).Conformance);
    }

    [TestMethod]
    public void Inspect_ConformanceThatTheInspectorReports_WinsOverThePackage()
    {
        var inspector = new FakeInspector(new PresentationFacts { Conformance = OoxmlConformance.Ecma376First });

        PresentationInfo info = Inspect(MinimalPptx.Transitional(), inspector);

        Assert.AreEqual(OoxmlConformance.Ecma376First, info.Conformance);
        Assert.AreEqual(ConformanceClass.Transitional, info.Package.Conformance);
    }

    [TestMethod]
    public void Inspect_SignatureStructure_MeansSignedEvenWhenTheInspectorSaysNothing()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        builder.AddPart(new BuilderPart("/_xmlsignatures/origin.sigs", OriginContentType, [0x01, 0x02]).AddRelationship(SignatureType, "sig1.xml"));
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureContentType, "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>");

        PresentationInfo info = Inspect(builder.Build());

        Assert.IsTrue(info.Package.HasSignatures);
        Assert.IsTrue(info.HasDigitalSignatures);
    }

    [TestMethod]
    public void Inspect_OriginWithoutASignaturePart_IsNotSigned()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        builder.AddPart(new BuilderPart("/_xmlsignatures/origin.sigs", OriginContentType, [0x01, 0x02]));

        PresentationInfo info = Inspect(builder.Build());

        Assert.IsFalse(info.HasDigitalSignatures);
    }

    // ---- damage and diagnostics ----

    [TestMethod]
    public void Inspect_ArchiveWithDamagedDirectory_IsRecoveredAndReportsToTheSinkOfTheOptions()
    {
        OpcBuilder builder = Deck();
        builder.ConfigureZip = static zip => zip.OmitEndOfCentralDirectory = true;
        var sink = new CollectingDiagnosticsSink();
        var options = new InspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        PresentationInfo info = Inspect(builder.Build(), options: options);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.IsTrue(info.Package.WasRecovered);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0615"), string.Join(", ", sink.Diagnostics.Select(static d => d.Code.Value)));
        Assert.IsEmpty(info.Package.Diagnostics, "The diagnostics went to the reporter of the inspection, which is the caller's sink.");
    }

    [TestMethod]
    public void Inspect_WordPackage_IsNotAPresentation()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "word/document.xml");
        builder.AddPart("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>");

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => Inspect(builder.Build()));

        Assert.AreEqual("PSA3102", exception.Code.Value);
    }

    [TestMethod]
    public void Inspect_ThePackageInspectorGetsTheSourceName_SoPptPpsAndPotAreToldApart()
    {
        // The name only tells PPT, PPS and POT apart (spec 06 FR-PKG-409); the package inspector must be given it, as the detector was.
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        byte[] currentUser = new byte[40];
        currentUser[2] = 0xF6;
        currentUser[3] = 0x0F;
        currentUser[4] = 32;
        currentUser[8] = 0x14;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(12), 0xE391C05F);
        builder.Root.AddStream("Current User", currentUser);
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("show.pps", builder.Build());

        PresentationInfo info = Presentation.Inspect(path, null, Table(new FakeInspector()));

        Assert.AreEqual(DocumentFormat.Pps, info.Format);
        Assert.AreEqual(DetectedFormat.Pps, info.Package.Format);
    }
}
