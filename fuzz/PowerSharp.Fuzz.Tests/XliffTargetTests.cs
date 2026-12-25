// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the XLIFF import fuzz target (T40.37.04, FR-ENH-141, FR-ENH-404): what each seed reaches, the refusal of entities and deep
/// nesting, and a short seeded campaign.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-141")]
[Requirement("FR-ENH-404")]
public sealed class XliffTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("xliff", out IFuzzTarget? target), "The target 'xliff' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input, scope);
    }

    [TestMethod]
    public void Seeds_AndTinyInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        Assert.AreEqual(FuzzInputFormat.Xml, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096]];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Seeds_ReachTheOutcomesTheyWereWrittenFor()
    {
        // The deck has five texts: two paragraphs, a comment, an alternative text and its title. Bit n of the last part is the issue kind n:
        // 1 a missing target, 2 a unit that is not in the deck, 4 one that is not in the document, 20 a malformed unit. "null" is a refusal.
        string?[] expected =
        [
            "ok-updated-00", // every text of the export translated
            "ok-updated-00", // the same per shape
            "ok-same-01", // the export itself, without targets
            "ok-updated-00", // right to left
            null, // targets without trgLang
            "ok-updated-04", // one paragraph, the other one missing
            "ok-same-24", // a span that the source does not have
            "ok-same-07", // no target, and a unit of another deck
            "ok-updated-04", // two segments whose targets change places
            null, // internal entities
            null, // external DTD
            null, // nesting above the limit
        ];
        IFuzzTarget target = Target();

        Assert.HasCount(expected.Length, target.Seeds);
        for (int i = 0; i < expected.Length; i++)
        {
            string? outcome = null;
            try
            {
                outcome = Run(target.Seeds[i].Span).Outcome;
            }
            catch (PowerSharpException exception)
            {
                Assert.AreEqual(i == expected.Length - 1 ? "PS0511" : "PSA4008", exception.Code.ToString());
            }

            Assert.AreEqual(expected[i], outcome, $"Seed {i}: {Encoding.UTF8.GetString(target.Seeds[i].Span)}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static finding => $"{finding.Kind} {finding.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
