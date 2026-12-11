using System.Text.Json;
using PowerSharp.Reports;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of <c>powersharp-reports dashboard</c> (T36.18.03, FR-TST-482, FR-TST-483).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DashboardCliTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "Dashboard", .. parts]);
    }

    private static (int Exit, string Output, string Error) Run(params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        int exit = ReportsCli.Run(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    private static string[] FixtureArguments(string outDirectory)
    {
        return
        [
            "dashboard",
            "--outcomes", Fixture("outcomes"),
            "--sarif", Fixture("sarif"),
            "--coverage-gate", Fixture("coverage", "gate.json"),
            "--manifest", Fixture("manifest"),
            "--run-id", "77",
            "--commit", "abc123",
            "--run-url", "https://example.test/runs/77",
            "--out", outDirectory,
        ];
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_FixtureNight_WritesThePageTheJsonTheSummaryAndTheIssues()
    {
        using TestTempDirectory temp = new();

        (int exit, string output, string error) = Run(FixtureArguments(temp.GetPath("out")));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "dashboard: 2 test legs, 3 harness runs, 3 regressions, flaky rate 7.143%");
        StringAssert.Contains(output, "dashboard: regression: Nightly regression: code coverage");
        StringAssert.Contains(output, "dashboard: regression: Nightly regression: failing tests in PowerSharp.Eng.Tests");
        foreach (string file in new[] { "index.html", "dashboard.json", "dashboard.md", "issues.json", Path.Combine("issues", "coverage.md"), Path.Combine("issues", "flaky-rate.md"), Path.Combine("issues", "tests_PowerSharp.Eng.Tests.md") })
        {
            Assert.IsTrue(File.Exists(temp.GetPath("out", file)), file);
        }

        using var issues = JsonDocument.Parse(File.ReadAllText(temp.GetPath("out", "issues.json")));
        Assert.AreEqual("powersharp-regression-issues/1", issues.RootElement.GetProperty("schema").GetString());
        Assert.AreEqual("nightly-regression", issues.RootElement.GetProperty("label").GetString());
        JsonElement first = issues.RootElement.GetProperty("issues")[0];
        Assert.AreEqual("coverage", first.GetProperty("key").GetString());
        Assert.AreEqual("Nightly regression: code coverage", first.GetProperty("title").GetString());
        Assert.AreEqual("issues/coverage.md", first.GetProperty("bodyFile").GetString());
        StringAssert.StartsWith(File.ReadAllText(temp.GetPath("out", "issues", "coverage.md")), "<!-- powersharp-regression: coverage -->\n");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_SeparateMarkdownPath_IsWrittenThere()
    {
        using TestTempDirectory temp = new();

        (int exit, _, string error) = Run([.. FixtureArguments(temp.GetPath("out")), "--markdown", temp.GetPath("summary", "night.md")]);

        Assert.AreEqual(0, exit, error);
        Assert.IsTrue(File.Exists(temp.GetPath("summary", "night.md")));
        Assert.IsFalse(File.Exists(temp.GetPath("out", "dashboard.md")));
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_PreviousNight_TurnsTheDropsIntoRegressions()
    {
        using TestTempDirectory temp = new();
        (int first, _, string firstError) = Run(FixtureArguments(temp.GetPath("night1")));
        Assert.AreEqual(0, first, firstError);
        string previous = File.ReadAllText(temp.GetPath("night1", "dashboard.json")).Replace("\"passRate\": 90", "\"passRate\": 95", StringComparison.Ordinal);
        temp.WriteAllText("previous.json", previous);

        (int exit, string output, string error) = Run([.. FixtureArguments(temp.GetPath("night2")), "--previous", temp.GetPath("previous.json")]);

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "dashboard: regression: Nightly regression: powersharp-roundtrip pass rate on m1-roundtrip");
        StringAssert.Contains(File.ReadAllText(temp.GetPath("night2", "issues", "tests_PowerSharp.Eng.Tests.md")), "still failing");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_PreviousFileMissing_IsSkipped()
    {
        using TestTempDirectory temp = new();

        (int exit, _, string error) = Run([.. FixtureArguments(temp.GetPath("out")), "--previous", temp.GetPath("none.json")]);

        Assert.AreEqual(0, exit, error);
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_SameInputsTwice_GiveByteIdenticalFiles()
    {
        using TestTempDirectory temp = new();

        Assert.AreEqual(0, Run(FixtureArguments(temp.GetPath("a"))).Exit);
        Assert.AreEqual(0, Run(FixtureArguments(temp.GetPath("b"))).Exit);

        foreach (string file in Directory.EnumerateFiles(temp.GetPath("a"), "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(temp.GetPath("a"), file);
            CollectionAssert.AreEqual(File.ReadAllBytes(file), File.ReadAllBytes(temp.GetPath("b", relative)), relative);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_NoRegression_LeavesNoStaleIssueFiles()
    {
        using TestTempDirectory temp = new();
        Assert.AreEqual(0, Run(FixtureArguments(temp.GetPath("out"))).Exit);
        Assert.IsTrue(Directory.Exists(temp.GetPath("out", "issues")));
        temp.WriteAllText(
            Path.Combine("quiet", "test-results-x", "outcomes.json"),
            """{"schema":"powersharp-test-outcomes/1","run":{"attempts":1},"summary":{"total":1,"passed":1,"failed":0,"flaky":0,"skipped":0},"tests":[{"suite":"S","test":"S.T.A","outcome":"passed","attempts":["passed"]}]}""");

        (int exit, string output, string error) = Run("dashboard", "--outcomes", temp.GetPath("quiet"), "--out", temp.GetPath("out"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "0 regressions");
        Assert.IsFalse(Directory.Exists(temp.GetPath("out", "issues")));
        using var issues = JsonDocument.Parse(File.ReadAllText(temp.GetPath("out", "issues.json")));
        Assert.AreEqual(0, issues.RootElement.GetProperty("issues").GetArrayLength());
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    [DataRow("--out")]
    [DataRow("--outcomes")]
    public void Dashboard_OptionWithoutValue_IsAUsageError(string option)
    {
        (int exit, _, string error) = Run("dashboard", option);

        Assert.AreEqual(2, exit);
        StringAssert.Contains(error, option + " needs a value");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_NoOutputDirectory_IsAUsageError()
    {
        (int exit, _, string error) = Run("dashboard", "--outcomes", Fixture("outcomes"));

        Assert.AreEqual(2, exit);
        StringAssert.Contains(error, "--out is required");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_NoInput_IsAUsageError()
    {
        using TestTempDirectory temp = new();

        (int exit, _, string error) = Run("dashboard", "--out", temp.GetPath("out"));

        Assert.AreEqual(2, exit);
        StringAssert.Contains(error, "at least one of --outcomes, --sarif and --coverage-gate");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_UnknownOptionOrMissingInput_IsAUsageError()
    {
        using TestTempDirectory temp = new();

        (int unknown, _, string unknownError) = Run("dashboard", "--bogus", "x");
        (int missing, _, string missingError) = Run("dashboard", "--sarif", temp.GetPath("none"), "--out", temp.GetPath("out"));
        (int count, _, string countError) = Run("dashboard", "--outcomes", Fixture("outcomes"), "--max-listed", "0", "--out", temp.GetPath("out"));

        Assert.AreEqual(2, unknown);
        StringAssert.Contains(unknownError, "unknown option '--bogus'");
        Assert.AreEqual(2, missing);
        StringAssert.Contains(missingError, "does not exist");
        Assert.AreEqual(2, count);
        StringAssert.Contains(countError, "--max-listed needs a number above zero");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Dashboard_MaxListed_LimitsTheListsButNotTheJson()
    {
        using TestTempDirectory temp = new();

        (int exit, _, string error) = Run([.. FixtureArguments(temp.GetPath("out")), "--max-listed", "1"]);

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(File.ReadAllText(temp.GetPath("out", "dashboard.md")), "| and 1 more | see dashboard.json | | |");
        StringAssert.Contains(File.ReadAllText(temp.GetPath("out", "dashboard.json")), "Lint_Repository_IsClean");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Help_ListsTheDashboardCommand()
    {
        (int exit, string output, _) = Run("help");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "dashboard     Aggregate the nightly results");
        StringAssert.Contains(output, "dashboard options:");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Markdown_FixtureNight_MatchesTheGoldenFile()
    {
        using TestTempDirectory temp = new();
        Assert.AreEqual(0, Run(FixtureArguments(temp.GetPath("out"))).Exit);

        Snapshot.Match(File.ReadAllText(temp.GetPath("out", "dashboard.md")), extension: ".md");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void Json_FixtureNight_MatchesTheGoldenFile()
    {
        using TestTempDirectory temp = new();
        Assert.AreEqual(0, Run(FixtureArguments(temp.GetPath("out"))).Exit);

        Snapshot.Match(File.ReadAllText(temp.GetPath("out", "dashboard.json")), extension: ".json");
    }

    [TestMethod]
    [Requirement("FR-TST-482")]
    public void IssueBody_FailingTests_MatchesTheGoldenFile()
    {
        using TestTempDirectory temp = new();
        Assert.AreEqual(0, Run(FixtureArguments(temp.GetPath("out"))).Exit);

        Snapshot.Match(File.ReadAllText(temp.GetPath("out", "issues", "tests_PowerSharp.Eng.Tests.md")), extension: ".md");
    }
}
