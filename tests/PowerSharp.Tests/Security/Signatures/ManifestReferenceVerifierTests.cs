// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="ManifestReferenceVerifier"/> (T32.05.02, FR-SEC-112, FR-SEC-232, FR-SEC-234): the references of the package object resolve to
/// parts and relationships parts, the transforms of ECMA-376-2 and spec 32 section 6.3 are applied, and the digests compare. The expected digests
/// are SHA hashes of the part bytes as built and of canonical forms written out by hand from Canonical XML 1.0, Exclusive Canonical XML 1.0 and
/// the Relationships Transform; the algorithm URIs are the literals of XML-DSig and the XML Encryption and XML-DSig-more RFCs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-112")]
[Requirement("FR-SEC-234")]
public sealed class ManifestReferenceVerifierTests
{
    private const string Dsig = "http://www.w3.org/2000/09/xmldsig#";
    private const string Sha1Uri = "http://www.w3.org/2000/09/xmldsig#sha1";
    private const string Sha256Uri = "http://www.w3.org/2001/04/xmlenc#sha256";
    private const string Sha384Uri = "http://www.w3.org/2001/04/xmldsig-more#sha384";
    private const string Sha512Uri = "http://www.w3.org/2001/04/xmlenc#sha512";
    private const string RelationshipTransformUri = "http://schemas.openxmlformats.org/package/2006/RelationshipTransform";
    private const string C14N = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";
    private const string C14NWithComments = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315#WithComments";
    private const string C14N11 = "http://www.w3.org/2006/12/xml-c14n11";
    private const string ExcC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";
    private const string ExcC14NWithComments = "http://www.w3.org/2001/10/xml-exc-c14n#WithComments";
    private const string SignatureNamespace = "http://schemas.openxmlformats.org/package/2006/digital-signature";

    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CoreProperties = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string SlideRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string HyperlinkRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string NotesMasterRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesMaster";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string CoreType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string RelationshipsType = "application/vnd.openxmlformats-package.relationships+xml";

    private const string PresentationXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<p:presentation xmlns:p=\"urn:p\"/>";
    private const string CoreXml = "<cp:coreProperties xmlns:cp=\"urn:cp\"/>";

    // A slide with what canonicalization changes: a declaration, a line break before the root, namespace declarations and attributes out of order,
    // an unused namespace, an empty element and a comment.
    private const string SlideXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<p:sld xmlns:r=\"urn:r\" xmlns:p=\"urn:p\" b=\"2\" a=\"1\"><p:cSld/><!--c--></p:sld>";
    private const string SlideC14N = "<p:sld xmlns:p=\"urn:p\" xmlns:r=\"urn:r\" a=\"1\" b=\"2\"><p:cSld></p:cSld></p:sld>";
    private const string SlideC14NWithComments = "<p:sld xmlns:p=\"urn:p\" xmlns:r=\"urn:r\" a=\"1\" b=\"2\"><p:cSld></p:cSld><!--c--></p:sld>";
    private const string SlideExcC14N = "<p:sld xmlns:p=\"urn:p\" a=\"1\" b=\"2\"><p:cSld></p:cSld></p:sld>";
    private const string SlideExcC14NWithComments = "<p:sld xmlns:p=\"urn:p\" a=\"1\" b=\"2\"><p:cSld></p:cSld><!--c--></p:sld>";

    private const string PackageRelationshipsC14N =
        "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
        + "<Relationship Id=\"rId1\" Target=\"ppt/presentation.xml\" TargetMode=\"Internal\" Type=\"" + OfficeDocument + "\"></Relationship>"
        + "<Relationship Id=\"rId2\" Target=\"docProps/core.xml\" TargetMode=\"Internal\" Type=\"" + CoreProperties + "\"></Relationship>"
        + "</Relationships>";

