// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="OfficeSignatureObject"/> (T32.05.04, FR-SEC-116, FR-SEC-117): the fields of <c>SignatureInfoV1</c>, comments, whether the object
/// is signed, and the signing time from XAdES or from the package <c>SignatureTime</c> in each format ECMA-376-2 allows. Expected values are the
/// builder's inputs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-116")]
[Requirement("FR-SEC-117")]
public sealed class OfficeSignatureObjectTests
{
    private const string FullInfo =
        "<SetupID>{5D4F0B39-34A1-4C1B-9B0E-7E0A3B6E2F11}</SetupID><SignatureText>Jane Doe</SignatureText><SignatureImage>AQID</SignatureImage>"
        + "<SignatureComments>Approved for release</SignatureComments><WindowsVersion>10.0</WindowsVersion><OfficeVersion>16.0.18000/26.0</OfficeVersion>"
        + "<ApplicationVersion>16.0.18000</ApplicationVersion><Monitors>2</Monitors><HorizontalResolution>1920</HorizontalResolution>"
        + "<VerticalResolution>1080</VerticalResolution><ColorDepth>32</ColorDepth><SignatureProviderId>{00000000-0000-0000-0000-000000000000}</SignatureProviderId>"
        + "<SignatureProviderUrl></SignatureProviderUrl><SignatureProviderDetails>9</SignatureProviderDetails><SignatureType>2</SignatureType>"
        + "<ManifestHashAlgorithm>http://www.w3.org/2001/04/xmlenc#sha256</ManifestHashAlgorithm>";

    private sealed record Result(OfficeObjectResult Office, PackageSignatureTime? PackageTime, SigningTimeInfo? SigningTime);

    private static Result Read(string xml)
    {
        using OperationScope scope = Scope(out _);
        LocatedSignature signature = Load(xml);
        var guard = ReferenceGuard.Create(signature);
        SignedInfoVerification signedInfo = SignedInfoVerifier.Verify(signature, guard, RsaCertificate, scope);
        XadesVerification xades = XadesVerifier.Verify(guard, signedInfo, RsaCertificate, null, scope);
        PackageSignatureTime? packageTime = OfficeSignatureObject.ReadPackageSignatureTime(guard);
        return new Result(OfficeSignatureObject.Read(guard, signedInfo), packageTime, OfficeSignatureObject.ResolveSigningTime(xades, packageTime, signedInfo));
    }

    // ---- SignatureInfoV1 ----

