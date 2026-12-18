// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="SignatureAlgorithms"/> and the signature value of <see cref="SignedInfoVerifier"/> (T32.05.03, FR-SEC-113, FR-SEC-114,
/// SR-SEC-011): every supported signature method verifies a signature that the test signer made with keys generated here; SHA-1 verifies with PS3205
/// and fails when disallowed; unknown algorithms are unsupported with PS3204. The identifiers are the literals of XML-DSig, the XML Encryption
/// recommendation and RFC 9231.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-113")]
[Requirement("FR-SEC-114")]
[Requirement("SR-SEC-011")]
public sealed class SignatureAlgorithmsTests
{
    private const string RsaSha1 = "http://www.w3.org/2000/09/xmldsig#rsa-sha1";
    private const string RsaSha384 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha384";
    private const string RsaSha512 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512";
    private const string EcdsaSha1 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha1";
    private const string EcdsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256";
    private const string EcdsaSha384 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384";
    private const string EcdsaSha512 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512";
    private const string Sha256RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha256-rsa-MGF1";
    private const string Sha384RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha384-rsa-MGF1";
    private const string Sha512RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha512-rsa-MGF1";
    private const string Sha1RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha1-rsa-MGF1";
    private const string RsaPssUri = "http://www.w3.org/2007/05/xmldsig-more#rsa-pss";
    private const string Pss = "http://www.w3.org/2007/05/xmldsig-more#";
    private const string HmacSha256 = "http://www.w3.org/2001/04/xmldsig-more#hmac-sha256";
    private const string DsaSha1 = "http://www.w3.org/2000/09/xmldsig#dsa-sha1";
    private const string Md5 = "http://www.w3.org/2001/04/xmldsig-more#md5";

    private static SignedInfoVerification Verify(string xml, X509Certificate2? certificate, out OperationScope scope)
    {
        scope = Scope(out _);
        LocatedSignature signature = Load(xml);
        return SignedInfoVerifier.Verify(signature, ReferenceGuard.Create(signature), certificate, scope);
    }

    private static SignedInfoVerification Verify(string xml, X509Certificate2? certificate)
    {
        SignedInfoVerification verification = Verify(xml, certificate, out OperationScope scope);
        scope.Dispose();
        return verification;
    }

    private static string Describe(SignedInfoVerification verification)
    {
        return verification.Status + " " + verification.SignatureValue + " [" + string.Join(", ", verification.References.Select(static r => r.Status + "/" + r.GuardViolation)) + "]";
    }

    // ---- each algorithm, signed by the test signer ----

    [TestMethod]
    [DataRow(RsaSha256, "SHA256")]
    [DataRow(RsaSha384, "SHA384")]
    [DataRow(RsaSha512, "SHA512")]
    [DataRow(RsaSha1, "SHA1")]
    public void RsaPkcs1_SignatureMadeByTheTestSigner_IsValid(string method, string hash)
    {
        var builder = new TestSignatureBuilder { SignatureMethod = method };
        string xml = builder.Build(RsaPkcs1(new HashAlgorithmName(hash)), RsaCertificate);

        SignedInfoVerification verification = Verify(xml, RsaCertificate);

        Assert.IsTrue(verification.IsValid, Describe(verification));
        Assert.AreEqual(SignatureKeyKind.RsaPkcs1, verification.SignatureMethod!.Kind);
        Assert.AreEqual(hash, verification.SignatureMethod.Digest.Name.Name);
    }

    [TestMethod]
    [DataRow(Sha256RsaMgf1, "SHA256")]
    [DataRow(Sha384RsaMgf1, "SHA384")]
    [DataRow(Sha512RsaMgf1, "SHA512")]
    [DataRow(Sha1RsaMgf1, "SHA1")]
    public void RsaPss_SignatureMadeByTheTestSigner_IsValid(string method, string hash)
    {
        var builder = new TestSignatureBuilder { SignatureMethod = method };
        string xml = builder.Build(RsaPss(new HashAlgorithmName(hash)), RsaCertificate);

        SignedInfoVerification verification = Verify(xml, RsaCertificate);

        Assert.IsTrue(verification.IsValid, Describe(verification));
        Assert.AreEqual(SignatureKeyKind.RsaPss, verification.SignatureMethod!.Kind);
    }

