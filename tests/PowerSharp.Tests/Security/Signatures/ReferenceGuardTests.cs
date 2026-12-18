// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="ReferenceGuard"/> (T32.05.07, FR-SEC-234, TR-SEC-005): one attack fixture per rule — duplicate and moved identifiers,
/// references outside the signature or the package, XSLT, XPath, XPath Filter 2.0 and enveloped transforms, DTDs and repeated resolution — each
/// rejected by the guard and by the verifiers that call it (<see cref="SignedInfoVerifier"/>, <see cref="ManifestReferenceVerifier"/>). The attack
/// signatures are otherwise correctly signed by the test signer, so only the attack makes them fail.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-234")]
[Requirement("TR-SEC-005")]
public sealed class ReferenceGuardTests
{
    private const string Xslt = "http://www.w3.org/TR/1999/REC-xslt-19991116";
    private const string XPath = "http://www.w3.org/TR/1999/REC-xpath-19991116";
    private const string XPathFilter2 = "http://www.w3.org/2002/06/xmldsig-filter2";
    private const string Enveloped = "http://www.w3.org/2000/09/xmldsig#enveloped-signature";
    private const string AnyDigest = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    private static SignedInfoVerification VerifySignedInfo(string xml, out ReferenceGuard guard)
    {
        using OperationScope scope = Scope(out _);
        LocatedSignature signature = Load(xml);
        guard = ReferenceGuard.Create(signature);
        return SignedInfoVerifier.Verify(signature, guard, RsaCertificate, scope);
    }

    private static string ExtraReference(string uri, string transforms = "")
    {
        return "<Reference URI=\"" + uri + "\">" + (transforms.Length == 0 ? string.Empty : "<Transforms>" + transforms + "</Transforms>")
            + "<DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>" + AnyDigest + "</DigestValue></Reference>";
    }

    private static string Transform(string algorithm)
    {
        return "<Transform Algorithm=\"" + algorithm + "\"></Transform>";
    }

    private static ManifestVerification VerifyManifest(string xml, out PackagePartResolver resolver)
    {
        LocatedSignature signature = Load(xml);
        return VerifyManifest(signature, ReferenceGuard.Create(signature), out resolver);
    }

    private static ManifestVerification VerifyManifest(LocatedSignature signature, ReferenceGuard guard, out PackagePartResolver resolver)
    {
        var builder = new OpcBuilder();
        builder.AddPart("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", PresentationXml);
        using OperationScope scope = Scope(out _);
        using var source = new MemoryStream(builder.Build(), writable: false);
        using var package = OpcPackage.Open(source, new PackageReadOptions(), scope);
        resolver = new PackagePartResolver(package);
        return ManifestReferenceVerifier.Verify(signature, guard, resolver, scope);
    }

    private static TestSignatureBuilder Signed()
    {
        var builder = new TestSignatureBuilder();
        builder.ManifestReferences.Add(PresentationReference());
        return builder;
    }

    // ---- the fixture without an attack ----

    [TestMethod]
    public void SignatureWithoutAnAttack_PassesEveryRule()
    {
        // One guard for the whole verification, as the verifier of the signature uses it.
        LocatedSignature signature = Load(Signed().Build());
        var guard = ReferenceGuard.Create(signature);
        using OperationScope scope = Scope(out _);

        SignedInfoVerification signedInfo = SignedInfoVerifier.Verify(signature, guard, RsaCertificate, scope);
        ManifestVerification manifest = VerifyManifest(signature, guard, out _);

        Assert.IsFalse(guard.RejectsDocument);
        Assert.AreEqual(ReferenceGuardViolation.None, guard.DocumentViolation);
        Assert.IsTrue(signedInfo.IsValid);
        Assert.IsTrue(manifest.IsValid);
        Assert.IsTrue(signedInfo.Covers(manifest.PackageObject!));
    }

    // ---- duplicate identifiers ----

    [TestMethod]
    public void DuplicatedId_RejectsTheSignature()
    {
        // A forged Office object with the identifier of the signed one, added after it.
        string forged = "<Object Id=\"idOfficeObject\"><SignatureProperties><SignatureProperty Target=\"#idPackageSignature\">"
            + "<SignatureInfoV1 xmlns=\"" + Digsig + "\"><SignatureComments>Forged</SignatureComments></SignatureInfoV1></SignatureProperty></SignatureProperties></Object>";
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignatureContent = forged;
        string xml = builder.Build();

        SignedInfoVerification signedInfo = VerifySignedInfo(xml, out ReferenceGuard guard);
        ManifestVerification manifest = VerifyManifest(xml, out PackagePartResolver resolver);

        Assert.AreEqual("idOfficeObject", guard.DuplicateIds.Single());
        Assert.AreEqual(ReferenceGuardViolation.DuplicateId, guard.DocumentViolation);
        Assert.AreEqual(IdLookup.Duplicated, guard.Find("idOfficeObject", out XmlElement? found));
        Assert.IsNull(found);
        Assert.AreEqual(SignedInfoStatus.SignatureRejected, signedInfo.Status);
        Assert.AreEqual(ManifestStatus.SignatureRejected, manifest.Status);
        Assert.AreEqual(0, resolver.Served.Count);
        Assert.AreEqual(OfficeObjectStatus.ObjectDuplicated, OfficeSignatureObject.Read(guard, signedInfo).Status);
    }

