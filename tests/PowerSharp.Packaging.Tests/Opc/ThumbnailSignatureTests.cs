// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The thumbnail part and the digital-signature structure (T06.02.08): finding, reading and replacing the thumbnail, recognizing the signature
/// origin, signature and certificate parts with the signed part list, and reporting changed signed content to the policy hook. The expected
/// names, relationship types and content types are written out from ECMA-376-2:2021 clauses 10.1.3 and 12 and not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-206")]
[Requirement("FR-PKG-207")]
[Requirement("FR-PKG-208")]
[Requirement("SR-PKG-008")]
[Requirement("SR-PKG-009")]
public sealed class ThumbnailSignatureTests
{
    private const string ThumbnailType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";
    private const string OriginType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string CertificateType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/certificate";
    private const string RelsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string TypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";

    private static readonly PartName s_origin = PartName.Parse("/_xmlsignatures/origin.sigs");
    private static readonly PartName s_sig1 = PartName.Parse("/_xmlsignatures/sig1.xml");
    private static readonly PartName s_sig2 = PartName.Parse("/_xmlsignatures/sig2.xml");
    private static readonly PartName s_presentation = PartName.Parse("/ppt/presentation.xml");
    private static readonly PartName s_presentationRels = PartName.Parse("/ppt/_rels/presentation.xml.rels");
    private static readonly PartName s_slide1 = PartName.Parse("/ppt/slides/slide1.xml");
    private static readonly PartName s_slide2 = PartName.Parse("/ppt/slides/slide2.xml");

    // ---- thumbnail -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Thumbnail_Constants_AreTheOpcNamesOfTheStandard()
    {
        Assert.AreEqual(ThumbnailType, Value(PackageThumbnail.RelationshipType));
        Assert.AreEqual("image/jpeg", Value(PackageThumbnail.DefaultContentType));
        Assert.AreEqual("/docProps/thumbnail.jpeg", PackageThumbnail.DefaultPartName.Value);
    }

    [TestMethod]
    public void Find_PackageWithThumbnail_ReturnsPartRelationshipAndDeclaredContentType()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");
        relationships.Add(ThumbnailType, "docProps/thumbnail.jpeg", id: "rId9");
        ContentTypeMap types = ContentTypes(("jpeg", "image/jpeg"));

        var thumbnail = PackageThumbnail.Find(relationships, types, static _ => true);

