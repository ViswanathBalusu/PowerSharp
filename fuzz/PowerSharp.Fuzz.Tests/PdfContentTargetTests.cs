// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the PDF content fuzz target (S31.07, NFR-NFR-170): the outcomes of known inputs, and the seeds, which pass the oracle.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-120")]
public sealed class PdfContentTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-content", out IFuzzTarget? target), "The target 'pdf-content' is not registered.");
        return target;
    }

    private static string? Outcome(string text)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.Latin1.GetBytes(text), scope).Outcome;
    }

    [TestMethod]
    public void Outcomes_SayWhatTheInputReached()
    {
        Assert.AreEqual("ok-empty", Outcome(" % nothing"));
        Assert.AreEqual("ok-operators", Outcome("q Q"));
        Assert.AreEqual("ok-operators-recovered", Outcome("q foo Q"));
        Assert.AreEqual("ok-operators-images", Outcome("BI /W 1 /H 1 /CS /G ID x EI Q"));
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
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261222, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
