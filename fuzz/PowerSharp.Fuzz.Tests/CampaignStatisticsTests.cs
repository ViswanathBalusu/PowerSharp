// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Fuzz.Campaign;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the link between a campaign and its statistics (T36.23.03, FR-TST-242, FR-TST-481): the numbers taken from a report, the
/// SARIF log the dashboard reads, and the command line. The history itself is tested in tests/PowerSharp.Tools.Tests/FuzzStatisticsTests.cs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CampaignStatisticsTests
{
    private static readonly DateTimeOffset s_started = new(2026, 12, 11, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_finished = new(2026, 12, 11, 6, 5, 0, TimeSpan.Zero);

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void ToRun_TakesTheTargetsThatRan_WithRoundedRatesAndTheSavedCorpusSize()
    {
        CampaignReport report = Report(
            Target("alpha", executions: 10_000, elapsed: TimeSpan.FromSeconds(3), corpusRestored: 4, corpusSaved: 9, findings: [], newFindings: 0),
            CampaignTargetReport.NotRun("beta", FuzzInputFormat.Text, 3, 0, 2, "no time left"),
            Target("gamma", executions: 100, elapsed: TimeSpan.FromMilliseconds(1500), corpusRestored: 0, corpusSaved: 1, findings: [Crash()], newFindings: 1));

        FuzzRunStatistics run = CampaignStatistics.ToRun(report);

        Assert.AreEqual(s_started, run.Started);
        Assert.AreEqual(s_finished, run.Finished);
        Assert.AreEqual(77L, run.Seed);
        Assert.AreEqual("engine", run.Engine);
        Assert.AreEqual("1.2", run.EngineVersion);
        Assert.IsFalse(run.Cancelled);
        CollectionAssert.AreEqual(new[] { "alpha", "gamma" }, run.Targets.Select(static target => target.Target).ToArray());
        Assert.AreEqual(new FuzzTargetSample("alpha", 3, 10_000, 3333.33, 7, 9, 0, 0, null), run.Targets[0]);
        Assert.AreEqual(new FuzzTargetSample("gamma", 1.5, 100, 66.67, 7, 1, 1, 1, null), run.Targets[1]);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Record_AddsTheRunToTheSavedHistory_NightAfterNight()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter { NewLine = "\n" };
        string root = temp.GetPath("corpus");
        CampaignReport night1 = Report(Target("alpha", 1000, TimeSpan.FromSeconds(10), 0, 5, [Crash()], 1));
        CampaignReport night2 = Report(s_finished.AddDays(1), Target("alpha", 2000, TimeSpan.FromSeconds(20), 5, 8, [], 0));

        RecordedStatistics first = CampaignStatistics.Record(root, night1, error)!;
        RecordedStatistics second = CampaignStatistics.Record(root, night2, error)!;

        Assert.AreEqual(string.Empty, error.ToString());
        Assert.AreEqual(0.0, first.Run.Targets[0].SecondsSinceLastFinding);
        Assert.AreEqual(86_400.0, second.Run.Targets[0].SecondsSinceLastFinding, "the second night ends one day after the finding of the first");
        var loaded = FuzzStatistics.Load(root);
        Assert.HasCount(2, loaded.Runs);
        Assert.AreEqual(30.0, loaded.CumulativeOf("alpha")!.FuzzSeconds);
        Assert.AreEqual(3000L, loaded.CumulativeOf("alpha")!.Executions);
        Assert.AreEqual(s_finished, loaded.CumulativeOf("alpha")!.LastFinding);
        Assert.AreEqual(second.Statistics.ToJson(), loaded.ToJson());
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Record_NoTargetRan_RecordsNothing()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter();
        CampaignReport report = Report(CampaignTargetReport.NotRun("beta", FuzzInputFormat.Text, 3, 0, 0, "cancelled before it started"));

        RecordedStatistics? recorded = CampaignStatistics.Record(temp.GetPath("corpus"), report, error);

        Assert.IsNull(recorded);
        Assert.IsFalse(File.Exists(temp.GetPath("corpus", FuzzStatistics.FileName)));
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Record_DamagedHistory_WarnsAndStartsAgain()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter { NewLine = "\n" };
        string root = temp.GetPath("corpus");
        _ = Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, FuzzStatistics.FileName), "garbage");

        RecordedStatistics? recorded = CampaignStatistics.Record(root, Report(Target("alpha", 1000, TimeSpan.FromSeconds(10), 0, 5, [], 0)), error);

        Assert.IsNotNull(recorded);
        StringAssert.Contains(error.ToString(), "could not be read", StringComparison.Ordinal);
        Assert.AreEqual("garbage", File.ReadAllText(Path.Combine(root, FuzzStatistics.DamagedFileName)));
        Assert.HasCount(1, FuzzStatistics.Load(root).Runs);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void Record_StatisticsFileThatCannotBeWritten_IsAWarning_NotAnError()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter { NewLine = "\n" };
        string root = temp.GetPath("corpus");

        // A folder where the file belongs: the history is read as missing, and moving the new file over the folder fails.
        _ = Directory.CreateDirectory(Path.Combine(root, FuzzStatistics.FileName));
        RecordedStatistics? recorded = CampaignStatistics.Record(root, Report(Target("alpha", 1000, TimeSpan.FromSeconds(10), 0, 5, [], 0)), error);

        Assert.IsNull(recorded);
        StringAssert.Contains(error.ToString(), "could not be saved", StringComparison.Ordinal);
    }

    // ----- the log for the dashboard -----

    [TestMethod]
    [Requirement("FR-TST-242")]
    [Requirement("FR-TST-481")]
    public void ToSarif_WritesOneRunPerTarget_WithTheStatisticsAsCounts()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter();
        CampaignReport report = Report(
            Target("alpha", executions: 10_000, elapsed: TimeSpan.FromSeconds(4), corpusRestored: 4, corpusSaved: 9, findings: [], newFindings: 0, restarts: 2),
            Target("gamma", executions: 100, elapsed: TimeSpan.FromSeconds(1), corpusRestored: 0, corpusSaved: 1, findings: [Crash(), Crash()], newFindings: 1),
            CampaignTargetReport.NotRun("zeta", FuzzInputFormat.Text, 3, 0, 2, "no time left"));
        RecordedStatistics recorded = CampaignStatistics.Record(temp.GetPath("corpus"), report, error)!;

        string json = CampaignStatistics.ToSarif(report, recorded);

        var log = SarifLog.Parse(json);
        Assert.AreEqual("2.1.0", log.Version);
        Assert.HasCount(2, log.Runs, "the target that did not run has no run");
        SarifRun alpha = log.Runs[0];
        Assert.AreEqual("powersharp-fuzz", alpha.Tool.Driver.Name);
        Assert.AreEqual("1.2", alpha.Tool.Driver.Version);
        CollectionAssert.AreEqual(
            HarnessRules.Fuzz.Select(static rule => rule.Id).ToArray(),
            alpha.Tool.Driver.Rules.Select(static rule => rule.Id).ToArray());
        Assert.HasCount(0, alpha.Results);
        SarifInvocation invocation = alpha.Invocations!.Single();
        Assert.IsTrue(invocation.ExecutionSuccessful);
        Assert.AreEqual("2026-12-11T02:00:00.000Z", invocation.StartTimeUtc);
        Assert.AreEqual("2026-12-11T06:05:00.000Z", invocation.EndTimeUtc);
        Assert.AreEqual("alpha", invocation.Properties!["subset"]!["name"]!.GetValue<string>());
        Assert.AreEqual("2026-12-11", invocation.Properties["subset"]!["version"]!.GetValue<string>());
        Assert.AreEqual("engine 1.2", invocation.Properties["toolVersions"]!["engine"]!.GetValue<string>());
        System.Text.Json.Nodes.JsonObject counts = invocation.Properties["counts"]!.AsObject();
        CollectionAssert.AreEqual(
            new[] { "behaviours", "corpusRestored", "corpusSize", "cumulativeFuzzSeconds", "executions", "executionsPerSecond", "findings", "fuzzSeconds", "newFindings", "workerRestarts" },
            counts.Select(static entry => entry.Key).ToArray());
        Assert.AreEqual(10_000, counts["executions"]!.GetValue<double>());
        Assert.AreEqual(2500, counts["executionsPerSecond"]!.GetValue<double>());
        Assert.AreEqual(9, counts["corpusSize"]!.GetValue<double>());
        Assert.AreEqual(4, counts["corpusRestored"]!.GetValue<double>());
        Assert.AreEqual(4, counts["fuzzSeconds"]!.GetValue<double>());
        Assert.AreEqual(4, counts["cumulativeFuzzSeconds"]!.GetValue<double>());
        Assert.AreEqual(2, counts["workerRestarts"]!.GetValue<double>());
        Assert.AreEqual(0, counts["findings"]!.GetValue<double>());

        SarifRun gamma = log.Runs[1];
        Assert.AreEqual("gamma", gamma.Invocations![0].Properties!["subset"]!["name"]!.GetValue<string>());
        Assert.HasCount(2, gamma.Results);
        Assert.IsTrue(gamma.Results.All(static result => result.RuleId == "PSH-FZ-001" && result.RuleIndex == 0 && result.Level == SarifLevel.Error));
        Assert.AreEqual(2, gamma.Invocations[0].Properties!["counts"]!["findings"]!.GetValue<double>());
        Assert.AreEqual(1, gamma.Invocations[0].Properties!["counts"]!["newFindings"]!.GetValue<double>());
        Assert.AreEqual(0, gamma.Invocations[0].Properties!["counts"]!["secondsSinceLastFinding"]!.GetValue<double>());
        Assert.IsTrue(json.EndsWith("}\n", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains('\r', StringComparison.Ordinal));
        Assert.AreEqual(json, CampaignStatistics.ToSarif(report, recorded));
    }

    [TestMethod]
    [Requirement("FR-TST-503")]
    public void ToSarif_NamesNoInputStackOrMessageOfAFinding()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter();
        Finding finding = Crash();
        CampaignReport report = Report(Target("planted-bug", 100, TimeSpan.FromSeconds(1), 0, 1, [finding], 1));
        RecordedStatistics recorded = CampaignStatistics.Record(temp.GetPath("corpus"), report, error)!;

        string json = CampaignStatistics.ToSarif(report, recorded);

        Assert.IsFalse(json.Contains(finding.Message, StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("planted bug", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("InvalidOperationException", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("locations", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("corpus://", StringComparison.Ordinal));
        string text = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(json));
        using var document = JsonDocument.Parse(text);
        Assert.AreEqual(
            "The target made a finding in the campaign; it is handled through the private reporting process.",
            document.RootElement.GetProperty("runs")[0].GetProperty("results")[0].GetProperty("message").GetProperty("text").GetString());
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void ToSarif_NothingRecorded_IsALogWithoutRuns()
    {
        CampaignReport report = Report(CampaignTargetReport.NotRun("beta", FuzzInputFormat.Text, 3, 0, 0, "no time left"));

        var log = SarifLog.Parse(CampaignStatistics.ToSarif(report, null));

        Assert.HasCount(0, log.Runs);
    }

    [TestMethod]
    [Requirement("FR-TST-242")]
    public void ToSarif_CancelledTarget_IsNotSuccessful_AndNeverHadAFindingHasNoTimeSince()
    {
        using var temp = new TestTempDirectory();
        using var error = new StringWriter();
        CampaignReport report = Report(Target("alpha", 100, TimeSpan.FromSeconds(1), 0, 1, [], 0, stop: CampaignStopReason.Cancelled));
        RecordedStatistics recorded = CampaignStatistics.Record(temp.GetPath("corpus"), report, error)!;

        SarifRun run = SarifLog.Parse(CampaignStatistics.ToSarif(report, recorded)).Runs.Single();

        Assert.IsFalse(run.Invocations![0].ExecutionSuccessful);
        Assert.IsNull(run.Invocations[0].Properties!["counts"]!["secondsSinceLastFinding"]);
    }

    [TestMethod]
    [Requirement("FR-TST-481")]
    public void Rules_AreThoseOfTheFuzzingHarnessOfTheTestUtilities()
    {
        Assert.HasCount(HarnessRules.Fuzz.Count, CampaignStatistics.Rules);
        for (int i = 0; i < HarnessRules.Fuzz.Count; i++)
        {
            HarnessRule expected = HarnessRules.Fuzz[i];
            Assert.AreEqual(expected.Id, CampaignStatistics.Rules[i].Id);
            Assert.AreEqual(expected.Name, CampaignStatistics.Rules[i].Name);
            Assert.AreEqual(expected.ShortDescription, CampaignStatistics.Rules[i].Description);
            Assert.AreEqual(expected.Requirement, CampaignStatistics.Rules[i].Requirement);
        }

        string harness = CampaignStatistics.HarnessName;
        Assert.AreEqual(HarnessRules.FuzzHarness, harness);
    }

    [TestMethod]
    [Requirement("FR-TST-481")]
    [DataRow(FindingKind.WorkerCrash, "PSH-FZ-001")]
    [DataRow(FindingKind.StackOverflow, "PSH-FZ-001")]
    [DataRow(FindingKind.DebugAssertion, "PSH-FZ-001")]
    [DataRow(FindingKind.UnexpectedException, "PSH-FZ-001")]
    [DataRow(FindingKind.DeterminismDifference, "PSH-FZ-001")]
    [DataRow(FindingKind.TimeBudgetExceeded, "PSH-FZ-002")]
    [DataRow(FindingKind.MemoryBudgetExceeded, "PSH-FZ-003")]
    public void RuleOf_MapsEachKindOfFindingToARuleOfTheTable(FindingKind kind, string expected)
    {
        Assert.AreEqual(expected, CampaignStatistics.RuleOf(kind));
        Assert.IsTrue(CampaignStatistics.Rules.Any(rule => rule.Id == expected));
    }

    // ----- the command line, with the real engine -----

    [TestMethod]
    [Requirement("FR-TST-242")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Command_KeepsTheStatisticsAcrossNights_AndWritesTheReports()
    {
        using var temp = new TestTempDirectory();
        TargetRegistry registry = new TargetRegistry().Register(new PlantedBugTarget()).Register(new RecordingTarget("recording", "seed"));

        (int exitCode, string output) = Invoke(registry, CommandArguments(temp, "1"));
        Assert.AreEqual(Program.FindingsFound, exitCode, output);
        (_, _) = Invoke(registry, CommandArguments(temp, "2"));

        var history = FuzzStatistics.Load(temp.GetPath("corpus"));
        Assert.HasCount(2, history.Runs);
        Assert.AreEqual(2, history.CumulativeOf("recording")!.Runs);
        Assert.AreEqual(2, history.CumulativeOf("planted-bug")!.Runs);
        Assert.IsTrue(history.CumulativeOf("recording")!.FuzzSeconds > 0);
        Assert.IsNotNull(history.CumulativeOf("planted-bug")!.LastFinding);
        Assert.IsNull(history.CumulativeOf("recording")!.LastFinding);
        Assert.AreEqual(history.ToJson(), File.ReadAllText(temp.GetPath("out", "history.json")));
        string markdown = File.ReadAllText(temp.GetPath("out", "campaign.md"));
        StringAssert.Contains(markdown, "### Fuzzing campaign", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "### Fuzzing statistics", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "Runs recorded: 2.", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "| recording |", StringComparison.Ordinal);
        var log = SarifLog.Parse(File.ReadAllText(temp.GetPath("out", "powersharp-fuzz.sarif")));
        CollectionAssert.AreEqual(new[] { "planted-bug", "recording" }, log.Runs.Select(static run => run.Invocations![0].Properties!["subset"]!["name"]!.GetValue<string>()).ToArray());
        Assert.AreEqual((int)log.Runs[0].Invocations![0].Properties!["counts"]!["findings"]!.GetValue<double>(), log.Runs[0].Results.Count, "one result per finding");
        Assert.HasCount(0, log.Runs[1].Results);
    }

    [TestMethod]
    public void Help_DescribesTheStatisticsOptions()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        _ = Program.Run(["help"], output, error, new TargetRegistry());

        StringAssert.Contains(output.ToString(), "--statistics <file>", StringComparison.Ordinal);
        StringAssert.Contains(output.ToString(), "--sarif <file>", StringComparison.Ordinal);
    }

    // ----- helpers -----

    private static (int ExitCode, string Output) Invoke(TargetRegistry registry, params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Program.Run(args, output, error, registry);
        return (exitCode, output + error.ToString());
    }

    private static Finding Crash()
    {
        return Finding.Create(
            "planted-bug",
            Engine.RunInput(new PlantedBugTarget(), "BUG"u8).Verdict.Primary!,
            "a long input around the BUG"u8,
            seed: 5,
            "engine",
            "1.2",
            s_started);
    }

    private static CampaignTargetReport Target(
        string name,
        long executions,
        TimeSpan elapsed,
        int corpusRestored,
        int corpusSaved,
        IReadOnlyList<Finding> findings,
        int newFindings,
        CampaignStopReason stop = CampaignStopReason.TimeLimit,
        int restarts = 0)
    {
        var result = new FuzzCampaignResult(name, "engine", "1.2", 77, executions, 7, [], findings, elapsed, stop, restarts);
        return new CampaignTargetReport(name, FuzzInputFormat.Text, 3, 0, TimeSpan.FromMinutes(1), result, corpusRestored, new CorpusSave(corpusSaved, 1, 0), newFindings, string.Empty);
    }

    private static CampaignReport Report(params CampaignTargetReport[] targets)
    {
        return Report(s_finished, targets);
    }

    private static CampaignReport Report(DateTimeOffset finished, params CampaignTargetReport[] targets)
    {
        return new CampaignReport("engine", "1.2", 77, TimeSpan.FromHours(4), finished - TimeSpan.FromHours(4) - TimeSpan.FromMinutes(5), finished, TimeSpan.FromHours(4) + TimeSpan.FromMinutes(5), false, targets);
    }

    private static string[] CommandArguments(TestTempDirectory temp, string seed)
    {
        return
        [
            "campaign", "--corpus", temp.GetPath("corpus"), "--findings", temp.GetPath("findings"), "--seconds", "3", "--seed", seed,
            "--markdown", temp.GetPath("out", "campaign.md"), "--statistics", temp.GetPath("out", "history.json"), "--sarif", temp.GetPath("out", "powersharp-fuzz.sarif"),
        ];
    }
}
