// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="PackageObjectBuilder"/> (T32.06.03, FR-SEC-142): the manifest of a signed package is compared with the parts, the relationship
/// identifiers and hand-written canonical forms, then verified with <see cref="SignatureVerifier"/>. No PowerPoint-signed package is available, so the set
/// of references is not compared with one.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-142")]
public sealed class PackageObjectBuilderTests
{
    private const string RelationshipsType = "application/vnd.openxmlformats-package.relationships+xml";

    private static readonly string[] s_references =
    [
        "/_rels/.rels?ContentType=" + RelationshipsType,
        "/ppt/_rels/presentation.xml.rels?ContentType=" + RelationshipsType,
        "/ppt/presentation.xml?ContentType=" + PresentationType,
        "/ppt/slides/_rels/slide1.xml.rels?ContentType=" + RelationshipsType,
        "/ppt/slides/slide1.xml?ContentType=" + SlideType,
    ];

    private static readonly string[] s_transforms = ["http://schemas.openxmlformats.org/package/2006/RelationshipTransform", C14N];

    [TestMethod]
    public void TheManifest_ReferencesEveryPartAndRelationshipsPartButTheCoreProperties()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), new SignatureRequest(RsaCertificate)));

        string[] references = Select(signature, "//ds:Manifest/ds:Reference/@URI");

        CollectionAssert.AreEqual(s_references, references.Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void ARelationshipsPart_IsSignedThroughTheTransformWithEachRelationshipById()
    {
        byte[] unsigned = Unsigned();
        XmlDocument signature = Signature(Sign(unsigned, new SignatureRequest(RsaCertificate)));
        string slide = "//ds:Manifest/ds:Reference[starts-with(@URI,'/ppt/slides/_rels/')]";

        CollectionAssert.AreEqual(s_transforms, Select(signature, slide + "/ds:Transforms/ds:Transform/@Algorithm"));
        Assert.AreEqual("rId7", Select(signature, slide + "//m:RelationshipReference/@SourceId").Single());

        // The package relationships: the presentation is listed, the core properties are not.
        var relationships = new XmlDocument();
        relationships.LoadXml(Read(unsigned, "_rels/.rels")!);
        string id = relationships.DocumentElement!.ChildNodes.Cast<XmlElement>().Single(static e => e.GetAttribute("Type") == OfficeDocument).GetAttribute("Id");
        Assert.AreEqual(id, Select(signature, "//ds:Manifest/ds:Reference[starts-with(@URI,'/_rels/')]//m:RelationshipReference/@SourceId").Single());

        // The canonical form after the transform, written by hand from ECMA-376-2 and Canonical XML 1.0.
        string canonical = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId7\" "
            + "Target=\"https://example.com/?a=1&amp;b=2\" TargetMode=\"External\" Type=\"" + LinkRelationship + "\"></Relationship></Relationships>";
        Assert.AreEqual(Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))), Select(signature, slide + "/ds:DigestValue").Single());
    }

    [TestMethod]
    [DataRow(256, Sha256)]
    [DataRow(384, Sha384)]
    [DataRow(512, Sha512)]
    public void APart_IsDigestedAsItsBytesWithTheHashOfTheRequest(int bits, string uri)
    {
        byte[] unsigned = Unsigned();
        XmlDocument signature = Signature(Sign(unsigned, new SignatureRequest(RsaCertificate) { Hash = new HashAlgorithmName("SHA" + bits) }));
        string slide = "//ds:Manifest/ds:Reference[starts-with(@URI,'/ppt/slides/slide1.xml?')]";

        Assert.AreEqual(uri, Select(signature, slide + "/ds:DigestMethod/@Algorithm").Single());
        Assert.AreEqual(
            Convert.ToBase64String(Hash(uri, Encoding.UTF8.GetBytes(Read(unsigned, "ppt/slides/slide1.xml")!))),
            Select(signature, slide + "/ds:DigestValue").Single());
        Assert.IsEmpty(Select(signature, slide + "/ds:Transforms"));
    }

    [TestMethod]
    public void TheSignatureTime_IsTheOnlyPropertyAfterTheManifest()
    {
        XmlDocument signature = Signature(Sign(Unsigned(), new SignatureRequest(RsaCertificate)));
        XmlNode package = signature.SelectSingleNode("//ds:Object[@Id='idPackageObject']", Names(signature))!;

        Assert.AreEqual("Manifest,SignatureProperties", string.Join(',', package.ChildNodes.Cast<XmlNode>().Select(static n => n.LocalName)));
        Assert.AreEqual("YYYY-MM-DDThh:mm:ssTZD", Select(signature, "//m:SignatureTime/m:Format").Single());
        Assert.AreEqual("2026-12-20T08:05:09Z", Select(signature, "//m:SignatureTime/m:Value").Single());
        Assert.AreEqual("#idPackageSignature", Select(signature, "//ds:SignatureProperty[m:SignatureTime]/@Target").Single());
    }

    [TestMethod]
    public void TheSignature_CoversTheDocument()
    {
        DigitalSignature verified = Verify(Sign(Unsigned(), new SignatureRequest(RsaCertificate)), RsaCertificate).Single();

        Assert.AreEqual(SignatureValidity.Valid, verified.Validity, string.Join(", ", verified.Problems));
        Assert.IsTrue(verified.CoversDocument);
    }

    [TestMethod]
    [DataRow("ppt/slides/slide1.xml", "text", "Text")]
    [DataRow("ppt/slides/_rels/slide1.xml.rels", "example.com", "example.org")]
    [DataRow("ppt/_rels/presentation.xml.rels", "relationships/slide\"", "relationships/slideMaster\"")]
    public void AChangeToACoveredItem_MakesTheSignatureInvalid(string item, string from, string to)
    {
        byte[] signed = Sign(Unsigned(), new SignatureRequest(RsaCertificate));
        string content = Read(signed, item)!;
        Assert.Contains(from, content);

        DigitalSignature verified = Verify(Replace(signed, item, content.Replace(from, to, StringComparison.Ordinal)), RsaCertificate).Single();

        Assert.AreEqual(SignatureValidity.Invalid, verified.Validity);
    }

    [TestMethod]
    public void AChangeToTheCoreProperties_LeavesTheSignatureValid()
    {
        byte[] changed = Replace(Sign(Unsigned(), new SignatureRequest(RsaCertificate)), "docProps/core.xml", "<cp:coreProperties xmlns:cp=\"urn:cp\"><a/></cp:coreProperties>");

        Assert.AreEqual(SignatureValidity.Valid, Verify(changed, RsaCertificate).Single().Validity);
    }
}