    [TestMethod]
    [DataRow("", "SHA256")]
    [DataRow("<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><DigestMethod Algorithm=\"" + Sha384 + "\"></DigestMethod></pss:RSAPSSParams>", "SHA384")]
    [DataRow(
        "<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><DigestMethod Algorithm=\"" + Sha512 + "\"></DigestMethod>"
        + "<pss:MaskGenerationFunction Algorithm=\"" + Pss + "MGF1\"><DigestMethod Algorithm=\"" + Sha512 + "\"></DigestMethod></pss:MaskGenerationFunction>"
        + "<pss:SaltLength>64</pss:SaltLength><pss:TrailerField>1</pss:TrailerField></pss:RSAPSSParams>",
        "SHA512")]
    public void RsaPssWithParameters_SignatureMadeByTheTestSigner_IsValid(string parameters, string hash)
    {
        var builder = new TestSignatureBuilder { SignatureMethod = RsaPssUri, SignatureMethodContent = parameters };
        string xml = builder.Build(RsaPss(new HashAlgorithmName(hash)), RsaCertificate);

        SignedInfoVerification verification = Verify(xml, RsaCertificate);

        Assert.IsTrue(verification.IsValid, Describe(verification));
        Assert.AreEqual(hash, verification.SignatureMethod!.Digest.Name.Name);
    }

    [TestMethod]
    [DataRow("nistP256", EcdsaSha256, "SHA256")]
    [DataRow("nistP384", EcdsaSha384, "SHA384")]
    [DataRow("nistP521", EcdsaSha512, "SHA512")]
    [DataRow("nistP256", EcdsaSha1, "SHA1")]
    public void Ecdsa_SignatureMadeByTheTestSigner_IsValid(string curveName, string method, string hash)
    {
        var curve = ECCurve.CreateFromFriendlyName(curveName);
        var builder = new TestSignatureBuilder { SignatureMethod = method };
        string xml = builder.Build(Ecdsa(curve, new HashAlgorithmName(hash)), EcCertificate(curve));

        SignedInfoVerification verification = Verify(xml, EcCertificate(curve));

        Assert.IsTrue(verification.IsValid, Describe(verification));
        Assert.AreEqual(SignatureKeyKind.Ecdsa, verification.SignatureMethod!.Kind);
    }

    [TestMethod]
    public void ExclusiveCanonicalizationOfSignedInfo_IsApplied()
    {
        // SignedInfo declares the only namespace it uses, so its exclusive canonical form is the text as written.
        var builder = new TestSignatureBuilder { Canonicalization = ExcC14N };

        Assert.IsTrue(Verify(builder.Build(), RsaCertificate).IsValid);
    }

    [TestMethod]
    public void SignedInfoThatInheritsItsNamespace_IsCanonicalizedWithIt()
    {
        // The canonical form of a SignedInfo that does not declare the XML-DSig namespace itself carries the declaration of the Signature.
        var builder = new TestSignatureBuilder { SignedInfoDeclaresNamespace = false };

        Assert.IsTrue(Verify(builder.Build(), RsaCertificate).IsValid);
    }

    [TestMethod]
    public void TestSigner_IsAcceptedBySignedXml()
    {
        // The oracle of the test signer: System.Security.Cryptography.Xml verifies the same signature on its own.
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(new TestSignatureBuilder().Build());
        var signedXml = new SignedXml(document);
        signedXml.LoadXml(document.DocumentElement!);

        Assert.IsTrue(signedXml.CheckSignature(RsaCertificate, verifySignatureOnly: true));
    }

    // ---- invalid values and keys ----

    [TestMethod]
    public void ChangedSignedInfo_IsInvalid()
    {
        string xml = new TestSignatureBuilder().Build().Replace(RsaSha256, RsaSha512, StringComparison.Ordinal);

        Assert.AreEqual(SignatureValueStatus.Invalid, Verify(xml, RsaCertificate).SignatureValue);
    }

