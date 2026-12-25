// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the PDF page fuzz target (S31.07 to S31.09, S31.13 to S31.15, NFR-NFR-170): what the seeds reach, and that they pass the oracle.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-148")]
[Requirement("FR-IMP-503")]
[Requirement("FR-IMP-506")]
public sealed class PdfPageTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-page", out IFuzzTarget? target), "The target 'pdf-page' is not registered.");
        return target;
    }

    private static string? Outcome(ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input, scope).Outcome;
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Seeds_ReachWhatTheyAreFor()
    {
        string[] expected = ["ok-path", "ok-path", "ok-image", "ok-shading", "ok-group-mask-path-tiling", "ok-link-path", "ok-drawnText-text", "ok-path-text"];
        Assert.AreEqual(string.Join(' ', expected), string.Join(' ', Target().Seeds.Select(static seed => Outcome(seed.Span))));
        Assert.AreEqual("ok-empty", Outcome(Encoding.ASCII.GetBytes("{ add }")));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void BuiltInSeeds_PassTheOracle()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261223, MaxInputs = 2_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
