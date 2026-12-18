// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// Tests of <see cref="OpcSignatureLocator"/> (T32.05.01, FR-SEC-110, FR-SEC-111, FR-SEC-230, TR-SEC-005): the origin and the signature parts are found
/// through the package relationship, the relationships of the origin part and their content types; a signature part is loaded with DTDs prohibited,
/// no resolver and its whitespace kept; and every part that is not used is reported with its reason. The relationship types, content types and
/// part names are the literals of ECMA-376 Part 2 clause 12 and the XML-DSig namespace, not the constants of the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-110")]
[Requirement("FR-SEC-111")]
[Requirement("FR-SEC-230")]
public sealed class OpcSignatureLocatorTests
{
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string OriginRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string CertificateRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/certificate";
    private const string OriginType = "application/vnd.openxmlformats-package.digital-signature-origin";
    private const string SignatureType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";
    private const string CertificateType = "application/vnd.openxmlformats-package.digital-signature-certificate";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";

    // A signature in the shape that PowerPoint writes it, without the cryptographic values: the locator reads the structure, it verifies nothing.
    private static readonly string s_signatureXml =
        "<Signature xmlns=\"" + DsigNamespace + "\" Id=\"idPackageSignature\">\n"
        + "  <SignedInfo>\n"
        + "    <CanonicalizationMethod Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"/>\n"
        + "    <SignatureMethod Algorithm=\"http://www.w3.org/2001/04/xmldsig-more#rsa-sha256\"/>\n"
        + "    <Reference URI=\"#idPackageObject\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AAAA</DigestValue></Reference>\n"
        + "  </SignedInfo>\n"
        + "  <SignatureValue>AAAA</SignatureValue>\n"
        + "  <Object Id=\"idPackageObject\"><Manifest>\n"
        + "    <Reference URI=\"/ppt/presentation.xml?ContentType=" + PresentationType + "\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AAAA</DigestValue></Reference>\n"
        + "  </Manifest></Object>\n"
        + "</Signature>";

    private sealed class Run : IDisposable
    {
        private MemoryStream? _source;
        private OpcPackage? _package;

        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public OpcPackage Open(OpcBuilder builder)
        {
            _package?.Dispose();
            _source?.Dispose();
            _source = new MemoryStream(builder.Build(), writable: false);
            _package = OpcPackage.Open(_source, new PackageReadOptions(), Scope);
            return _package;
        }

        public LocatedSignatures Locate(OpcBuilder builder, SignatureReadLimits? limits = null)
        {
            return OpcSignatureLocator.Locate(Open(builder), Scope, limits);
        }

