// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Provenance;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Provenance.Tests;

/// <summary>The smoke run of the fuzz target of manifests (T40.37.06): 10,000 mutations of valid files find no exception.</summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
[Requirement("FR-ENH-408")]
public sealed class FuzzSmokeTests
{
    private const int Mutations = 10_000;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Run_TenThousandMutations_FindNothing()
    {
        // The signed files reach the checks behind the signature.
        var target = new ManifestTarget(SignedImages.Png(), SignedImages.Jpeg(), SignedImages.WithSidecar().Sidecar);
        var options = new FuzzCampaignOptions { Seed = 40_37_06, MaxInputs = target.Seeds.Count + Mutations, MaxInputLength = 16 * 1024, MaxDuration = Timeout.InfiniteTimeSpan };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.IsEmpty(result.Findings, string.Join('\n', result.Findings.Select(static finding => finding.Message)));
        Assert.AreEqual(CampaignStopReason.InputLimit, result.StopReason);
        Assert.AreEqual(options.MaxInputs, result.Executions);
    }

    [TestMethod]
    public void Seeds_AreManifestsInEveryPlace()
    {
        var target = new ManifestTarget();

        Assert.AreEqual("Sidecar,Png,Jpeg,Pdf,Pptx,None", string.Join(',', target.Seeds.Select(static seed => ProvenanceVerifier.Verify(seed).Location)));
        Assert.IsTrue(target.Seeds.All(seed => !Engine.RunInput(target, seed.Span).Verdict.IsFailure));
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(target.Name, out _));
    }

    [TestMethod]
    public void SeedFiles_ReachTheReadersOfPackagesAndPdfFiles()
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        byte[][] files = [.. Directory.EnumerateFiles(Path.Combine(root, "fuzz", "seeds", "c2pa-manifest"), "*.bin").Select(File.ReadAllBytes)];
        ManifestLocation[] locations = [.. files.Select(static file => ProvenanceVerifier.Verify(file).Location)];

        Assert.HasCount(8, files);
        Assert.HasCount(4, locations.Where(static location => location == ManifestLocation.Pptx).ToArray());
        Assert.HasCount(3, locations.Where(static location => location == ManifestLocation.Pdf).ToArray());
        var target = new ManifestTarget();
        Assert.IsTrue(files.All(file => !Engine.RunInput(target, file).Verdict.IsFailure));
    }
}
