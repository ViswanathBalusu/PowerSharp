// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>The targets of the doors of the agent host (T41.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-509")]
[Requirement("FR-AGT-504")]
[Requirement("TR-AGT-017")]
public sealed class AgentDoorTargetTests
{
    [TestMethod]
    [DataRow("door-agui-input", "read", 4)]
    [DataRow("door-a2a-request", "read", 6)]
    [DataRow("door-operations", "read", 4)]
    [DataRow("door-interaction-response", "taken", 6)]
    [DataRow("door-a2ui-action", "taken", 4)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Seeds_AreReadOrRefusedAsDocumented(string target, string good, int count)
    {
        IFuzzTarget door = Target(target);
        string[] outcomes = [.. door.Seeds.Select(seed => Run(door, seed.Span).Outcome!)];

        Assert.HasCount(count, outcomes.Where(outcome => outcome.StartsWith(good, StringComparison.Ordinal)).ToArray(), string.Join(", ", outcomes));
        Assert.IsTrue(outcomes.Any(static outcome => outcome.StartsWith("refused ", StringComparison.Ordinal)), string.Join(", ", outcomes));
    }

    [TestMethod]
    [DataRow("door-agui-input")]
    [DataRow("door-a2a-request")]
    [DataRow("door-operations")]
    [DataRow("door-interaction-response")]
    [DataRow("door-a2ui-action")]
    public void Input_BeyondALimit_IsRefusedByTheGuard(string target)
    {
        IFuzzTarget door = Target(target);
        foreach (string input in new[]
        {
            new string('[', 1000) + new string(']', 1000),
            "{\"a\":\"" + new string('x', 2000) + "\"}",
            "[" + string.Join(',', Enumerable.Repeat("1", 100)) + "]",
            "{\"a\":1,\"a\":2}",
            "{\"a\":\"\\ud800\"}",
            "\"" + new string('x', 9000) + "\"",
        })
        {
            Assert.StartsWith("refused PSA4110", Run(door, Encoding.UTF8.GetBytes(input)).Outcome!, input[..Math.Min(40, input.Length)]);
        }
    }

    [TestMethod]
    [DataRow("door-agui-input")]
    [DataRow("door-a2a-request")]
    [DataRow("door-operations")]
    [DataRow("door-interaction-response")]
    [DataRow("door-a2ui-action")]
    public void AShortCampaign_FindsNothing(string target)
    {
        FuzzCampaignResult result = new Engine().Run(Target(target), new FuzzCampaignOptions { Seed = 20261224, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static finding => finding.Kind + " " + finding.Message).ToArray());
    }

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), "The target is not registered: " + name);
        return target;
    }

    private static FuzzRunResult Run(IFuzzTarget target, ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return target.Run(input, scope);
    }
}
