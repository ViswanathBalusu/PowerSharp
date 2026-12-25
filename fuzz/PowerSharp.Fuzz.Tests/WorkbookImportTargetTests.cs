// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the fuzz target of the workbook import: what each seed reaches, and a short seeded campaign.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-211")]
[Requirement("NFR-NFR-170")]
public sealed class WorkbookImportTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("workbook-import", out IFuzzTarget? target), "The target 'workbook-import' is not registered.");
        return target;
    }

    [TestMethod]
    public void Seeds_ReachTheTableAndTheChart()
    {
        IFuzzTarget target = Target();
        string?[] expected = ["table", "table-chart", "table"];
        var outcomes = new List<string?>();
        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
            FuzzRunResult result = target.Run(seed.Span, scope);
            outcomes.Add(result.Outcome);
            Assert.IsFalse(string.IsNullOrEmpty(result.Digest?.Trim('|')));
        }

        CollectionAssert.AreEqual(expected, outcomes);
    }

    [TestMethod]
    public void Seeds_AndTinyInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[4096], "PK"u8.ToArray()];
        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261225, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static finding => $"{finding.Kind} {finding.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