        public void Dispose()
        {
            _package?.Dispose();
            _source?.Dispose();
            Scope.Dispose();
        }
    }

    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationType, "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
        return builder;
    }

    // A signed deck: the origin part and one signature part per name, in the order given. A name is a file of /_xmlsignatures.
    private static OpcBuilder Signed(params string[] signatures)
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
        foreach (string signature in signatures)
        {
            origin.AddRelationship(SignatureRelationship, signature);
        }

        builder.AddPart(origin);

        // The parts are in the archive in the order of their names, which is not always the order of the relationships.
        foreach (string signature in signatures.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            builder.AddPart("/_xmlsignatures/" + signature, SignatureType, s_signatureXml.Replace("idPackageSignature", "id-" + signature, StringComparison.Ordinal));
        }

        return builder;
    }

    private static string Joined(IEnumerable<PartName> parts)
    {
        return string.Join(", ", parts.Select(static part => part.Value));
    }

    // ---- what is found ----

    [TestMethod]
    public void Locate_PackageWithoutSignatures_FindsNothingAndReportsNothing()
    {
        using var run = new Run();

        LocatedSignatures located = run.Locate(Deck());

        Assert.IsFalse(located.HasSignatures);
        Assert.IsNull(located.OriginPart);
        Assert.IsEmpty(located.Signatures);
        Assert.IsEmpty(located.Problems);
    }

    [TestMethod]
    public void Locate_OriginWithoutSignatureRelationships_HasTheOriginAndNoSignatures()
    {
        using var run = new Run();

        LocatedSignatures located = run.Locate(Signed());

        Assert.IsFalse(located.HasSignatures);
        Assert.AreEqual("/_xmlsignatures/origin.sigs", located.OriginPart?.Value);
        Assert.IsEmpty(located.Problems);
    }

    [TestMethod]
    public void Locate_OneSignature_LoadsItsDocumentWithTheWhitespaceAsWritten()
    {
        using var run = new Run();
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
        origin.AddRelationship(SignatureRelationship, "sig1.xml");
        builder.AddPart(origin);
        var signature = new BuilderPart("/_xmlsignatures/sig1.xml", SignatureType, s_signatureXml);
        signature.AddRelationship(CertificateRelationship, "cert1.cer");
        builder.AddPart(signature);
        builder.AddPart("/_xmlsignatures/cert1.cer", CertificateType, new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 });

        LocatedSignatures located = run.Locate(builder);

        Assert.IsTrue(located.HasSignatures);
        Assert.AreEqual("/_xmlsignatures/origin.sigs", located.OriginPart?.Value);
        Assert.IsEmpty(located.Problems);
        LocatedSignature found = Assert.ContainsSingle(located.Signatures);
        Assert.AreEqual("/_xmlsignatures/sig1.xml", found.Part.Value);
        Assert.AreEqual("Signature", found.Element.LocalName);
        Assert.AreEqual(DsigNamespace, found.Element.NamespaceURI);
        Assert.AreEqual("idPackageSignature", found.Element.GetAttribute("Id"));
        Assert.AreEqual("/_xmlsignatures/cert1.cer", Joined(found.CertificateParts));

        // The digests are over the text as written: the line break and the indentation around SignedInfo are nodes of the tree.
        Assert.IsTrue(found.Document.PreserveWhitespace);
        XmlNode first = found.Element.FirstChild!;
        Assert.AreEqual(XmlNodeType.Whitespace, first.NodeType);
        Assert.AreEqual("\n  ", first.Value);
        Assert.AreEqual("SignedInfo", first.NextSibling!.LocalName);
        Assert.AreEqual(XmlNodeType.Whitespace, found.Element.LastChild!.NodeType);
        Assert.AreEqual("\n", found.Element.LastChild.Value);
    }

    [TestMethod]
    public void Locate_TwoSignatures_AreLoadedInTheOrderOfTheOriginRelationships()
    {
        using var run = new Run();

        // The relationships name sig2 before sig1; the order of the part names and of the archive entries is the other one.
        LocatedSignatures located = run.Locate(Signed("sig2.xml", "sig1.xml"));

        Assert.AreEqual("/_xmlsignatures/sig2.xml, /_xmlsignatures/sig1.xml", Joined(located.Signatures.Select(static s => s.Part)));
        Assert.AreEqual("id-sig2.xml", located.Signatures[0].Element.GetAttribute("Id"));
        Assert.AreEqual("id-sig1.xml", located.Signatures[1].Element.GetAttribute("Id"));
        Assert.AreNotSame(located.Signatures[0].Document, located.Signatures[1].Document);
        Assert.IsEmpty(located.Problems);
    }

    [TestMethod]
    public void Locate_TwoRelationshipsToOneSignaturePart_LoadItOnce()
    {
        using var run = new Run();

        LocatedSignatures located = run.Locate(Signed("sig1.xml", "sig1.xml"));

        Assert.HasCount(1, located.Signatures);
        Assert.IsEmpty(located.Problems);
    }

    // ---- what is not used ----

    [TestMethod]
    public void Locate_OriginRelationshipToAMissingPart_IsReportedAndNothingIsLocated()
    {
        using var run = new Run();
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        builder.AddPart(new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []) { OmitPartItem = true });
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureType, s_signatureXml);

        LocatedSignatures located = run.Locate(builder);

        Assert.IsFalse(located.HasSignatures);
        Assert.IsNull(located.OriginPart);
        SignatureLocationProblem problem = FirstOfKind(located, SignatureLocationProblemKind.OriginPartMissing);
        Assert.AreEqual("/_xmlsignatures/origin.sigs", problem.Part?.Value);
        Assert.AreEqual(
            "/_xmlsignatures/sig1.xml",
            FirstOfKind(located, SignatureLocationProblemKind.UnreferencedSignaturePart).Part?.Value,
            "Without an origin the signature part is not reachable, and it says so.");
    }

    [TestMethod]
    public void Locate_ExternalOriginRelationship_IsReportedWithoutAPart()
    {
        using var run = new Run();
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "http://example.com/origin.sigs", OpcTargetMode.External);

        LocatedSignatures located = run.Locate(builder);

        Assert.IsFalse(located.HasSignatures);
        SignatureLocationProblem problem = Assert.ContainsSingle(located.Problems);
        Assert.AreEqual(SignatureLocationProblemKind.OriginPartMissing, problem.Kind);
        Assert.IsNull(problem.Part);
    }

    [TestMethod]
    public void Locate_OriginWithAnotherContentType_IsNotUsed()
    {
        using var run = new Run();
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", "application/octet-stream", []);
        origin.AddRelationship(SignatureRelationship, "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureType, s_signatureXml);

        LocatedSignatures located = run.Locate(builder);

        Assert.IsFalse(located.HasSignatures);
        Assert.IsNull(located.OriginPart);
        Assert.AreEqual("/_xmlsignatures/origin.sigs", FirstOfKind(located, SignatureLocationProblemKind.OriginContentTypeMismatch).Part?.Value);
    }

    [TestMethod]
    public void Locate_SignatureRelationshipToAMissingPart_IsReportedAndTheOtherSignatureIsKept()
    {
        using var run = new Run();
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
        origin.AddRelationship(SignatureRelationship, "sig1.xml");
        origin.AddRelationship(SignatureRelationship, "sig2.xml");
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureType, s_signatureXml);
        builder.AddPart(new BuilderPart("/_xmlsignatures/sig2.xml", SignatureType, s_signatureXml) { OmitPartItem = true });

        LocatedSignatures located = run.Locate(builder);

        Assert.AreEqual("/_xmlsignatures/sig1.xml", Joined(located.Signatures.Select(static s => s.Part)));
        Assert.AreEqual("/_xmlsignatures/sig2.xml", FirstOfKind(located, SignatureLocationProblemKind.SignaturePartMissing).Part?.Value);
    }

    [TestMethod]
    public void Locate_SignatureWithAnotherContentType_IsNotReadAndTheOtherSignatureIsKept()
    {
        using var run = new Run();
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
        origin.AddRelationship(SignatureRelationship, "sig1.xml");
        origin.AddRelationship(SignatureRelationship, "sig2.xml");
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureType, s_signatureXml);
        builder.AddPart("/_xmlsignatures/sig2.xml", "application/xml", s_signatureXml);

        LocatedSignatures located = run.Locate(builder);

        Assert.AreEqual("/_xmlsignatures/sig1.xml", Joined(located.Signatures.Select(static s => s.Part)));
        Assert.AreEqual("/_xmlsignatures/sig2.xml", FirstOfKind(located, SignatureLocationProblemKind.SignatureContentTypeMismatch).Part?.Value);
    }

    [TestMethod]
    public void Locate_SignaturePartWithAContentTypeInAnotherCase_IsAnXmlSignature()
    {
        using var run = new Run();
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType.ToUpperInvariant(), []);
        origin.AddRelationship(SignatureRelationship, "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureType.ToUpperInvariant(), s_signatureXml);

        LocatedSignatures located = run.Locate(builder);

        Assert.HasCount(1, located.Signatures);
        Assert.IsEmpty(located.Problems);
    }

    [TestMethod]
    public void Locate_SignaturePartNoRelationshipRefersTo_IsReportedAsUnreferenced()
    {
        using var run = new Run();
        OpcBuilder builder = Signed("sig1.xml");
        builder.AddPart("/_xmlsignatures/stray.xml", SignatureType, s_signatureXml);

        LocatedSignatures located = run.Locate(builder);

        Assert.AreEqual("/_xmlsignatures/sig1.xml", Joined(located.Signatures.Select(static s => s.Part)));
        SignatureLocationProblem problem = Assert.ContainsSingle(located.Problems);
        Assert.AreEqual(SignatureLocationProblemKind.UnreferencedSignaturePart, problem.Kind);
        Assert.AreEqual("/_xmlsignatures/stray.xml", problem.Part?.Value);
    }

    // ---- the XML of a signature part (FR-SEC-111, FR-SEC-234) ----

    [TestMethod]
    public void Locate_SignatureWithADocumentTypeDeclaration_IsNotLoaded()
    {
        using var run = new Run();
        string hostile = "<!DOCTYPE Signature [<!ENTITY x SYSTEM \"http://127.0.0.1:9/never\">]>" + s_signatureXml.Replace("idPackageSignature", "&x;", StringComparison.Ordinal);

        LocatedSignatures located = run.Locate(SignedWith(hostile));

        Assert.IsFalse(located.HasSignatures);
        Assert.AreEqual("/_xmlsignatures/sig1.xml", FirstOfKind(located, SignatureLocationProblemKind.SignatureNotWellFormed).Part?.Value);
    }

    [TestMethod]
    public void Locate_SignatureThatIsNotWellFormed_IsNotLoaded()
    {
        using var run = new Run();

        LocatedSignatures located = run.Locate(SignedWith(s_signatureXml.Replace("</SignatureValue>", "</SignatureValu>", StringComparison.Ordinal)));

        Assert.IsFalse(located.HasSignatures);
        Assert.AreEqual("/_xmlsignatures/sig1.xml", FirstOfKind(located, SignatureLocationProblemKind.SignatureNotWellFormed).Part?.Value);
    }

    [TestMethod]
    public void Locate_SignatureWithACharacterThatXmlForbids_IsNotLoadedAndNotRepaired()
    {
        using var run = new Run();

        LocatedSignatures located = run.Locate(SignedWith(s_signatureXml.Replace("<SignatureValue>AAAA", "<SignatureValue>AA\u0001AA", StringComparison.Ordinal)));

        Assert.IsFalse(located.HasSignatures, "A repaired part is not the part that was signed.");
        Assert.AreEqual("/_xmlsignatures/sig1.xml", FirstOfKind(located, SignatureLocationProblemKind.SignatureNotWellFormed).Part?.Value);
    }

    [TestMethod]
    [DataRow("<Signature xmlns=\"urn:example:other\"/>")]
    [DataRow("<other xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>")]
    [DataRow("<Signature/>")]
    public void Locate_RootThatIsNotTheXmlDsigSignature_IsNotLoaded(string xml)
    {
        using var run = new Run();

        LocatedSignatures located = run.Locate(SignedWith(xml));

        Assert.IsFalse(located.HasSignatures);
        Assert.AreEqual("/_xmlsignatures/sig1.xml", FirstOfKind(located, SignatureLocationProblemKind.SignatureNotAnXmlSignature).Part?.Value);
    }

    // ---- limits (FR-SEC-230) ----

    [TestMethod]
    public void Locate_MoreSignaturesThanTheLimit_FailsBeforeAnyIsLoaded()
    {
        using var run = new Run();
        OpcBuilder builder = Signed("sig1.xml", "sig2.xml", "sig3.xml");

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => run.Locate(builder, new SignatureReadLimits { MaxSignatures = 2 }));

        Assert.AreEqual("MaxSignaturesPerPackage", exception.LimitId.Name);
        Assert.AreEqual(2L, exception.ConfiguredValue);
        Assert.AreEqual(3L, exception.ObservedValue);
        CollectionAssert.Contains(run.Codes, "PS0511");
    }

    [TestMethod]
    public void Locate_TheDefaultLimitsAreThoseOfTheSpecification()
    {
        Assert.AreEqual(64, SignatureReadLimits.Default.MaxSignatures);
        Assert.AreEqual(16L * 1024 * 1024, SignatureReadLimits.Default.MaxPartBytes);
        Assert.AreEqual(100_000, SignatureReadLimits.Default.MaxReferences);
    }

    [TestMethod]
    public void Locate_SignaturePartLargerThanTheLimit_FailsAndNamesThePart()
    {
        using var run = new Run();
        OpcBuilder builder = SignedWith(s_signatureXml);
        long size = Encoding.UTF8.GetByteCount(s_signatureXml);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => run.Locate(builder, new SignatureReadLimits { MaxPartBytes = size - 1 }));

        Assert.AreEqual("MaxSignaturePartBytes", exception.LimitId.Name);
        Assert.AreEqual(size - 1, exception.ConfiguredValue);
        Assert.AreEqual(size, exception.ObservedValue);
        Assert.AreEqual("/_xmlsignatures/sig1.xml", exception.Location?.PartName);

        // At the limit the part is read.
        Assert.HasCount(1, run.Locate(builder, new SignatureReadLimits { MaxPartBytes = size }).Signatures);
    }

    [TestMethod]
    public void Locate_MoreReferencesThanTheLimit_FailsBeforeTheDocumentIsBuilt()
    {
        using var run = new Run();
        OpcBuilder builder = SignedWith(s_signatureXml);

        // The sample has two Reference elements: one in SignedInfo and one in the manifest.
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => run.Locate(builder, new SignatureReadLimits { MaxReferences = 1 }));

        Assert.AreEqual("MaxReferencesPerSignature", exception.LimitId.Name);
        Assert.AreEqual(1L, exception.ConfiguredValue);
        Assert.AreEqual(2L, exception.ObservedValue);
        Assert.HasCount(1, run.Locate(builder, new SignatureReadLimits { MaxReferences = 2 }).Signatures);
    }

    [TestMethod]
    public void Locate_NullArguments_Throw()
    {
        using var run = new Run();

        Assert.Throws<ArgumentNullException>(() => OpcSignatureLocator.Locate(null!, run.Scope));
        Assert.Throws<ArgumentNullException>(() => OpcSignatureLocator.Locate(run.Open(Deck()), null!));
    }

    // ---- helpers ----

    private static SignatureLocationProblem FirstOfKind(LocatedSignatures located, SignatureLocationProblemKind kind)
    {
        SignatureLocationProblem? problem = located.Problems.FirstOrDefault(p => p.Kind == kind);
        Assert.IsNotNull(problem, "No problem of kind " + kind + "; found: " + string.Join(", ", located.Problems.Select(static p => p.Kind)));
        return problem;
    }

    // A deck whose one signature part, /_xmlsignatures/sig1.xml, has the given text.
    private static OpcBuilder SignedWith(string signatureXml)
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", OriginType, []);
        origin.AddRelationship(SignatureRelationship, "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", SignatureType, signatureXml);
        return builder;
    }
}