    [TestMethod]
    public void OtherKey_IsInvalid()
    {
        Assert.AreEqual(SignatureValueStatus.Invalid, Verify(new TestSignatureBuilder().Build(), OtherRsaCertificate).SignatureValue);
    }

    [TestMethod]
    public void PssValueCheckedAsPkcs1_IsInvalid()
    {
        var builder = new TestSignatureBuilder { SignatureMethod = RsaSha256 };

        Assert.AreEqual(SignatureValueStatus.Invalid, Verify(builder.Build(RsaPss(HashAlgorithmName.SHA256), RsaCertificate), RsaCertificate).SignatureValue);
    }

    [TestMethod]
    public void RsaMethodWithAnEcCertificate_IsKeyMismatch()
    {
        X509Certificate2 ec = EcCertificate(ECCurve.NamedCurves.nistP256);

        Assert.AreEqual(SignatureValueStatus.KeyMismatch, Verify(new TestSignatureBuilder().Build(), ec).SignatureValue);
        Assert.AreEqual(SignatureValueStatus.KeyMismatch, Verify(new TestSignatureBuilder { SignatureMethod = EcdsaSha256 }.Build(), RsaCertificate).SignatureValue);
    }

    [TestMethod]
    public void EcdsaOnACurveOtherThanTheNistCurves_IsUnsupportedKey()
    {
        ECCurve brainpool = ECCurve.NamedCurves.brainpoolP256r1;
        X509Certificate2 certificate;
        try
        {
            certificate = EcCertificate(brainpool);
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException or CryptographicException)
        {
            Assert.Inconclusive("The platform has no brainpool curves.");
            return;
        }

        var builder = new TestSignatureBuilder { SignatureMethod = EcdsaSha256 };

        Assert.AreEqual(SignatureValueStatus.UnsupportedKey, Verify(builder.Build(Ecdsa(brainpool, HashAlgorithmName.SHA256), certificate), certificate).SignatureValue);
    }

    [TestMethod]
    public void NoCertificate_IsNotChecked()
    {
        SignedInfoVerification verification = Verify(new TestSignatureBuilder().Build(), certificate: null);

        Assert.AreEqual(SignatureValueStatus.NotChecked, verification.SignatureValue);
        Assert.IsFalse(verification.IsValid);
        Assert.IsTrue(verification.References.All(static r => r.IsValid));
    }

    [TestMethod]
    [DataRow("<SignatureValue>not*base64</SignatureValue>")]
    [DataRow("<SignatureValue><x xmlns=\"urn:x\"/></SignatureValue>")]
    [DataRow("<SignatureValue></SignatureValue>")]
    public void SignatureValueNotBase64_IsMalformed(string signatureValue)
    {
        string xml = new TestSignatureBuilder().Build();
        int start = xml.IndexOf("<SignatureValue>", StringComparison.Ordinal);
        int end = xml.IndexOf("</SignatureValue>", StringComparison.Ordinal) + "</SignatureValue>".Length;

        Assert.AreEqual(SignatureValueStatus.Malformed, Verify(xml[..start] + signatureValue + xml[end..], RsaCertificate).SignatureValue);
    }

    // ---- unsupported and malformed methods ----

    [TestMethod]
    [DataRow(HmacSha256)]
    [DataRow(DsaSha1)]
    [DataRow("http://www.w3.org/2001/04/xmldsig-more#rsa-md5")]
    [DataRow("http://www.w3.org/2007/05/xmldsig-more#sha3-256-rsa-MGF1")]
    [DataRow("urn:example:unknown")]
    public void UnknownSignatureMethod_IsUnsupportedWithPS3204(string method)
    {
        string xml = new TestSignatureBuilder { SignatureMethod = method }.Build();

        SignedInfoVerification verification = Verify(xml, RsaCertificate, out OperationScope scope);
        AlgorithmPolicyResult policy = SignatureAlgorithms.ApplyPolicy(verification.Algorithms, allowSha1: true, scope, PartName.Parse("/_xmlsignatures/sig1.xml"));

        Assert.AreEqual(SignatureMethodStatus.Unsupported, verification.SignatureMethodStatus);
        Assert.AreEqual(SignatureValueStatus.UnsupportedAlgorithm, verification.SignatureValue);
        Assert.AreEqual(AlgorithmPolicyVerdict.Unsupported, policy.Verdict);
        Assert.AreEqual(method, policy.UnsupportedAlgorithms.Single());
        scope.Dispose();
    }

