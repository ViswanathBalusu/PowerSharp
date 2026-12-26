// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Eng.Tests.Smoke;

/// <summary>Tests of the smoke scenario runner and its line format (T02.04.01, FR-PLT-060, TR-PLT-006).</summary>
[TestClass]
public sealed class SmokeOutputTests
{
    private static readonly Regex s_passLine = new(@"^SMOKE [A-Za-z0-9._-]+ PASS \d+$", RegexOptions.CultureInvariant);

    // The host of the one run of the whole scenario, and whether the scenario passed.
    private static readonly RecordingHost s_default = new();
    private static bool s_defaultPassed;

    /// <summary>Runs the scenario of the smoke app before the tests: it uses most of the library, and compiling that is most of its time, which is not that of a test.</summary>
    [ClassInitialize]
    public static void RunDefaultScenario(TestContext context)
    {
        s_defaultPassed = SmokeScenario.CreateDefault().Run(s_default);
        context.CancellationToken.ThrowIfCancellationRequested();
    }

    [TestMethod]
    public void Run_PassingSteps_PrintsOnePassLinePerStepAndDonePass()
    {
        RecordingHost host = new();
        SmokeScenario scenario = new([new SmokeStep("first", static _ => { }), new SmokeStep("second.step-2_x", static _ => { })]);

        bool passed = scenario.Run(host);

        Assert.IsTrue(passed);
        Assert.HasCount(3, host.Lines);
        Assert.IsTrue(s_passLine.IsMatch(host.Lines[0]), host.Lines[0]);
        Assert.StartsWith("SMOKE first PASS ", host.Lines[0]);
        Assert.IsTrue(s_passLine.IsMatch(host.Lines[1]), host.Lines[1]);
        Assert.StartsWith("SMOKE second.step-2_x PASS ", host.Lines[1]);
        Assert.AreEqual("SMOKE DONE PASS", host.Lines[2]);
    }

    [TestMethod]
    public void Run_FailingStep_PrintsFailLineStopsAndPrintsDoneFail()
    {
        RecordingHost host = new();
        bool laterStepRan = false;
        SmokeScenario scenario = new(
        [
            new SmokeStep("ok", static _ => { }),
            new SmokeStep("broken", static _ => throw new SmokeFailureException("expected 3 slides,\r\n  found 2")),
            new SmokeStep("later", _ => laterStepRan = true),
        ]);

        bool passed = scenario.Run(host);

        Assert.IsFalse(passed);
        Assert.IsFalse(laterStepRan);
        Assert.HasCount(3, host.Lines);
        Assert.IsTrue(s_passLine.IsMatch(host.Lines[0]), host.Lines[0]);
        Assert.AreEqual("SMOKE broken FAIL expected 3 slides, found 2", host.Lines[1]);
        Assert.AreEqual("SMOKE DONE FAIL", host.Lines[2]);
    }

    [TestMethod]
    public void Run_UnexpectedException_ReportsTypeAndMessageOnOneLine()
    {
        RecordingHost host = new();
        SmokeScenario scenario = new([new SmokeStep("boom", static _ => throw new InvalidOperationException("bad\nstate"))]);

        bool passed = scenario.Run(host);

        Assert.IsFalse(passed);
        Assert.AreEqual("SMOKE boom FAIL InvalidOperationException: bad state", host.Lines[0]);
        Assert.AreEqual("SMOKE DONE FAIL", host.Lines[1]);
    }

    [TestMethod]
    public void Run_NoSteps_PrintsDonePass()
    {
        RecordingHost host = new();

        Assert.IsTrue(new SmokeScenario([]).Run(host));
        Assert.HasCount(1, host.Lines);
        Assert.AreEqual("SMOKE DONE PASS", host.Lines[0]);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("two words")]
    [DataRow("DONE")]
    [DataRow("tab\tname")]
    [DataRow("umlaut-ä")]
    public void StepName_NotOneToken_IsRejected(string name)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SmokeStep(name, static _ => { }));
    }

    [TestMethod]
    public void Scenario_DuplicateStepNames_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SmokeScenario([new SmokeStep("a", static _ => { }), new SmokeStep("a", static _ => { })]));
    }

    [TestMethod]
    public void DefaultScenario_RunsInProcess_AndEveryLineMatchesTheFormat()
    {
        RecordingHost host = s_default;

        Assert.IsTrue(s_defaultPassed, string.Join(Environment.NewLine, host.Lines));
        Assert.AreEqual("SMOKE DONE PASS", host.Lines[^1]);
        Assert.IsTrue(s_passLine.IsMatch(host.Lines[0]), host.Lines[0]);
        Assert.StartsWith("SMOKE assemblies PASS ", host.Lines[0]);
        Assert.StartsWith("SMOKE create PASS ", host.Lines[1]);
        Assert.StartsWith("SMOKE units PASS ", host.Lines[2]);
        Assert.StartsWith("SMOKE operations PASS ", host.Lines[3]);
        foreach (string step in (string[])["load", "edit", "save", "reload"])
        {
            Assert.IsTrue(host.Lines.Exists(line => line.StartsWith("SMOKE " + step + " PASS ", StringComparison.Ordinal)), step);
        }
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
