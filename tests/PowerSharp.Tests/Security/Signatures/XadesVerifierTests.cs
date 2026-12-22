// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="XadesVerifier"/> (T32.05.04, FR-SEC-117, FR-SEC-118): B-B and B-T signatures made by the test signer, with time-stamp tokens
/// of a test time-stamping authority; a wrong certificate digest; changed signed properties; the detected level; and the wrapping-safe placement of
/// the qualifying properties. Expected times and digests come from the builder's inputs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-117")]
[Requirement("FR-SEC-118")]
public sealed class XadesVerifierTests
{
    private const string Md5 = "http://www.w3.org/2001/04/xmldsig-more#md5";
    private const string QualifyingStart = "<Object><xd:QualifyingProperties xmlns:xd=\"" + Xades + "\" Target=\"#idPackageSignature\">";

    private static readonly DateTimeOffset s_signingTime = new(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_timestampTime = new(2026, 12, 2, 9, 31, 0, TimeSpan.Zero);

    private static XadesVerification Verify(string xml, X509Certificate2? certificate = null, X509Certificate2Collection? extra = null)
    {
        using OperationScope scope = Scope(out _);
        LocatedSignature signature = Load(xml);
        var guard = ReferenceGuard.Create(signature);
        SignedInfoVerification signedInfo = SignedInfoVerifier.Verify(signature, guard, RsaCertificate, scope);
        return XadesVerifier.Verify(guard, signedInfo, certificate ?? RsaCertificate, extra, scope);
    }

    private static string Describe(XadesVerification xades)
    {
        return xades.Status + " covered=" + xades.SignedPropertiesCovered + " digest=" + xades.CertificateDigest + " level=" + xades.Level
            + " [" + string.Join(", ", xades.SignatureTimestamps.Select(static t => t.Status)) + "]";
    }

    // ---- B-B ----

    [TestMethod]
    public void BaselineB_Verifies()
    {
        XadesVerification xades = Verify(new TestSignatureBuilder().Build());

        Assert.IsTrue(xades.IsValid, Describe(xades));
        Assert.AreEqual(XadesStatus.Found, xades.Status);
        Assert.IsTrue(xades.SignedPropertiesCovered);
        Assert.IsTrue(xades.SignedPropertiesTyped);
        Assert.AreEqual(CertificateDigestStatus.Matches, xades.CertificateDigest);
        Assert.IsTrue(xades.IsSigningCertificateV2);
        Assert.AreEqual(s_signingTime, xades.SigningTime);
        Assert.AreEqual(XadesLevel.BaselineB, xades.Level);
        Assert.AreEqual(0, xades.SignatureTimestamps.Count);
        Assert.AreEqual(Sha256, xades.Algorithms.Single().Uri);
    }

    [TestMethod]
    [DataRow(Sha1)]
    [DataRow(Sha384)]
    [DataRow(Sha512)]
    public void SigningCertificateV1WithOtherDigests_Verifies(string digest)
    {
        var builder = new TestSignatureBuilder { SigningCertificateV2 = false, CertificateDigest = digest };

        XadesVerification xades = Verify(builder.Build());

        Assert.IsTrue(xades.IsValid, Describe(xades));
        Assert.IsFalse(xades.IsSigningCertificateV2);
        Assert.AreEqual(digest, xades.Algorithms.Single().Uri);
        Assert.AreEqual(digest == Sha1, xades.Algorithms.Single().IsSha1);
    }

    [TestMethod]
    public void WrongCertificateDigest_IsMismatch()
    {
        var builder = new TestSignatureBuilder { CertificateForDigest = OtherRsaCertificate };

        XadesVerification xades = Verify(builder.Build());

        Assert.AreEqual(CertificateDigestStatus.Mismatch, xades.CertificateDigest);
        Assert.IsFalse(xades.IsValid);

        // The properties are covered and hold a certificate reference, so the level is still reported; it is not valid.
        Assert.AreEqual(XadesLevel.BaselineB, xades.Level);
    }

    [TestMethod]
    public void CertificateDigestWithAnUnsupportedMethod_IsUnsupported()
    {
        var builder = new TestSignatureBuilder { CertificateDigest = Md5 };

        XadesVerification xades = Verify(builder.Build());

        Assert.AreEqual(CertificateDigestStatus.UnsupportedDigestMethod, xades.CertificateDigest);
        Assert.IsFalse(xades.Algorithms.Single().IsSupported);
    }

    [TestMethod]
    public void NoSigningCertificate_LeavesTheDigestUnchecked()
    {
        using OperationScope scope = Scope(out _);
        LocatedSignature signature = Load(new TestSignatureBuilder().Build());
        var guard = ReferenceGuard.Create(signature);

        XadesVerification xades = XadesVerifier.Verify(guard, SignedInfoVerifier.Verify(signature, guard, null, scope), null, null, scope);

        Assert.AreEqual(CertificateDigestStatus.NotChecked, xades.CertificateDigest);
        Assert.IsFalse(xades.IsValid);
    }

    [TestMethod]
    public void BothSigningCertificateElementsNamingTheSigner_Verify()
    {
        var builder = new TestSignatureBuilder { SecondSigningCertificate = RsaCertificate };

        XadesVerification xades = Verify(builder.Build());

        Assert.IsTrue(xades.IsValid, Describe(xades));
        Assert.IsTrue(xades.IsSigningCertificateV2);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SigningCertificateElementsThatDisagree_AreMismatch(bool oldOneIsWrong)
    {
        var builder = new TestSignatureBuilder
        {
            SecondSigningCertificate = oldOneIsWrong ? OtherRsaCertificate : RsaCertificate,
            CertificateForDigest = oldOneIsWrong ? RsaCertificate : OtherRsaCertificate,
        };

        XadesVerification xades = Verify(builder.Build());

        Assert.AreEqual(CertificateDigestStatus.Mismatch, xades.CertificateDigest);
        Assert.IsFalse(xades.IsValid);
    }

    [TestMethod]
    public void AnEmptySecondSigningCertificateElement_IsMalformed()
    {
        string xml = new TestSignatureBuilder().Build().Replace(
            "</xd:SigningCertificateV2>",
            "</xd:SigningCertificateV2><xd:SigningCertificate></xd:SigningCertificate>",
            StringComparison.Ordinal);

        // The signed properties changed, so they are no longer covered either; the digest check still sees the two elements.
        Assert.AreEqual(CertificateDigestStatus.Malformed, Verify(xml).CertificateDigest);
    }

    [TestMethod]
    public void ChangedSignedProperties_AreNotCovered()
    {
        string xml = new TestSignatureBuilder().Build().Replace("2026-12-02T09:30:00Z", "2020-01-01T00:00:00Z", StringComparison.Ordinal);

        XadesVerification xades = Verify(xml);

        Assert.IsFalse(xades.SignedPropertiesCovered);
        Assert.IsNull(xades.Level);
        Assert.IsFalse(xades.IsValid);
    }

    [TestMethod]
    public void SigningTimeThatIsNotADateTime_IsInvalid()
    {
        var builder = new TestSignatureBuilder { SigningTime = "yesterday" };

        XadesVerification xades = Verify(builder.Build());

        Assert.IsTrue(xades.HasSigningTime);
        Assert.IsNull(xades.SigningTime);
        Assert.IsFalse(xades.IsValid);
    }

    [TestMethod]
    public void SigningTimeWithAnOffset_IsRead()
    {
        var builder = new TestSignatureBuilder { SigningTime = "2026-12-02T10:30:00+01:00" };

        Assert.AreEqual(s_signingTime, Verify(builder.Build()).SigningTime);
    }

    [TestMethod]
    public void NoSigningTime_HasNoLevel()
    {
        var builder = new TestSignatureBuilder { SigningTime = null };

        XadesVerification xades = Verify(builder.Build());

        Assert.IsTrue(xades.IsValid);
        Assert.IsNull(xades.Level);
    }

    // ---- B-T and time-stamps ----

    [TestMethod]
    public void BaselineT_Verifies()
    {
        var builder = new TestSignatureBuilder { Timestamp = true };

        XadesVerification xades = Verify(builder.Build());

        Assert.IsTrue(xades.IsValid, Describe(xades));
        Assert.AreEqual(XadesLevel.BaselineT, xades.Level);
        XadesTimestamp timestamp = xades.SignatureTimestamps.Single();
        Assert.AreEqual(TimestampStatus.Valid, timestamp.Status);
        Assert.AreEqual(s_timestampTime, timestamp.Time);
        Assert.AreEqual("SHA256", timestamp.Hash!.Value.Name);
        Assert.AreEqual(TsaCertificate.Thumbprint, timestamp.SignerCertificate!.Thumbprint);
    }

    [TestMethod]
    public void TimestampOverOtherData_IsImprintMismatch()
    {
        var builder = new TestSignatureBuilder { Timestamp = true, TimestampOverOtherData = true };

        XadesVerification xades = Verify(builder.Build());

        Assert.AreEqual(TimestampStatus.ImprintMismatch, xades.SignatureTimestamps.Single().Status);
        Assert.IsFalse(xades.IsValid);
        Assert.AreEqual(XadesLevel.BaselineT, xades.Level);
    }

    [TestMethod]
    public void TimestampFromAnotherSignature_IsImprintMismatch()
    {
        // The token of one signature copied into another: the signature values differ.
        string first = new TestSignatureBuilder { Timestamp = true }.Build();
        string token = first[first.IndexOf("<xd:SignatureTimeStamp>", StringComparison.Ordinal)..(first.IndexOf("</xd:SignatureTimeStamp>", StringComparison.Ordinal) + "</xd:SignatureTimeStamp>".Length)];
        var second = new TestSignatureBuilder { SignatureMethod = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512", ExtraUnsignedProperties = token };

        XadesVerification xades = Verify(second.Build(RsaPkcs1(System.Security.Cryptography.HashAlgorithmName.SHA512), RsaCertificate));

        Assert.AreEqual(TimestampStatus.ImprintMismatch, xades.SignatureTimestamps.Single().Status);
    }

    [TestMethod]
    public void TimestampWithoutTheAuthorityCertificate_NeedsTheCallerToSupplyIt()
    {
        var builder = new TestSignatureBuilder { Timestamp = true, TimestampIncludesCertificate = false };
        string xml = builder.Build();

        Assert.AreEqual(TimestampStatus.SignerCertificateMissing, Verify(xml).SignatureTimestamps.Single().Status);
        Assert.AreEqual(TimestampStatus.Valid, Verify(xml, extra: [TsaCertificate]).SignatureTimestamps.Single().Status);
        Assert.AreEqual(TimestampStatus.SignatureInvalid, Verify(xml, extra: [OtherRsaCertificate]).SignatureTimestamps.Single().Status);
    }

    [TestMethod]
    [DataRow("<xd:EncapsulatedTimeStamp>AAAA</xd:EncapsulatedTimeStamp>", nameof(TimestampStatus.Malformed))]
    [DataRow("<xd:EncapsulatedTimeStamp>not*base64</xd:EncapsulatedTimeStamp>", nameof(TimestampStatus.Malformed))]
    [DataRow("<xd:EncapsulatedTimeStamp></xd:EncapsulatedTimeStamp>", nameof(TimestampStatus.Malformed))]
    [DataRow("", nameof(TimestampStatus.Malformed))]
    [DataRow("<xd:Include URI=\"#x\"></xd:Include><xd:EncapsulatedTimeStamp>AAAA</xd:EncapsulatedTimeStamp>", nameof(TimestampStatus.Malformed))]
    [DataRow("<xd:XMLTimeStamp></xd:XMLTimeStamp>", nameof(TimestampStatus.Unsupported))]
    [DataRow("<xd:EncapsulatedTimeStamp Encoding=\"http://uri.etsi.org/01903/v1.2.2#BER\">AAAA</xd:EncapsulatedTimeStamp>", nameof(TimestampStatus.Unsupported))]
    [DataRow("<CanonicalizationMethod Algorithm=\"urn:example:c14n\"></CanonicalizationMethod><xd:EncapsulatedTimeStamp>AAAA</xd:EncapsulatedTimeStamp>", nameof(TimestampStatus.Unsupported))]
    public void TimestampNotInTheFormOfXades_IsRejected(string content, string status)
    {
        var builder = new TestSignatureBuilder { ExtraUnsignedProperties = "<xd:SignatureTimeStamp>" + content + "</xd:SignatureTimeStamp>" };

        Assert.AreEqual(status, Verify(builder.Build()).SignatureTimestamps.Single().Status.ToString());
    }

    [TestMethod]
    public void TokenWithTrailingBytes_IsMalformed()
    {
        byte[] token = CreateTimestampToken(Encoding.UTF8.GetBytes("x"));
        string base64 = Convert.ToBase64String([.. token, 0x00]);
        var builder = new TestSignatureBuilder { ExtraUnsignedProperties = "<xd:SignatureTimeStamp><xd:EncapsulatedTimeStamp>" + base64 + "</xd:EncapsulatedTimeStamp></xd:SignatureTimeStamp>" };

        Assert.AreEqual(TimestampStatus.Malformed, Verify(builder.Build()).SignatureTimestamps.Single().Status);
    }

    [TestMethod]
    public void TokenLargerThan64KiB_IsTooLarge()
    {
        string base64 = Convert.ToBase64String(new byte[XadesVerifier.MaxTimestampTokenBytes + 1]);
        var builder = new TestSignatureBuilder { ExtraUnsignedProperties = "<xd:SignatureTimeStamp><xd:EncapsulatedTimeStamp>" + base64 + "</xd:EncapsulatedTimeStamp></xd:SignatureTimeStamp>" };

        Assert.AreEqual(TimestampStatus.TooLarge, Verify(builder.Build()).SignatureTimestamps.Single().Status);
    }

    [TestMethod]
    public void TimestampsBeyondTheBound_AreNotChecked()
    {
        string one = "<xd:SignatureTimeStamp><xd:EncapsulatedTimeStamp>AAAA</xd:EncapsulatedTimeStamp></xd:SignatureTimeStamp>";
        var builder = new TestSignatureBuilder { ExtraUnsignedProperties = string.Concat(Enumerable.Repeat(one, XadesVerifier.MaxTimestamps + 2)) };

        XadesVerification xades = Verify(builder.Build());

        Assert.AreEqual(XadesVerifier.MaxTimestamps + 2, xades.SignatureTimestamps.Count);
        Assert.AreEqual(2, xades.SignatureTimestamps.Count(static t => t.Status == TimestampStatus.NotChecked));
    }

    // ---- levels ----

    [TestMethod]
    public void CertificateAndRevocationValues_AreBaselineLT()
    {
        var builder = new TestSignatureBuilder { Timestamp = true, ExtraUnsignedProperties = "<xd:CertificateValues></xd:CertificateValues><xd:RevocationValues></xd:RevocationValues>" };

        XadesVerification xades = Verify(builder.Build());

        Assert.AreEqual(XadesLevel.BaselineLT, xades.Level);
        Assert.IsTrue(xades.HasCertificateValues && xades.HasRevocationValues);
    }

    [TestMethod]
    public void ArchiveTimestamp_IsBaselineLTA()
    {
        var builder = new TestSignatureBuilder
        {
            Timestamp = true,
            ExtraUnsignedProperties = "<xd:CertificateValues></xd:CertificateValues><xd:RevocationValues></xd:RevocationValues>"
                + "<xa:ArchiveTimeStamp xmlns:xa=\"" + Xades141 + "\"></xa:ArchiveTimeStamp>",
        };

        Assert.AreEqual(XadesLevel.BaselineLTA, Verify(builder.Build()).Level);
    }

    [TestMethod]
    public void ValuesWithoutATimestamp_AreBaselineB()
    {
        var builder = new TestSignatureBuilder { ExtraUnsignedProperties = "<xd:CertificateValues></xd:CertificateValues><xd:RevocationValues></xd:RevocationValues>" };

        Assert.AreEqual(XadesLevel.BaselineB, Verify(builder.Build()).Level);
    }

    // ---- placement ----

    [TestMethod]
    public void NoQualifyingProperties_IsNone()
    {
        XadesVerification xades = Verify(new TestSignatureBuilder { Xades132 = false }.Build());

        Assert.AreEqual(XadesStatus.None, xades.Status);
        Assert.IsNull(xades.Level);
        Assert.IsFalse(xades.IsValid);
    }

    [TestMethod]
    public void SecondQualifyingProperties_IsDuplicated()
    {
        var builder = new TestSignatureBuilder { ExtraSignatureContent = "<Object><xd:QualifyingProperties xmlns:xd=\"" + Xades + "\" Target=\"#idPackageSignature\"></xd:QualifyingProperties></Object>" };

        Assert.AreEqual(XadesStatus.Duplicated, Verify(builder.Build()).Status);
    }

    [TestMethod]
    public void SecondSignedPropertiesElsewhere_IsDuplicated()
    {
        var builder = new TestSignatureBuilder { ExtraSignatureContent = "<Object><xd:SignedProperties xmlns:xd=\"" + Xades + "\"></xd:SignedProperties></Object>" };

        Assert.AreEqual(XadesStatus.Duplicated, Verify(builder.Build()).Status);
    }

    [TestMethod]
    public void QualifyingPropertiesNotAChildOfAnObject_IsMisplaced()
    {
        string xml = new TestSignatureBuilder().Build()
            .Replace(QualifyingStart, "<Object><x:w xmlns:x=\"urn:x\">" + QualifyingStart[8..], StringComparison.Ordinal)
            .Replace("</xd:QualifyingProperties></Object>", "</xd:QualifyingProperties></x:w></Object>", StringComparison.Ordinal);

        Assert.AreEqual(XadesStatus.Misplaced, Verify(xml).Status);
    }

    [TestMethod]
    public void QualifyingPropertiesForAnotherSignature_IsTargetMismatch()
    {
        string xml = new TestSignatureBuilder().Build().Replace(QualifyingStart, QualifyingStart.Replace("#idPackageSignature", "#idOther", StringComparison.Ordinal), StringComparison.Ordinal);

        Assert.AreEqual(XadesStatus.TargetMismatch, Verify(xml).Status);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        using OperationScope scope = Scope(out _);
        LocatedSignature signature = Load(new TestSignatureBuilder().Build());
        var guard = ReferenceGuard.Create(signature);
        SignedInfoVerification signedInfo = SignedInfoVerifier.Verify(signature, guard, null, scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => XadesVerifier.Verify(null!, signedInfo, null, null, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => XadesVerifier.Verify(guard, null!, null, null, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => XadesVerifier.Verify(guard, signedInfo, null, null, null!));
    }
}