    [TestMethod]
    [DataRow("<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><pss:SaltLength>20</pss:SaltLength></pss:RSAPSSParams>")]
    [DataRow("<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><pss:TrailerField>2</pss:TrailerField></pss:RSAPSSParams>")]
    [DataRow("<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><pss:MaskGenerationFunction><DigestMethod Algorithm=\"" + Sha512 + "\"></DigestMethod></pss:MaskGenerationFunction></pss:RSAPSSParams>")]
    [DataRow("<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><pss:MaskGenerationFunction Algorithm=\"urn:example:mgf2\"></pss:MaskGenerationFunction></pss:RSAPSSParams>")]
    [DataRow("<pss:RSAPSSParams xmlns:pss=\"" + Pss + "\"><DigestMethod Algorithm=\"" + Md5 + "\"></DigestMethod></pss:RSAPSSParams>")]
    public void PssParametersDotNetDoesNotApply_AreUnsupported(string parameters)
    {
        var document = new XmlDocument();
        document.LoadXml("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaPssUri + "\">" + parameters + "</SignatureMethod>");

        Assert.AreEqual(SignatureMethodStatus.Unsupported, SignatureAlgorithms.ReadSignatureMethod(document.DocumentElement!, out XmlSignatureMethod? method));
        Assert.IsNull(method);
    }

    [TestMethod]
    [DataRow("<SignatureMethod xmlns=\"" + Dsig + "\"/>")]
    [DataRow("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaSha256 + "\"><x xmlns=\"urn:x\"/></SignatureMethod>")]
    [DataRow("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaSha256 + "\">text</SignatureMethod>")]
    [DataRow("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaPssUri + "\"><x xmlns=\"urn:x\"/></SignatureMethod>")]
    [DataRow("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaPssUri + "\"><p:RSAPSSParams xmlns:p=\"" + Pss + "\"><p:SaltLength>x</p:SaltLength></p:RSAPSSParams></SignatureMethod>")]
    [DataRow("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaPssUri + "\"><p:RSAPSSParams xmlns:p=\"" + Pss + "\"><p:TrailerField>1</p:TrailerField><p:SaltLength>32</p:SaltLength></p:RSAPSSParams></SignatureMethod>")]
    public void MalformedSignatureMethod_IsMalformed(string xml)
    {
        var document = new XmlDocument();
        document.LoadXml(xml);

        Assert.AreEqual(SignatureMethodStatus.Malformed, SignatureAlgorithms.ReadSignatureMethod(document.DocumentElement!, out _));
    }

    [TestMethod]
    public void UnknownCanonicalizationOfSignedInfo_IsUnsupported()
    {
        string xml = new TestSignatureBuilder { Canonicalization = "urn:example:c14n" }.Build();

        SignedInfoVerification verification = Verify(xml, RsaCertificate);

        Assert.AreEqual(SignatureValueStatus.UnsupportedAlgorithm, verification.SignatureValue);
        Assert.IsTrue(verification.Algorithms.Any(static a => a.Uri == "urn:example:c14n" && !a.IsSupported));
    }

    // ---- digests ----

    [TestMethod]
    [DataRow(Sha1, "SHA1", 20)]
    [DataRow(Sha256, "SHA256", 32)]
    [DataRow(Sha384, "SHA384", 48)]
    [DataRow(Sha512, "SHA512", 64)]
    public void TryGetDigest_MapsTheIdentifiers(string uri, string name, int size)
    {
        Assert.IsTrue(SignatureAlgorithms.TryGetDigest(uri, out DigestAlgorithm? digest));
        Assert.AreEqual(name, digest!.Name.Name);
        Assert.AreEqual(size, digest.SizeInBytes);
        Assert.AreEqual(uri == Sha1, digest.IsSha1);
        CollectionAssert.AreEqual(Hash(uri, [1, 2, 3]), digest.HashData([1, 2, 3]));
    }

