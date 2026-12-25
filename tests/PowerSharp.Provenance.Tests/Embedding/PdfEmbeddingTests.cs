// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Embedding;

/// <summary>Tests of manifests in PDF files (T40.23.02, FR-ENH-161).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-161")]
public sealed class PdfEmbeddingTests
{
    private static readonly ProvenanceManifest s_manifest = new(
        SHA256.HashData([1]), [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia)])], "Plan");

    private static readonly ProvenanceVerifierOptions s_trusting = new() { TrustAnchors = [SignedImages.Root.RawData] };

    [TestMethod]
    [DataRow("pdf-1.7")]
    [DataRow("pdfa-3b")]
    [DataRow("pdfa-4f")]
    public void TheManifest_IsAnAssociatedFile_AndHolds(string compliance)
    {
        byte[] pdf = Export(new PdfExportOptions { Compliance = PdfCompliance.Parse(compliance), Compression = new PdfCompressionOptions { ObjectStreams = false } });

        VerificationResult result = ProvenanceVerifier.Verify(pdf, s_trusting);

        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.AreEqual(ManifestLocation.Pdf, result.Location);
        Assert.AreEqual(SignerTrust.Trusted, result.Trust);
        Assert.IsFalse(result.HasUncoveredBytes);
        string text = Encoding.Latin1.GetString(pdf);
        string compact = text.Replace(" /", "/", StringComparison.Ordinal);
        Assert.Contains("/AFRelationship/C2PA_Manifest", compact);
        Assert.Contains("/Subtype/application#2Fc2pa", compact);
        Assert.IsGreaterThan(0, Regex.Count(compact, @"/AF ?\["), "The catalog lists it.");
        Assert.DoesNotContain("/CheckSum", text, "It would be the one of the space.");
    }

    [TestMethod]
    public void TheHash_LeavesOutTheStore_AndNothingElse()
    {
        byte[] pdf = Export(new PdfExportOptions());
        int start = pdf.AsSpan().IndexOf("jumb"u8) - 4;
        int length = (pdf[start] << 24) | (pdf[start + 1] << 16) | (pdf[start + 2] << 8) | pdf[start + 3];
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(pdf.AsSpan(start, length).ToArray(), out DataHashAssertion? assertion));

        DataHashRange range = assertion.Exclusions.Single();
        Assert.AreEqual(start, range.Start);
        Assert.AreEqual(length, range.Length);
        for (int i = 0; i < pdf.Length; i += i > start - 200 && i < start + length + 200 ? 1 : 97)
        {
            if (i < start || i >= start + length)
            {
                byte[] changed = [.. pdf];
                changed[i] ^= 0x20;
                Assert.AreNotEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(changed).Status, "Byte " + i);
            }
        }

        // What somebody adds behind the end is not signed either.
        Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.Verify((byte[])[.. pdf, .. "\n%%EOF"u8]).Status);
    }

    [TestMethod]
    public void TheExtensionOfTheCaller_RunsToo()
    {
        var extension = new AddingExtension();

        byte[] pdf = Export(new PdfExportOptions { Extension = extension });

        Assert.AreEqual(1, extension.Calls);
        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(pdf).Status);
        Assert.Contains("/CheckSum", Encoding.Latin1.GetString(pdf), "The file of the caller is an ordinary one.");
    }

    [TestMethod]
    public void AProfileWithoutAssociatedFiles_IsRefused()
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => Export(new PdfExportOptions { Compliance = PdfCompliance.PdfA4 }));
        Assert.AreEqual("PS2726", exception.Code.ToString());
    }

    [TestMethod]
    public void AnEncryptedPdf_IsRefused()
    {
        using var password = SecretValue.FromChars("a test password");
        _ = Assert.ThrowsExactly<ArgumentException>(() => Export(new PdfExportOptions { Encryption = new PdfEncryptionOptions { UserPassword = password } }));
    }

    private static byte[] Export(PdfExportOptions options)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);
        using var output = new MemoryStream();
        _ = PdfProvenance.Export(deck, output, options, s_manifest, SignedImages.Signer());
        return output.ToArray();
    }

    private sealed class AddingExtension : IPdfExportExtension
    {
        public int Calls { get; private set; }

        public void OnFinishDocument(PdfExtensionContext context)
        {
            Calls++;
            context.AddAssociatedFile("data.json", "application/json", "{}"u8.ToArray(), PdfAfRelationship.Data);
        }
    }
}
