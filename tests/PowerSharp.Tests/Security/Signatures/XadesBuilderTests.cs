// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Asn1;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using System.Xml.Schema;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="XadesBuilder"/> and <see cref="OfficeObjectBuilder"/> (T32.06.04, FR-SEC-143, FR-SEC-144, SR-SEC-010). The expected structure is
/// written out from EN 319 132-1 and [MS-OFFCRYPTO] 2.5.2.5, and the signature is also checked with the platform's <see cref="SignedXml"/>.
/// </summary>
/// <remarks>
/// The ETSI and W3C schemas are not in the repository (D-087). The schema test runs when <c>POWERSHARP_XADES_SCHEMAS</c> names a folder with the
/// XAdES 1.3.2 schema as <c>xades.xsd</c> and the XML Signature schema as <c>dsig.xsd</c>, and is inconclusive otherwise.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-143")]
[Requirement("FR-SEC-144")]
[Requirement("SR-SEC-010")]
public sealed class XadesBuilderTests
{
    private const string Approval = "http://uri.etsi.org/01903/v1.2.2#ProofOfApproval";

    private static readonly string[] s_references = ["#idPackageObject", "#idOfficeObject", "#idSignedProperties"];
    private static readonly string[] s_children = ["SignedInfo", "SignatureValue", "KeyInfo", "Object", "Object", "Object"];
    private static readonly string[] s_objectReferences = ["#idPackageObjectReference", "#idOfficeObjectReference"];

    private static SignatureRequest Full()
    {
        return new SignatureRequest(RsaCertificate) { Comments = "Line 1\r\nLine 2 <&> \u00fc", SignerRole = "Head of <Finance>", CommitmentType = Approval };
    }