    [TestMethod]
    [DataRow(Md5)]
    [DataRow("http://www.w3.org/2001/04/xmlenc#sha384")]
    [DataRow("http://www.w3.org/2001/04/XMLENC#sha256")]
    [DataRow("")]
    public void TryGetDigest_OtherIdentifiers_AreNotDigests(string uri)
    {
        Assert.IsFalse(SignatureAlgorithms.TryGetDigest(uri, out _));
    }

    [TestMethod]
    [DataRow(Sha384)]
    [DataRow(Sha512)]
    [DataRow(Sha1)]
    public void SignedInfoReferenceDigests_AreComputedWithTheirMethod(string digest)
    {
        var builder = new TestSignatureBuilder { ReferenceDigest = digest };

        SignedInfoVerification verification = Verify(builder.Build(), RsaCertificate);

        Assert.IsTrue(verification.IsValid, Describe(verification));
        Assert.IsTrue(verification.References.All(r => r.DigestMethod == digest));
    }

    [TestMethod]
    public void UnsupportedReferenceDigest_IsUnsupportedWithPS3204()
    {
        string xml = new TestSignatureBuilder().Build().Replace(
            "<DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>",
            "<DigestMethod Algorithm=\"" + Md5 + "\"></DigestMethod><DigestValue>",
            StringComparison.Ordinal);

        SignedInfoVerification verification = Verify(xml, RsaCertificate, out OperationScope scope);
        AlgorithmPolicyResult policy = SignatureAlgorithms.ApplyPolicy(verification.Algorithms, allowSha1: true, scope, PartName.Parse("/_xmlsignatures/sig1.xml"));

        Assert.IsTrue(verification.References.All(static r => r.Status == SignedInfoReferenceStatus.UnsupportedDigestMethod));
        Assert.AreEqual(AlgorithmPolicyVerdict.Unsupported, policy.Verdict);
        CollectionAssert.AreEqual(new[] { Md5 }, policy.UnsupportedAlgorithms.ToArray());
        scope.Dispose();
    }

    // ---- the SHA-1 policy ----

    [TestMethod]
    public void Sha1Allowed_IsAcceptedWithPS3205()
    {
        using OperationScope scope = Scope(out CollectingDiagnosticsSink sink);
        AlgorithmUse[] uses = [SignatureAlgorithms.DigestUse(Sha256), SignatureAlgorithms.DigestUse(Sha1), SignatureAlgorithms.DigestUse(Sha1)];

        AlgorithmPolicyResult result = SignatureAlgorithms.ApplyPolicy(uses, allowSha1: true, scope, PartName.Parse("/_xmlsignatures/sig1.xml"));

        Assert.AreEqual(AlgorithmPolicyVerdict.AcceptedWithSha1, result.Verdict);
        CollectionAssert.AreEqual(new[] { Sha1 }, result.Sha1Algorithms.ToArray());
        Assert.AreEqual("PS3205", sink.Diagnostics.Single().Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Diagnostics.Single().Severity);
        Assert.AreEqual("/_xmlsignatures/sig1.xml", sink.Diagnostics.Single().Location!.PartName);
    }

