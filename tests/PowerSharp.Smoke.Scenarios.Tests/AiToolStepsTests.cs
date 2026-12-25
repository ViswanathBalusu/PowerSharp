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
    [TestMethod]
    public void Steps_CallEveryToolAndCheckItsAnswer()
    {
        var host = new RecordingHost();

        bool passed = new SmokeScenario(AiToolSteps.CreateAll()).Run(host);

        Assert.IsTrue(passed, string.Join('\n', host.Lines));
        Assert.IsTrue(host.Lines.Exists(static line => line.StartsWith("SMOKE tools.all PASS ", StringComparison.Ordinal)));
    }

    private sealed class RecordingHost : ISmokeHost
    {
        public List<string> Lines { get; } = [];

        public string TemporaryDirectory => Path.GetTempPath();

        public void WriteLine(string line)
        {
            Lines.Add(line);
        }

        public Stream OpenAsset(string name)
        {
            return typeof(SmokeScenario).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException("No such asset.", name);
        }
    }
}
