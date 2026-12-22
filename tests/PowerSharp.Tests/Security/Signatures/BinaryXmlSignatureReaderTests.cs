// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of <see cref="BinaryXmlSignatureReader"/> (T32.09.01, FR-SEC-170) on compound files and signatures built here.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-170")]
public sealed class BinaryXmlSignatureReaderTests
{
    private static readonly byte[] s_document = Encoding.ASCII.GetBytes("the document stream");

    private static string Reference(string uri, byte[] hashed)
    {
        return "<Reference URI=\"" + uri + "\"><DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>"
            + Convert.ToBase64String(SHA256.HashData(hashed)) + "</DigestValue></Reference>";
    }

    private static DigitalSignature Verify(byte[]? document = null, bool extraStream = false)
    {
        var signer = new TestSignatureBuilder();
        signer.ManifestReferences.Add(Reference("/PowerPoint%20Document", s_document));
        signer.ManifestReferences.Add(Reference("/Current%20User", []));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var file = CompoundFile.Create(CfbVersion.V3);
        file.Root.AddStream("PowerPoint Document").SetContent(document ?? s_document);
        file.Root.AddStream("Current User").SetContent(new byte[] { 1, 2, 3 });
        file.Root.AddStream("\u0005SummaryInformation").SetContent(new byte[] { 4 });
        file.Root.AddStorage("_xmlsignatures").AddStream("1681692777").SetContent(Encoding.UTF8.GetBytes(signer.Build()));
        if (extraStream)
        {
            file.Root.AddStream("Pictures").SetContent(new byte[] { 5 });
        }

        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        policy.CustomTrustStore.Add(RsaCertificate);
        var options = new VerificationOptions { ChainPolicy = policy, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) };
        return BinaryXmlSignatureReader.Verify(file.Root, options, scope).Single();
    }

    private static string Describe(DigitalSignature signature)
    {
        return signature.Validity + " " + string.Join(", ", signature.Problems);
    }

    [TestMethod]
    public void ASignatureOverEveryStream_IsValidAndCoversTheDocument()
    {
        DigitalSignature signature = Verify();

        Assert.AreEqual(SignatureKind.BinaryXmlDsig, signature.Kind);
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Describe(signature));
        Assert.IsTrue(signature.CoversDocument);
        Assert.AreEqual("Current User|PowerPoint Document", string.Join("|", signature.CoveredParts));
    }

    [TestMethod]
    public void AChangedStream_IsContentChanged()
    {
        DigitalSignature signature = Verify(document: [9, 9]);

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.IsTrue(signature.Problems.Any(problem => problem.Kind == SignatureProblemKind.ContentChanged), Describe(signature));
    }

    [TestMethod]
    public void AStreamThatIsNotSigned_IsIncompleteCoverage()
    {
        DigitalSignature signature = Verify(extraStream: true);

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.AreEqual(SignatureProblemKind.IncompleteCoverage, signature.Problems.Single().Kind, Describe(signature));
        Assert.AreEqual("Pictures", signature.UncoveredParts.Single());
        Assert.IsFalse(signature.CoversDocument);
    }

    [TestMethod]
    public void AStreamThatIsNotASignature_IsMalformed()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var file = CompoundFile.Create(CfbVersion.V3);
        file.Root.AddStorage("_xmlsignatures").AddStream("1").SetContent("<a/>"u8.ToArray());

        DigitalSignature signature = BinaryXmlSignatureReader.Verify(file.Root, null, scope).Single();

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.AreEqual(SignatureProblemKind.MalformedSignature, signature.Problems.Single().Kind);
    }
}
