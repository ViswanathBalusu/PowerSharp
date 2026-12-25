// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the PDF encryption fuzz target (S31.05, NFR-NFR-170): how far each seed gets, and that the seeds pass the oracle.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-080")]
[Requirement("FR-IMP-086")]
public sealed class PdfEncryptionTargetTests
{
    private static readonly string[] s_outcomes = ["ok-r2-user", "ok-r3-user", "ok-r4-user", "ok-r4-user", "ok-wrong-password", "ok-unsupported"];

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-encryption", out IFuzzTarget? target), "The target 'pdf-encryption' is not registered.");
        return target;
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void BuiltInSeeds_ReachTheirRevisionAndPassTheOracle()
    {
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = Target().Seeds;
        Assert.HasCount(s_outcomes.Length, seeds);
        for (int i = 0; i < s_outcomes.Length; i++)
        {
            ReadOnlyMemory<byte> seed = seeds[i];
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");

            using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
            Assert.StartsWith(s_outcomes[i], Target().Run(seed.Span, scope).Outcome);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261222, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
