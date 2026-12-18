// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests that invalid, untrusted and unverifiable signatures are never reported as trusted (T32.05.08, NFR-NFR-181, FR-SEC-119, spec 32 section 6.3):
/// a fixture set of signed packages built in the test (tampered part, altered signature value, self-signed certificate without a caller trust list,
/// expired certificate, SHA-1-only digest, missing certificate, unsupported algorithm, revocation status unknown offline) with the validity, the
/// problems and the status text that <c>DeckView</c>, reports and agent results show for each; combinations of problems; and the rule that maps every
/// kind of problem to the best validity that it allows. The test CA and its certificates are generated in the test, nothing is fetched, and the
/// expected values are literals written from the specification, not computed by the verifier.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-181")]
[Requirement("FR-SEC-119")]
public sealed class SignatureTrustTests
{
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string OriginRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string OriginType = "application/vnd.openxmlformats-package.digital-signature-origin";
    private const string SignatureType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string HmacSha256 = "http://www.w3.org/2001/04/xmldsig-more#hmac-sha256";
    private const string Md5 = "http://www.w3.org/2001/04/xmldsig-more#md5";
    private const string ChangedPresentation = "<p:presentation xmlns:p=\"urn:p\" changed=\"1\"/>";

    private static readonly DateTimeOffset s_verificationTime = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] s_fixtures =
    [
        "valid",
        "tamperedPart",
        "alteredSignatureValue",
        "truncatedSignatureValue",
        "tamperedSignedInfo",
        "selfSignedWithoutCallerTrust",
        "untrustedCa",
        "expired",
        "notYetValid",
        "sha1Allowed",
        "sha1Rejected",
        "missingCertificate",
        "revocationUnavailableOffline",
        "unsupportedSignatureMethod",
        "unsupportedManifestDigest",
        "unsupportedAndUntrusted",
        "tamperedAndMissingCertificate",
        "tamperedExpiredAndUntrusted",
    ];

    private static readonly Lazy<Authority> s_root = new(static () => Authority.Root("CN=PowerSharp Trust Test Root CA"));
    private static readonly Lazy<Authority> s_otherRoot = new(static () => Authority.Root("CN=PowerSharp Trust Test Other Root CA"));
    private static readonly Lazy<Leaf> s_valid = new(static () => s_root.Value.IssueLeaf("CN=Valid Signer", At(2026, 1, 1), At(2027, 1, 1)));
    private static readonly Lazy<Leaf> s_expired = new(static () => s_root.Value.IssueLeaf("CN=Expired Signer", At(2025, 1, 1), At(2026, 6, 1)));
    private static readonly Lazy<Leaf> s_future = new(static () => s_root.Value.IssueLeaf("CN=Future Signer", At(2026, 12, 20), At(2027, 12, 20)));
    private static readonly Lazy<Leaf> s_untrusted = new(static () => s_otherRoot.Value.IssueLeaf("CN=Untrusted Signer", At(2026, 1, 1), At(2027, 1, 1)));

    // ---- the status of each fixture ----

    [TestMethod]
    [DataRow("valid", SignatureValidity.Valid, "valid")]
    [DataRow("tamperedPart", SignatureValidity.Invalid, "invalid: ContentChanged /ppt/presentation.xml")]
    [DataRow("alteredSignatureValue", SignatureValidity.Invalid, "invalid: SignatureValueInvalid")]
    [DataRow("truncatedSignatureValue", SignatureValidity.Invalid, "invalid: SignatureValueInvalid")]
    [DataRow("tamperedSignedInfo", SignatureValidity.Invalid, "invalid: ContentChanged /_xmlsignatures/sig1.xml, SignatureValueInvalid")]
    [DataRow("untrustedCa", SignatureValidity.Invalid, "invalid: CertificateUntrusted")]
    [DataRow("expired", SignatureValidity.Invalid, "invalid: CertificateExpired")]
    [DataRow("notYetValid", SignatureValidity.Invalid, "invalid: CertificateExpired")]
    [DataRow("sha1Allowed", SignatureValidity.Valid, "valid: WeakAlgorithm")]
    [DataRow("sha1Rejected", SignatureValidity.Invalid, "invalid: WeakAlgorithm")]
    [DataRow("missingCertificate", SignatureValidity.Unverified, "unverified: CertificateMissing")]
    [DataRow("revocationUnavailableOffline", SignatureValidity.Unverified, "unverified: RevocationUnknown")]
    [DataRow("unsupportedSignatureMethod", SignatureValidity.Unsupported, "unsupported: UnsupportedAlgorithm")]
    [DataRow("unsupportedManifestDigest", SignatureValidity.Unsupported, "unsupported: UnsupportedAlgorithm")]
    [DataRow("unsupportedAndUntrusted", SignatureValidity.Invalid, "invalid: UnsupportedAlgorithm, CertificateUntrusted")]
    [DataRow("tamperedAndMissingCertificate", SignatureValidity.Invalid, "invalid: ContentChanged /ppt/presentation.xml, CertificateMissing")]
    [DataRow("tamperedExpiredAndUntrusted", SignatureValidity.Invalid, "invalid: ContentChanged /ppt/presentation.xml, CertificateUntrusted, CertificateExpired")]
    public void Fixture_ReportsTheStatusItDeserves(string name, SignatureValidity expected, string expectedText)
    {
        DigitalSignature signature = VerifyFixture(name);

        Assert.AreEqual(expected, signature.Validity, Describe(signature));
        Assert.AreEqual(expectedText, SignatureVerifier.StatusText(signature));
    }

    [TestMethod]
    public void SelfSignedCertificateWithoutCallerTrust_IsInvalidAndUntrusted()
    {
        // No caller policy: the system trust store, which does not hold the test certificate. Whatever else the platform adds about revocation, the
        // signature is invalid because of the certificate.
        DigitalSignature signature = VerifyFixture("selfSignedWithoutCallerTrust");

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity, Describe(signature));
        Assert.AreEqual(SignatureProblemKind.CertificateUntrusted, signature.Problems[0].Kind);
        Assert.StartsWith("invalid: CertificateUntrusted", SignatureVerifier.StatusText(signature), StringComparison.Ordinal);
    }

    [TestMethod]
    public void SelfSignedCertificateTheCallerTrusts_IsValid()
    {
        // The same signature becomes valid only by the caller's choice of trust anchor.
        VerificationOptions options = Options(Trusting(RsaCertificate));

        Assert.AreEqual(SignatureValidity.Valid, VerifyOne(Signer().Build(), options).Validity);
    }

    [TestMethod]
    public void EveryFixtureThatIsNotValid_IsNeverReadAsValid()
    {
        foreach (string name in s_fixtures)
        {
            DigitalSignature signature = VerifyFixture(name);
            string text = SignatureVerifier.StatusText(signature);
            bool validFixture = name is "valid" or "sha1Allowed";

            Assert.AreEqual(validFixture, signature.Validity == SignatureValidity.Valid, name + ": " + text);
            Assert.AreEqual(validFixture, text.StartsWith("valid", StringComparison.Ordinal), name + ": " + text);
        }
    }

    [TestMethod]
    public void StatusTexts_NeverImplyTrust()
    {
        // The words say what the verifier found: no text calls a signature trusted, verified (other than "unverified"), authentic or safe, and the
        // only use of "trust" is the problem that the certificate is untrusted.
        string[] implying = ["trust", "verified", "authentic", "genuine", "safe", "secure", "approved", "ok"];
        foreach (string name in s_fixtures)
        {
            string text = SignatureVerifier.StatusText(VerifyFixture(name))
                .Replace("unverified", string.Empty, StringComparison.Ordinal)
                .Replace("Untrusted", string.Empty, StringComparison.Ordinal);

            foreach (string word in implying)
            {
                Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase, name + ": " + text);
            }
        }
    }

    [TestMethod]
    public void WeakAlgorithm_IsReportedEvenWhenTheSignatureIsValid()
    {
        DigitalSignature signature = VerifyFixture("sha1Allowed");

        CollectionAssert.AreEqual(new[] { SignatureProblemKind.WeakAlgorithm }, Kinds(signature));
        Assert.AreEqual("http://www.w3.org/2000/09/xmldsig#sha1", signature.DigestAlgorithm);
    }

    [TestMethod]
    public void UnverifiableSignatures_KeepTheirCertificateOnlyWhenOneWasRead()
    {
        Assert.IsNull(VerifyFixture("missingCertificate").Certificate);
        Assert.AreEqual(s_valid.Value.Certificate.Thumbprint, VerifyFixture("revocationUnavailableOffline").Certificate!.Thumbprint);
    }

    [TestMethod]
    public void RevocationUnknown_IsUnverifiedWhetherTheCallerAskedForOfflineOrOnlineChecks()
    {
        foreach (X509RevocationMode mode in new[] { X509RevocationMode.Offline, X509RevocationMode.Online })
        {
            X509ChainPolicy policy = Trusting(s_root.Value.Certificate);
            policy.RevocationMode = mode;

            DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value), Options(policy));

            Assert.AreEqual(SignatureValidity.Unverified, signature.Validity, mode + ": " + Describe(signature));
            CollectionAssert.AreEqual(new[] { SignatureProblemKind.RevocationUnknown }, Kinds(signature), mode.ToString());
        }
    }

    [TestMethod]
    public void RevocationCheckTurnedOffByTheCaller_DoesNotMakeAnUntrustedSignatureValid()
    {
        DigitalSignature signature = VerifyOne(SignedBy(s_untrusted.Value), Options(Trusting(s_root.Value.Certificate)));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
    }

    [TestMethod]
    public void TamperedDeck_InvalidatesEverySignatureOverIt()
    {
        using var run = new Run(Deck(ChangedPresentation, SignedBy(s_valid.Value), SignedBy(s_root.Value.IssueLeaf("CN=Second Signer", At(2026, 1, 1), At(2027, 1, 1)))));

        IReadOnlyList<DigitalSignature> signatures = run.Verify(Options());

        Assert.HasCount(2, signatures);
        foreach (DigitalSignature signature in signatures)
        {
            Assert.AreEqual(SignatureValidity.Invalid, signature.Validity, Describe(signature));
            Assert.AreEqual("invalid: ContentChanged /ppt/presentation.xml", SignatureVerifier.StatusText(signature));
            Assert.IsEmpty(signature.CoveredParts);
        }
    }

    // ---- the rule that maps problems to a validity ----

    [TestMethod]
    [DataRow(SignatureProblemKind.ContentChanged, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.SignatureValueInvalid, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.MalformedSignature, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.CertificateMismatch, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.CertificateUntrusted, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.CertificateExpired, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.CertificateRevoked, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.TimestampInvalid, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.IncompleteCoverage, SignatureValidity.Invalid)]
    [DataRow(SignatureProblemKind.UnsupportedAlgorithm, SignatureValidity.Unsupported)]
    [DataRow(SignatureProblemKind.CertificateMissing, SignatureValidity.Unverified)]
    [DataRow(SignatureProblemKind.RevocationUnknown, SignatureValidity.Unverified)]
    [DataRow(SignatureProblemKind.WeakAlgorithm, SignatureValidity.Valid)]
    [DataRow(SignatureProblemKind.TimestampUntrusted, SignatureValidity.Valid)]
    public void Resolve_GivesTheBestValidityThatAProblemAllows(SignatureProblemKind kind, SignatureValidity best)
    {
        SignatureProblem[] problems = [new SignatureProblem(kind, null)];

        Assert.AreEqual(best, SignatureVerifier.Resolve(SignatureValidity.Valid, problems));
    }

    [TestMethod]
    public void Resolve_CoversEveryKindOfProblem()
    {
        // The table above names every kind: a new kind must be given its place there.
        Assert.HasCount(14, Enum.GetValues<SignatureProblemKind>());
    }

    [TestMethod]
    public void Resolve_NeverImprovesWhatTheChecksProposed()
    {
        foreach (SignatureValidity proposed in Enum.GetValues<SignatureValidity>())
        {
            foreach (SignatureProblemKind kind in Enum.GetValues<SignatureProblemKind>())
            {
                SignatureValidity result = SignatureVerifier.Resolve(proposed, [new SignatureProblem(kind, null)]);

                Assert.IsGreaterThanOrEqualTo(Rank(proposed), Rank(result), proposed + " with " + kind + " gave " + result);
            }

            Assert.AreEqual(proposed, SignatureVerifier.Resolve(proposed, []));
        }
    }

    [TestMethod]
    public void Resolve_TakesTheLeastTrustworthyOfSeveralProblems()
    {
        SignatureProblem[] unverified = [new SignatureProblem(SignatureProblemKind.CertificateMissing, null), new SignatureProblem(SignatureProblemKind.WeakAlgorithm, null)];
        SignatureProblem[] unsupported = [.. unverified, new SignatureProblem(SignatureProblemKind.UnsupportedAlgorithm, null)];
        SignatureProblem[] invalid = [.. unsupported, new SignatureProblem(SignatureProblemKind.IncompleteCoverage, null)];

        Assert.AreEqual(SignatureValidity.Unverified, SignatureVerifier.Resolve(SignatureValidity.Valid, unverified));
        Assert.AreEqual(SignatureValidity.Unsupported, SignatureVerifier.Resolve(SignatureValidity.Valid, unsupported));
        Assert.AreEqual(SignatureValidity.Invalid, SignatureVerifier.Resolve(SignatureValidity.Valid, invalid));
        Assert.AreEqual(SignatureValidity.Invalid, SignatureVerifier.Resolve(SignatureValidity.Invalid, unverified));
    }

    [TestMethod]
    public void Resolve_FailsClosedForAKindItDoesNotKnow()
    {
        var unknown = new SignatureProblem((SignatureProblemKind)999, null);

        Assert.AreEqual(SignatureValidity.Invalid, SignatureVerifier.Resolve(SignatureValidity.Valid, [unknown]));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureVerifier.Resolve(SignatureValidity.Valid, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureVerifier.StatusText(null!));
    }

    // ---- fixtures ----

    private static DigitalSignature VerifyFixture(string name)
    {
        (string signature, VerificationOptions options, string presentation) = Build(name);
        return VerifyOne(signature, options, presentation);
    }

    private static (string Signature, VerificationOptions Options, string Presentation) Build(string name)
    {
        VerificationOptions options = Options();
        string presentation = PresentationXml;
        string signature;
        switch (name)
        {
            case "valid":
                signature = SignedBy(s_valid.Value);
                break;
            case "tamperedPart":
                signature = SignedBy(s_valid.Value);
                presentation = ChangedPresentation;
                break;
            case "alteredSignatureValue":
                signature = ChangeSignatureValue(SignedBy(s_valid.Value), static bytes => [(byte)(bytes[0] ^ 0x01), .. bytes[1..]]);
                break;
            case "truncatedSignatureValue":
                signature = ChangeSignatureValue(SignedBy(s_valid.Value), static bytes => bytes[..(bytes.Length / 2)]);
                break;
            case "tamperedSignedInfo":
                signature = TamperSignedInfo(SignedBy(s_valid.Value));
                break;
            case "selfSignedWithoutCallerTrust":
                signature = Signer().Build();
                options = new VerificationOptions { VerificationTime = s_verificationTime };
                break;
            case "untrustedCa":
                signature = SignedBy(s_untrusted.Value);
                break;
            case "expired":
                signature = SignedBy(s_expired.Value);
                break;
            case "notYetValid":
                signature = SignedBy(s_future.Value);
                break;
            case "sha1Allowed":
                signature = SignedBy(s_valid.Value, Sha1Signer());
                break;
            case "sha1Rejected":
                signature = SignedBy(s_valid.Value, Sha1Signer());
                options = Options(allowSha1: false);
                break;
            case "missingCertificate":
                signature = WithoutKeyInfo(SignedBy(s_valid.Value));
                break;
            case "revocationUnavailableOffline":
                signature = SignedBy(s_valid.Value);
                X509ChainPolicy offline = Trusting(s_root.Value.Certificate);
                offline.RevocationMode = X509RevocationMode.Offline;
                options = Options(offline);
                break;
            case "unsupportedSignatureMethod":
                TestSignatureBuilder hmac = Signer();
                hmac.SignatureMethod = HmacSha256;
                signature = SignedBy(s_valid.Value, hmac);
                break;
            case "unsupportedManifestDigest":
                TestSignatureBuilder md5 = new();
                md5.ManifestReferences.Add("<Reference URI=\"" + PresentationReferenceUri + "\"><DigestMethod Algorithm=\"" + Md5 + "\"></DigestMethod><DigestValue>"
                    + Convert.ToBase64String(Hash(Sha256, System.Text.Encoding.UTF8.GetBytes(PresentationXml))) + "</DigestValue></Reference>");
                signature = SignedBy(s_valid.Value, md5);
                break;
            case "unsupportedAndUntrusted":
                TestSignatureBuilder hmacUntrusted = Signer();
                hmacUntrusted.SignatureMethod = HmacSha256;
                signature = SignedBy(s_untrusted.Value, hmacUntrusted);
                break;
            case "tamperedAndMissingCertificate":
                signature = WithoutKeyInfo(SignedBy(s_valid.Value));
                presentation = ChangedPresentation;
                break;
            case "tamperedExpiredAndUntrusted":
                signature = SignedBy(s_expired.Value);
                presentation = ChangedPresentation;
                options = Options(Trusting(s_otherRoot.Value.Certificate));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown fixture.");
        }

        return (signature, options, presentation);
    }

    // The signature value with its bytes replaced by what the change returns; the SignatureValue element is written without attributes, on one line.
    private static string ChangeSignatureValue(string xml, Func<byte[], byte[]> change)
    {
        const string Open = "<SignatureValue>";
        int start = xml.IndexOf(Open, StringComparison.Ordinal) + Open.Length;
        int end = xml.IndexOf("</SignatureValue>", StringComparison.Ordinal);
        return xml[..start] + Convert.ToBase64String(change(Convert.FromBase64String(xml[start..end]))) + xml[end..];
    }
    // A digest of SignedInfo that no longer matches: the signed object it names is unchanged, so the signature value is what fails with it.
    private static string TamperSignedInfo(string xml)
    {
        const string Marker = "URI=\"#idOfficeObject\">";
        int reference = xml.IndexOf(Marker, StringComparison.Ordinal);
        const string Open = "<DigestValue>";
        int start = xml.IndexOf(Open, reference, StringComparison.Ordinal) + Open.Length;
        int end = xml.IndexOf("</DigestValue>", start, StringComparison.Ordinal);
        byte[] digest = Convert.FromBase64String(xml[start..end]);
        digest[0] ^= 0x01;
        return xml[..start] + Convert.ToBase64String(digest) + xml[end..];
    }

    private static string WithoutKeyInfo(string xml)
    {
        int start = xml.IndexOf("<KeyInfo>", StringComparison.Ordinal);
        int end = xml.IndexOf("</KeyInfo>", StringComparison.Ordinal) + "</KeyInfo>".Length;
        return xml[..start] + xml[end..];
    }

    // A signature whose only digest algorithm is SHA-1: the manifest reference, the references of SignedInfo and (through the builder) nothing else.
    private static TestSignatureBuilder Sha1Signer()
    {
        var builder = new TestSignatureBuilder { ReferenceDigest = Sha1, CertificateDigest = Sha1 };
        builder.ManifestReferences.Add("<Reference URI=\"" + PresentationReferenceUri + "\"><DigestMethod Algorithm=\"" + Sha1 + "\"></DigestMethod><DigestValue>"
            + Convert.ToBase64String(Hash(Sha1, System.Text.Encoding.UTF8.GetBytes(PresentationXml))) + "</DigestValue></Reference>");
        return builder;
    }

    private static TestSignatureBuilder Signer()
    {
        var builder = new TestSignatureBuilder();
        builder.ManifestReferences.Add(PresentationReference());
        return builder;
    }

    private static string SignedBy(Leaf leaf, TestSignatureBuilder? builder = null)
    {
        return (builder ?? Signer()).Build(leaf.Sign, leaf.Certificate);
    }

    private static X509ChainPolicy Trusting(params X509Certificate2[] anchors)
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.AddRange(anchors);
        return policy;
    }

    private static VerificationOptions Options(X509ChainPolicy? policy = null, bool allowSha1 = true)
    {
        return new VerificationOptions { ChainPolicy = policy ?? Trusting(s_root.Value.Certificate), VerificationTime = s_verificationTime, AllowSha1 = allowSha1 };
    }

    private static DigitalSignature VerifyOne(string signatureXml, VerificationOptions? options = null, string presentationXml = PresentationXml)
    {
        using var run = new Run(Deck(presentationXml, signatureXml));
        return run.Verify(options ?? Options()).Single();
    }

    private static DateTimeOffset At(int year, int month, int day)
    {
        return new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero);
    }

    private static string Describe(DigitalSignature signature)
    {
        return signature.Validity + " [" + string.Join(", ", signature.Problems) + "]";
    }

    private static SignatureProblemKind[] Kinds(DigitalSignature signature)
    {
        return [.. signature.Problems.Select(static p => p.Kind)];
    }

    private static int Rank(SignatureValidity validity)
    {
        return validity switch
        {
            SignatureValidity.Valid => 0,
            SignatureValidity.Unverified => 1,
            SignatureValidity.Unsupported => 2,
            SignatureValidity.Invalid => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(validity), validity.ToString(), null),
        };
    }

    // A deck with a presentation part (the signed content), and one signature part per XML text given.
    private static OpcBuilder Deck(string presentationXml, params string[] signatures)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationType, presentationXml);
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
        for (int i = 0; i < signatures.Length; i++)
        {
            origin.AddRelationship(SignatureRelationship, "sig" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".xml");
        }

        builder.AddPart(origin);
        for (int i = 0; i < signatures.Length; i++)
        {
            builder.AddPart("/_xmlsignatures/sig" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".xml", SignatureType, signatures[i]);
        }

        return builder;
    }

    // ---- the test PKI ----

    private sealed class Authority(X509Certificate2 certificate)
    {
        public X509Certificate2 Certificate { get; } = certificate;

        public static Authority Root(string name)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            return new Authority(request.CreateSelfSigned(At(2024, 1, 1), At(2036, 1, 1)));
        }

        public Leaf IssueLeaf(string name, DateTimeOffset notBefore, DateTimeOffset notAfter)
        {
            var key = RSA.Create(2048);
            var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
            byte[] serial = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name))[..8];
            return new Leaf(key, request.Create(Certificate, notBefore, notAfter, serial));
        }
    }

    private sealed class Leaf(RSA key, X509Certificate2 certificate)
    {
        public X509Certificate2 Certificate { get; } = certificate;

        public Func<byte[], byte[]> Sign => data => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder)
        {
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
            _source = new MemoryStream(builder.Build(), writable: false);
            Package = OpcPackage.Open(_source, new PackageReadOptions(), Scope);
        }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public IReadOnlyList<DigitalSignature> Verify(VerificationOptions? options)
        {
            return SignatureVerifier.Verify(Package, options, Scope);
        }

        public void Dispose()
        {
            Package.Dispose();
            _source.Dispose();
            Scope.Dispose();
        }
    }
}