    [TestMethod]
    [DataRow("ID")]
    [DataRow("id")]
    [DataRow("xml:id")]
    public void DuplicatedIdUnderAnotherIdAttributeName_RejectsTheSignature(string attribute)
    {
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignatureContent = "<Object " + attribute + "=\"idPackageObject\"></Object>";

        VerifySignedInfo(builder.Build(), out ReferenceGuard guard);

        Assert.AreEqual("idPackageObject", guard.DuplicateIds.Single());
    }

    [TestMethod]
    public void SameIdTwiceOnOneElement_IsNotADuplicate()
    {
        string xml = Signed().Build().Replace("<Object Id=\"idPackageObject\">", "<Object Id=\"idPackageObject\" ID=\"idPackageObject\">", StringComparison.Ordinal);

        var guard = ReferenceGuard.Create(Load(xml));

        Assert.AreEqual(0, guard.DuplicateIds.Count);
        Assert.AreEqual(IdLookup.Unique, guard.Find("idPackageObject", out _));
    }

    [TestMethod]
    public void MovedPackageObject_IsRejectedAsMisplaced()
    {
        // Wrapping: the signed package object is moved into KeyInfo (its digest still matches) and a forged manifest would be read in its place.
        string xml = Signed().Build();
        int start = xml.IndexOf("<Object xmlns=\"" + Dsig + "\" Id=\"idPackageObject\">", StringComparison.Ordinal);
        int end = xml.IndexOf("</Object>", start, StringComparison.Ordinal) + "</Object>".Length;
        string packageObject = xml[start..end];
        string moved = (xml[..start] + xml[end..]).Replace("</X509Data></KeyInfo>", "</X509Data>" + packageObject + "</KeyInfo>", StringComparison.Ordinal);

        SignedInfoVerification signedInfo = VerifySignedInfo(moved, out _);
        ManifestVerification manifest = VerifyManifest(moved, out PackagePartResolver resolver);

        SignedInfoReferenceResult reference = signedInfo.References[0];
        Assert.AreEqual(SignedInfoReferenceStatus.Rejected, reference.Status);
        Assert.AreEqual(ReferenceGuardViolation.TargetMisplaced, reference.GuardViolation);
        Assert.AreEqual(ManifestStatus.PackageObjectMisplaced, manifest.Status);
        Assert.AreEqual(0, resolver.Served.Count);
    }

    // ---- references outside the signature or the package ----

    [TestMethod]
    [DataRow("/ppt/presentation.xml", nameof(ReferenceGuardViolation.ExternalReference))]
    [DataRow("http://example.com/object.xml", nameof(ReferenceGuardViolation.ExternalReference))]
    [DataRow("file:///c:/windows/win.ini", nameof(ReferenceGuardViolation.ExternalReference))]
    [DataRow("object.xml#idPackageObject", nameof(ReferenceGuardViolation.ExternalReference))]
    [DataRow("", nameof(ReferenceGuardViolation.WholeDocumentReference))]
    [DataRow("#xpointer(/)", nameof(ReferenceGuardViolation.XPointerReference))]
    [DataRow("#xpointer(id('idPackageObject'))", nameof(ReferenceGuardViolation.XPointerReference))]
    [DataRow("#", nameof(ReferenceGuardViolation.XPointerReference))]
    [DataRow("#idMissing", nameof(ReferenceGuardViolation.TargetMissing))]
    [DataRow("#idPackageSignature", nameof(ReferenceGuardViolation.TargetMisplaced))]
    [DataRow("#idSignatureTime", nameof(ReferenceGuardViolation.None))]
    public void SignedInfoReferenceOutsideTheSignedObjects_IsRejected(string uri, string violation)
    {
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignedInfoReferences = ExtraReference(uri);

        SignedInfoReferenceResult reference = VerifySignedInfo(builder.Build(), out _).References[^1];

        Assert.AreEqual(violation, reference.GuardViolation.ToString());

        // A reference into a signed object is allowed by the guard; its digest is then simply wrong.
        Assert.AreEqual(
            violation == nameof(ReferenceGuardViolation.None) ? SignedInfoReferenceStatus.DigestMismatch : SignedInfoReferenceStatus.Rejected,
            reference.Status);
    }

