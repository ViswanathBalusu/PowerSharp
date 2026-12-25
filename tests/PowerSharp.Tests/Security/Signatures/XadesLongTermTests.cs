// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;
using static PowerSharp.Tests.Security.Signatures.TimestampStageTests;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of the certificate and revocation values of B-LT signatures (T32.08.01, FR-SEC-146). Every value is made in memory; nothing is contacted.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-146")]
[Requirement("FR-SEC-121")]
public sealed class XadesLongTermTests
{
    private const string Unsigned132 = "//xd:QualifyingProperties/xd:UnsignedProperties/xd:UnsignedSignatureProperties/";
    private const string OcspSigning = "1.3.6.1.5.5.7.3.9";

    // The certificates of TestAuthority expire on 1 July 2027 and 1 January 2028, that of the time-stamping authority on 1 January 2031.
    private static readonly DateTimeOffset s_later = new(2030, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] s_properties = ["SignatureTimeStamp", "TimeStampValidationData", "CertificateValues", "RevocationValues"];

    internal static SignatureValidationDataCallback Data(TestAuthority authority, X509Certificate2 signer, string kind = "crl", List<string>? calls = null)
    {
        return (chain, _) =>
        {
            calls?.Add(chain[0].Subject);
            SignatureValidationData data = !chain[0].Equals(signer) ? new SignatureValidationData([], [], [])
                : kind == "crl" ? new SignatureValidationData([authority.Root.RawData], [], [authority.List(SigningTime, SigningTime.AddDays(7))])
                : new SignatureValidationData(
                    [authority.Root.RawData],
                    [authority.Response(signer, SigningTime, SigningTime.AddDays(1), responder: kind == "ocsp" ? null : authority.Issue("CN=Responder", 0x70, null, OcspSigning))],
                    []);
            return ValueTask.FromResult(data);
        };
    }

    internal static SignatureRequest Request(X509Certificate2 signer, SignatureValidationDataCallback data, XadesLevel level = XadesLevel.BaselineLT)
    {
        return new SignatureRequest(signer) { Level = level, TimestampClient = new Tsa((digest, _) => Token(digest)), ValidationData = data };
    }

