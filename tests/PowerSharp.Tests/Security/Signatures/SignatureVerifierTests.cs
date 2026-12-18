// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// Tests of <see cref="SignatureVerifier"/> (T32.05.05, FR-SEC-115, FR-SEC-119, FR-SEC-121): signed packages built in the test with a test root CA,
/// an intermediate CA and leaf certificates that are valid, expired, short-lived or issued by a CA the policy does not trust; the chain is built under
/// the caller's policy at the time of a trusted time-stamp or at the verification time, nothing is fetched, and each signature reports its validity,
/// problems, algorithms and coverage. Expected values are the literals of the inputs (names, algorithm URIs of XML-DSig and RFC 9231, times).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-115")]
[Requirement("FR-SEC-119")]
[Requirement("FR-SEC-121")]
public sealed class SignatureVerifierTests
{
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CoreRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string OriginRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string OriginType = "application/vnd.openxmlformats-package.digital-signature-origin";
    private const string SignatureType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string CoreType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string HmacSha256 = "http://www.w3.org/2001/04/xmldsig-more#hmac-sha256";

    private static readonly string[] s_presentationPart = ["/ppt/presentation.xml"];
    private static readonly string[] s_corePart = ["/docProps/core.xml"];
    private static readonly string[] s_bothParts = ["/ppt/presentation.xml", "/docProps/core.xml"];

