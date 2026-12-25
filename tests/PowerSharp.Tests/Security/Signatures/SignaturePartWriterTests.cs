// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of <see cref="SignaturePartWriter"/> (T32.06.05, FR-SEC-147, SR-SEC-009): the parts, their relationships and types, and co-signing.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-147")]
[Requirement("SR-SEC-009")]
public sealed class SignaturePartWriterTests
{
    private const string OriginType = "application/vnd.openxmlformats-package.digital-signature-origin";
    private const string SignatureType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";
    private const string SignatureRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";

    private static void AssertBothValid(byte[] package)
    {
        IReadOnlyList<DigitalSignature> verified = Verify(package, RsaCertificate, OtherRsaCertificate);
        Assert.HasCount(2, verified);
        foreach (DigitalSignature signature in verified)
        {
            Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
            Assert.IsTrue(signature.CoversDocument);
        }

        Assert.AreEqual(RsaCertificate.Thumbprint, verified[0].Certificate!.Thumbprint);
        Assert.AreEqual(OtherRsaCertificate.Thumbprint, verified[1].Certificate!.Thumbprint);
    }

    private static XmlElement[] Children(byte[] package, string item)
    {
        var document = new XmlDocument();
        document.LoadXml(Read(package, item)!);
        return [.. document.DocumentElement!.ChildNodes.Cast<XmlElement>()];
    }

    [TestMethod]
    public void TheParts_HaveTheNamesTypesAndRelationshipsOfTheSpecification()
    {
        byte[] signed = Sign(Unsigned(), new SignatureRequest(RsaCertificate));

        Assert.AreEqual(string.Empty, Read(signed, "_xmlsignatures/origin.sigs"));
        XmlElement[] types = Children(signed, "[Content_Types].xml");
        Assert.AreEqual(OriginType, types.Single(static e => e.GetAttribute("Extension") == "sigs").GetAttribute("ContentType"));
        Assert.AreEqual(SignatureType, types.Single(static e => e.GetAttribute("PartName") == "/_xmlsignatures/sig1.xml").GetAttribute("ContentType"));
        Assert.AreEqual(1, Children(signed, "_rels/.rels").Count(static e => e.GetAttribute("Type") == OriginRelationship));
        XmlElement relationship = Children(signed, "_xmlsignatures/_rels/origin.sigs.rels").Single();
        Assert.AreEqual(SignatureRelationship, relationship.GetAttribute("Type"));
        Assert.AreEqual("sig1.xml", relationship.GetAttribute("Target"));
    }

    [TestMethod]
    public void EveryOtherItem_KeepsItsBytes()
    {
        byte[] unsigned = Unsigned();
        byte[] signed = Sign(unsigned, new SignatureRequest(RsaCertificate));

        using var before = new ZipArchive(new MemoryStream(unsigned), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in before.Entries.Where(static e => e.FullName is not ("[Content_Types].xml" or "_rels/.rels")))
        {
            Assert.AreEqual(Read(unsigned, entry.FullName), Read(signed, entry.FullName), entry.FullName);
        }
    }

    [TestMethod]
    public void TwoRequestsInOneSave_AreBothValid()
    {
        AssertBothValid(Sign(Unsigned(), new SignatureRequest(RsaCertificate), new SignatureRequest(OtherRsaCertificate)));
    }

    [TestMethod]
    public void ASecondSigner_KeepsTheFirstSignatureAndItsBytes()
    {
        byte[] once = Sign(Unsigned(), new SignatureRequest(RsaCertificate));
        byte[] twice = Sign(once, new SignatureRequest(OtherRsaCertificate));

        AssertBothValid(twice);
        Assert.AreEqual(Read(once, "_xmlsignatures/sig1.xml"), Read(twice, "_xmlsignatures/sig1.xml"));
        Assert.AreEqual(1, Children(twice, "_rels/.rels").Count(static e => e.GetAttribute("Type") == OriginRelationship));
        Assert.HasCount(2, Children(twice, "_xmlsignatures/_rels/origin.sigs.rels"));
    }

    [TestMethod]
    public void AChangeAfterCoSigning_InvalidatesBoth()
    {
        byte[] signed = Sign(Unsigned(), new SignatureRequest(RsaCertificate), new SignatureRequest(OtherRsaCertificate));

        IReadOnlyList<DigitalSignature> verified = Verify(Replace(signed, "ppt/slides/slide1.xml", "<p:sld xmlns:p=\"urn:p\"/>"), RsaCertificate, OtherRsaCertificate);

        Assert.IsTrue(verified.All(static s => s.Validity == SignatureValidity.Invalid));
    }

    [TestMethod]
    public void AnOriginRelationshipWithoutAPart_IsReplaced()
    {
        byte[] unsigned = Unsigned();
        string relationships = Read(unsigned, "_rels/.rels")!.Replace(
            "</Relationships>",
            "<Relationship Id=\"stale\" Type=\"" + OriginRelationship + "\" Target=\"gone/origin.sigs\"/></Relationships>",
            StringComparison.Ordinal);

        byte[] signed = Sign(Replace(unsigned, "_rels/.rels", relationships), new SignatureRequest(RsaCertificate));

        Assert.AreEqual(SignatureValidity.Valid, Verify(signed, RsaCertificate).Single().Validity);
        Assert.AreEqual(1, Children(signed, "_rels/.rels").Count(static e => e.GetAttribute("Type") == OriginRelationship));
    }

    [TestMethod]
    public void AnOriginWithAnEmptyRelationshipsPart_IsUsed()
    {
        byte[] signed = Sign(Unsigned(), new SignatureRequest(RsaCertificate));
        byte[] emptied = Replace(signed, "_xmlsignatures/_rels/origin.sigs.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>");

        byte[] again = Sign(emptied, new SignatureRequest(OtherRsaCertificate));

        // The first signature part is still there, so the new one takes the next number.
        Assert.AreEqual("sig2.xml", Children(again, "_xmlsignatures/_rels/origin.sigs.rels").Single().GetAttribute("Target"));
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    [Requirement("FR-SEC-140")]
    [Requirement("FR-SEC-164")]
    public void ASavedPresentation_IsSignedAndVerifiesAfterLoading(OoxmlConformance conformance)
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate) { Comments = "Approved" });
        presentation.Security.Signatures.Add(new SignatureRequest(EcCertificate(ECCurve.NamedCurves.nistP256)));
        var output = new MemoryStream();

        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new FixedTime(), Pptx = new PptxSaveOptions { Conformance = conformance } });

        output.Position = 0;
        using var loaded = Presentation.Load(output);
        IReadOnlyList<DigitalSignature> verified = loaded.Security.Signatures.Verify(Trusting(RsaCertificate, EcCertificate(ECCurve.NamedCurves.nistP256)));
        Assert.HasCount(2, verified);
        foreach (DigitalSignature signature in verified)
        {
            Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
            Assert.IsTrue(signature.CoversDocument);
            Assert.AreEqual(SigningTime, signature.SigningTime);
        }

        Assert.AreEqual("Approved", verified[0].Comments);
    }

    [TestMethod]
    [Requirement("FR-SEC-140")]
    public void ALoadedSignedPresentation_TakesASecondSignature()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var first = new MemoryStream();
        presentation.Save(first, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new FixedTime() });
        first.Position = 0;
        using var loaded = Presentation.Load(first);
        loaded.Security.Signatures.Add(new SignatureRequest(OtherRsaCertificate));
        var second = new MemoryStream();

        loaded.Save(second, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new FixedTime() });

        AssertBothValid(second.ToArray());
    }
}
