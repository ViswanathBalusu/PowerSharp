// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the fuzz targets of colors in a theme and of the literals of lengths, angles, ratios and colors (T04.13.02, TR-CORE-008, FR-CORE-342).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CORE-008")]
public sealed class LiteralTargetTests
{
    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), name);
        return target;
    }

    private static FuzzRunResult Run(string name, ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target(name).Run(input, scope);
    }

    [TestMethod]
    [DataRow("color-resolution")]
    [DataRow("literals")]
    public void Seeds_AndTinyInputs_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096], Enumerable.Repeat((byte)0xFF, 600).ToArray(), Enumerable.Repeat((byte)'1', 5000).ToArray()];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {Encoding.UTF8.GetString(input.Span)}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-342")]
    public void TheSeedsOfColors_ReachTheLimitsAndACycle()
    {
        FuzzRunResult[] results = [.. Target("color-resolution").Seeds.Select(static seed => Run("color-resolution", seed.Span))];

        Assert.AreEqual(TextInput.Ok, results[0].Outcome);
        Assert.Contains("PS0401", results[2].Outcome!, "A chain of slots deeper than the limit.");
        Assert.Contains("PS0401", results[3].Outcome!, "A cycle.");
        Assert.Contains("PS0407", results[4].Outcome!, "10,000 transforms.");
        Assert.AreEqual(ColorResolutionTarget.MaxSteps + 1, results[4].Elements);
    }

    [TestMethod]
    [DataRow("72pt", 1)]
    [DataRow("75%", 1)]
    [DataRow("\"#4472C4\"", 1)]
    [DataRow("0.75", 4)] // An angle and a ratio, as text and as a JSON number.
    [DataRow("nothing", 0)]
    [DataRow("{\"scheme\":\"accent1\"}", 1)]
    public void ALiteral_IsAcceptedAsWhatItIs(string text, int accepted)
    {
        Assert.AreEqual(accepted, Run("literals", Encoding.UTF8.GetBytes(text)).Elements);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("color-resolution", 1000)]
    [DataRow("literals", 3000)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name, int inputs)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261225, MaxInputs = inputs, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour.");
    }
}