    private static readonly DateTimeOffset s_verificationTime = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_signingTime = new(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_timestampTime = new(2026, 12, 2, 9, 31, 0, TimeSpan.Zero);

    private static readonly Lazy<Authority> s_root = new(static () => Authority.Root("CN=PowerSharp Test Root CA"));
    private static readonly Lazy<Authority> s_intermediate = new(static () => s_root.Value.IssueAuthority("CN=PowerSharp Test Issuing CA"));
    private static readonly Lazy<Authority> s_otherRoot = new(static () => Authority.Root("CN=PowerSharp Test Other Root CA"));
    private static readonly Lazy<Leaf> s_valid = new(static () => s_root.Value.IssueLeaf("CN=Valid Signer", new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    private static readonly Lazy<Leaf> s_expired = new(static () => s_root.Value.IssueLeaf("CN=Expired Signer", new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)));
    private static readonly Lazy<Leaf> s_shortLived = new(static () => s_root.Value.IssueLeaf("CN=Short-lived Signer", new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero)));
    private static readonly Lazy<Leaf> s_untrusted = new(static () => s_otherRoot.Value.IssueLeaf("CN=Untrusted Signer", new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    private static readonly Lazy<Leaf> s_issued = new(static () => s_intermediate.Value.IssueLeaf("CN=Issued Signer", new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));

    // ---- the test PKI ----

    private sealed class Authority(X509Certificate2 certificate)
    {
        public X509Certificate2 Certificate { get; } = certificate;

        public static Authority Root(string name)
        {
            using var key = RSA.Create(2048);
            CertificateRequest request = AuthorityRequest(name, key);
            return new Authority(request.CreateSelfSigned(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2036, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        }

        public Authority IssueAuthority(string name)
        {
            using var key = RSA.Create(2048);
            CertificateRequest request = AuthorityRequest(name, key);
            using X509Certificate2 issued = request.Create(Certificate, new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero), [0x10, 0x01]);
            return new Authority(issued.CopyWithPrivateKey(key));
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

        private static CertificateRequest AuthorityRequest(string name, RSA key)
        {
            var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            return request;
        }
    }

    private sealed class Leaf(RSA key, X509Certificate2 certificate)
    {
        public X509Certificate2 Certificate { get; } = certificate;

        public Func<byte[], byte[]> Sign => data => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    // ---- packages ----

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _source = new MemoryStream(builder.Build(), writable: false);
            Package = OpcPackage.Open(_source, new PackageReadOptions(), Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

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

    // A deck with a presentation part (the signed content) and core properties (not signed), and one signature part per XML text given.
    private static OpcBuilder Deck(string presentationXml = PresentationXml, params string[] signatures)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml");
        builder.AddPackageRelationship(CoreRelationship, "docProps/core.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationType, presentationXml);
        builder.AddPart("/docProps/core.xml", CoreType, "<cp:coreProperties xmlns:cp=\"urn:cp\"/>");
        if (signatures.Length > 0)
        {
            builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
            var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
            for (int i = 0; i < signatures.Length; i++)
            {
                origin.AddRelationship(SignatureRelationship, "sig" + (i + 1) + ".xml");
            }

            builder.AddPart(origin);
            for (int i = 0; i < signatures.Length; i++)
            {
                builder.AddPart("/_xmlsignatures/sig" + (i + 1) + ".xml", SignatureType, signatures[i]);
            }
        }

        return builder;
    }

    private static TestSignatureBuilder Signer(bool timestamp = false)
    {
        var builder = new TestSignatureBuilder { Timestamp = timestamp };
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

    private static string Describe(DigitalSignature signature)
    {
        return signature.Validity + " [" + string.Join(", ", signature.Problems) + "]";
    }

    private static SignatureProblemKind[] Kinds(DigitalSignature signature)
    {
        return [.. signature.Problems.Select(static p => p.Kind)];
    }

    // ---- valid, expired and untrusted leaves ----

    [TestMethod]
    public void ValidLeaf_IsValidAndReportsTheSignature()
    {
        DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value));

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
        Assert.IsEmpty(signature.Problems);
        Assert.AreEqual(SignatureKind.OpcXmlDsig, signature.Kind);
        Assert.AreEqual(s_valid.Value.Certificate.Thumbprint, signature.Certificate!.Thumbprint);
        Assert.AreEqual("http://www.w3.org/2001/04/xmldsig-more#rsa-sha256", signature.SignatureAlgorithm);
        Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#sha256", signature.DigestAlgorithm);
        Assert.AreEqual(s_signingTime, signature.SigningTime);
        Assert.AreEqual("Approved", signature.Comments);
        Assert.AreEqual(XadesLevel.BaselineB, signature.XadesLevel);
        Assert.IsNull(signature.Timestamp);
        CollectionAssert.AreEqual(s_presentationPart, signature.CoveredParts.ToArray());
        CollectionAssert.AreEqual(s_corePart, signature.UncoveredParts.ToArray());
    }

    [TestMethod]
    public void ExpiredLeaf_IsInvalidAsExpired()
    {
        DigitalSignature signature = VerifyOne(SignedBy(s_expired.Value));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateExpired }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void LeafOfAnUntrustedCa_IsInvalidAsUntrusted()
    {
        DigitalSignature signature = VerifyOne(SignedBy(s_untrusted.Value));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateUntrusted }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void SelfSignedCertificateWithoutCallerTrust_IsUntrusted()
    {
        // The certificate of the test signer is self-signed; the caller trusts only the test root.
        DigitalSignature signature = VerifyOne(Signer().Build());

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.Contains(Kinds(signature), SignatureProblemKind.CertificateUntrusted);
    }

    [TestMethod]
    public void TrustedAnchor_IsTheCallersChoice()
    {
        // The leaf of the other CA becomes valid once the caller trusts that CA.
        DigitalSignature signature = VerifyOne(SignedBy(s_untrusted.Value), Options(Trusting(s_otherRoot.Value.Certificate)));

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
    }

    [TestMethod]
    public void IntermediateInKeyInfo_CompletesTheChainAndTheLeafSigns()
    {
        // The intermediate is written before the leaf: the signer is the certificate that issues no other, not the first one.
        string intermediate = Convert.ToBase64String(s_intermediate.Value.Certificate.RawData);
        string xml = SignedBy(s_issued.Value).Replace("<X509Data><X509Certificate>", "<X509Data><X509Certificate>" + intermediate + "</X509Certificate><X509Certificate>", StringComparison.Ordinal);

        DigitalSignature signature = VerifyOne(xml);

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
        Assert.AreEqual(s_issued.Value.Certificate.Thumbprint, signature.Certificate!.Thumbprint);
    }

    [TestMethod]
    public void MissingIntermediate_IsUntrusted()
    {
        DigitalSignature signature = VerifyOne(SignedBy(s_issued.Value));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateUntrusted }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void IntermediateFromTheCallersExtraStore_CompletesTheChain()
    {
        X509ChainPolicy policy = Trusting(s_root.Value.Certificate);
        policy.ExtraStore.Add(s_intermediate.Value.Certificate);

        Assert.AreEqual(SignatureValidity.Valid, VerifyOne(SignedBy(s_issued.Value), Options(policy)).Validity);
    }

    // ---- the time of evaluation ----

    [TestMethod]
    public void LeafExpiredSinceATrustedTimestamp_IsValidAtTheTimestamp()
    {
        // The leaf expired on 2026-12-05; the time-stamp of 2026-12-02 is trusted, so the chain is evaluated then, not on 2026-12-10.
        DigitalSignature signature = VerifyOne(SignedBy(s_shortLived.Value, Signer(timestamp: true)), Options(Trusting(s_root.Value.Certificate, TsaCertificate)));

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
        Assert.AreEqual(XadesLevel.BaselineT, signature.XadesLevel);
        Assert.IsNotNull(signature.Timestamp);
        Assert.IsTrue(signature.Timestamp.IsTrusted);
        Assert.AreEqual(s_timestampTime, signature.Timestamp.Time);
        Assert.AreEqual(HashAlgorithmName.SHA256, signature.Timestamp.HashAlgorithm);
        Assert.AreEqual(TsaCertificate.Thumbprint, signature.Timestamp.Authority!.Thumbprint);
    }

    [TestMethod]
    public void TimestampOfAnUntrustedAuthority_IsNotUsed()
    {
        // The token verifies, but the caller does not trust its authority: the chain is evaluated at the verification time, when the leaf is expired.
        DigitalSignature signature = VerifyOne(SignedBy(s_shortLived.Value, Signer(timestamp: true)));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEquivalent(new[] { SignatureProblemKind.TimestampUntrusted, SignatureProblemKind.CertificateExpired }, Kinds(signature), Describe(signature));
        Assert.IsFalse(signature.Timestamp!.IsTrusted);
    }

    [TestMethod]
    public void ClaimedSigningTime_IsNotATrustedTime()
    {
        // Without a time-stamp the claimed signing time (2026-12-02) is not used: the leaf is evaluated at the verification time.
        DigitalSignature signature = VerifyOne(SignedBy(s_shortLived.Value));

        Assert.AreEqual(s_signingTime, signature.SigningTime);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateExpired }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void VerificationTime_IsTheCallersChoice()
    {
        VerificationOptions before = Options() with { VerificationTime = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero) };

        Assert.AreEqual(SignatureValidity.Valid, VerifyOne(SignedBy(s_shortLived.Value), before).Validity);
    }

    [TestMethod]
    public void VerificationTime_DefaultsToTheClockOfTheOperation()
    {
        // A clock at 2026-11-15 makes the short-lived leaf valid; nothing reads the wall clock.
        using var run = new Run(Deck(PresentationXml, SignedBy(s_shortLived.Value)));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), timeProvider: new FixedTime(new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero)));

        DigitalSignature signature = SignatureVerifier.Verify(run.Package, new VerificationOptions { ChainPolicy = Trusting(s_root.Value.Certificate) }, scope).Single();

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
    }

    // ---- no network ----

    [TestMethod]
    public void Policy_WithoutCallerPolicy_IsSystemTrustWithOfflineRevocationAndNoDownloads()
    {
        X509ChainPolicy policy = SignatureVerifier.CreatePolicy(null, s_verificationTime);

        Assert.AreEqual(X509ChainTrustMode.System, policy.TrustMode);
        Assert.AreEqual(X509RevocationMode.Offline, policy.RevocationMode);
        Assert.IsTrue(policy.DisableCertificateDownloads);
        Assert.IsFalse(policy.VerificationTimeIgnored);
        Assert.AreEqual(s_verificationTime.UtcDateTime, policy.VerificationTime.ToUniversalTime());
    }

    [TestMethod]
    public void Policy_OfACallerAskingForOnlineChecks_FetchesNothingAndIsNotChanged()
    {
        var caller = new X509ChainPolicy { RevocationMode = X509RevocationMode.Online, DisableCertificateDownloads = false, TrustMode = X509ChainTrustMode.CustomRootTrust };
        caller.CustomTrustStore.Add(s_root.Value.Certificate);

        X509ChainPolicy policy = SignatureVerifier.CreatePolicy(caller, s_verificationTime);

        Assert.AreEqual(X509RevocationMode.Offline, policy.RevocationMode);
        Assert.IsTrue(policy.DisableCertificateDownloads);
        Assert.AreEqual(X509ChainTrustMode.CustomRootTrust, policy.TrustMode);
        Assert.HasCount(1, policy.CustomTrustStore);
        Assert.AreEqual(X509RevocationMode.Online, caller.RevocationMode);
        Assert.IsFalse(caller.DisableCertificateDownloads);
    }

    [TestMethod]
    public void OfflineRevocationWithoutData_IsUnverified()
    {
        // The test certificates name no revocation source and the caller supplied no revocation data: the status cannot be known offline.
        X509ChainPolicy policy = Trusting(s_root.Value.Certificate);
        policy.RevocationMode = X509RevocationMode.Online;

        DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value), Options(policy));

        Assert.AreEqual(SignatureValidity.Unverified, signature.Validity, Describe(signature));
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.RevocationUnknown }, Kinds(signature));
    }

    // ---- what the signature reports ----

    [TestMethod]
    public void TamperedPart_IsContentChangedForThatPart()
    {
        DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value), presentationXml: "<p:presentation xmlns:p=\"urn:p\" changed=\"1\"/>");

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.AreEqual(SignatureProblemKind.ContentChanged, signature.Problems.Single().Kind, Describe(signature));
        Assert.AreEqual("/ppt/presentation.xml", signature.Problems.Single().Part);
        Assert.IsEmpty(signature.CoveredParts);
        CollectionAssert.AreEqual(s_bothParts, signature.UncoveredParts.ToArray());
    }

    [TestMethod]
    public void SignatureValueOfAnotherKey_IsSignatureValueInvalid()
    {
        // Signed with the key of the expired leaf, but the KeyInfo and the signed properties name the valid one.
        string xml = Signer().Build(s_expired.Value.Sign, s_valid.Value.Certificate);

        DigitalSignature signature = VerifyOne(xml);

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.SignatureValueInvalid }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void MissingCertificate_IsUnverified()
    {
        string xml = SignedBy(s_valid.Value);
        int start = xml.IndexOf("<KeyInfo>", StringComparison.Ordinal);
        int end = xml.IndexOf("</KeyInfo>", StringComparison.Ordinal) + "</KeyInfo>".Length;

        DigitalSignature signature = VerifyOne(xml[..start] + xml[end..]);

        Assert.AreEqual(SignatureValidity.Unverified, signature.Validity, Describe(signature));
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateMissing }, Kinds(signature));
        Assert.IsNull(signature.Certificate);
    }

    [TestMethod]
    public void CertificateThatIsNotDer_IsMissing()
    {
        string xml = SignedBy(s_valid.Value);
        int start = xml.IndexOf("<X509Certificate>", StringComparison.Ordinal) + "<X509Certificate>".Length;
        int end = xml.IndexOf("</X509Certificate>", StringComparison.Ordinal);

        DigitalSignature signature = VerifyOne(xml[..start] + "AAAA" + xml[end..]);

        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateMissing }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void SignedPropertiesForAnotherCertificate_IsCertificateMismatch()
    {
        TestSignatureBuilder builder = Signer();
        builder.CertificateForDigest = s_expired.Value.Certificate;

        DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value, builder));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.CertificateMismatch }, Kinds(signature), Describe(signature));
    }

    [TestMethod]
    public void Sha1Digest_IsWeakAndFailsWhenNotAllowed()
    {
        TestSignatureBuilder builder = Signer();
        builder.ReferenceDigest = Sha1;
        string xml = SignedBy(s_valid.Value, builder);

        using var allowed = new Run(Deck(PresentationXml, xml));
        DigitalSignature weak = allowed.Verify(Options()).Single();
        DigitalSignature rejected = VerifyOne(xml, Options(allowSha1: false));

        Assert.AreEqual(SignatureValidity.Valid, weak.Validity, Describe(weak));
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.WeakAlgorithm }, Kinds(weak));
        CollectionAssert.Contains(allowed.Codes, "PS3205");
        Assert.AreEqual(SignatureValidity.Invalid, rejected.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.WeakAlgorithm }, Kinds(rejected));
    }

    [TestMethod]
    public void UnsupportedSignatureMethod_IsUnsupported()
    {
        TestSignatureBuilder builder = Signer();
        builder.SignatureMethod = HmacSha256;

        using var run = new Run(Deck(PresentationXml, SignedBy(s_valid.Value, builder)));
        DigitalSignature signature = run.Verify(Options()).Single();

        Assert.AreEqual(SignatureValidity.Unsupported, signature.Validity, Describe(signature));
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.UnsupportedAlgorithm }, Kinds(signature));
        Assert.AreEqual(HmacSha256, signature.SignatureAlgorithm);
        CollectionAssert.Contains(run.Codes, "PS3204");
    }

    [TestMethod]
    public void WrappedObject_IsMalformed()
    {
        // A second element with the identifier of the package object: the signature is rejected as a whole (FR-SEC-234).
        TestSignatureBuilder builder = Signer();
        builder.ExtraSignatureContent = "<Object Id=\"idPackageObject\"><Manifest></Manifest></Object>";

        DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value, builder));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.Contains(Kinds(signature), SignatureProblemKind.MalformedSignature, Describe(signature));
        Assert.IsEmpty(signature.CoveredParts);
    }

    [TestMethod]
    public void TimestampOverAnotherValue_IsInvalid()
    {
        TestSignatureBuilder builder = Signer(timestamp: true);
        builder.TimestampOverOtherData = true;

        DigitalSignature signature = VerifyOne(SignedBy(s_valid.Value, builder), Options(Trusting(s_root.Value.Certificate, TsaCertificate)));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        CollectionAssert.AreEqual(new[] { SignatureProblemKind.TimestampInvalid }, Kinds(signature), Describe(signature));
        Assert.IsNull(signature.Timestamp);
    }

    [TestMethod]
    public void SignaturePartThatIsNotXml_IsReportedInvalid()
    {
        using var run = new Run(Deck(PresentationXml, SignedBy(s_valid.Value), "not xml"));

        IReadOnlyList<DigitalSignature> signatures = run.Verify(Options());

        Assert.HasCount(2, signatures);
        Assert.AreEqual(SignatureValidity.Valid, signatures[0].Validity, Describe(signatures[0]));
        Assert.AreEqual(SignatureValidity.Invalid, signatures[1].Validity);
        Assert.AreEqual(SignatureProblemKind.MalformedSignature, signatures[1].Problems.Single().Kind);
        Assert.AreEqual("/_xmlsignatures/sig2.xml", signatures[1].Problems.Single().Part);
        Assert.IsNull(signatures[1].Certificate);
        CollectionAssert.AreEqual(s_bothParts, signatures[1].UncoveredParts.ToArray());
    }

    [TestMethod]
    public void SignaturesAreReportedInTheOrderOfTheOrigin()
    {
        using var run = new Run(Deck(PresentationXml, SignedBy(s_expired.Value), SignedBy(s_valid.Value)));

        IReadOnlyList<DigitalSignature> signatures = run.Verify(Options());

        Assert.HasCount(2, signatures);
        Assert.AreEqual(s_expired.Value.Certificate.Thumbprint, signatures[0].Certificate!.Thumbprint);
        Assert.AreEqual(SignatureValidity.Invalid, signatures[0].Validity);
        Assert.AreEqual(SignatureValidity.Valid, signatures[1].Validity);
    }

    [TestMethod]
    public void UnsignedPackage_HasNoSignatures()
    {
        using var run = new Run(Deck());

        Assert.IsEmpty(run.Verify(null));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void CallerPolicy_IsNotChanged()
    {
        X509ChainPolicy policy = Trusting(s_root.Value.Certificate);

        _ = VerifyOne(SignedBy(s_issued.Value), Options(policy));

        Assert.IsEmpty(policy.ExtraStore);
        Assert.AreEqual(X509RevocationMode.NoCheck, policy.RevocationMode);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        using var run = new Run(Deck());

        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureVerifier.Verify(null!, null, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureVerifier.Verify(run.Package, null, null!));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