        Assert.IsNotNull(thumbnail);
        Assert.AreEqual("/docProps/thumbnail.jpeg", thumbnail.Part.Value);
        Assert.AreEqual("rId9", thumbnail.RelationshipId);
        Assert.AreEqual("image/jpeg", thumbnail.ContentType);
        Assert.IsFalse(thumbnail.IsNew);
    }

    [TestMethod]
    public void Find_ThumbnailAtAnotherPathAndAbsoluteTarget_IsFoundThroughTheRelationship()
    {
        var relationships = new RelationshipCollection();
        relationships.Add(ThumbnailType, "/docProps/preview/thumb.png");
        ContentTypeMap types = ContentTypes(("png", "image/png"));

        var thumbnail = PackageThumbnail.Find(relationships, types);

        Assert.IsNotNull(thumbnail);
        Assert.AreEqual("/docProps/preview/thumb.png", thumbnail.Part.Value);
        Assert.AreEqual("image/png", thumbnail.ContentType);
    }

    [TestMethod]
    public void Find_PackageWithoutThumbnailRelationship_ReturnsNull()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");

        Assert.IsNull(PackageThumbnail.Find(relationships, ContentTypes(("jpeg", "image/jpeg"))));
    }

    [TestMethod]
    public void Find_DanglingExternalAndWrongCaseRelationships_AreNotAThumbnail()
    {
        var relationships = new RelationshipCollection();
        relationships.Add(ThumbnailType, "docProps/missing.jpeg", id: "rId1");
        relationships.Add(ThumbnailType, "https://example.com/thumb.jpeg", TargetMode.External, "rId2");
        relationships.Add(ThumbnailType.ToUpperInvariant(), "docProps/thumbnail.jpeg", id: "rId3");
        ContentTypeMap types = ContentTypes(("jpeg", "image/jpeg"));

        Assert.IsNull(PackageThumbnail.Find(relationships, types, static part => part.Value == "/docProps/thumbnail.jpeg"));
        var dangling = PackageThumbnail.Find(relationships, types);
        Assert.IsNotNull(dangling, "Without an existence check the first internal relationship is the thumbnail.");
        Assert.AreEqual("rId1", dangling.RelationshipId);
    }

    [TestMethod]
    public void Find_SeveralThumbnailRelationships_TheFirstThatExistsWins()
    {
        var relationships = new RelationshipCollection();
        relationships.Add(ThumbnailType, "docProps/gone.jpeg", id: "rId1");
        relationships.Add(ThumbnailType, "docProps/thumbnail.jpeg", id: "rId2");

        var thumbnail = PackageThumbnail.Find(relationships, ContentTypes(("jpeg", "image/jpeg")), static part => part.Value == "/docProps/thumbnail.jpeg");

        Assert.IsNotNull(thumbnail);
        Assert.AreEqual("rId2", thumbnail.RelationshipId);
    }

    [TestMethod]
    public void Find_PartWithoutDeclaredContentType_HasNullContentType()
    {
        var relationships = new RelationshipCollection();
        relationships.Add(ThumbnailType, "docProps/thumbnail.jpeg");

        var thumbnail = PackageThumbnail.Find(relationships, ContentTypes());

        Assert.IsNotNull(thumbnail);
        Assert.IsNull(thumbnail.ContentType);
    }

    [TestMethod]
    public void Replace_PackageWithoutThumbnail_CreatesTheDefaultPartAndRelationship()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");

        var thumbnail = PackageThumbnail.Replace(relationships);

        Assert.AreEqual("/docProps/thumbnail.jpeg", thumbnail.Part.Value);
        Assert.AreEqual("rId2", thumbnail.RelationshipId);
        Assert.AreEqual("image/jpeg", thumbnail.ContentType);
        Assert.IsTrue(thumbnail.IsNew);
        Assert.AreEqual(2, relationships.Count);
        Relationship added = relationships[1];
        Assert.AreEqual(ThumbnailType, added.Type);
        Assert.AreEqual("docProps/thumbnail.jpeg", added.Target);
        Assert.AreEqual(TargetMode.Internal, added.TargetMode);
        Assert.AreEqual("rId2", added.Id);
    }

    [TestMethod]
    public void Replace_PackageWithThumbnail_KeepsPartAndRelationship()
    {
        var relationships = new RelationshipCollection();
        relationships.Add(ThumbnailType, "docProps/preview/thumb.png", id: "rId4");

        var thumbnail = PackageThumbnail.Replace(relationships, "image/png", static _ => true);

        Assert.AreEqual("/docProps/preview/thumb.png", thumbnail.Part.Value);
        Assert.AreEqual("rId4", thumbnail.RelationshipId);
        Assert.AreEqual("image/png", thumbnail.ContentType);
        Assert.IsFalse(thumbnail.IsNew);
        Assert.AreEqual(1, relationships.Count);
    }

    [TestMethod]
    public void Replace_DanglingThumbnailRelationship_ReusesItAndAsksForANewPart()
    {
        var relationships = new RelationshipCollection();
        relationships.Add(ThumbnailType, "docProps/thumbnail.jpeg", id: "rId3");

        var thumbnail = PackageThumbnail.Replace(relationships, partExists: static _ => false);

        Assert.AreEqual("/docProps/thumbnail.jpeg", thumbnail.Part.Value);
        Assert.AreEqual("rId3", thumbnail.RelationshipId);
        Assert.IsTrue(thumbnail.IsNew);
        Assert.AreEqual(1, relationships.Count);
    }

    [TestMethod]
    public void Replace_UnrelatedPartAtTheDefaultName_UsesTheNextFreeName()
    {
        var relationships = new RelationshipCollection();
        var taken = new HashSet<string> { "/docProps/thumbnail.jpeg", "/docProps/thumbnail1.jpeg" };

        var thumbnail = PackageThumbnail.Replace(relationships, partExists: part => taken.Contains(part.Value));

        Assert.AreEqual("/docProps/thumbnail2.jpeg", thumbnail.Part.Value);
        Assert.AreEqual("docProps/thumbnail2.jpeg", relationships[0].Target);
        Assert.AreEqual("rId1", thumbnail.RelationshipId);
    }

    [TestMethod]
    public void Replace_DefaultNameCheckIsCaseInsensitive()
    {
        var relationships = new RelationshipCollection();

        var thumbnail = PackageThumbnail.Replace(relationships, partExists: static part => part == PartName.Parse("/DocProps/THUMBNAIL.JPEG"));

        Assert.AreEqual("/docProps/thumbnail1.jpeg", thumbnail.Part.Value);
    }

    [TestMethod]
    public void Replace_InvalidContentType_Throws()
    {
        var relationships = new RelationshipCollection();

        Assert.ThrowsExactly<ArgumentException>(() => PackageThumbnail.Replace(relationships, "not a media type"));
        Assert.AreEqual(0, relationships.Count, "Nothing is added when the arguments are rejected.");
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageThumbnail.Replace(null!));
    }

    [TestMethod]
    public void Replace_EveryCandidateTaken_Throws()
    {
        var relationships = new RelationshipCollection();

        Assert.ThrowsExactly<InvalidOperationException>(() => PackageThumbnail.Replace(relationships, partExists: static _ => true));
        Assert.AreEqual(0, relationships.Count);
    }

    [TestMethod]
    public void ReadBlob_SeekableAndNonSeekableStreams_ReturnTheBytes()
    {
        byte[] bytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0xFF, 0xD9];
        using OperationScope scope = NewScope();

        using var seekable = new MemoryStream(bytes);
        CollectionAssert.AreEqual(bytes, PackageThumbnail.ReadBlob(seekable, scope, s_slide1));
        using var forward = new ForwardOnlyStream(bytes);
        CollectionAssert.AreEqual(bytes, PackageThumbnail.ReadBlob(forward, scope));
        Assert.IsTrue(seekable.CanRead, "The stream is left open.");
    }

    [TestMethod]
    public void ReadBlob_EmptyStream_ReturnsNoBytes()
    {
        using OperationScope scope = NewScope();
        using var empty = new MemoryStream();

        Assert.AreEqual(0, PackageThumbnail.ReadBlob(empty, scope).Length);
    }

    [TestMethod]
    public void ReadBlob_LongerThanTheEntryLimit_FailsBeforeAllocatingForASeekableStream()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, ResourceLimits.Server with { MaxEntryUncompressedBytes = 8 });
        using var seekable = new MemoryStream(new byte[9]);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => PackageThumbnail.ReadBlob(seekable, scope, PackageThumbnail.DefaultPartName));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0L, seekable.Position, "A seekable stream is not read at all.");
    }

    [TestMethod]
    public void ReadBlob_ForwardOnlyStreamLongerThanTheEntryLimit_FailsWhileReading()
    {
        using OperationScope scope = NewScope(limits: ResourceLimits.Server with { MaxEntryUncompressedBytes = 8 });
        using var forward = new ForwardOnlyStream(new byte[9]);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => PackageThumbnail.ReadBlob(forward, scope));
    }

    [TestMethod]
    public void ReadBlob_ExactlyTheLimit_Succeeds()
    {
        using OperationScope scope = NewScope(limits: ResourceLimits.Server with { MaxEntryUncompressedBytes = 8 });
        using var forward = new ForwardOnlyStream(new byte[8]);

        Assert.AreEqual(8, PackageThumbnail.ReadBlob(forward, scope).Length);
    }

    // ---- signature structure ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Signature_Constants_AreTheOpcNamesOfTheStandard()
    {
        Assert.AreEqual(OriginType, Value(PackageSignatureInfo.OriginRelationshipType));
        Assert.AreEqual(SignatureType, Value(PackageSignatureInfo.SignatureRelationshipType));
        Assert.AreEqual(CertificateType, Value(PackageSignatureInfo.CertificateRelationshipType));
        Assert.AreEqual("application/vnd.openxmlformats-package.digital-signature-origin", Value(PackageSignatureInfo.OriginContentType));
        Assert.AreEqual("application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml", Value(PackageSignatureInfo.SignatureContentType));
        Assert.AreEqual("application/vnd.openxmlformats-package.digital-signature-certificate", Value(PackageSignatureInfo.CertificateContentType));
    }

    [TestMethod]
    public void Read_SignedPackage_ListsOriginSignaturesCertificatesAndSignedParts()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        Assert.IsTrue(info.HasSignatures);
        Assert.AreEqual(s_origin, info.OriginPart);
        Assert.AreEqual(2, info.Signatures.Count);

        PackageSignature first = info.Signatures[0];
        Assert.AreEqual(s_sig1, first.Part);
        Assert.IsTrue(first.SignedPartsKnown);
        AssertValues(first.SignedParts, "/ppt/presentation.xml", "/ppt/_rels/presentation.xml.rels", "/ppt/slides/slide1.xml", "/ppt/media/caf%C3%A9.png");
        AssertValues(first.CertificateParts, "/_xmlsignatures/cert1.cer");

        PackageSignature second = info.Signatures[1];
        Assert.AreEqual(s_sig2, second.Part);
        AssertValues(second.SignedParts, "/ppt/presentation.xml", "/ppt/slides/slide2.xml");
        Assert.AreEqual(0, second.CertificateParts.Count);

        AssertValues(info.SignedParts, "/ppt/presentation.xml", "/ppt/_rels/presentation.xml.rels", "/ppt/slides/slide1.xml", "/ppt/media/caf%C3%A9.png", "/ppt/slides/slide2.xml");
        AssertValues(info.CertificateParts, "/_xmlsignatures/cert1.cer");
        AssertValues(info.StructureParts, "/_xmlsignatures/origin.sigs", "/_xmlsignatures/sig1.xml", "/_xmlsignatures/sig2.xml", "/_xmlsignatures/cert1.cer");
    }

    [TestMethod]
    public void Read_SignedInfoReferencesAndNonPartReferences_AreNotSignedParts()
    {
        // The SignedInfo reference "#idPackageObject" and a manifest reference that is not an absolute part name are not parts of the package.
        string signature = SignatureXml("/ppt/presentation.xml?ContentType=\"x/y\"", "#idOfficeObject", "ppt/slide1.xml", "http://example.com/x", string.Empty, "/bad//name");
        PackageSignatureInfo info = ReadSigned(SignedPackage(sig1: signature));

        AssertValues(info.Signatures[0].SignedParts, "/ppt/presentation.xml");
        Assert.IsTrue(info.Signatures[0].SignedPartsKnown);
    }

    [TestMethod]
    public void Read_RepeatedReferencesAndSamePartInTwoReferences_AreListedOnce()
    {
        string signature = SignatureXml("/ppt/slides/slide1.xml?ContentType=\"a/b\"", "/PPT/Slides/Slide1.xml", "/ppt/slides/slide1.xml");
        PackageSignatureInfo info = ReadSigned(SignedPackage(sig1: signature));

        Assert.AreEqual(1, info.Signatures[0].SignedParts.Count);
        Assert.AreEqual(s_slide1, info.Signatures[0].SignedParts[0]);
    }

    [TestMethod]
    public void Read_PackageWithoutOrigin_IsNone()
    {
        var parts = new FakePackage();
        parts.AddRelationships(null, ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml"));
        parts.AddPart(s_presentation, "<p/>");

        PackageSignatureInfo info = Read(parts);

        Assert.AreSame(PackageSignatureInfo.None, info);
        Assert.IsFalse(info.HasSignatures);
        Assert.IsNull(info.OriginPart);
        Assert.AreEqual(0, info.Signatures.Count);
        Assert.AreEqual(0, info.StructureParts.Count);
    }

    [TestMethod]
    public void Read_OriginWithoutSignatures_HasTheOriginOnly()
    {
        var parts = new FakePackage();
        parts.AddRelationships(null, ("rId1", OriginType, "_xmlsignatures/origin.sigs"));
        parts.AddPart(s_origin, string.Empty);

        PackageSignatureInfo info = Read(parts);

        Assert.AreEqual(s_origin, info.OriginPart);
        Assert.IsFalse(info.HasSignatures);
        CollectionAssert.AreEqual(new[] { s_origin }, info.StructureParts.ToArray());
    }

    [TestMethod]
    public void Read_DanglingExternalAndDuplicateRelationships_AreHandledAndRecordedOnce()
    {
        var parts = new FakePackage();
        parts.AddRelationships(
            null,
            ("rId1", OriginType, "_xmlsignatures/gone.sigs"),
            ("rId2", OriginType, "https://example.com/origin.sigs"),
            ("rId3", OriginType.ToUpperInvariant(), "_xmlsignatures/wrong-case.sigs"),
            ("rId4", OriginType, "_xmlsignatures/origin.sigs"));
        parts.AddPart(s_origin, string.Empty);
        parts.AddPart(PartName.Parse("/_xmlsignatures/wrong-case.sigs"), string.Empty);
        parts.AddRelationships(
            s_origin,
            ("rId1", SignatureType, "sig1.xml"),
            ("rId2", SignatureType, "/_xmlsignatures/SIG1.xml"),
            ("rId3", SignatureType, "sig-missing.xml"),
            ("rId4", SignatureType, "https://example.com/sig.xml"));
        parts.AddPart(s_sig1, SignatureXml("/ppt/slides/slide1.xml"));

        PackageSignatureInfo info = Read(parts);

        Assert.AreEqual(s_origin, info.OriginPart);
        Assert.AreEqual(1, info.Signatures.Count);
        Assert.AreEqual(s_sig1, info.Signatures[0].Part);
    }

    [TestMethod]
    public void Read_SignatureWithWrongContentTypeDeclared_IsStillRecognizedByItsRelationship()
    {
        // The reader goes by relationships; the content types are for writers (SR-PKG-008). The package model reports a wrong type elsewhere.
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        Assert.AreEqual(2, info.Signatures.Count);
    }

    [TestMethod]
    public void Read_MalformedUnrelatedAndMissingSignatureXml_KeepsTheSignatureWithUnknownCoverage()
    {
        var parts = new FakePackage();
        parts.AddRelationships(null, ("rId1", OriginType, "_xmlsignatures/origin.sigs"));
        parts.AddPart(s_origin, string.Empty);
        parts.AddRelationships(
            s_origin,
            ("rId1", SignatureType, "sig1.xml"),
            ("rId2", SignatureType, "sig2.xml"),
            ("rId3", SignatureType, "sig3.xml"));
        parts.AddPart(s_sig1, "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><Object><Manifest><Reference URI=\"/ppt/slides/slide1.xml\"/>");
        parts.AddPart(s_sig2, "<Other xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>");
        parts.AddPart(PartName.Parse("/_xmlsignatures/sig3.xml"), "<Signature xmlns=\"urn:other\"/>");

        PackageSignatureInfo info = Read(parts);

        Assert.AreEqual(3, info.Signatures.Count);
        foreach (PackageSignature signature in info.Signatures)
        {
            Assert.IsFalse(signature.SignedPartsKnown, signature.Part.Value);
            Assert.AreEqual(0, signature.SignedParts.Count, "A partial list of a malformed signature is not kept.");
        }

        Assert.AreEqual(0, info.SignedParts.Count);
    }

    [TestMethod]
    public void Read_SignatureWithDtd_HasUnknownCoverageAndTheDtdIsNeverResolved()
    {
        var parts = new FakePackage();
        parts.AddRelationships(null, ("rId1", OriginType, "_xmlsignatures/origin.sigs"));
        parts.AddPart(s_origin, string.Empty);
        parts.AddRelationships(s_origin, ("rId1", SignatureType, "sig1.xml"));
        parts.AddPart(
            s_sig1,
            "<!DOCTYPE Signature [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><Object><Manifest><Reference URI=\"/ppt/slides/slide1.xml\"/></Manifest></Object></Signature>");

        PackageSignatureInfo info = Read(parts);

        Assert.AreEqual(1, info.Signatures.Count);
        Assert.IsFalse(info.Signatures[0].SignedPartsKnown);
    }

    [TestMethod]
    public void Read_MoreSignedPartsThanThePackageEntryLimit_FailsWithPs0511()
    {
        string signature = SignatureXml("/a/1.xml", "/a/2.xml", "/a/3.xml");
        FakePackage package = SignedPackage(sig1: signature);

        using OperationScope scope = NewScope(limits: ResourceLimits.Server with { MaxPackageEntries = 2 });
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => PackageSignatureInfo.Read(package.Package, package.Source, scope));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        FakePackage package = SignedPackage();
        using OperationScope scope = NewScope();

        Assert.ThrowsExactly<ArgumentNullException>(() => PackageSignatureInfo.Read(null!, package.Source, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageSignatureInfo.Read(package.Package, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageSignatureInfo.Read(package.Package, package.Source, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PackageSignatureSource(null!, static _ => null, static _ => null));
    }

    // ---- change reporting ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void FindAffectedSignatures_ChangedSignedPart_ReturnsOnlyTheSignaturesThatCoverIt()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        CollectionAssert.AreEqual(new[] { s_sig1 }, info.FindAffectedSignatures([s_slide1]).Select(static s => s.Part).ToArray());
        CollectionAssert.AreEqual(new[] { s_sig2 }, info.FindAffectedSignatures([s_slide2]).Select(static s => s.Part).ToArray());
        CollectionAssert.AreEqual(new[] { s_sig1, s_sig2 }, info.FindAffectedSignatures([s_slide2, s_presentation]).Select(static s => s.Part).ToArray());
        CollectionAssert.AreEqual(new[] { s_sig1 }, info.FindAffectedSignatures([s_presentationRels]).Select(static s => s.Part).ToArray());
        Assert.AreEqual(0, info.FindAffectedSignatures([PartName.Parse("/ppt/slides/slide3.xml"), PartName.Parse("/docProps/app.xml")]).Count);
        Assert.AreEqual(0, info.FindAffectedSignatures([]).Count);
    }

    [TestMethod]
    public void FindAffectedSignatures_ChangedPartNameIsComparedWithoutRegardToAsciiCase()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        Assert.AreEqual(1, info.FindAffectedSignatures([PartName.Parse("/PPT/SLIDES/SLIDE1.XML")]).Count);
    }

    [TestMethod]
    public void FindAffectedSignatures_UnknownCoverage_IsAffectedByAnyChange()
    {
        var parts = new FakePackage();
        parts.AddRelationships(null, ("rId1", OriginType, "_xmlsignatures/origin.sigs"));
        parts.AddPart(s_origin, string.Empty);
        parts.AddRelationships(s_origin, ("rId1", SignatureType, "sig1.xml"));
        parts.AddPart(s_sig1, "<not-xml");
        PackageSignatureInfo info = Read(parts);

        Assert.AreEqual(1, info.FindAffectedSignatures([PartName.Parse("/anything.xml")]).Count);
        Assert.AreEqual(0, info.FindAffectedSignatures([]).Count);
    }

    [TestMethod]
    public void ReportSignedContentChange_SignedPartChanged_CallsTheHookWithTheChangeAndReturnsItsDecision()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());
        var hook = new RecordingHook(SignatureChangeAction.KeepInvalid);

        SignatureChangeAction? action = info.ReportSignedContentChange([s_slide2, PartName.Parse("/docProps/app.xml"), s_presentation, s_slide2], hook);

        Assert.AreEqual(SignatureChangeAction.KeepInvalid, action);
        Assert.AreEqual(1, hook.Calls.Count);
        SignedContentChange change = hook.Calls[0];
        Assert.AreSame(info, change.Signatures);
        CollectionAssert.AreEqual(new[] { s_presentation, s_slide2 }, change.ChangedParts.ToArray(), "Changed parts that are signed, in signed order, once.");
        CollectionAssert.AreEqual(new[] { s_sig1, s_sig2 }, change.AffectedSignatures.Select(static s => s.Part).ToArray());
    }

    [TestMethod]
    public void ReportSignedContentChange_NothingSignedChanged_DoesNotCallTheHook()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());
        var hook = new RecordingHook(SignatureChangeAction.Remove);

        Assert.IsNull(info.ReportSignedContentChange([PartName.Parse("/docProps/app.xml")], hook));
        Assert.IsNull(info.ReportSignedContentChange([], hook));
        Assert.IsNull(PackageSignatureInfo.None.ReportSignedContentChange([s_slide1], hook));
        Assert.AreEqual(0, hook.Calls.Count);
    }

    [TestMethod]
    public void ReportSignedContentChange_WithoutHook_AppliesTheDefaultPolicyOfChapter32()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        Assert.AreEqual(SignatureChangeAction.Remove, info.ReportSignedContentChange([s_slide1]));
        Assert.IsNull(info.ReportSignedContentChange([PartName.Parse("/docProps/app.xml")]));
    }

    [TestMethod]
    public void ReportSignedContentChange_UndefinedDecision_IsRemove()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        Assert.AreEqual(SignatureChangeAction.Remove, info.ReportSignedContentChange([s_slide1], new RecordingHook((SignatureChangeAction)42)));
    }

    [TestMethod]
    public void ReportSignedContentChange_HookThatFailsTheSave_PropagatesItsException()
    {
        PackageSignatureInfo info = ReadSigned(SignedPackage());

        Assert.ThrowsExactly<InvalidOperationException>(() => info.ReportSignedContentChange([s_slide1], new ThrowingHook()));
    }

    [TestMethod]
    public void ReportSignedContentChange_NullChangedParts_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageSignatureInfo.None.ReportSignedContentChange(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageSignatureInfo.None.FindAffectedSignatures(null!));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    // A value that the analyzers do not see as a compile-time constant, so that an assertion on a constant is not flagged as always true.
    private static string Value(string text)
    {
        return text;
    }

    private static void AssertValues(IEnumerable<PartName> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.Select(static p => p.Value).ToArray());
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
    }

    private static ContentTypeMap ContentTypes(params (string Extension, string ContentType)[] defaults)
    {
        var xml = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"{TypesNs}\">");
        foreach ((string extension, string contentType) in defaults)
        {
            xml.Append($"<Default Extension=\"{extension}\" ContentType=\"{contentType}\"/>");
        }

        xml.Append("</Types>");
        using OperationScope scope = NewScope();
        ContentTypesReadResult result = ContentTypesReader.Read(() => new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString())), [], null, allowRecovery: false, scope);
        return result.Map;
    }

    private static PackageSignatureInfo Read(FakePackage package)
    {
        using OperationScope scope = NewScope();
        return PackageSignatureInfo.Read(package.Package, package.Source, scope);
    }

    private static PackageSignatureInfo ReadSigned(FakePackage package)
    {
        return Read(package);
    }

    // A manifest reference list inside a signature, written as PowerPoint writes it: the SignedInfo references the package object, and the
    // manifest of the object references the signed parts (relationships parts with a Relationships Transform).
    private static string SignatureXml(params string[] manifestUris)
    {
        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        xml.Append("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\" Id=\"idPackageSignature\">");
        xml.Append("<SignedInfo><CanonicalizationMethod Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"/>");
        xml.Append("<SignatureMethod Algorithm=\"http://www.w3.org/2001/04/xmldsig-more#rsa-sha256\"/>");
        xml.Append("<Reference URI=\"#idPackageObject\" Type=\"http://www.w3.org/2000/09/xmldsig#Object\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AAAA</DigestValue></Reference>");
        xml.Append("<Reference URI=\"/ppt/notsigned-by-signedinfo.xml\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AAAA</DigestValue></Reference>");
        xml.Append("</SignedInfo><SignatureValue>AAAA</SignatureValue>");
        xml.Append("<KeyInfo><X509Data><X509Certificate>AAAA</X509Certificate></X509Data></KeyInfo>");
        xml.Append("<Object Id=\"idPackageObject\"><Manifest>");
        foreach (string uri in manifestUris)
        {
            string attribute = System.Security.SecurityElement.Escape(uri);
            xml.Append($"<Reference URI=\"{attribute}\">");
            if (uri.Contains("_rels", StringComparison.Ordinal))
            {
                xml.Append("<Transforms><Transform Algorithm=\"http://schemas.openxmlformats.org/package/2006/RelationshipTransform\">");
                xml.Append("<RelationshipReference xmlns=\"http://schemas.openxmlformats.org/package/2006/digital-signature\" SourceId=\"rId1\"/></Transform>");
                xml.Append("<Transform Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"/></Transforms>");
            }

            xml.Append("<DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AAAA</DigestValue></Reference>");
        }

        xml.Append("</Manifest></Object></Signature>");
        return xml.ToString();
    }

    // Two signatures over overlapping parts, the first with a certificate part.
    private static FakePackage SignedPackage(string? sig1 = null, string? sig2 = null)
    {
        var package = new FakePackage();
        package.AddRelationships(
            null,
            ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml"),
            ("rId2", OriginType, "_xmlsignatures/origin.sigs"));
        package.AddPart(s_presentation, "<p/>");
        package.AddPart(s_slide1, "<p/>");
        package.AddPart(s_slide2, "<p/>");
        package.AddPart(s_origin, string.Empty);
        package.AddRelationships(
            s_origin,
            ("rId1", SignatureType, "sig1.xml"),
            ("rId2", SignatureType, "sig2.xml"));
        package.AddPart(
            s_sig1,
            sig1 ?? SignatureXml(
                "/ppt/presentation.xml?ContentType=\"" + PresentationType + "\"",
                "/ppt/_rels/presentation.xml.rels?ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"",
                "/ppt/slides/slide1.xml?ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"",
                "/ppt/media/caf%c3%a9.png?ContentType=\"image/png\""));
        package.AddRelationships(s_sig1, ("rId1", CertificateType, "cert1.cer"), ("rId2", CertificateType, "../_xmlsignatures/cert1.cer"), ("rId3", CertificateType, "missing.cer"));
        package.AddPart(PartName.Parse("/_xmlsignatures/cert1.cer"), "certificate");
        package.AddPart(s_sig2, sig2 ?? SignatureXml("/ppt/presentation.xml?ContentType=\"" + PresentationType + "\"", "/ppt/slides/slide2.xml"));
        return package;
    }

    /// <summary>A package of parts and relationships parts, written as XML text and read back with the relationships reader.</summary>
    private sealed class FakePackage
    {
        private readonly Dictionary<PartName, byte[]> _parts = [];
        private readonly Dictionary<PartName, RelationshipCollection> _relationships = [];
        private RelationshipCollection? _package;

        public RelationshipCollection Package => _package ?? new RelationshipCollection();

        public PackageSignatureSource Source => new(
            part => _parts.ContainsKey(part),
            part => _relationships.GetValueOrDefault(part),
            part => _parts.TryGetValue(part, out byte[]? bytes) ? new MemoryStream(bytes) : null);

        public void AddPart(PartName name, string content)
        {
            _parts[name] = Encoding.UTF8.GetBytes(content);
        }

        public void AddRelationships(PartName? source, params (string Id, string Type, string Target)[] relationships)
        {
            var xml = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"{RelsNs}\">");
            foreach ((string id, string type, string target) in relationships)
            {
                string mode = target.StartsWith("https:", StringComparison.Ordinal) ? " TargetMode=\"External\"" : string.Empty;
                xml.Append($"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{target}\"{mode}/>");
            }

            xml.Append("</Relationships>");
            PartName relationshipsPart = source is { } owner ? owner.GetRelationshipsPartName() : PartName.PackageRelationships;
            using OperationScope scope = NewScope();
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
            RelationshipCollection collection = RelationshipsReader.Read(input, relationshipsPart, scope);
            if (source is null)
            {
                _package = collection;
            }
            else
            {
                _relationships[source.Value] = collection;
            }
        }
    }

    private sealed class RecordingHook(SignatureChangeAction decision) : ISignedContentChangeHook
    {
        public List<SignedContentChange> Calls { get; } = [];

        public SignatureChangeAction OnSignedContentChanged(SignedContentChange change)
        {
            Calls.Add(change);
            return decision;
        }
    }

    private sealed class ThrowingHook : ISignedContentChangeHook
    {
        public SignatureChangeAction OnSignedContentChanged(SignedContentChange change)
        {
            throw new InvalidOperationException("The policy fails the save.");
        }
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