    [TestMethod]
    public void TheSignature_HasTheStructureOfTheSpecification()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), Full()));

        Assert.AreEqual("idPackageSignature", signature.DocumentElement!.GetAttribute("Id"));
        CollectionAssert.AreEqual(s_children, signature.DocumentElement.ChildNodes.Cast<XmlNode>().Select(static n => n.LocalName).ToArray());
        CollectionAssert.AreEqual(s_references, Select(signature, "/ds:Signature/ds:SignedInfo/ds:Reference/@URI"));
        Assert.AreEqual(C14N, Select(signature, "//ds:CanonicalizationMethod/@Algorithm").Single());
        Assert.AreEqual(Convert.ToBase64String(RsaCertificate.RawData), Select(signature, "//ds:KeyInfo/ds:X509Data/ds:X509Certificate").Single());
    }

    [TestMethod]
    public void TheSignedProperties_HoldTheTimeTheCertificateTheRoleAndTheCommitment()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), Full()));
        string signed = "//xd:SignedProperties/xd:SignedSignatureProperties";

        Assert.AreEqual("2026-12-20T08:05:09Z", Select(signature, signed + "/xd:SigningTime").Single());
        Assert.AreEqual(Sha256, Select(signature, signed + "/xd:SigningCertificate/xd:Cert/xd:CertDigest/ds:DigestMethod/@Algorithm").Single());
        Assert.AreEqual(
            Convert.ToBase64String(SHA256.HashData(RsaCertificate.RawData)),
            Select(signature, signed + "/xd:SigningCertificate/xd:Cert/xd:CertDigest/ds:DigestValue").Single());
        Assert.IsEmpty(Select(signature, "//xd:SigningCertificateV2"));

        // The test certificate is self-signed with the subject "CN=PowerSharp RSA test signer", or similar: one attribute without characters to escape.
        Assert.AreEqual(RsaCertificate.Issuer, Select(signature, signed + "/xd:SigningCertificate/xd:Cert/xd:IssuerSerial/ds:X509IssuerName").Single());
        Assert.AreEqual(
            new BigInteger(Convert.FromHexString(RsaCertificate.SerialNumber), isBigEndian: true).ToString(CultureInfo.InvariantCulture),
            Select(signature, signed + "/xd:SigningCertificate/xd:Cert/xd:IssuerSerial/ds:X509SerialNumber").Single());
        Assert.AreEqual("Head of <Finance>", Select(signature, signed + "/xd:SignerRoleV2/xd:ClaimedRoles/xd:ClaimedRole").Single());
        Assert.AreEqual(Approval, Select(signature, "//xd:CommitmentTypeIndication[xd:AllSignedDataObjects]/xd:CommitmentTypeId/xd:Identifier").Single());
        Assert.AreEqual(Approval, Select(signature, "//xd:CommitmentTypeId/xd:Identifier/following-sibling::xd:Description").Single());
        CollectionAssert.AreEqual(s_objectReferences, Select(signature, "//xd:DataObjectFormat[xd:MimeType]/@ObjectReference"));
    }

    [TestMethod]
    public void TheBaselineForm_WritesSigningCertificateV2Alone()
    {
        var document = new XmlDocument();
        XmlElement signature = SignatureXml.Dsig(document, "Signature");

        XadesBuilder.Append(signature, new SignatureRequest(RsaCertificate), SigningTime, SigningCertificateForm.Baseline);

        Assert.AreEqual(
            Convert.ToBase64String(SHA256.HashData(RsaCertificate.RawData)),
            Select(document, "//xd:SigningCertificateV2/xd:Cert/xd:CertDigest/ds:DigestValue").Single());
        Assert.IsEmpty(Select(document, "//xd:SigningCertificate | //xd:IssuerSerial"));
    }

    private static void Relative(AsnWriter writer, string type, string value, UniversalTagNumber encoding)
    {
        using (writer.PushSetOf())
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(type);
            writer.WriteCharacterString(encoding, value);
        }
    }

    // RFC 4514 section 2: the last relative name of the encoding is written first; the characters of clause 2.4 take a backslash; a type without a
    // short name is its number with the hex of the encoded value (here UTF8String, tag 0x0C, of the one byte 'x').
    [TestMethod]
    public void TheIssuerName_IsTheStringOfRfc4514()
    {
        // The DER encoding, written by hand in the order C, O, CN, serialNumber.
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            Relative(writer, "2.5.4.6", "DE", UniversalTagNumber.PrintableString);
            Relative(writer, "2.5.4.10", " A, B+C \"D\" <E>; F\\ ", UniversalTagNumber.UTF8String);
            Relative(writer, "2.5.4.3", "#1 \u00fc", UniversalTagNumber.UTF8String);
            Relative(writer, "2.5.4.5", "x", UniversalTagNumber.UTF8String);
        }

        string text = DistinguishedNameText.Format(new X500DistinguishedName(writer.Encode()));

        Assert.AreEqual("2.5.4.5=#0C0178,CN=\\#1 \u00fc,O=\\ A\\, B\\+C \\\"D\\\" \\<E\\>\\; F\\\\\\ ,C=DE", text);
    }

    [TestMethod]
    public void WithoutRoleAndCommitment_NeitherIsWritten()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), new SignatureRequest(RsaCertificate) { SignerRole = " " }));

        Assert.IsEmpty(Select(signature, "//xd:SignerRoleV2 | //xd:CommitmentTypeIndication"));
    }

    [TestMethod]
    public void AnObjectIdentifierAsCommitment_IsQualified()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), new SignatureRequest(RsaCertificate) { CommitmentType = "urn:oid:1.2.3" }));

        Assert.AreEqual("OIDAsURN", Select(signature, "//xd:Identifier/@Qualifier").Single());
    }

    [TestMethod]
    public void TheOfficeObject_HasTheCommentsAndNothingAboutTheComputer()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), Full()));
        XmlNode info = signature.SelectSingleNode("//ds:Object[@Id='idOfficeObject']/ds:SignatureProperties/ds:SignatureProperty/o:SignatureInfoV1", Names(signature))!;
        var values = info.ChildNodes.Cast<XmlNode>().ToDictionary(static n => n.LocalName, static n => n.InnerText);

        Assert.AreEqual("Line 1\nLine 2 <&> \u00fc", values["SignatureComments"]);
        Assert.AreEqual("1", values["SignatureType"]);
        Assert.AreEqual(Sha256, values["ManifestHashAlgorithm"]);
        Assert.StartsWith("PowerSharp ", values["ApplicationVersion"]);
        Assert.IsLessThanOrEqualTo(64, values["ApplicationVersion"].Length);
        Assert.AreEqual(string.Empty, values["WindowsVersion"]);
        Assert.AreEqual(string.Empty, values["OfficeVersion"]);
        foreach (string machine in new[] { "Monitors", "HorizontalResolution", "VerticalResolution", "ColorDepth" })
        {
            Assert.IsFalse(values.ContainsKey(machine), machine);
        }
    }

    [TestMethod]
    [DataRow(SignatureAlgorithmChoice.RsaPkcs1, 256)]
    [DataRow(SignatureAlgorithmChoice.RsaPkcs1, 512)]
    [DataRow(SignatureAlgorithmChoice.RsaPss, 256)]
    [DataRow(SignatureAlgorithmChoice.Ecdsa, 384)]
    public void TheSignature_VerifiesAsBaselineB(SignatureAlgorithmChoice algorithm, int hash)
    {
        X509Certificate2 certificate = algorithm == SignatureAlgorithmChoice.Ecdsa ? EcCertificate(ECCurve.NamedCurves.nistP384) : RsaCertificate;
        SignatureRequest request = Full() with { Certificate = certificate, Algorithm = algorithm, Hash = new HashAlgorithmName("SHA" + hash) };

        DigitalSignature verified = Verify(Sign(Unsigned(), request), certificate).Single();

        Assert.AreEqual(SignatureValidity.Valid, verified.Validity, string.Join(", ", verified.Problems));
        Assert.AreEqual(XadesLevel.BaselineB, verified.XadesLevel);
        Assert.AreEqual(SigningTime, verified.SigningTime);
        Assert.AreEqual("Line 1\nLine 2 <&> \u00fc", verified.Comments);
    }

    [TestMethod]
    [DataRow("One line <&> \u00fc")]
    [DataRow("Line 1\nLine 2")]
    [DataRow("Line 1\r\nLine 2")]
    public void ThePlatformVerifier_AcceptsTheSignedInfoAndItsReferences(string comments)
    {
        XmlDocument signature = Signature(Sign(Unsigned(), Full() with { Comments = comments }));
        var signed = new SignedXml(signature);
        signed.LoadXml(signature.DocumentElement!);

        Assert.IsTrue(signed.CheckSignature(RsaCertificate, verifySignatureOnly: true));
    }

    [TestMethod]
    [DataRow("Head of", "Lead of")]
    [DataRow("Line 1", "Line 9")]
    [DataRow("T08:05:09Z</xd:SigningTime>", "T08:05:08Z</xd:SigningTime>")]
    public void AChangeInsideTheSignature_MakesItInvalid(string from, string to)
    {
        byte[] signed = Sign(Unsigned(), Full());
        string content = Read(signed, "_xmlsignatures/sig1.xml")!;
        Assert.Contains(from, content);

        byte[] changed = Replace(signed, "_xmlsignatures/sig1.xml", content.Replace(from, to, StringComparison.Ordinal));

        Assert.AreEqual(SignatureValidity.Invalid, Verify(changed, RsaCertificate).Single().Validity);
    }

    [TestMethod]
    public void TheSignature_IsValidAgainstTheXadesSchema()
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_XADES_SCHEMAS") is not { Length: > 0 } folder)
        {
            Assert.Inconclusive("POWERSHARP_XADES_SCHEMAS does not name a folder with xades.xsd and dsig.xsd.");
            return;
        }

        var schemas = new XmlSchemaSet { XmlResolver = null };
        foreach (string file in new[] { "dsig.xsd", "xades.xsd" })
        {
            using var reader = XmlReader.Create(Path.Combine(folder, file), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
            schemas.Add(null, reader);
        }

        schemas.Compile();
        XmlDocument signature = Signature(Sign(Unsigned(), Full()));
        signature.Schemas = schemas;
        var problems = new List<string>();
        signature.Validate((_, e) => problems.Add(e.Severity + ": " + e.Message));

        // The content of a signature property is any other namespace, validated only where a schema is known: the OPC and Office ones are not loaded.
        problems.RemoveAll(static p => p.StartsWith("Warning", StringComparison.Ordinal));
        Assert.IsTrue(schemas.GlobalElements.Contains(new XmlQualifiedName("QualifyingProperties", Xades)));
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }
}
