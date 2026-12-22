// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of <see cref="OfficeSigningProfile"/> (T32.05.06, FR-SEC-120): uncovered parts are listed and coverage is decided over parts and relationships.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-120")]
public sealed class OfficeSigningProfileTests
{
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string OriginRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string RelationshipsType = "application/vnd.openxmlformats-package.relationships+xml";

    // The canonical form of the package relationships after the Relationships Transform that selects rId1, written out by hand.
    private const string CanonicalRelationships = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Target=\"ppt/presentation.xml\" TargetMode=\"Internal\" Type=\"" + OfficeDocument + "\"></Relationship></Relationships>";

    private static string RelationshipsReference()
    {
        return "<Reference URI=\"/_rels/.rels?ContentType=" + RelationshipsType + "\"><Transforms>"
            + "<Transform Algorithm=\"http://schemas.openxmlformats.org/package/2006/RelationshipTransform\">"
            + "<mdssi:RelationshipReference xmlns:mdssi=\"http://schemas.openxmlformats.org/package/2006/digital-signature\" SourceId=\"rId1\"></mdssi:RelationshipReference>"
            + "</Transform><Transform Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"></Transform></Transforms>"
            + "<DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>"
            + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(CanonicalRelationships))) + "</DigestValue></Reference>";
    }

    private static DigitalSignature Verify(bool signRelationships = true, string? extraPart = null, bool extraRelationship = false, bool coreProperties = false)
    {
        var signer = new TestSignatureBuilder();
        signer.ManifestReferences.Add(PresentationReference());
        if (signRelationships)
        {
            signer.ManifestReferences.Add(RelationshipsReference());
        }

        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml");
        builder.AddPackageRelationship(OriginRelationship, "_xmlsignatures/origin.sigs");
        if (extraRelationship)
        {
            builder.AddPackageRelationship("urn:test:extra", "ppt/presentation.xml");
        }

        builder.AddPart("/ppt/presentation.xml", PresentationType, PresentationXml);
        if (coreProperties)
        {
            builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");
            builder.AddPart("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", "<a/>");
        }
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", []);
        origin.AddRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature", "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml", signer.Build());
        if (extraPart is not null)
        {
            builder.AddPart(extraPart, "application/xml", "<a/>");
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var source = new MemoryStream(builder.Build(), writable: false);
        using var package = OpcPackage.Open(source, new PackageReadOptions(), scope);
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.Add(RsaCertificate);
        var options = new VerificationOptions { ChainPolicy = policy, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) };
        return SignatureVerifier.Verify(package, options, scope).Single();
    }

    [TestMethod]
    public void EveryPartAndRelationshipSigned_CoversTheDocument()
    {
        DigitalSignature signature = Verify();

        Assert.IsTrue(signature.CoversDocument, signature.Validity + " " + string.Join(", ", signature.Problems));
        Assert.IsEmpty(signature.UncoveredParts);
    }

    [TestMethod]
    public void AnUnsignedPartAdded_IsListedAndTheDocumentIsNotCovered()
    {
        DigitalSignature signature = Verify(extraPart: "/ppt/added.xml");

        Assert.AreEqual("/ppt/added.xml", signature.UncoveredParts.Single());
        Assert.IsFalse(signature.CoversDocument);
    }

    [TestMethod]
    public void UnsignedCoreProperties_AreListedButExcludedByTheProfile()
    {
        DigitalSignature signature = Verify(coreProperties: true);

        Assert.AreEqual("/docProps/core.xml", signature.UncoveredParts.Single());
        Assert.IsTrue(signature.CoversDocument, string.Join(", ", signature.Problems));
    }

    [TestMethod]
    public void AnUnselectedRelationship_IsNotCovered()
    {
        Assert.IsFalse(Verify(extraRelationship: true).CoversDocument);
        Assert.IsFalse(Verify(signRelationships: false).CoversDocument);
    }
}
