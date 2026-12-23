// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the PDF document fuzz target (S31.03, S31.06, NFR-NFR-170): the outcomes of known inputs, and the seeds, which pass the oracle.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-111")]
public sealed class PdfDocumentTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-document", out IFuzzTarget? target), "The target 'pdf-document' is not registered.");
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
        Assert.AreEqual("rejected-PSA3102", Outcome("nothing"));
        Assert.AreEqual("ok-repaired-empty", Outcome("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj 2 0 obj << /Type /Pages /Kids [] >> endobj"));
        Assert.AreEqual("ok-intact-empty", Outcome(Encoding.ASCII.GetString(Target().Seeds[^1].Span)));
    }

    [TestMethod]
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
