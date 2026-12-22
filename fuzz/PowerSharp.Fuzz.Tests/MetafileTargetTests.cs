// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the metafile fuzz target (TR-IMG-017): its seeds are drawings without damage, and a short seeded campaign finds nothing.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-017")]
public sealed class MetafileTargetTests
{
    [TestMethod]
    [DataRow(0, 25)]
    [DataRow(1, 23)]
    [DataRow(2, 21)]
    public void EverySeed_IsADrawing_WithoutDamagedRecords(int index, int commands)
    {
        FuzzRunResult result = Run(new MetafileTarget().Seeds[index].Span);

        Assert.IsGreaterThanOrEqualTo(commands, result.Elements, result.Outcome);
        Assert.DoesNotContain("PS1408", result.Outcome ?? "");
        Assert.DoesNotContain("PS1402", result.Outcome ?? "");
    }

    [TestMethod]
    public void AShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(
            new MetafileTarget(), new FuzzCampaignOptions { Seed = 20261222, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static finding => finding.ToString())));
    }

    private static FuzzRunResult Run(ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return new MetafileTarget().Run(input, scope);
    }
}