    [TestMethod]
    public void Sha1Disallowed_FailsWithPS3205()
    {
        using OperationScope scope = Scope(out CollectingDiagnosticsSink sink);
        string xml = new TestSignatureBuilder { SignatureMethod = RsaSha1 }.Build(RsaPkcs1(HashAlgorithmName.SHA1), RsaCertificate);
        LocatedSignature signature = Load(xml);
        SignedInfoVerification verification = SignedInfoVerifier.Verify(signature, ReferenceGuard.Create(signature), RsaCertificate, scope);

        AlgorithmPolicyResult result = SignatureAlgorithms.ApplyPolicy(verification.Algorithms, allowSha1: false, scope, signature.Part);

        // The value itself verifies; the policy is what fails the signature.
        Assert.AreEqual(SignatureValueStatus.Valid, verification.SignatureValue);
        Assert.AreEqual(AlgorithmPolicyVerdict.RejectedSha1, result.Verdict);
        CollectionAssert.AreEqual(new[] { RsaSha1 }, result.Sha1Algorithms.ToArray());
        Assert.AreEqual("PS3205", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void StrongAlgorithms_AreAcceptedWithoutDiagnostics()
    {
        using OperationScope scope = Scope(out CollectingDiagnosticsSink sink);
        LocatedSignature signature = Load(new TestSignatureBuilder().Build());
        SignedInfoVerification verification = SignedInfoVerifier.Verify(signature, ReferenceGuard.Create(signature), RsaCertificate, scope);

        AlgorithmPolicyResult result = SignatureAlgorithms.ApplyPolicy(verification.Algorithms, allowSha1: false, scope, signature.Part);

        Assert.AreEqual(AlgorithmPolicyVerdict.Accepted, result.Verdict);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.AreEqual(RsaSha256 + ", " + Sha256, string.Join(", ", verification.Algorithms.Select(static a => a.Uri).Distinct()));
    }

    [TestMethod]
    public void UnsupportedAndSha1Together_AreUnsupportedWithBothCodes()
    {
        using OperationScope scope = Scope(out CollectingDiagnosticsSink sink);
        AlgorithmUse[] uses = [SignatureAlgorithms.DigestUse(Sha1), SignatureAlgorithms.DigestUse(Md5)];

        AlgorithmPolicyResult result = SignatureAlgorithms.ApplyPolicy(uses, allowSha1: true, scope, PartName.Parse("/_xmlsignatures/sig1.xml"));

        Assert.AreEqual(AlgorithmPolicyVerdict.Unsupported, result.Verdict);
        Assert.AreEqual("PS3204, PS3205", string.Join(", ", sink.Diagnostics.Select(static d => d.Code.Value).Order(StringComparer.Ordinal)));
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics.Single(static d => d.Code.Value == "PS3204").Severity);
    }

    // ---- the structure of SignedInfo ----

    [TestMethod]
    public void SignatureNotStartingWithSignedInfoAndSignatureValue_IsSignedInfoMissing()
    {
        const string Xml = "<Signature xmlns=\"" + Dsig + "\"><SignatureValue>AAAA</SignatureValue><SignedInfo></SignedInfo></Signature>";

        SignedInfoVerification verification = Verify(Xml, RsaCertificate);

        Assert.AreEqual(SignedInfoStatus.SignedInfoMissing, verification.Status);
        Assert.AreEqual(SignatureValueStatus.Malformed, verification.SignatureValue);
    }

    [TestMethod]
    [DataRow("<CanonicalizationMethod Algorithm=\"" + C14N + "\"/><SignatureMethod Algorithm=\"" + RsaSha256 + "\"/>")]
    [DataRow("<SignatureMethod Algorithm=\"" + RsaSha256 + "\"/><CanonicalizationMethod Algorithm=\"" + C14N + "\"/><Reference URI=\"#a\"/>")]
    [DataRow("text<CanonicalizationMethod Algorithm=\"" + C14N + "\"/><SignatureMethod Algorithm=\"" + RsaSha256 + "\"/><Reference URI=\"#a\"/>")]
    public void SignedInfoNotInItsForm_IsMalformed(string content)
    {
        string xml = "<Signature xmlns=\"" + Dsig + "\"><SignedInfo>" + content + "</SignedInfo><SignatureValue>AAAA</SignatureValue></Signature>";

        Assert.AreEqual(SignedInfoStatus.Malformed, Verify(xml, RsaCertificate).Status);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        using OperationScope scope = Scope(out _);
        var document = new XmlDocument();
        document.LoadXml("<SignatureMethod xmlns=\"" + Dsig + "\" Algorithm=\"" + RsaSha256 + "\"/>");
        SignatureAlgorithms.ReadSignatureMethod(document.DocumentElement!, out XmlSignatureMethod? method);

        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureAlgorithms.ReadSignatureMethod(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureAlgorithms.VerifySignatureValue(null!, RsaCertificate, [], []));
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureAlgorithms.VerifySignatureValue(method!, null!, [], []));
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureAlgorithms.ApplyPolicy(null!, true, scope, PartName.Parse("/a.xml")));
        Assert.ThrowsExactly<ArgumentNullException>(() => SignatureAlgorithms.ApplyPolicy([], true, null!, PartName.Parse("/a.xml")));
    }
}