    internal static DigitalSignature VerifyAt(byte[] package, DateTimeOffset time, X509RevocationMode mode, params X509Certificate2[] trusted)
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = mode };
        policy.CustomTrustStore.AddRange(trusted);
        using OperationScope scope = Scope(out _);
        using var opened = OpcPackage.Open(new MemoryStream(package), new PackageReadOptions(), scope);
        return Assert.ContainsSingle(SignatureVerifier.Verify(opened, new VerificationOptions { ChainPolicy = policy, VerificationTime = time }, scope));
    }

    private static string Problems(DigitalSignature signature)
    {
        return SignatureVerifier.StatusText(signature);
    }

    [TestMethod]
    [DataRow("crl")]
    [DataRow("ocsp")]
    [DataRow("delegated")]
    public void ASignature_VerifiesAfterItsCertificatesExpired(string kind)
    {
        using var authority = new TestAuthority();
        X509Certificate2 signer = authority.Issue("CN=Signer", 0x21);
        var calls = new List<string>();

        byte[] signed = Sign(Unsigned(), Request(signer, Data(authority, signer, kind, calls)));

        CollectionAssert.AreEqual(new[] { "CN=Signer", TsaCertificate.Subject }, calls);
        DigitalSignature result = VerifyAt(signed, s_later, X509RevocationMode.Offline, authority.Root, TsaCertificate);
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, Problems(result));
        Assert.IsEmpty(result.Problems);
        Assert.AreEqual(XadesLevel.BaselineLT, result.XadesLevel);

        // Without the time-stamp nothing says that the signature is as old as its certificate.
        DigitalSignature untrusted = VerifyAt(signed, s_later, X509RevocationMode.Offline, authority.Root);
        Assert.AreEqual(SignatureValidity.Invalid, untrusted.Validity);
        Assert.Contains(static problem => problem.Kind == SignatureProblemKind.CertificateExpired, untrusted.Problems);
    }

    [TestMethod]
    public void WithoutTheValues_TheRevocationStatusIsNotKnown()
    {
        using var authority = new TestAuthority();
        X509Certificate2 signer = authority.Issue("CN=Signer", 0x22);

        // The certificate of the issuer comes from the trust store, the status from nowhere.
        byte[] signed = Sign(Unsigned(), Request(signer, Data(authority, signer), XadesLevel.BaselineT));

        DigitalSignature result = VerifyAt(signed, s_later, X509RevocationMode.Offline, authority.Root, TsaCertificate);
        Assert.AreEqual(SignatureValidity.Unverified, result.Validity, Problems(result));
        Assert.AreEqual(SignatureProblemKind.RevocationUnknown, Assert.ContainsSingle(result.Problems).Kind);
    }

    [TestMethod]
    public void TheValues_AreStoredInTheOrderOfTheStandardAndNotRepeated()
    {
        using var authority = new TestAuthority();
        X509Certificate2 signer = authority.Issue("CN=Signer", 0x23);
        byte[] list = authority.List(SigningTime, SigningTime.AddDays(7));
        byte[] response = authority.Response(signer, SigningTime, null);

        // The signer is in KeyInfo and the authority in its token; the callback gives them all the same, and the list twice.
        byte[] signed = Sign(Unsigned(), Request(signer, (chain, _) => ValueTask.FromResult(
            new SignatureValidationData([signer.RawData, authority.Root.RawData, TsaCertificate.RawData], [response], [list, list]))));

        XmlDocument signature = Signature(signed);
        var properties = (XmlElement)signature.SelectSingleNode(Unsigned132[..^1], Names(signature))!;
        CollectionAssert.AreEqual(
            s_properties,
            properties.ChildNodes.Cast<XmlNode>().Select(static node => node.LocalName).ToArray());
        Assert.AreEqual("http://uri.etsi.org/01903/v1.4.1#", properties.ChildNodes[1]!.NamespaceURI);
        Assert.AreEqual(Convert.ToBase64String(authority.Root.RawData), Assert.ContainsSingle(Select(signature, "//xd:EncapsulatedX509Certificate")));
        Assert.AreEqual(Convert.ToBase64String(list), Assert.ContainsSingle(Select(signature, Unsigned132 + "xd:RevocationValues/xd:CRLValues/xd:EncapsulatedCRLValue")));
        Assert.AreEqual(Convert.ToBase64String(response), Assert.ContainsSingle(Select(signature, Unsigned132 + "xd:RevocationValues/xd:OCSPValues/xd:EncapsulatedOCSPValue")));
        Assert.HasCount(1, Select(signature, "//xd:CRLValues"));
    }

    [TestMethod]
    public void AnEmbeddedValueThatSaysRevoked_MakesTheSignatureInvalid()
    {
        using var authority = new TestAuthority();
        X509Certificate2 signer = authority.Issue("CN=Signer", 0x24);
        byte[] signed = Sign(Unsigned(), Request(signer, Data(authority, signer)));
        string text = Read(signed, "_xmlsignatures/sig1.xml")!;
        string stored = Select(Signature(signed), "//xd:EncapsulatedCRLValue")[0];

        byte[] revoked = Replace(signed, "_xmlsignatures/sig1.xml", text.Replace(
            stored, Convert.ToBase64String(authority.List(SigningTime.AddDays(1), SigningTime.AddDays(8), (signer, SigningTime.AddDays(-30)))), StringComparison.Ordinal));
        DigitalSignature result = VerifyAt(revoked, s_later, X509RevocationMode.Offline, authority.Root, TsaCertificate);
        Assert.AreEqual(SignatureValidity.Invalid, result.Validity);
        Assert.AreEqual(SignatureProblemKind.CertificateRevoked, Assert.ContainsSingle(result.Problems.Where(static problem => problem.Kind == SignatureProblemKind.CertificateRevoked)).Kind);

        // The caller decides whether revocation is checked at all.
        Assert.AreEqual(SignatureValidity.Valid, VerifyAt(revoked, s_later, X509RevocationMode.NoCheck, authority.Root, TsaCertificate).Validity);

        // What cannot be read proves nothing.
        byte[] damaged = Replace(signed, "_xmlsignatures/sig1.xml", text.Replace(stored, "AAAA", StringComparison.Ordinal));
        Assert.AreEqual(SignatureValidity.Unverified, VerifyAt(damaged, s_later, X509RevocationMode.Offline, authority.Root, TsaCertificate).Validity);
    }

    [TestMethod]
    [DataRow("nothing", "issuer")]
    [DataRow("no issuer", "issuer")]
    [DataRow("no status", "status")]
    [DataRow("revoked", "revoked")]
    [DataRow("of another authority", "status")]
    [DataRow("old", "status")]
    [DataRow("no certificate", "certificate")]
    [DataRow("no list", "revocation list")]
    [DataRow("no response", "OCSP response")]
    public void DataThatDoesNotSuffice_IsRefusedAndNothingIsWritten(string fault, string named)
    {
        using var authority = new TestAuthority();
        using var impostor = new TestAuthority();
        X509Certificate2 signer = authority.Issue("CN=Signer", 0x25);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        byte[] list = authority.List(now, now.AddDays(7));
        byte[] root = authority.Root.RawData;
        SignatureValidationData? data = fault switch
        {
            "nothing" => null,
            "no issuer" => new([], [], [list]),
            "no status" => new([root], [], []),
            "revoked" => new([root], [], [authority.List(now, now.AddDays(7), (signer, now.AddDays(-1)))]),
            "of another authority" => new([root], [], [impostor.List(now, now.AddDays(7))]),
            "old" => new([root], [], [authority.List(now.AddDays(-9), now.AddDays(-2))]),
            "no certificate" => new([root, new byte[] { 1 }], [], [list]),
            "no list" => new([root], [], [list, new byte[] { 1 }]),
            _ => new([root], [new byte[] { 1 }], [list]),
        };
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(Request(signer, (_, _) => ValueTask.FromResult(data!)));
        var output = new MemoryStream();

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx));

        Assert.Contains(named, thrown.Message);
        Assert.Contains(signer.Thumbprint, thrown.Message);
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void APresentation_IsSavedAndReadBack()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(Request(RsaCertificate, static (_, _) => ValueTask.FromResult(new SignatureValidationData([], [], []))));
        var output = new MemoryStream();

        presentation.Save(output, DocumentFormat.Pptx);

        // A certificate that issued itself needs no issuer and has no revocation status.
        DigitalSignature result = Assert.ContainsSingle(Verify(output.ToArray(), RsaCertificate, TsaCertificate));
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, Problems(result));
        Assert.AreEqual(XadesLevel.BaselineLT, result.XadesLevel);
    }

    [TestMethod]
    public void ARequestWithoutTheCallback_IsRefused()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(Request(RsaCertificate, null!));
        var output = new MemoryStream();

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx));

        Assert.Contains("ValidationData", thrown.Message);
        Assert.AreEqual(0L, output.Length);
    }
}
