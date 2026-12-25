// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Smoke.Scenarios.Steps;
using PowerSharp.Testing;

namespace PowerSharp.Smoke.Scenarios.Tests;

/// <summary>Runs the agent tool steps of the NativeAOT smoke app under JIT (T39.22.02, FR-AIS-010).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-010")]
public sealed class AiToolStepsTests
{
    // The one test of the process that uses nearly all of the library: the JIT compiler has some 40,000 methods to compile, which is most of its time.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Steps_CallEveryToolAndCheckItsAnswer()
    {
        var host = new RecordingHost(Path.GetTempPath());

        bool passed = new SmokeScenario(AiToolSteps.CreateAll()).Run(host);

        Assert.IsTrue(passed, string.Join('\n', host.Lines));
        Assert.IsTrue(host.Lines.Exists(static line => line.StartsWith("SMOKE tools.all PASS ", StringComparison.Ordinal)));
    }
}
