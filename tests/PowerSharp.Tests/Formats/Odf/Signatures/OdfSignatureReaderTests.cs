// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats.Odf.Signatures;

/// <summary>
/// Tests of <see cref="OdfSignatureReader"/> (T23.15.01, FR-ODP-360) on packages and signatures built here in the form that LibreOffice writes: file
/// references in <c>SignedInfo</c>, canonical XML for the XML files, a <c>dc:date</c> property and XAdES. No file signed by LibreOffice was available.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-360")]
public sealed class OdfSignatureReaderTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    // The canonical form of the content, which the package stores in another one.
    private const string CanonicalContent = "<o:document-content xmlns:o=\"" + Office + "\" o:version=\"1.3\"><o:body></o:body></o:document-content>";
    private const string StoredContent = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<o:document-content o:version='1.3' xmlns:o=\"" + Office + "\"><o:body/></o:document-content>";

    private const string Manifest =
        "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">"
        + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + Presentation + "\"/>"
        + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>"
        + "<manifest:file-entry manifest:full-path=\"Object 1/data.bin\" manifest:media-type=\"\"/></manifest:manifest>";

    private static readonly byte[] s_data = [1, 2, 3, 4];

    private sealed class Signer
    {
        public List<string> Files { get; } =
        [
            File("mimetype", Encoding.UTF8.GetBytes(Presentation)),
            File("META-INF/manifest.xml", Encoding.UTF8.GetBytes(Manifest), C14NTransform, manifestCanonical: true),
            File("content.xml", Encoding.UTF8.GetBytes(CanonicalContent), C14NTransform),
            File("Object%201/data.bin", s_data),
        ];

        public string Id { get; init; } = "ID_1";

        public string InheritedNamespace { get; init; } = string.Empty;

        public bool SignsProperties { get; init; } = true;

        public X509Certificate2 Certificate { get; init; } = RsaCertificate;

        public string Date { get; init; } = "2026-12-01T10:00:00,123456789";

        public string Build()
        {
            string properties = "<SignatureProperties><SignatureProperty Id=\"" + Id + "_date\" Target=\"#" + Id + "\"><dc:date xmlns:dc=\"http://purl.org/dc/elements/1.1/\">" + Date
                + "</dc:date></SignatureProperty><SignatureProperty Id=\"" + Id + "_text\" Target=\"#" + Id + "\"><dc:description xmlns:dc=\"http://purl.org/dc/elements/1.1/\">Approved</dc:description></SignatureProperty></SignatureProperties>";
            string signedObject = "<Object xmlns=\"" + Dsig + "\"" + InheritedNamespace + " Id=\"" + Id + "_object\">" + properties + "</Object>";
            string content = "<CanonicalizationMethod Algorithm=\"" + C14N + "\"></CanonicalizationMethod><SignatureMethod Algorithm=\"" + RsaSha256 + "\"></SignatureMethod>"
                + string.Concat(Files)
                + (SignsProperties ? Reference("#" + Id + "_object", Encoding.UTF8.GetBytes(signedObject), string.Empty) : string.Empty)
                + "</SignedInfo>";
            byte[] value = RsaPkcs1(HashAlgorithmName.SHA256)(Encoding.UTF8.GetBytes("<SignedInfo xmlns=\"" + Dsig + "\"" + InheritedNamespace + ">" + content));
            return "<Signature xmlns=\"" + Dsig + "\" Id=\"" + Id + "\"><SignedInfo>" + content + "<SignatureValue>" + Convert.ToBase64String(value) + "</SignatureValue>"
                + "<KeyInfo><X509Data><X509Certificate>" + Convert.ToBase64String(Certificate.RawData) + "</X509Certificate></X509Data></KeyInfo>"
                + "<Object Id=\"" + Id + "_object\">" + properties + "</Object></Signature>";
        }
    }

    private const string C14NTransform = "<Transforms><Transform Algorithm=\"" + C14N + "\"></Transform></Transforms>";

    private static string Reference(string uri, byte[] hashed, string transforms)
    {
        return "<Reference URI=\"" + uri + "\">" + transforms + "<DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>"
            + Convert.ToBase64String(SHA256.HashData(hashed)) + "</DigestValue></Reference>";
    }

    // The manifest is written in canonical form but for its empty elements.
    private static string File(string uri, byte[] hashed, string transforms = "", bool manifestCanonical = false)
    {
        return Reference(
            uri,
            manifestCanonical ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(hashed).Replace("/>", "></manifest:file-entry>", StringComparison.Ordinal)) : hashed,
            transforms);
    }

    private static string Signatures(params Signer[] signers)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\">"
            + string.Concat(signers.Select(static signer => signer.Build())) + "</document-signatures>";
    }

    private static byte[] Package(string? signatures, string content = StoredContent, string manifest = Manifest, bool withData = true, params string[] extra)
    {
        var zip = new ZipBuilder();
        zip.Add("mimetype", Encoding.UTF8.GetBytes(Presentation));
        zip.Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest));
        zip.Add("content.xml", Encoding.UTF8.GetBytes(content));
        if (withData)
        {
            zip.Add("Object 1/data.bin", s_data);
        }

        foreach (string name in extra)
        {
            zip.Add(name, [7]);
        }

        if (signatures is not null)
        {
            zip.Add("META-INF/documentsignatures.xml", Encoding.UTF8.GetBytes(signatures));
        }

        return zip.Build();
    }

    private static IReadOnlyList<DigitalSignature> Verify(byte[] package, bool isTrusted = true)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var opened = OdfPackage.Open(new MemoryStream(package), scope);
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        policy.CustomTrustStore.Add(isTrusted ? RsaCertificate : OtherRsaCertificate);
        return OdfSignatureReader.Verify(
            opened, new VerificationOptions { ChainPolicy = policy, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) }, scope);
    }

    private static string Describe(DigitalSignature signature)
    {
        return signature.Validity + " " + string.Join(", ", signature.Problems);
    }

    private static void AssertInvalid(DigitalSignature signature, SignatureProblemKind kind, string? part = null)
    {
        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity, Describe(signature));
        Assert.IsTrue(signature.Problems.Any(problem => problem.Kind == kind && (part is null || problem.Part == part)), Describe(signature));
        Assert.IsFalse(signature.CoversDocument);
    }

    [TestMethod]
    public void ASignatureOverEveryFile_IsValid()
    {
        DigitalSignature signature = Assert.ContainsSingle(Verify(Package(Signatures(new Signer()))));

        Assert.AreEqual(SignatureKind.OdfXmlDsig, signature.Kind);
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
        Assert.IsTrue(signature.CoversDocument);
        Assert.AreEqual("mimetype|META-INF/manifest.xml|content.xml|Object 1/data.bin", string.Join("|", signature.CoveredParts));
        Assert.IsEmpty(signature.UncoveredParts);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_567), signature.SigningTime);
        Assert.AreEqual("Approved", signature.Comments);
        Assert.AreEqual(RsaCertificate.Thumbprint, signature.Certificate!.Thumbprint);
        Assert.AreEqual(RsaSha256, signature.SignatureAlgorithm);
    }

    [TestMethod]
    public void AnUnsignedPackage_HasNoSignatures()
    {
        Assert.IsEmpty(Verify(Package(null)));
    }

    [TestMethod]
    public void AChangedFile_IsContentChanged()
    {
        byte[] package = Package(Signatures(new Signer()), content: StoredContent.Replace("<o:body/>", "<o:body> </o:body>", StringComparison.Ordinal));
        DigitalSignature signature = Verify(package).Single();

        AssertInvalid(signature, SignatureProblemKind.ContentChanged, "content.xml");
        Assert.AreEqual("content.xml", signature.UncoveredParts.Single());
        Assert.IsFalse(signature.Problems.Any(static problem => problem.Kind == SignatureProblemKind.IncompleteCoverage), Describe(signature));
    }

    [TestMethod]
    public void ARemovedFile_IsContentChanged()
    {
        AssertInvalid(Verify(Package(Signatures(new Signer()), withData: false)).Single(), SignatureProblemKind.ContentChanged, "Object 1/data.bin");
    }

    [TestMethod]
    [DataRow("Pictures/added.png")]
    [DataRow("META-INF/other.xml")]
    public void AnAddedFile_IsIncompleteCoverage(string name)
    {
        DigitalSignature signature = Verify(Package(Signatures(new Signer()), extra: name)).Single();

        AssertInvalid(signature, SignatureProblemKind.IncompleteCoverage);
        Assert.AreEqual(name, signature.UncoveredParts.Single());
    }

    [TestMethod]
    public void AnotherSignatureFile_NeedNotBeSigned()
    {
        Assert.AreEqual(SignatureValidity.Valid, Verify(Package(Signatures(new Signer()), extra: "META-INF/macrosignatures.xml")).Single().Validity);
    }

    [TestMethod]
    public void TwoSigners_AreVerifiedByThemselves()
    {
        IReadOnlyList<DigitalSignature> signatures = Verify(Package(Signatures(new Signer(), new Signer { Certificate = OtherRsaCertificate })));

        Assert.HasCount(2, signatures);
        Assert.AreEqual(SignatureValidity.Valid, signatures[0].Validity, Describe(signatures[0]));
        AssertInvalid(signatures[1], SignatureProblemKind.SignatureValueInvalid);
    }

    [TestMethod]
    public void NamespacesOfTheRoot_AreInScopeOfTheCanonicalForm()
    {
        string signed = Signatures(new Signer { InheritedNamespace = " xmlns:x=\"urn:x\"" });
        string declared = signed.Replace("<document-signatures ", "<document-signatures xmlns:x=\"urn:x\" ", StringComparison.Ordinal);

        Assert.AreEqual(SignatureValidity.Valid, Verify(Package(declared)).Single().Validity);
        AssertInvalid(Verify(Package(signed)).Single(), SignatureProblemKind.SignatureValueInvalid);
    }

    [TestMethod]
    public void UnsignedProperties_AreNotReported()
    {
        DigitalSignature signature = Verify(Package(Signatures(new Signer { SignsProperties = false }))).Single();

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
        Assert.IsNull(signature.SigningTime);
        Assert.IsNull(signature.Comments);
    }

    [TestMethod]
    public void AnUntrustedSigner_IsInvalid()
    {
        AssertInvalid(Verify(Package(Signatures(new Signer())), isTrusted: false).Single(), SignatureProblemKind.CertificateUntrusted);
    }

    [TestMethod]
    [DataRow("https://example.com/content.xml")]
    [DataRow("/content.xml")]
    [DataRow("//host/content.xml")]
    [DataRow("content.xml?x")]
    [DataRow("content.xml#x")]
    public void AReferenceThatIsNotAPath_IsMalformed(string uri)
    {
        var signer = new Signer();
        signer.Files.Add(File(uri, s_data));

        AssertInvalid(Verify(Package(Signatures(signer))).Single(), SignatureProblemKind.MalformedSignature);
    }

    [TestMethod]
    public void ARepeatedReference_IsMalformed()
    {
        var signer = new Signer();
        signer.Files.Add(signer.Files[^1]);

        AssertInvalid(Verify(Package(Signatures(signer))).Single(), SignatureProblemKind.MalformedSignature);
    }

    [TestMethod]
    public void AForbiddenTransform_IsMalformed()
    {
        var signer = new Signer();
        signer.Files[^1] = File("Object%201/data.bin", s_data, "<Transforms><Transform Algorithm=\"http://www.w3.org/TR/1999/REC-xslt-19991116\"></Transform></Transforms>");

        AssertInvalid(Verify(Package(Signatures(signer))).Single(), SignatureProblemKind.MalformedSignature);
    }

    [TestMethod]
    public void ASignatureWithoutFiles_IsMalformed()
    {
        var signer = new Signer();
        signer.Files.Clear();

        AssertInvalid(Verify(Package(Signatures(signer))).Single(), SignatureProblemKind.MalformedSignature);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<a/>")]
    [DataRow("<document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\"/>")]
    [DataRow("<document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\"><x/></document-signatures>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e 'x'>]><document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\">&e;</document-signatures>")]
    public void AFileThatIsNotAListOfSignatures_IsOneInvalidSignature(string text)
    {
        AssertInvalid(Verify(Package(text)).Single(), SignatureProblemKind.MalformedSignature);
    }

    [TestMethod]
    public void AnEncryptedFile_IsUnsupported()
    {
        string manifest = Manifest.Replace(
            "manifest:media-type=\"\"/>",
            "manifest:media-type=\"\" manifest:size=\"4\"><manifest:encryption-data><manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"AAAAAAAAAAAAAAAAAAAAAA==\"/>"
            + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"1000\" manifest:salt=\"AAAAAAAAAAAAAAAAAAAAAA==\"/></manifest:encryption-data></manifest:file-entry>",
            StringComparison.Ordinal);
        var signer = new Signer();
        signer.Files[1] = File("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest));
        DigitalSignature signature = Verify(Package(Signatures(signer), manifest: manifest)).Single();

        Assert.AreEqual(SignatureValidity.Unsupported, signature.Validity, Describe(signature));
        Assert.IsFalse(signature.CoversDocument);
    }

    [TestMethod]
    [Requirement("FR-SEC-230")]
    public void TooManySignatures_AreRefused()
    {
        string text = "<document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\">"
            + string.Concat(Enumerable.Repeat("<Signature xmlns=\"" + Dsig + "\"/>", 65)) + "</document-signatures>";

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Verify(Package(text)));
    }

    [TestMethod]
    public void TheCollection_ListsThem()
    {
        IReadOnlyList<DigitalSignature> found = Verify(Package(Signatures(new Signer())));
        using var presentation = PowerSharp.Presentation.Create();
        presentation.Security.Signatures.FileSignatures = _ => found;

        Assert.AreSame(found[0], Assert.ContainsSingle(presentation.Security.Signatures));
        presentation.Security.Signatures.Clear();
        Assert.IsEmpty(presentation.Security.Signatures);
    }
}