    [TestMethod]
    public void SignedInfoReferenceToTheSignedInfoOrTheSignatureValue_IsMisplaced()
    {
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignedInfoReferences = ExtraReference("#idValue");
        string xml = builder.Build().Replace("<SignatureValue>", "<SignatureValue Id=\"idValue\">", StringComparison.Ordinal);

        Assert.AreEqual(ReferenceGuardViolation.TargetMisplaced, VerifySignedInfo(xml, out _).References[^1].GuardViolation);
    }

    [TestMethod]
    public void SignedInfoReferenceWithoutUri_IsExternal()
    {
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignedInfoReferences = ExtraReference("#idPackageObject").Replace(" URI=\"#idPackageObject\"", string.Empty, StringComparison.Ordinal);

        Assert.AreEqual(ReferenceGuardViolation.ExternalReference, VerifySignedInfo(builder.Build(), out _).References[^1].GuardViolation);
    }

    [TestMethod]
    [DataRow("http://example.com/ppt/presentation.xml")]
    [DataRow("file:///ppt/presentation.xml")]
    [DataRow("//example.com/ppt/presentation.xml")]
    public void ManifestReferenceOutsideThePackage_IsExternalAndNothingIsOpened(string uri)
    {
        TestSignatureBuilder builder = Signed();
        builder.ManifestReferences.Add(PresentationReference().Replace(PresentationReferenceUri, uri, StringComparison.Ordinal));

        ManifestVerification manifest = VerifyManifest(builder.Build(), out PackagePartResolver resolver);

        ManifestReferenceResult result = manifest.References[^1];
        Assert.AreEqual(ManifestReferenceStatus.Unresolved, result.Status);
        Assert.AreEqual(ReferenceGuardViolation.ExternalReference, result.GuardViolation);
        Assert.AreEqual(1, resolver.Served.Count);
    }

    [TestMethod]
    [DataRow("http://example.com/a", true)]
    [DataRow("HTTPS://example.com/a", true)]
    [DataRow("file:///c:/a", true)]
    [DataRow("urn:example:a", true)]
    [DataRow("//server/share/a", true)]
    [DataRow("/ppt/presentation.xml", false)]
    [DataRow("ppt/presentation.xml", false)]
    [DataRow("#idPackageObject", false)]
    [DataRow("/a:b", false)]
    [DataRow("1http://x", false)]
    [DataRow(null, false)]
    public void ClassifyPartReference_TellsExternalReferences(string? uri, bool external)
    {
        Assert.AreEqual(external ? ReferenceGuardViolation.ExternalReference : ReferenceGuardViolation.None, ReferenceGuard.ClassifyPartReference(uri));
    }

    // ---- forbidden transforms ----

    [TestMethod]
    [DataRow(Xslt)]
    [DataRow(XPath)]
    [DataRow(XPathFilter2)]
    [DataRow(Enveloped)]
    public void ForbiddenTransformInSignedInfo_IsRejectedWithoutResolving(string algorithm)
    {
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignedInfoReferences = ExtraReference("#idSignatureTime", Transform(C14N) + Transform(algorithm));

        SignedInfoReferenceResult reference = VerifySignedInfo(builder.Build(), out ReferenceGuard guard).References[^1];

        Assert.AreEqual(SignedInfoReferenceStatus.Rejected, reference.Status);
        Assert.AreEqual(ReferenceGuardViolation.ForbiddenTransform, reference.GuardViolation);
        Assert.IsNull(reference.Target);

        // The element was not claimed: a later resolution of it is the first one.
        Assert.AreEqual(IdLookup.Unique, guard.Find("idSignatureTime", out XmlElement? element));
        Assert.IsTrue(guard.ClaimElement(element!));
    }

    [TestMethod]
    [DataRow(Xslt)]
    [DataRow(XPath)]
    [DataRow(XPathFilter2)]
    [DataRow(Enveloped)]
    public void ForbiddenTransformInTheManifest_IsRejectedWithoutOpening(string algorithm)
    {
        TestSignatureBuilder builder = new();
        builder.ManifestReferences.Add(PresentationReference().Replace("><DigestMethod", "><Transforms>" + Transform(algorithm) + "</Transforms><DigestMethod", StringComparison.Ordinal));

        ManifestVerification manifest = VerifyManifest(builder.Build(), out PackagePartResolver resolver);

        Assert.AreEqual(ManifestReferenceStatus.ForbiddenTransform, manifest.References.Single().Status);
        Assert.AreEqual(ReferenceGuardViolation.ForbiddenTransform, manifest.References.Single().GuardViolation);
        Assert.AreEqual(0, resolver.Served.Count);
    }

