using System.Text.Json;
using PowerSharp.Flaky;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Flaky;

/// <summary>
/// Tests of the retry of failed tests (T36.12.01, FR-TST-460, FR-TST-463) against a fake <c>dotnet</c> that writes
/// the TRX files a test run would write.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RetryRunnerTests
{
    private const string Suite = "Retry.Tests";

    private delegate int Step(int call, string resultsDirectory, IReadOnlyList<string> arguments);

    private sealed class FakeDotnet
    {
        private readonly Step _step;

        public FakeDotnet(Step step)
        {
            _step = step;
        }

        public List<IReadOnlyList<string>> Calls { get; } = [];

        public int Invoke(IReadOnlyList<string> arguments)
        {
            int index = arguments.ToList().IndexOf("--results-directory");
            Assert.IsGreaterThanOrEqualTo(0, index, "every attempt gets its own results directory");
            Calls.Add(arguments);
            return _step(Calls.Count - 1, arguments[index + 1], arguments);
        }
    }

    private static RunOptions Options(TestTempDirectory temp, int maxRetry = FlakyCli.DefaultMaxRetry, params string[] dotnetArguments)
    {
        return new RunOptions(
            temp.GetPath("results"),
            temp.GetPath("results", "outcomes.json"),
            temp.GetPath("summary.md"),
            maxRetry,
            dotnetArguments.Length == 0 ? ["--project", "X.csproj"] : dotnetArguments,
            new OutcomeMetadata("run-1", "sha", OmitPassed: false));
    }

    private static (int Exit, string Output, string Error) Run(RunOptions options, FakeDotnet dotnet)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exit = RetryRunner.Run(options, dotnet.Invoke, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    private static JsonElement Outcomes(RunOptions options, out JsonDocument document)
    {
        document = JsonDocument.Parse(File.ReadAllText(options.OutFile));
        return document.RootElement;
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Run_AllTestsPass_RunsOnceAndRecordsThem()
    {
        using TestTempDirectory temp = new();
        RunOptions options = Options(temp);
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            TrxFiles.Write(dir, Suite, FakeTest.Pass("A"), FakeTest.Pass("B"));
            return 0;
        });

        (int exit, _, string error) = Run(options, dotnet);

        Assert.AreEqual(0, exit, error);
        Assert.HasCount(1, dotnet.Calls);
        CollectionAssert.AreEqual(new[] { "test", "--project", "X.csproj", "--results-directory", Path.Combine(options.Results, "attempt1") }, dotnet.Calls[0].ToArray());
        JsonElement root = Outcomes(options, out JsonDocument document);
        using (document)
        {
            Assert.AreEqual(2, root.GetProperty("summary").GetProperty("passed").GetInt32());
            Assert.AreEqual(1, root.GetProperty("run").GetProperty("attempts").GetInt32());
        }

        Assert.IsFalse(Directory.Exists(Path.Combine(options.Results, "attempt2")));
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Run_TestFailsThenPasses_RetriesOnlyThatTestAndPassesTheRunAsFlaky()
    {
        using TestTempDirectory temp = new();
        RunOptions options = Options(temp);
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            if (call == 0)
            {
                TrxFiles.Write(dir, Suite, FakeTest.Pass("Stable"), FakeTest.Fail("Wobbly"));
                return 2;
            }

            TrxFiles.Write(dir, Suite, FakeTest.Pass("Wobbly"));
            return 0;
        });

        (int exit, string output, string error) = Run(options, dotnet);

        Assert.AreEqual(0, exit, error);
        Assert.HasCount(2, dotnet.Calls);
        CollectionAssert.AreEqual(
            new[]
            {
                "test", "--project", "X.csproj", "-p:PowerSharpCoverage=false", "--results-directory", Path.Combine(options.Results, "attempt2"),
                "--", "--filter", "FullyQualifiedName=Tests.Sample.Wobbly", "--ignore-exit-code", "8",
            },
            dotnet.Calls[1].ToArray());
        StringAssert.Contains(output, "flaky: Retry.Tests Tests.Sample.Wobbly");
        JsonElement root = Outcomes(options, out JsonDocument document);
        using (document)
        {
            Assert.AreEqual(1, root.GetProperty("summary").GetProperty("flaky").GetInt32());
            Assert.AreEqual(0, root.GetProperty("summary").GetProperty("failed").GetInt32());
            Assert.AreEqual(2, root.GetProperty("run").GetProperty("attempts").GetInt32());
        }

        StringAssert.Contains(File.ReadAllText(options.Summary!), "Tests.Sample.Wobbly");
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Run_TestFailsTwice_FailsTheRun()
    {
        using TestTempDirectory temp = new();
        RunOptions options = Options(temp);
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            TrxFiles.Write(dir, Suite, FakeTest.Pass("Stable"), FakeTest.Fail("Broken", "still broken"));
            return 2;
        });

        (int exit, string output, _) = Run(options, dotnet);

        Assert.AreEqual(FlakyCli.TestsFailed, exit);
        StringAssert.Contains(output, "failed: Retry.Tests Tests.Sample.Broken");
        JsonElement root = Outcomes(options, out JsonDocument document);
        using (document)
        {
            Assert.AreEqual(1, root.GetProperty("summary").GetProperty("failed").GetInt32());
            Assert.AreEqual("still broken", root.GetProperty("tests")[0].GetProperty("message").GetString());
        }
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Run_RetryProducesNoResults_TheFailureIsNotHidden()
    {
        using TestTempDirectory temp = new();
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            if (call == 0)
            {
                TrxFiles.Write(dir, Suite, FakeTest.Fail("Broken"));
                return 2;
            }

            return 7;
        });

        (int exit, _, _) = Run(Options(temp), dotnet);

        Assert.AreEqual(FlakyCli.TestsFailed, exit);
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Run_HostCrashWithoutFailedTest_PassesTheExitCodeThrough()
    {
        using TestTempDirectory temp = new();
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            TrxFiles.Write(dir, Suite, FakeTest.Pass("A"));
            return 7;
        });

        (int exit, _, _) = Run(Options(temp), dotnet);

        Assert.AreEqual(7, exit, "a crash is not a flaky test");
        Assert.HasCount(1, dotnet.Calls);
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Run_RetryCrashesAfterEveryFailedTestPassed_PassesTheCrashExitCodeThrough()
    {
        using TestTempDirectory temp = new();
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            TrxFiles.Write(dir, Suite, call == 0 ? FakeTest.Fail("Wobbly") : FakeTest.Pass("Wobbly"));
            return call == 0 ? 2 : 7;
        });

        (int exit, _, _) = Run(Options(temp), dotnet);

        Assert.AreEqual(7, exit);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(0, 2)]
    [Requirement("FR-TST-463")]
    public void Run_NoResultsAtAll_FailsWithTheBuildExitCodeOrUsageError(int dotnetExit, int expected)
    {
        using TestTempDirectory temp = new();
        FakeDotnet dotnet = new((call, dir, args) => dotnetExit);

        (int exit, _, string error) = Run(Options(temp), dotnet);

        Assert.AreEqual(expected, exit);
        StringAssert.Contains(error, "produced no TRX results");
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Run_MoreFailedMethodsThanMaxRetry_AreNotRetried()
    {
        using TestTempDirectory temp = new();
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            TrxFiles.Write(dir, Suite, FakeTest.Fail("A"), FakeTest.Fail("B"), FakeTest.Fail("C"));
            return 2;
        });

        (int exit, string output, _) = Run(Options(temp, maxRetry: 2), dotnet);

        Assert.AreEqual(FlakyCli.TestsFailed, exit);
        Assert.HasCount(1, dotnet.Calls);
        StringAssert.Contains(output, "3 test methods failed, more than --max-retry 2; not retried.");
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Run_ResultsOfAnEarlierRun_AreClearedFirst()
    {
        using TestTempDirectory temp = new();
        RunOptions options = Options(temp);
        TrxFiles.Write(Path.Combine(options.Results, "attempt1"), "Stale.Tests", FakeTest.Fail("Old"));
        TrxFiles.Write(Path.Combine(options.Results, "attempt2"), "Stale.Tests", FakeTest.Fail("Old"));
        FakeDotnet dotnet = new((call, dir, args) =>
        {
            TrxFiles.Write(dir, Suite, FakeTest.Pass("A"));
            return 0;
        });

        (int exit, _, _) = Run(options, dotnet);

        Assert.AreEqual(0, exit);
        Assert.IsFalse(File.Exists(Path.Combine(options.Results, "attempt1", "Stale.Tests_net10.0_x64.trx")));
        Assert.IsFalse(Directory.Exists(Path.Combine(options.Results, "attempt2")));
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void TestArguments_UserSeparator_KeepsTheUsersApplicationArgumentsBeforeTheRetryFilter()
    {
        IReadOnlyList<string> withSeparator = RetryRunner.TestArguments(["--solution", "S.slnx", "--", "--report-trx"], "r", ["-p:X=1"], ["--filter", "F"]);
        IReadOnlyList<string> withoutSeparator = RetryRunner.TestArguments(["--solution", "S.slnx"], "r", [], ["--filter", "F"]);
        IReadOnlyList<string> firstAttempt = RetryRunner.TestArguments(["--solution", "S.slnx"], "r", [], []);

        Assert.AreEqual("test --solution S.slnx -p:X=1 --results-directory r -- --report-trx --filter F", string.Join(' ', withSeparator));
        Assert.AreEqual("test --solution S.slnx --results-directory r -- --filter F", string.Join(' ', withoutSeparator));
        Assert.AreEqual("test --solution S.slnx --results-directory r", string.Join(' ', firstAttempt));
    }
}
