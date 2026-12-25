// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the four animation targets (T20.27.05, TR-ANI-009, FR-ANI-812): the seeds, small inputs whose outcome is known, and a short campaign.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ANI-009")]
[Requirement("FR-ANI-812")]
public sealed class AnimationTargetTests
{
    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), name);
        return target;
    }

    private static FuzzRunResult Run(string name, string input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target(name).Run(Encoding.UTF8.GetBytes(input), scope);
    }

    [TestMethod]
    [DataRow("animation-timing")]
    [DataRow("animation-filter")]
    [DataRow("animation-formula")]
    [DataRow("motion-path")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SeedsAndTinyInputs_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);
        foreach (ReadOnlyMemory<byte> input in (ReadOnlyMemory<byte>[])[.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096]])
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void EveryTimingSeedWithEffects_IsReadAndWritten()
    {
        IFuzzTarget target = Target("animation-timing");
        Assert.HasCount(8, target.Seeds);
        foreach (ReadOnlyMemory<byte> seed in target.Seeds.Skip(1))
        {
            FuzzRunResult result = Run(target.Name, Encoding.UTF8.GetString(seed.Span));

            Assert.StartsWith(TextInput.Ok + " ", result.Outcome);

            // At least the root, the main sequence, the three containers around an effect, its behavior and the build.
            Assert.IsGreaterThanOrEqualTo(7, result.Elements);
            Assert.IsLessThanOrEqualTo(4096, seed.Length, "The engine would cut the seed.");
        }
    }

    [TestMethod]
    [DataRow("animation-timing", "", "empty")]
    [DataRow("animation-timing", "<p:timing>", "damaged")]
    [DataRow("animation-filter", "wipe(left)", TextInput.Ok)]
    [DataRow("animation-filter", "unknown(x)", "unsupported")]
    public void KnownInputs_HaveTheirOutcome(string name, string input, string outcome)
    {
        Assert.AreEqual(outcome, Run(name, input).Outcome);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("animation-timing", 300)]
    [DataRow("animation-filter", 1500)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name, int inputs)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261223, MaxInputs = inputs, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static finding => $"{finding.Kind} {finding.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count);
    }
}