    [TestMethod]
    public void CheckTransforms_FindsAForbiddenTransformAnywhereInTheChain()
    {
        Assert.AreEqual(ReferenceGuardViolation.None, ReferenceGuard.CheckTransforms([C14N, ExcC14N]));
        Assert.AreEqual(ReferenceGuardViolation.ForbiddenTransform, ReferenceGuard.CheckTransforms([C14N, ExcC14N, Xslt]));
        Assert.IsFalse(ReferenceGuard.IsForbiddenTransform("http://www.w3.org/TR/1999/REC-xslt-19991116#"));
    }

    // ---- DTDs ----

    [TestMethod]
    public void DocumentTypeDeclaration_RejectsTheSignature()
    {
        string xml = "<!DOCTYPE Signature [<!ENTITY e \"Approved\">]>" + Signed().Build().Replace(">Approved<", ">&e;<", StringComparison.Ordinal);
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null }))
        {
            document.Load(reader);
        }

        var signature = new LocatedSignature(PartName.Parse("/_xmlsignatures/sig1.xml"), document, []);
        var guard = ReferenceGuard.Create(signature);
        using OperationScope scope = Scope(out _);

        Assert.IsTrue(guard.HasDocumentType);
        Assert.AreEqual(ReferenceGuardViolation.DocumentTypeDeclaration, guard.DocumentViolation);
        Assert.AreEqual(SignedInfoStatus.SignatureRejected, SignedInfoVerifier.Verify(signature, guard, RsaCertificate, scope).Status);
    }

    [TestMethod]
    public void SignaturePartWithADocumentTypeDeclaration_IsNotLoadedByTheLocator()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin", "_xmlsignatures/origin.sigs");
        var origin = new PowerSharp.Testing.Builders.OpcPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", []);
        origin.AddRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature", "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart(
            "/_xmlsignatures/sig1.xml",
            "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml",
            "<!DOCTYPE Signature [<!ENTITY e \"x\">]>" + Signed().Build());
        using OperationScope scope = Scope(out _);
        using var source = new MemoryStream(builder.Build(), writable: false);
        using var package = OpcPackage.Open(source, new PackageReadOptions(), scope);

        LocatedSignatures located = OpcSignatureLocator.Locate(package, scope);

        Assert.AreEqual(0, located.Signatures.Count);
        Assert.AreEqual(SignatureLocationProblemKind.SignatureNotWellFormed, located.Problems.Single().Kind);
    }

    // ---- repeated resolution ----

    [TestMethod]
    public void SecondSignedInfoReferenceToTheSameObject_IsNotResolvedAgain()
    {
        TestSignatureBuilder builder = Signed();
        builder.ExtraSignedInfoReferences = ExtraReference("#idPackageObject");

        SignedInfoVerification signedInfo = VerifySignedInfo(builder.Build(), out _);

        Assert.IsTrue(signedInfo.References[0].IsValid);
        Assert.AreEqual(SignedInfoReferenceStatus.Rejected, signedInfo.References[^1].Status);
        Assert.AreEqual(ReferenceGuardViolation.RepeatedResolution, signedInfo.References[^1].GuardViolation);
        Assert.IsFalse(signedInfo.IsValid);
    }

    [TestMethod]
    public void SecondManifestReferenceToTheSamePart_IsNotResolvedAgain()
    {
        TestSignatureBuilder builder = Signed();
        builder.ManifestReferences.Add(PresentationReference().Replace("/ppt/presentation.xml", "/PPT/Presentation.XML", StringComparison.Ordinal));

        ManifestVerification manifest = VerifyManifest(builder.Build(), out PackagePartResolver resolver);

        Assert.AreEqual(ManifestReferenceStatus.DuplicateReference, manifest.References[^1].Status);
        Assert.AreEqual(ReferenceGuardViolation.RepeatedResolution, manifest.References[^1].GuardViolation);
        Assert.AreEqual(1, resolver.Served.Count);
    }

    [TestMethod]
    public void ClaimPart_ComparesPartNamesAsThePackageDoes()
    {
        var guard = ReferenceGuard.Create(Load(Signed().Build()));

        Assert.IsTrue(guard.ClaimPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.IsFalse(guard.ClaimPart(PartName.Parse("/PPT/Slides/Slide1.xml")));
        Assert.IsTrue(guard.ClaimPart(PartName.Parse("/ppt/slides/slide2.xml")));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        var guard = ReferenceGuard.Create(Load(Signed().Build()));

        Assert.ThrowsExactly<ArgumentNullException>(() => ReferenceGuard.Create(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ReferenceGuard.IsForbiddenTransform(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ReferenceGuard.CheckTransforms(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => guard.Find(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => guard.ClaimElement(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => guard.IsSignatureObject(null!));
    }
}