    [TestMethod]
    public void EveryField_IsRead()
    {
        OfficeObjectResult office = Read(new TestSignatureBuilder { OfficeInfo = FullInfo }.Build()).Office;

        Assert.AreEqual(OfficeObjectStatus.Found, office.Status);
        Assert.IsTrue(office.IsSigned);
        OfficeSignatureInfo info = office.Info!;
        Assert.AreEqual("{5D4F0B39-34A1-4C1B-9B0E-7E0A3B6E2F11}", info.SetupId);
        Assert.AreEqual("Jane Doe", info.SignatureText);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, info.SignatureImage);
        Assert.AreEqual("Approved for release", info.Comments);
        Assert.AreEqual("10.0", info.WindowsVersion);
        Assert.AreEqual("16.0.18000/26.0", info.OfficeVersion);
        Assert.AreEqual("16.0.18000", info.ApplicationVersion);
        Assert.AreEqual(2, info.Monitors);
        Assert.AreEqual(1920, info.HorizontalResolution);
        Assert.AreEqual(1080, info.VerticalResolution);
        Assert.AreEqual(32, info.ColorDepth);
        Assert.AreEqual(Guid.Empty, info.SignatureProviderId);
        Assert.AreEqual(string.Empty, info.SignatureProviderUrl);
        Assert.AreEqual(9, info.SignatureProviderDetails);
        Assert.AreEqual(2, info.SignatureType);
        Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#sha256", info.ManifestHashAlgorithm);
    }

    [TestMethod]
    public void AbsentAndMalformedFields_AreNull()
    {
        const string Info = "<SignatureComments>c</SignatureComments><Monitors>two</Monitors><ColorDepth>99999999999999999</ColorDepth>"
            + "<SignatureProviderId>not-a-guid</SignatureProviderId><SignatureImage>*</SignatureImage><SignatureText><b>x</b></SignatureText>";

        OfficeSignatureInfo info = Read(new TestSignatureBuilder { OfficeInfo = Info }.Build()).Office.Info!;

        Assert.AreEqual("c", info.Comments);
        Assert.IsNull(info.Monitors);
        Assert.IsNull(info.ColorDepth);
        Assert.IsNull(info.SignatureProviderId);
        Assert.IsNull(info.SignatureImage);
        Assert.IsNull(info.SignatureText);
        Assert.IsNull(info.SetupId);
        Assert.IsNull(info.SignatureType);
    }

    [TestMethod]
    public void ChangedComments_AreReadButNotSigned()
    {
        string xml = new TestSignatureBuilder().Build().Replace(">Approved<", ">Rejected<", StringComparison.Ordinal);

        OfficeObjectResult office = Read(xml).Office;

        Assert.AreEqual("Rejected", office.Info!.Comments);
        Assert.IsFalse(office.IsSigned);
    }

    [TestMethod]
    public void NoOfficeObject_IsObjectMissing()
    {
        Assert.AreEqual(OfficeObjectStatus.ObjectMissing, Read(new TestSignatureBuilder { OfficeInfo = null }.Build()).Office.Status);
    }

    [TestMethod]
    public void OfficeObjectInsideAnotherObject_IsMisplaced()
    {
        string xml = new TestSignatureBuilder().Build()
            .Replace("<Object xmlns=\"" + Dsig + "\" Id=\"idOfficeObject\">", "<Object><Object xmlns=\"" + Dsig + "\" Id=\"idOfficeObject\">", StringComparison.Ordinal)
            .Replace("</SignatureInfoV1></SignatureProperty></SignatureProperties></Object>", "</SignatureInfoV1></SignatureProperty></SignatureProperties></Object></Object>", StringComparison.Ordinal);

        Assert.AreEqual(OfficeObjectStatus.ObjectMisplaced, Read(xml).Office.Status);
    }

    [TestMethod]
    [DataRow("<SignatureInfoV1 xmlns=\"" + Digsig + "\">", "<SignatureInfoV2 xmlns=\"" + Digsig + "\">", "</SignatureInfoV1>", "</SignatureInfoV2>")]
    [DataRow("<SignatureInfoV1 xmlns=\"" + Digsig + "\">", "<x:w xmlns:x=\"urn:x\"><SignatureInfoV1 xmlns=\"" + Digsig + "\">", "</SignatureInfoV1>", "</SignatureInfoV1></x:w>")]
    [DataRow("</SignatureInfoV1>", "</SignatureInfoV1><SignatureInfoV1 xmlns=\"" + Digsig + "\"></SignatureInfoV1>", "", "")]
    public void SignatureInfoV1MissingMisplacedOrRepeated_IsInfoMissing(string from1, string to1, string from2, string to2)
    {
        string xml = new TestSignatureBuilder().Build().Replace(from1, to1, StringComparison.Ordinal);
        if (from2.Length > 0)
        {
            xml = xml.Replace(from2, to2, StringComparison.Ordinal);
        }

        Assert.AreEqual(OfficeObjectStatus.InfoMissing, Read(xml).Office.Status);
    }

    // ---- signing time ----

    [TestMethod]
    public void XadesSigningTime_IsPreferred()
    {
        SigningTimeInfo time = Read(new TestSignatureBuilder().Build()).SigningTime!;

        Assert.AreEqual(new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero), time.Time);
        Assert.AreEqual(SigningTimeSource.Xades, time.Source);
        Assert.IsTrue(time.IsSigned);
    }

    [TestMethod]
    public void WithoutXades_ThePackageSignatureTimeIsUsed()
    {
        Result result = Read(new TestSignatureBuilder { Xades132 = false }.Build());

        Assert.AreEqual(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero), result.SigningTime!.Time);
        Assert.AreEqual(SigningTimeSource.PackageSignatureTime, result.SigningTime.Source);
        Assert.IsTrue(result.SigningTime.IsSigned);
        Assert.AreEqual("YYYY-MM-DDThh:mm:ssTZD", result.PackageTime!.Format);
        Assert.AreEqual("2026-12-01T10:00:00Z", result.PackageTime.Value);
    }

    [TestMethod]
    public void InvalidXadesSigningTime_FallsBackToThePackageSignatureTime()
    {
        SigningTimeInfo time = Read(new TestSignatureBuilder { SigningTime = "soon" }.Build()).SigningTime!;

        Assert.AreEqual(SigningTimeSource.PackageSignatureTime, time.Source);
    }

    [TestMethod]
    [DataRow("YYYY", "2026", "2026-01-01T00:00:00+00:00")]
    [DataRow("YYYY-MM", "2026-12", "2026-12-01T00:00:00+00:00")]
    [DataRow("YYYY-MM-DD", "2026-12-03", "2026-12-03T00:00:00+00:00")]
    [DataRow("YYYY-MM-DDThh:mmTZD", "2026-12-03T08:15+02:00", "2026-12-03T08:15:00+02:00")]
    [DataRow("YYYY-MM-DDThh:mm:ssTZD", "2026-12-03T08:15:30Z", "2026-12-03T08:15:30+00:00")]
    [DataRow("YYYY-MM-DDThh:mm:ss.sTZD", "2026-12-03T08:15:30.25-05:00", "2026-12-03T08:15:30.2500000-05:00")]
    [DataRow("YYYY-MM-DDThh:mm:ss.sTZD", "2026-12-03T08:15:30.1234567Z", "2026-12-03T08:15:30.1234567+00:00")]
    public void PackageSignatureTime_IsReadInItsFormat(string format, string value, string expected)
    {
        PackageSignatureTime time = Read(new TestSignatureBuilder { Xades132 = false, SignatureTime = (format, value) }.Build()).PackageTime!;

        Assert.AreEqual(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), time.Time);
        Assert.AreEqual(TimeSpan.Parse(expected[^6..].Replace("+", string.Empty, StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture), time.Time!.Value.Offset);
    }

    [TestMethod]
    [DataRow("YYYY-MM-DD", "2026-12-03T08:15:30Z")]
    [DataRow("YYYY-MM-DDThh:mm:ssTZD", "2026-12-03")]
    [DataRow("DD/MM/YYYY", "03/12/2026")]
    [DataRow("YYYY-MM-DDThh:mm:ssTZD", "2026-13-03T08:15:30Z")]
    public void PackageSignatureTimeNotInItsFormat_HasNoTime(string format, string value)
    {
        Result result = Read(new TestSignatureBuilder { Xades132 = false, SignatureTime = (format, value) }.Build());

        Assert.IsNull(result.PackageTime!.Time);
        Assert.AreEqual(value, result.PackageTime.Value);
        Assert.IsNull(result.SigningTime);
    }

    [TestMethod]
    public void NoSigningTimeAnywhere_IsNull()
    {
        Result result = Read(new TestSignatureBuilder { Xades132 = false, SignatureTime = null }.Build());

        Assert.IsNull(result.PackageTime);
        Assert.IsNull(result.SigningTime);
    }

    [TestMethod]
    public void ChangedPackageSignatureTime_IsNotSigned()
    {
        string xml = new TestSignatureBuilder { Xades132 = false }.Build().Replace("2026-12-01T10:00:00Z", "2020-12-01T10:00:00Z", StringComparison.Ordinal);

        SigningTimeInfo time = Read(xml).SigningTime!;

        Assert.AreEqual(2020, time.Time.Year);
        Assert.IsFalse(time.IsSigned);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OfficeSignatureObject.Read(null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => OfficeSignatureObject.ReadPackageSignatureTime(null!));
    }
}
