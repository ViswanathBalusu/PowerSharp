// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the fuzz targets of PDF fonts (S31.11, S31.12, NFR-NFR-170): the outcomes of the seeds, and short campaigns.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-187")]
[Requirement("FR-IMP-193")]
public sealed class PdfFontTargetTests
{
    [TestMethod]
    [DataRow("pdf-cmap", 0, "ok-ranges-cids")]
    [DataRow("pdf-cmap", 1, "ok-ranges-texts")]
    [DataRow("pdf-cmap", 2, "ok-parent-ranges-cids")]
    [DataRow("pdf-type1", 0, "ok-encrypted")]
    [DataRow("pdf-type1", 1, "ok-encrypted")]
    [DataRow("pdf-type1", 2, "ok")]
    [DataRow("pdf-font-isolation", 0, "ok-type1-glyphs-text-path-PS3104")]
    [DataRow("pdf-font-isolation", 3, "ok-cff-glyphs-text-path")]
    [DataRow("pdf-font-isolation", 4, "ok-truetype-glyphs-text-path")]
    [DataRow("pdf-font-isolation", 5, "ok-tounicode-text-path")]
    [DataRow("pdf-font-isolation", 6, "ok-cmap-text-path")]
    [DataRow("pdf-font-isolation", 7, "ok-cid-cff-glyphs-text-path")]
    [DataRow("pdf-font-isolation", 8, "ok-function-text-path")]
    public void Seeds_ReachTheirOutcome(string name, int seed, string outcome)
    {
        IFuzzTarget target = Target(name);
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));

        FuzzRunResult result = target.Run(target.Seeds[seed].Span, scope);
        FuzzExecution execution = Engine.RunInput(target, target.Seeds[seed].Span);

        Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        Assert.AreEqual(outcome, result.Outcome, result.ToString());
    }

    // What is damaged is not read, and the rest of the page is as it is without the damage; the target compares it (T31.23.03, TR-IMP-010).
    [TestMethod]
    [Requirement("FR-IMP-506")]
    public void ADamagedFontOrFunction_LeavesTheRestOfThePage()
    {
        IFuzzTarget target = Target("pdf-font-isolation");
        for (byte kind = 0; kind < 7; kind++)
        {
            foreach (byte[] data in (byte[][])[[], [0], [.. Enumerable.Repeat((byte)0xFF, 600)], [.. "endstream endobj 8 0 obj << >> endobj 4 0 obj << >> stream"u8]])
            {
                FuzzExecution execution = Engine.RunInput(target, [kind, .. data]);

                Assert.IsNull(execution.Verdict.Primary, $"kind {kind}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("pdf-cmap")]
    [DataRow("pdf-type1")]
    public void ShortCampaign_FindsNothing(string name)
    {
        RunShortCampaign(name);
    }

    // Every input reads a whole file, so the same number of inputs takes longer.
    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaignOfWholeFiles_FindsNothing()
    {
        RunShortCampaign("pdf-font-isolation");
    }

    private static void RunShortCampaign(string name)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261223, MaxInputs = 5_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count);
    }

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }
}
