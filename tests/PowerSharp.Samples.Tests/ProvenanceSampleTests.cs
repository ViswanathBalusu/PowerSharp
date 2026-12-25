// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The provenance sample writes a picture that verifies and a SARIF file that names the deck (T40.39.05). <c>powersharp-eng run-samples</c> compares what it prints.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-ENH-160")]
[Requirement("FR-ENH-163")]
[Requirement("FR-ENH-200")]
public sealed class ProvenanceSampleTests
{
    [TestMethod]
    public void Sample_WritesASignedPictureAndTheFindings()
    {
        using var folder = new TestTempDirectory();
        _ = Assembly.Load("PowerSharp.Samples.Provenance").EntryPoint!.Invoke(null, [new[] { folder.Path }]);

        byte[] picture = File.ReadAllBytes(Path.Combine(folder.Path, "plan.png"));
        VerificationResult result = ProvenanceVerifier.Verify(picture);
        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.IsTrue(result.IsAiGenerated);
        Assert.IsFalse(result.HasUncoveredBytes);
        Assert.AreNotEqual(SignerTrust.Trusted, result.Trust, "Nobody trusts a certificate that was made for one run.");

        // Other programs open the picture too: the chunk is a right one.
        Assert.IsGreaterThan(0, Imaging.RasterImage.Decode(picture).Width);

        VerificationResult page = ProvenanceVerifier.VerifySidecar(File.ReadAllBytes(Path.Combine(folder.Path, "page.svg")), File.ReadAllBytes(Path.Combine(folder.Path, "page.c2pa")));
        Assert.AreEqual(ManifestStatus.Valid, page.Status);
        VerificationResult deck = ProvenanceVerifier.Verify(File.ReadAllBytes(Path.Combine(folder.Path, "plan.pptx")));
        Assert.AreEqual(ManifestStatus.Valid, deck.Status, deck.Reason);
        Assert.AreEqual(ManifestLocation.Pptx, deck.Location);

        var sarif = JsonElement.Parse(File.ReadAllText(Path.Combine(folder.Path, "plan.sarif")));
        JsonElement run = sarif.GetProperty("runs")[0];
        Assert.IsGreaterThan(0, run.GetProperty("results").GetArrayLength());
        StringAssert.Contains(run.GetProperty("originalUriBaseIds").ToString(), "plan.pptx");
    }
}
