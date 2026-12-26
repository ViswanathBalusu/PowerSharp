using System.Globalization;
using System.Text.Json;
using PowerSharp.Flaky;
using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>Tests of the quarantine of flaky tests with simulated run histories at the thresholds (T36.12.02, TR-TST-008, spec 36 section 6.8).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class QuarantineTests
{
    private const string Suite = "S.Tests";
    private const string Test = "Tests.Sample.Wobbly";
    private static readonly TestKey s_key = new(Suite, Test);
    private static readonly DateOnly s_today = new(2026, 12, 25);

    /// <summary>One letter for each run, the oldest first: P passed, F failed on both attempts, K flaky, S skipped.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    [DataRow("PPPPPPPPPPPPPPPPPPPP", false, DisplayName = "never flaky")]
    [DataRow("PPPPPPPPPPPPPPPPPPPK", false, DisplayName = "flaky once")]
    [DataRow("KPPPPPPPPPPPPPPPPPPK", true, DisplayName = "flaky in the first and the last of 20 runs")]
    [DataRow("KPPPPPPPPPPPPPPPPPPPK", false, DisplayName = "flaky twice, 21 runs apart")]
    [DataRow("KK", true, DisplayName = "flaky in the only two runs")]
    [DataRow("FFFFFFFFFFFFFFFFFFFF", false, DisplayName = "always broken is not flaky")]
    [DataRow("KFFFFFFFFFFFFFFFFFFF", false, DisplayName = "flaky once, then broken")]
    [DataRow("KSSSSSSSSSSSSSSSSSSSSSSSSK", true, DisplayName = "a skipped run is no run of the test")]
    [DataRow("KKPPPPPPPPPPPPPPPPPPP", false, DisplayName = "one of two flaky runs has left the window")]
    [DataRow("KKPPPPPPPPPPPPPPPPPP", true, DisplayName = "two flaky runs at the end of the window")]
    public void Rules_CountTheFlakyRunsOfTheLast20(string runs, bool quarantined)
    {
        // Once in a single night, and once with a night for each run, where the history goes through its file.
        QuarantineDecision atOnce = QuarantineRules.Apply([], new TestHistory(), Runs(runs), [], s_today);
        (QuarantineDecision nightly, _) = Nights(runs);

        foreach (QuarantineDecision decision in (QuarantineDecision[])[atOnce, nightly])
        {
            Assert.HasCount(quarantined ? 1 : 0, decision.Added);
            Assert.IsTrue(decision.Passes);
        }

        if (quarantined)
        {
            Assert.AreEqual(s_key, atOnce.Added[0].Key);
            Assert.AreEqual(s_today, atOnce.Added[0].Since);
            Assert.AreEqual("flaky in 2 of the last 20 runs", atOnce.Added[0].Reason);
            Assert.AreEqual(atOnce.Added[0].Key, atOnce.Proposal.Single().Key);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Rules_CountARunOnce()
    {
        TestHistory history = new();
        OutcomeFile run = Leg("7", TestOutcome.Flaky);

        _ = QuarantineRules.Apply([], history, [run], [], s_today);
        QuarantineDecision again = QuarantineRules.Apply([], history, [run], [], s_today);

        Assert.IsEmpty(again.Added);
        Assert.AreEqual("7", history.Runs.Single());
    }

    /// <summary>The systems of one run write one file each, all with the same run ID.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Rules_CountEverySystemOfARun()
    {
        QuarantineDecision decision = QuarantineRules.Apply([], new TestHistory(), [Leg("7", TestOutcome.Flaky), Leg("7", TestOutcome.Flaky)], [], s_today);

        Assert.HasCount(1, decision.Added);
    }

    /// <summary>Until the pull request is merged the same proposal is made each night, and the 14 days run from the first.</summary>
    [TestMethod]
    [Requirement("FR-TST-462")]
    public void Rules_KeepTheDayOfTheFirstProposal()
    {
        TestHistory history = new();
        _ = QuarantineRules.Apply([], history, Runs("KK"), [], s_today);

        QuarantineDecision later = QuarantineRules.Apply([], Reload(history), [Leg("next", TestOutcome.Passed)], [], s_today.AddDays(3));

        Assert.AreEqual(s_today, later.Added.Single().Since);
    }

    [TestMethod]
    [Requirement("FR-TST-462")]
    [DataRow(14, true)]
    [DataRow(15, false)]
    public void Rules_FailForAQuarantineOlderThan14Days(int age, bool passes)
    {
        QuarantineDecision decision = QuarantineRules.Apply([Entry(s_today.AddDays(-age))], new TestHistory(), [], [Leg("q", TestOutcome.Failed)], s_today);

        Assert.AreEqual(passes, decision.Passes);
        Assert.AreEqual(!passes, QuarantineReport.ToMarkdown(decision).Contains("**Too old:** `Tests.Sample.Wobbly` (S.Tests) is quarantined for 15 days", StringComparison.Ordinal));
        Assert.HasCount(1, decision.Proposal, "an old quarantine is not lifted, it is reported");
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    [DataRow("PPPPPPPPP", 9, false)]
    [DataRow("PPPPPPPPPP", 10, true)]
    [DataRow("PPPPPPPPPFPPPPPPPPP", 9, false)]
    [DataRow("PPPPPPPPPKPPPPPPPPPP", 10, true)]
    [DataRow("PPPPPSPPPPP", 10, true)]
    public void Rules_ProposeTheReleaseAfterTenPassesInARow(string nights, int passes, bool released)
    {
        TestHistory history = new();
        QuarantineDecision? decision = null;
        foreach (char night in nights)
        {
            decision = QuarantineRules.Apply([Entry(s_today)], history, [], [Leg("q", Outcome(night))], s_today);
            history = Reload(history);
        }

        Assert.AreEqual(passes, decision!.Quarantined.Single().Passes);
        Assert.HasCount(released ? 1 : 0, decision.Released);
        Assert.HasCount(released ? 0 : 1, decision.Proposal);
    }

    /// <summary>A night counts as passed only when the test passed on every system that ran it.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Rules_AFailureOnOneSystemBeginsTheCountAgain()
    {
        TestHistory history = new();
        history.Passes[s_key] = 9;

        QuarantineDecision decision = QuarantineRules.Apply([Entry(s_today)], history, [], [Leg("q", TestOutcome.Passed), Leg("q", TestOutcome.Failed), Leg("q", TestOutcome.Skipped)], s_today);

        Assert.AreEqual(0, decision.Quarantined.Single().Passes);
        Assert.AreEqual(TestOutcome.Failed, decision.Quarantined.Single().Tonight);
    }

    /// <summary>A quarantine must not hide a test: a night in which nobody ran it fails the report.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Rules_FailWhenAQuarantinedTestDidNotRun()
    {
        QuarantineDecision decision = QuarantineRules.Apply([Entry(s_today)], new TestHistory(), Runs("PP"), [], s_today);

        Assert.IsFalse(decision.Passes);
        Assert.Contains("**Did not run:** `Tests.Sample.Wobbly` (S.Tests)", QuarantineReport.ToMarkdown(decision));
    }

    [TestMethod]
    [Requirement("FR-TST-462")]
    public void Rules_ProposeToDropATestThatIsGone()
    {
        QuarantineDecision gone = QuarantineRules.Apply([Entry(s_today)], new TestHistory(), [], [Leg("q", TestOutcome.NotRun), Leg("q", TestOutcome.NotRun)], s_today);
        QuarantineDecision onOneSystem = QuarantineRules.Apply([Entry(s_today)], new TestHistory(), [], [Leg("q", TestOutcome.NotRun), Leg("q", TestOutcome.Passed)], s_today);

        Assert.IsEmpty(gone.Proposal);
        Assert.Contains("there is no such test any more", QuarantineReport.ToPullRequest(gone, null));
        Assert.HasCount(1, onOneSystem.Proposal);
    }

    /// <summary>What a test did before its quarantine does not count after its release, or it would go straight back.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Rules_StartAnewAfterTheRelease()
    {
        TestHistory history = new();
        _ = QuarantineRules.Apply([], history, Runs("KK"), [], s_today);
        _ = QuarantineRules.Apply([Entry(s_today)], history, [Leg("late", TestOutcome.Flaky)], [Leg("q", TestOutcome.Passed)], s_today);
        Assert.IsEmpty(history.Tests);

        QuarantineDecision released = QuarantineRules.Apply([], history, [Leg("new", TestOutcome.Flaky)], [], s_today);

        Assert.IsEmpty(released.Added);
        Assert.IsEmpty(history.Passes);
        Assert.AreEqual("K", history.Tests[s_key].Outcomes);
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Outcomes_OfTheRowsOfATest_CountAsOneRunOfTheMethod()
    {
        using TestTempDirectory temp = new();
        TrxFiles.Write(
            temp.GetPath("a1"),
            Suite,
            new FakeTest("Tests.Sample", "Wobbly", "Passed", DisplayName: "Wobbly (1)"),
            new FakeTest("Tests.Sample", "Wobbly", "Failed", "boom", "Wobbly (2)"),
            new FakeTest("Tests.Sample", "Wobbly", "Failed", "boom", "Wobbly (3)"));
        TrxFiles.Write(
            temp.GetPath("a2"),
            Suite,
            new FakeTest("Tests.Sample", "Wobbly", "Passed", DisplayName: "Wobbly (2)"),
            new FakeTest("Tests.Sample", "Wobbly", "Passed", DisplayName: "Wobbly (3)"));
        (int exit, _, string error) = Run(null, "record", "--attempt", temp.GetPath("a1"), "--attempt", temp.GetPath("a2"), "--run-id", "5", "--out", temp.GetPath("leg", "outcomes.json"));
        Assert.AreEqual(0, exit, error);

        OutcomeFile file = OutcomeFile.ReadAll(temp.GetPath("leg")).Single();

        Assert.AreEqual("5", file.RunId);
        Assert.AreEqual(new MethodOutcome(s_key, TestOutcome.Flaky), file.Methods.Single());
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Run_LeavesOutTheQuarantinedTests_AndNamesThem()
    {
        using TestTempDirectory temp = new();
        File.WriteAllText(temp.GetPath("quarantine.json"), QuarantineList.ToJson([Entry(s_today), new QuarantineEntry(new TestKey("T.Tests", "Tests.Other.Slow"), s_today, "r")]));
        IReadOnlyList<string> call = [];

        (int exit, string output, string error) = Run(
            arguments =>
            {
                call = arguments;
                TrxFiles.Write(temp.GetPath("results", "attempt1"), Suite, FakeTest.Pass("Stable"));
                return 0;
            },
            "run", "--results", temp.GetPath("results"), "--summary", temp.GetPath("flaky.md"), "--quarantine", temp.GetPath("quarantine.json"), "--", "--solution", "X.slnx");

        Assert.AreEqual(0, exit, error);
        CollectionAssert.AreEqual(
            new[] { "test", "--solution", "X.slnx", "--results-directory", temp.GetPath("results", "attempt1"), "--", "--filter", "FullyQualifiedName!=Tests.Sample.Wobbly&FullyQualifiedName!=Tests.Other.Slow" },
            call.ToArray());
        Assert.Contains("quarantined, not part of this run: S.Tests Tests.Sample.Wobbly\n", output);
        Assert.Contains("- `Tests.Other.Slow` (T.Tests), since 2026-12-25\n", File.ReadAllText(temp.GetPath("flaky.md")));
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Run_WithAnEmptyQuarantine_RunsEverything()
    {
        using TestTempDirectory temp = new();
        File.WriteAllText(temp.GetPath("quarantine.json"), QuarantineList.ToJson([]));
        IReadOnlyList<string> call = [];

        (int exit, _, string error) = Run(
            arguments =>
            {
                call = arguments;
                TrxFiles.Write(temp.GetPath("results", "attempt1"), Suite, FakeTest.Pass("Stable"));
                return 0;
            },
            "run", "--results", temp.GetPath("results"), "--quarantine", temp.GetPath("quarantine.json"), "--", "--solution", "X.slnx", "--", "--filter", "FullyQualifiedName~X");

        Assert.AreEqual(0, exit, error);
        Assert.DoesNotContain("!=", string.Join(' ', call));
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Run_WithAQuarantineAndAFilter_IsAnError()
    {
        using TestTempDirectory temp = new();
        File.WriteAllText(temp.GetPath("quarantine.json"), QuarantineList.ToJson([Entry(s_today)]));

        (int exit, _, string error) = Run(null, "run", "--quarantine", temp.GetPath("quarantine.json"), "--", "--", "--filter", "FullyQualifiedName~X");

        Assert.AreEqual(FlakyCli.UsageError, exit);
        Assert.Contains("--filter", error);
    }

    /// <summary>The job of the quarantined tests records whatever happens and does not fail for it.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void RunQuarantined_RecordsEveryEntry_AndDoesNotFail()
    {
        using TestTempDirectory temp = new();
        foreach (string suite in (string[])["tests/S.Tests", "tests/Crash.Tests", "tools/Tool.Tests", "tests/Empty.Tests"])
        {
            _ = Directory.CreateDirectory(temp.GetPath(suite));
            File.WriteAllText(temp.GetPath(suite, Path.GetFileName(suite) + ".csproj"), "<Project/>");
        }

        QuarantineEntry[] entries =
        [
            Entry(s_today),
            .. new[] { (Suite, "Tests.Sample.Renamed"), ("Crash.Tests", "Tests.C.Dies"), ("Tool.Tests", "Tests.Sample.Good"), ("Empty.Tests", "Tests.E.Gone"), ("NoSuch.Tests", "Tests.N.Gone") }
                .Select(static test => new QuarantineEntry(new TestKey(test.Item1, test.Item2), s_today, "r")),
        ];
        File.WriteAllText(temp.GetPath("quarantine.json"), QuarantineList.ToJson(entries));
        List<string> calls = [];

        (int exit, string output, string error) = Run(
            arguments =>
            {
                calls.Add(string.Join(' ', arguments));
                string folder = arguments[arguments.ToList().IndexOf("--results-directory") + 1];
                switch (Path.GetFileName(folder))
                {
                    case Suite:
                        TrxFiles.Write(folder, Suite, FakeTest.Fail("Wobbly"));
                        return 2;
                    case "Tool.Tests":
                        TrxFiles.Write(folder, "Tool.Tests", FakeTest.Pass("Good"));
                        return 0;
                    case "Empty.Tests":
                        return 8;
                    default:
                        return 134;
                }
            },
            "run-quarantined", "--quarantine", temp.GetPath("quarantine.json"), "--root", temp.Path, "--results", temp.GetPath("results"), "--summary", temp.GetPath("q.md"), "--run-id", "9", "--", "-c", "Release");

        Assert.AreEqual(0, exit, error);
        Assert.HasCount(4, calls);
        Assert.EndsWith("--filter FullyQualifiedName=Tests.Sample.Renamed|FullyQualifiedName=Tests.Sample.Wobbly", calls.Single(static call => call.Contains("S.Tests.csproj -c Release", StringComparison.Ordinal)));
        Assert.Contains("there is no project NoSuch.Tests", output);
        var found = OutcomeFile.ReadAll(temp.GetPath("results")).Single().Methods.ToDictionary(static method => method.Key.Test, static method => method.Outcome);
        Assert.HasCount(entries.Length, found);
        Assert.AreEqual(TestOutcome.Failed, found[Test]);
        Assert.AreEqual(TestOutcome.Failed, found["Tests.C.Dies"], "a run that broke off is a failure");
        Assert.AreEqual(TestOutcome.Failed, found["Tests.Sample.Renamed"], "a run with a failure may have ended early");
        Assert.AreEqual(TestOutcome.Passed, found["Tests.Sample.Good"]);
        Assert.AreEqual(TestOutcome.NotRun, found["Tests.E.Gone"]);
        Assert.AreEqual(TestOutcome.NotRun, found["Tests.N.Gone"]);
        Assert.Contains("### Failed (3)", File.ReadAllText(temp.GetPath("q.md")));
    }

    /// <summary>The whole night by its command line: files in, files out.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Quarantine_WritesTheProposalTheIssuesAndTheHistory()
    {
        using TestTempDirectory temp = new();
        QuarantineEntry old = new(new TestKey(Suite, "Tests.Sample.Old"), s_today.AddDays(-15), "flaky in 3 of the last 20 runs");
        File.WriteAllText(temp.GetPath("quarantine.json"), QuarantineList.ToJson([old]));
        for (int run = 1; run <= 2; run++)
        {
            TrxFiles.Write(temp.GetPath("a1"), Suite, FakeTest.Fail("Wobbly"), FakeTest.Pass("Stable"));
            TrxFiles.Write(temp.GetPath("a2"), Suite, FakeTest.Pass("Wobbly"));
            _ = Run(null, "record", "--attempt", temp.GetPath("a1"), "--attempt", temp.GetPath("a2"), "--run-id", run.ToString(CultureInfo.InvariantCulture), "--out", temp.GetPath("outcomes", "run" + run, "outcomes.json"));
        }

        TrxFiles.Write(temp.GetPath("q"), Suite, FakeTest.Pass("Old"));
        _ = Run(null, "record", "--attempt", temp.GetPath("q"), "--run-id", "2", "--out", temp.GetPath("quarantined", "outcomes.json"));

        (int exit, string output, string error) = Run(
            null, "quarantine", "--quarantine", temp.GetPath("quarantine.json"), "--history", temp.GetPath("none.json"), "--today", "2026-12-25", "--out", temp.GetPath("out"),
            "--outcomes", temp.GetPath("outcomes"), "--quarantined", temp.GetPath("quarantined"), "--run-url", "https://x/2");

        Assert.AreEqual(FlakyCli.TestsFailed, exit, error);
        Assert.Contains("**Too old:** `Tests.Sample.Old`", output);
        CollectionAssert.AreEqual(new[] { "Tests.Sample.Old", Test }, QuarantineList.Read(temp.GetPath("out", "quarantine.json")).Select(static entry => entry.Key.Test).ToArray());
        Assert.Contains("- `Tests.Sample.Wobbly` (S.Tests): flaky in 2 of the last 20 runs\n", File.ReadAllText(temp.GetPath("out", "pull-request.md")));
        using (var issues = JsonDocument.Parse(File.ReadAllText(temp.GetPath("out", "issues.json"))))
        {
            JsonElement issue = issues.RootElement.GetProperty("issues")[1];
            Assert.AreEqual("Flaky test: Tests.Sample.Wobbly", issue.GetProperty("title").GetString());
            string body = File.ReadAllText(temp.GetPath("out", issue.GetProperty("bodyFile").GetString()!));
            Assert.Contains("Fix it or remove it by 2027-01-08", body);
            Assert.Contains("Nightly run: https://x/2", body);
        }

        var history = TestHistory.Read(temp.GetPath("out", "history.json"));
        Assert.AreEqual("KK", history.Tests.Single().Value.Outcomes);
        Assert.AreEqual(1, history.Passes.Single().Value);
        Assert.AreEqual("1 2", string.Join(" ", history.Runs));
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    public void Quarantine_WithNothingToDo_ProposesNothing()
    {
        using TestTempDirectory temp = new();
        File.WriteAllText(temp.GetPath("quarantine.json"), QuarantineList.ToJson([]));

        (int exit, string output, string error) = Run(null, "quarantine", "--quarantine", temp.GetPath("quarantine.json"), "--history", temp.GetPath("none.json"), "--today", "2026-12-25", "--out", temp.GetPath("out"));

        Assert.AreEqual(0, exit, error);
        Assert.Contains("No test is quarantined.", output);
        Assert.AreEqual(string.Empty, File.ReadAllText(temp.GetPath("out", "pull-request.md")));
        Assert.AreEqual(File.ReadAllText(temp.GetPath("quarantine.json")), File.ReadAllText(temp.GetPath("out", "quarantine.json")));
    }

    [TestMethod]
    [Requirement("FR-TST-461")]
    [DataRow("""{"schema":"other/1","tests":[]}""")]
    [DataRow("""{"schema":"powersharp-quarantine/1","tests":[{"suite":"S","test":"T","since":"25.12.2026","reason":"r"}]}""")]
    [DataRow("""{"schema":"powersharp-quarantine/1","tests":[{"suite":"S","test":"T","since":"2026-12-25"}]}""")]
    [DataRow("""{"schema":"powersharp-quarantine/1","tests":[{"suite":"S","test":"T","since":"2026-12-25","reason":"r"},{"suite":"S","test":"T","since":"2026-12-25","reason":"r"}]}""")]
    [DataRow("[")]
    public void Commands_RejectADamagedQuarantineFile(string json)
    {
        using TestTempDirectory temp = new();
        File.WriteAllText(temp.GetPath("quarantine.json"), json);

        Assert.AreEqual(FlakyCli.UsageError, Run(null, "run", "--quarantine", temp.GetPath("quarantine.json")).Exit);
        Assert.AreEqual(FlakyCli.UsageError, Run(null, "run-quarantined", "--quarantine", temp.GetPath("quarantine.json")).Exit);
        Assert.AreEqual(FlakyCli.UsageError, Run(null, "quarantine", "--quarantine", temp.GetPath("quarantine.json"), "--history", "h", "--today", "2026-12-25", "--out", temp.GetPath("o")).Exit);
    }

    /// <summary>The file in the repository is in the form that the tool writes, so that a pull request of the workflow changes only its entries.</summary>
    [TestMethod]
    [Requirement("FR-TST-461")]
    public void TheFileOfTheRepository_IsAsTheToolWritesIt()
    {
        string file = Path.Combine(RepositoryRoot(), "tests", "quarantine.json");

        Assert.AreEqual(QuarantineList.ToJson(QuarantineList.Read(file)), File.ReadAllText(file).ReplaceLineEndings("\n"));
    }

    private static string RepositoryRoot()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder ?? throw new InvalidOperationException("The repository was not found.");
    }

    private static (int Exit, string Output, string Error) Run(Func<IReadOnlyList<string>, int>? dotnet, params string[] args)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exit = FlakyCli.Run(args, output, error, dotnet ?? (_ => throw new InvalidOperationException("dotnet must not run")));
        return (exit, output.ToString(), error.ToString());
    }

    private static QuarantineEntry Entry(DateOnly since)
    {
        return new QuarantineEntry(s_key, since, "flaky in 2 of the last 20 runs");
    }

    private static OutcomeFile Leg(string run, TestOutcome outcome)
    {
        return new OutcomeFile(run, [new MethodOutcome(s_key, outcome)]);
    }

    private static List<OutcomeFile> Runs(string letters)
    {
        return [.. letters.Select(static (letter, i) => Leg(i.ToString(CultureInfo.InvariantCulture), Outcome(letter)))];
    }

    private static (QuarantineDecision Last, TestHistory History) Nights(string letters)
    {
        TestHistory history = new();
        QuarantineDecision? decision = null;
        foreach (OutcomeFile run in Runs(letters))
        {
            decision = QuarantineRules.Apply([], history, [run], [], s_today);
            history = Reload(history);
        }

        return (decision!, history);
    }

    private static TestHistory Reload(TestHistory history)
    {
        using TestTempDirectory temp = new();
        File.WriteAllText(temp.GetPath("history.json"), history.ToJson());
        return TestHistory.Read(temp.GetPath("history.json"));
    }

    private static TestOutcome Outcome(char letter)
    {
        return letter switch
        {
            'P' => TestOutcome.Passed,
            'F' => TestOutcome.Failed,
            'K' => TestOutcome.Flaky,
            _ => TestOutcome.Skipped,
        };
    }
}