    private const string PresentationRelationshipsC14N =
        "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
        + "<Relationship Id=\"rId7\" Target=\"slides/slide1.xml\" TargetMode=\"Internal\" Type=\"" + SlideRelationship + "\"></Relationship>"
        + "<Relationship Id=\"rId9\" Target=\"http://example.com/a?b=c\" TargetMode=\"External\" Type=\"" + HyperlinkRelationship + "\"></Relationship>"
        + "</Relationships>";

    private const string Presentation = "/ppt/presentation.xml?ContentType=" + PresentationType;
    private const string Slide1 = "/ppt/slides/slide1.xml?ContentType=" + SlideType;
    private const string PackageRels = "/_rels/.rels?ContentType=" + RelationshipsType;
    private const string PresentationRels = "/ppt/_rels/presentation.xml.rels?ContentType=" + RelationshipsType;

    private static readonly byte[] s_image = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01, 0xFF];

    private static readonly string s_packageRelsTransforms =
        "<Transform Algorithm=\"" + RelationshipTransformUri + "\">"
        + "<mdssi:RelationshipReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceId=\"rId1\"/>"
        + "<mdssi:RelationshipReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceId=\"rId2\"/>"
        + "</Transform><Transform Algorithm=\"" + C14N + "\"/>";

    private static readonly string s_presentationRelsTransforms =
        "<Transform Algorithm=\"" + RelationshipTransformUri + "\">"
        + "<mdssi:RelationshipsGroupReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceType=\"" + SlideRelationship + "\"/>"
        + "<mdssi:RelationshipReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceId=\"rId9\"/>"
        + "</Transform><Transform Algorithm=\"" + C14N + "\"/>";

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder, ResourceLimits? limits = null)
        {
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
            _source = new MemoryStream(builder.Build(), writable: false);
            Package = OpcPackage.Open(_source, new PackageReadOptions(), Scope);
            Resolver = new PackagePartResolver(Package);
        }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PackagePartResolver Resolver { get; }

        public ManifestVerification Verify(string signatureXml)
        {
            var document = new XmlDocument { PreserveWhitespace = true };
            document.LoadXml(signatureXml);
            return ManifestReferenceVerifier.Verify(new LocatedSignature(PartName.Parse("/_xmlsignatures/sig1.xml"), document, []), Resolver, Scope);
        }

        public void Dispose()
        {
            Package.Dispose();
            _source.Dispose();
            Scope.Dispose();
        }
    }

    // A deck: package relationships rId1 (presentation) and rId2 (core properties); the presentation has rId7 (slide) and rId9 (an external link).
    private static OpcBuilder Deck(string slideXml = SlideXml, Action<BuilderPart>? presentationRelationships = null)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml", id: "rId1");
        builder.AddPackageRelationship(CoreProperties, "docProps/core.xml", id: "rId2");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationType, PresentationXml);
        presentation.AddRelationship(SlideRelationship, "slides/slide1.xml", id: "rId7");
        presentation.AddRelationship(HyperlinkRelationship, "http://example.com/a?b=c", OpcTargetMode.External, id: "rId9");
        presentationRelationships?.Invoke(presentation);
        builder.AddPart(presentation);
        builder.AddPart("/docProps/core.xml", CoreType, CoreXml);
        builder.AddPart("/ppt/slides/slide1.xml", SlideType, slideXml);
        builder.AddPart("/ppt/media/image1.png", "image/png", s_image);
        return builder;
    }

    private static string Signature(params string[] references)
    {
        return "<Signature xmlns=\"" + Dsig + "\" Id=\"idPackageSignature\">\n"
            + "  <SignedInfo><CanonicalizationMethod Algorithm=\"" + C14N + "\"/></SignedInfo>\n"
            + "  <SignatureValue>AAAA</SignatureValue>\n"
            + "  <Object Id=\"idPackageObject\"><Manifest>\n    "
            + string.Join("\n    ", references)
            + "\n  </Manifest></Object>\n"
            + "</Signature>";
    }

    private static string Reference(string uri, string digest, string? transforms = null, string digestMethod = Sha256Uri)
    {
        return "<Reference URI=\"" + uri + "\">"
            + (transforms is null ? string.Empty : "<Transforms>" + transforms + "</Transforms>")
            + "<DigestMethod Algorithm=\"" + digestMethod + "\"/><DigestValue>" + digest + "</DigestValue></Reference>";
    }

    private static string Transform(string algorithm, string content = "")
    {
        return "<Transform Algorithm=\"" + algorithm + "\">" + content + "</Transform>";
    }

    private static string Sha256Of(string text)
    {
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string Sha256Of(byte[] bytes)
    {
        return Convert.ToBase64String(SHA256.HashData(bytes));
    }

    // The references of a correctly signed deck, in the shape PowerPoint writes them: parts by their bytes, relationships parts through the
    // Relationships Transform and C14N.
    private static string[] DeckReferences()
    {
        return
        [
            Reference(PackageRels, Sha256Of(PackageRelationshipsC14N), s_packageRelsTransforms),
            Reference(Presentation, Sha256Of(PresentationXml)),
            Reference(PresentationRels, Sha256Of(PresentationRelationshipsC14N), s_presentationRelsTransforms),
            Reference(Slide1, Sha256Of(SlideXml)),
            Reference("/ppt/media/image1.png?ContentType=image/png", Sha256Of(s_image)),
        ];
    }

    private static string Statuses(ManifestVerification verification)
    {
        return string.Join(", ", verification.References.Select(static r => r.Status));
    }

    // ---- a signed deck ----

    [TestMethod]
    public void Verify_SignedDeck_EveryReferenceIsValid()
    {
        using var run = new Run(Deck());

        ManifestVerification verification = run.Verify(Signature(DeckReferences()));

        Assert.AreEqual(ManifestStatus.Found, verification.Status);
        Assert.IsTrue(verification.IsValid, Statuses(verification));
        Assert.AreEqual(
            "/_rels/.rels, /ppt/presentation.xml, /ppt/_rels/presentation.xml.rels, /ppt/slides/slide1.xml, /ppt/media/image1.png",
            string.Join(", ", verification.VerifiedParts.Select(static p => p.Value)));
        Assert.AreEqual("0, 1, 2, 3, 4", string.Join(", ", verification.References.Select(static r => r.Index)));
        Assert.AreEqual("rId1, rId2", string.Join(", ", verification.References[0].Selection!.SourceIds));
        Assert.AreEqual(SlideRelationship, string.Join(", ", verification.References[2].Selection!.SourceTypes));
        Assert.IsNull(verification.References[1].Selection);
        Assert.AreEqual(Sha256Uri, verification.References[1].DigestMethod);
        Assert.AreEqual(RelationshipTransformUri + ", " + C14N, string.Join(", ", verification.References[0].Transforms));
    }

    [TestMethod]
    public void Verify_SignedDeck_ResolvesEachReferenceExactlyOnce()
    {
        using var run = new Run(Deck());

        run.Verify(Signature(DeckReferences()));

        Assert.AreEqual(
            "/_rels/.rels, /ppt/presentation.xml, /ppt/_rels/presentation.xml.rels, /ppt/slides/slide1.xml, /ppt/media/image1.png",
            string.Join(", ", run.Resolver.Served.Select(static r => r.Part.Value)));
    }

    [TestMethod]
    public void Verify_SignatureFoundByTheLocator_IsVerified()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin", "_xmlsignatures/origin.sigs", id: "rId3");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", []);
        origin.AddRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature", "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml", Signature(DeckReferences()));
        using var run = new Run(builder);

        LocatedSignatures located = OpcSignatureLocator.Locate(run.Package, run.Scope);
        ManifestVerification verification = ManifestReferenceVerifier.Verify(located.Signatures.Single(), run.Resolver, run.Scope);

        // The origin relationship rId3 is not selected by the transform of the package relationships part, so adding it breaks nothing.
        Assert.IsTrue(verification.IsValid, Statuses(verification));
    }

    [TestMethod]
    [DataRow(Sha1Uri)]
    [DataRow(Sha384Uri)]
    [DataRow(Sha512Uri)]
    public void Verify_OtherDigestMethods_AreComputed(string digestMethod)
    {
        using var run = new Run(Deck());
        byte[] bytes = Encoding.UTF8.GetBytes(PresentationXml);
#pragma warning disable CA5350 // The expected value of a SHA-1 reference.
        byte[] digest = digestMethod switch
        {
            Sha1Uri => SHA1.HashData(bytes),
            Sha384Uri => SHA384.HashData(bytes),
            _ => SHA512.HashData(bytes),
        };
#pragma warning restore CA5350

        ManifestVerification verification = run.Verify(Signature(Reference(Presentation, Convert.ToBase64String(digest), digestMethod: digestMethod)));

        Assert.IsTrue(verification.IsValid, Statuses(verification));
        Assert.AreEqual(digestMethod, verification.References[0].DigestMethod);
    }

    [TestMethod]
    public void Verify_DigestValueWithWhiteSpace_IsBase64Binary()
    {
        using var run = new Run(Deck());
        string digest = Sha256Of(PresentationXml);
        string spaced = "\n  " + digest[..20] + "\n  " + digest[20..] + "\n";

        Assert.IsTrue(run.Verify(Signature(Reference(Presentation, spaced))).IsValid);
    }

    // ---- canonicalization of parts ----

    [TestMethod]
    [DataRow(C14N, SlideC14N)]
    [DataRow(C14N11, SlideC14N)]
    [DataRow(C14NWithComments, SlideC14NWithComments)]
    [DataRow(ExcC14N, SlideExcC14N)]
    [DataRow(ExcC14NWithComments, SlideExcC14NWithComments)]
    public void Verify_CanonicalizedPart_HashesTheCanonicalForm(string algorithm, string canonical)
    {
        using var run = new Run(Deck());

        ManifestVerification verification = run.Verify(Signature(Reference(Slide1, Sha256Of(canonical), Transform(algorithm))));

        Assert.IsTrue(verification.IsValid, Statuses(verification));
    }

    [TestMethod]
    public void Verify_ExclusiveC14NWithPrefixList_RendersTheListedNamespaces()
    {
        using var run = new Run(Deck());
        string transform = Transform(ExcC14N, "<ec:InclusiveNamespaces xmlns:ec=\"" + ExcC14N + "\" PrefixList=\"r\"/>");

        ManifestVerification verification = run.Verify(Signature(Reference(Slide1, Sha256Of(SlideC14N), transform)));

        Assert.IsTrue(verification.IsValid, Statuses(verification));
    }

    [TestMethod]
    public void Verify_CanonicalizedPartWrittenDifferently_StaysValid()
    {
        // The same infoset without the declaration, with other attribute order and an explicit end tag: C14N gives the same octets.
        const string Rewritten = "<p:sld xmlns:p=\"urn:p\" a=\"1\" xmlns:r=\"urn:r\" b=\"2\"><p:cSld></p:cSld><!--c--></p:sld>";
        using var run = new Run(Deck(slideXml: Rewritten));

        Assert.IsTrue(run.Verify(Signature(Reference(Slide1, Sha256Of(SlideC14N), Transform(C14N)))).IsValid);
    }

    [TestMethod]
    public void Verify_CanonicalizationOfAPartThatIsNotXml_IsContentNotWellFormed()
    {
        using var run = new Run(Deck());

        ManifestVerification verification = run.Verify(Signature(Reference("/ppt/media/image1.png", Sha256Of(s_image), Transform(C14N))));

        Assert.AreEqual(ManifestReferenceStatus.ContentNotWellFormed, verification.References[0].Status);
        Assert.IsFalse(verification.IsValid);
    }

    [TestMethod]
    public void Verify_CanonicalizationOfAPartWithADoctype_IsContentNotWellFormed()
    {
        using var run = new Run(Deck(slideXml: "<!DOCTYPE p:sld [<!ENTITY e \"x\">]><p:sld xmlns:p=\"urn:p\">&e;</p:sld>"));

        ManifestVerification verification = run.Verify(Signature(Reference(Slide1, Sha256Of("<p:sld xmlns:p=\"urn:p\">x</p:sld>"), Transform(C14N))));

        Assert.AreEqual(ManifestReferenceStatus.ContentNotWellFormed, verification.References[0].Status);
    }

    // ---- changed content ----

    [TestMethod]
    public void Verify_ChangedPart_IsDigestMismatch()
    {
        using var run = new Run(Deck(slideXml: SlideXml.Replace("a=\"1\"", "a=\"3\"", StringComparison.Ordinal)));

        ManifestVerification verification = run.Verify(Signature(DeckReferences()));

        Assert.AreEqual("Valid, Valid, Valid, DigestMismatch, Valid", Statuses(verification));
        Assert.IsFalse(verification.IsValid);
        Assert.IsFalse(verification.VerifiedParts.Any(static p => p.Value == "/ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void Verify_ChangedTargetOfASelectedRelationship_IsDigestMismatch()
    {
        OpcBuilder builder = Deck(presentationRelationships: static p => p.Relationships[0].Target = "slides/slide2.xml");
        builder.AddPart("/ppt/slides/slide2.xml", SlideType, SlideXml);
        using var run = new Run(builder);

        ManifestVerification verification = run.Verify(Signature(DeckReferences()));

        Assert.AreEqual(ManifestReferenceStatus.DigestMismatch, verification.References[2].Status);
    }

    [TestMethod]
    public void Verify_AddedRelationshipOfASelectedType_IsDigestMismatch()
    {
        OpcBuilder builder = Deck(presentationRelationships: static p => p.AddRelationship(SlideRelationship, "slides/slide2.xml", id: "rId10"));
        builder.AddPart("/ppt/slides/slide2.xml", SlideType, SlideXml);
        using var run = new Run(builder);

        Assert.AreEqual(ManifestReferenceStatus.DigestMismatch, run.Verify(Signature(DeckReferences())).References[2].Status);
    }

    [TestMethod]
    public void Verify_AddedRelationshipThatIsNotSelected_StaysValid()
    {
        OpcBuilder builder = Deck(presentationRelationships: static p => p.AddRelationship(NotesMasterRelationship, "notesMasters/notesMaster1.xml", id: "rId10"));
        builder.AddPart("/ppt/notesMasters/notesMaster1.xml", "application/vnd.openxmlformats-officedocument.presentationml.notesMaster+xml", "<p:notesMaster xmlns:p=\"urn:p\"/>");
        using var run = new Run(builder);

        Assert.IsTrue(run.Verify(Signature(DeckReferences())).IsValid);
    }

    [TestMethod]
    public void Verify_RelationshipsPartWrittenInAnotherOrder_StaysValid()
    {
        OpcBuilder builder = Deck(presentationRelationships: static p =>
        {
            (p.Relationships[0], p.Relationships[1]) = (p.Relationships[1], p.Relationships[0]);
        });
        using var run = new Run(builder);

        Assert.IsTrue(run.Verify(Signature(DeckReferences())).IsValid);
    }

    // ---- references that are not verified ----

    [TestMethod]
    [DataRow("/ppt/slides/slide9.xml", nameof(PackageReferenceError.PartMissing))]
    [DataRow("/ppt/presentation.xml?ContentType=" + SlideType, nameof(PackageReferenceError.ContentTypeMismatch))]
    [DataRow("http://example.com/ppt/presentation.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("#idOfficeObject", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/presentation.xml?Other=1", nameof(PackageReferenceError.UnsupportedQuery))]
    public void Verify_ReferenceThatDoesNotResolve_IsUnresolvedAndNothingIsOpened(string uri, string error)
    {
        using var run = new Run(Deck());

        ManifestReferenceResult result = run.Verify(Signature(Reference(uri, Sha256Of(PresentationXml)))).References.Single();

        Assert.AreEqual(ManifestReferenceStatus.Unresolved, result.Status);
        Assert.AreEqual(error, result.ResolveError.ToString());
        Assert.IsNull(result.Reference);
        Assert.AreEqual(uri, result.Uri);
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    public void Verify_SamePartTwice_IsResolvedOnce()
    {
        using var run = new Run(Deck());
        string reference = Reference(Presentation, Sha256Of(PresentationXml));

        ManifestVerification verification = run.Verify(Signature(reference, Reference("/PPT/Presentation.xml", Sha256Of(PresentationXml))));

        Assert.AreEqual("Valid, DuplicateReference", Statuses(verification));
        Assert.IsFalse(verification.IsValid);
        Assert.AreEqual(1, run.Resolver.Served.Count);
        Assert.AreEqual("/ppt/presentation.xml", string.Join(", ", verification.VerifiedParts.Select(static p => p.Value)));
    }

    [TestMethod]
    [DataRow("http://www.w3.org/TR/1999/REC-xslt-19991116")]
    [DataRow("http://www.w3.org/TR/1999/REC-xpath-19991116")]
    [DataRow("http://www.w3.org/2002/06/xmldsig-filter2")]
    [DataRow("http://www.w3.org/2000/09/xmldsig#enveloped-signature")]
    public void Verify_ForbiddenTransform_IsRejectedWithoutOpeningThePart(string algorithm)
    {
        using var run = new Run(Deck());

        // The forbidden transform is reported even when an allowed one comes first.
        ManifestReferenceResult result = run.Verify(Signature(Reference(Slide1, Sha256Of(SlideC14N), Transform(C14N) + Transform(algorithm)))).References.Single();

        Assert.AreEqual(ManifestReferenceStatus.ForbiddenTransform, result.Status);
        Assert.AreEqual(C14N + ", " + algorithm, string.Join(", ", result.Transforms));
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    [DataRow("http://www.w3.org/2000/09/xmldsig#base64")]
    [DataRow("http://www.w3.org/2002/07/decrypt#XML")]
    [DataRow("urn:example:unknown")]
    [DataRow("http://www.w3.org/TR/2001/REC-xml-c14n-20010315#withcomments")]
    public void Verify_UnknownTransform_IsUnsupported(string algorithm)
    {
        using var run = new Run(Deck());

        ManifestReferenceResult result = run.Verify(Signature(Reference(Slide1, Sha256Of(SlideXml), Transform(algorithm)))).References.Single();

        Assert.AreEqual(ManifestReferenceStatus.UnsupportedTransform, result.Status);
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    public void Verify_TransformsInAnOrderTheStandardDoesNotGive_AreAnInvalidChain()
    {
        using var run = new Run(Deck());
        string relationships = Transform(RelationshipTransformUri, "<mdssi:RelationshipReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceId=\"rId1\"/>");
        string digest = Sha256Of(PackageRelationshipsC14N);

        ManifestVerification verification = run.Verify(Signature(
            Reference(PackageRels, digest, Transform(C14N) + relationships),
            Reference(PresentationRels, digest, relationships + relationships + Transform(C14N)),
            Reference(Slide1, digest, Transform(C14N) + Transform(ExcC14N)),
            Reference(Presentation, digest, relationships + Transform(C14N))));

        Assert.AreEqual("InvalidTransformChain, InvalidTransformChain, InvalidTransformChain, InvalidTransformChain", Statuses(verification));
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    public void Verify_RelationshipsPartWithoutTheRelationshipsTransform_IsNotVerified()
    {
        using var run = new Run(Deck());

        ManifestVerification verification = run.Verify(Signature(
            Reference(PackageRels, Sha256Of(PackageRelationshipsC14N)),
            Reference(PresentationRels, Sha256Of(PresentationRelationshipsC14N), Transform(C14N))));

        Assert.AreEqual("RelationshipsTransformRequired, RelationshipsTransformRequired", Statuses(verification));
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    public void Verify_RelationshipsTransformWithoutCanonicalization_UsesInclusiveC14N()
    {
        using var run = new Run(Deck());
        string relationships = Transform(
            RelationshipTransformUri,
            "<mdssi:RelationshipReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceId=\"rId2\"/>"
            + "<mdssi:RelationshipReference xmlns:mdssi=\"" + SignatureNamespace + "\" SourceId=\"rId1\"/>");

        Assert.IsTrue(run.Verify(Signature(Reference(PackageRels, Sha256Of(PackageRelationshipsC14N), relationships))).IsValid);
    }

    [TestMethod]
    public void Verify_UnsupportedDigestMethod_IsReportedWithItsUri()
    {
        using var run = new Run(Deck());
        const string Md5 = "http://www.w3.org/2001/04/xmldsig-more#md5";

        ManifestReferenceResult result = run.Verify(Signature(Reference(Presentation, "AAAAAAAAAAAAAAAAAAAAAA==", digestMethod: Md5))).References.Single();

        Assert.AreEqual(ManifestReferenceStatus.UnsupportedDigestMethod, result.Status);
        Assert.AreEqual(Md5, result.DigestMethod);
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    [DataRow("<Reference><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestValue>{0}</DigestValue><DigestMethod Algorithm=\"" + Sha256Uri + "\"/></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue><Transforms/></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><Transforms/><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><Transforms><Transform/></Transforms><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><Transforms><Other Algorithm=\"" + C14N + "\"/></Transforms><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><Transforms><Transform Algorithm=\"" + C14N + "\"><x:p xmlns:x=\"urn:x\"/></Transform></Transforms><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\">text<DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue><b>{0}</b></DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>not*base64</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>AAAAAAAAAAAAAAAAAAAAAA==</DigestValue></Reference>")]
    [DataRow("<Reference URI=\"" + Presentation + "\"><DigestMethod Algorithm=\"" + Sha256Uri + "\"/><DigestValue>{0}{0}</DigestValue></Reference>")]
    public void Verify_MalformedReference_IsMalformedAndNothingIsOpened(string template)
    {
        using var run = new Run(Deck());
        string reference = template.Replace("{0}", Sha256Of(PresentationXml), StringComparison.Ordinal);

        ManifestReferenceResult result = run.Verify(Signature(reference)).References.Single();

        Assert.AreEqual(ManifestReferenceStatus.Malformed, result.Status);
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    public void Verify_DigestValueBeyondTheBound_IsMalformed()
    {
        using var run = new Run(Deck());
        string padded = new string(' ', 2000) + Sha256Of(PresentationXml);

        Assert.AreEqual(ManifestReferenceStatus.Malformed, run.Verify(Signature(Reference(Presentation, padded))).References.Single().Status);
    }

    // ---- the package object ----

    [TestMethod]
    public void Verify_NoPackageObject_IsPackageObjectMissing()
    {
        using var run = new Run(Deck());
        string signature = Signature(DeckReferences()).Replace("idPackageObject", "idOtherObject", StringComparison.Ordinal);

        ManifestVerification verification = run.Verify(signature);

        Assert.AreEqual(ManifestStatus.PackageObjectMissing, verification.Status);
        Assert.AreEqual(0, verification.References.Count);
        Assert.IsFalse(verification.IsValid);
    }

    [TestMethod]
    public void Verify_SecondElementWithThePackageObjectId_IsPackageObjectDuplicated()
    {
        using var run = new Run(Deck());
        string signature = Signature(DeckReferences()).Replace(
            "<SignatureValue>AAAA</SignatureValue>",
            "<SignatureValue>AAAA</SignatureValue><KeyInfo><x:y xmlns:x=\"urn:x\" Id=\"idPackageObject\"/></KeyInfo>",
            StringComparison.Ordinal);

        ManifestVerification verification = run.Verify(signature);

        Assert.AreEqual(ManifestStatus.PackageObjectDuplicated, verification.Status);
        Assert.AreEqual(0, run.Resolver.Served.Count);
    }

    [TestMethod]
    public void Verify_PackageObjectNotAChildOfTheSignature_IsPackageObjectMisplaced()
    {
        using var run = new Run(Deck());
        string signature = Signature(DeckReferences())
            .Replace("<Object Id=\"idPackageObject\">", "<Object><Object Id=\"idPackageObject\">", StringComparison.Ordinal)
            .Replace("</Object>", "</Object></Object>", StringComparison.Ordinal);

        Assert.AreEqual(ManifestStatus.PackageObjectMisplaced, run.Verify(signature).Status);
    }

    [TestMethod]
    public void Verify_PackageObjectInAnotherNamespace_IsPackageObjectMisplaced()
    {
        using var run = new Run(Deck());
        string signature = Signature(DeckReferences())
            .Replace("<Object Id=\"idPackageObject\">", "<x:Object xmlns:x=\"urn:x\" Id=\"idPackageObject\">", StringComparison.Ordinal)
            .Replace("</Object>", "</x:Object>", StringComparison.Ordinal);

        Assert.AreEqual(ManifestStatus.PackageObjectMisplaced, run.Verify(signature).Status);
    }

    [TestMethod]
    public void Verify_PackageObjectWithoutManifest_IsManifestMissing()
    {
        using var run = new Run(Deck());
        const string Xml = "<Signature xmlns=\"" + Dsig + "\"><Object Id=\"idPackageObject\"><SignatureProperties/></Object></Signature>";

        Assert.AreEqual(ManifestStatus.ManifestMissing, run.Verify(Xml).Status);
    }

    [TestMethod]
    public void Verify_ManifestWithoutReferences_IsFoundButNotValid()
    {
        using var run = new Run(Deck());

        ManifestVerification verification = run.Verify(Signature());

        Assert.AreEqual(ManifestStatus.Found, verification.Status);
        Assert.AreEqual(0, verification.References.Count);
        Assert.IsFalse(verification.IsValid);
    }

    [TestMethod]
    public void Verify_ReferencesOfEveryManifestOfThePackageObject_AreVerifiedInOrder()
    {
        using var run = new Run(Deck());
        string signature = Signature(Reference(Presentation, Sha256Of(PresentationXml))).Replace(
            "</Manifest>",
            "</Manifest><Manifest>" + Reference(Slide1, Sha256Of(SlideXml)) + "</Manifest>",
            StringComparison.Ordinal);

        ManifestVerification verification = run.Verify(signature);

        Assert.IsTrue(verification.IsValid, Statuses(verification));
        Assert.AreEqual("/ppt/presentation.xml, /ppt/slides/slide1.xml", string.Join(", ", verification.VerifiedParts.Select(static p => p.Value)));
    }

    // ---- limits and arguments ----

    [TestMethod]
    public void Verify_RelationshipsAtTheLimit_AreVerified()
    {
        // Each relationships part of the deck has two relationships; the limit applies again when the transform reads the relationships part.
        using var run = new Run(Deck(), ResourceLimits.Server with { MaxRelationshipsPerPart = 2 });

        Assert.IsTrue(run.Verify(Signature(DeckReferences())).IsValid);
    }

    [TestMethod]
    public void Verify_NullArguments_Throw()
    {
        using var run = new Run(Deck());
        var document = new XmlDocument();
        document.LoadXml(Signature());
        var signature = new LocatedSignature(PartName.Parse("/_xmlsignatures/sig1.xml"), document, []);

        Assert.ThrowsExactly<ArgumentNullException>(() => ManifestReferenceVerifier.Verify(null!, run.Resolver, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ManifestReferenceVerifier.Verify(signature, null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ManifestReferenceVerifier.Verify(signature, run.Resolver, null!));
    }
}
