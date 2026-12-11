using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of the command line of <c>powersharp-reports trx-summary</c> (T36.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ReportsCliTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "Trx", .. parts]);
    }

    private static (int Exit, string Output, string Error) Run(params string[] args)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exit = ReportsCli.Run(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void TrxSummary_FixtureDirectory_WritesHtmlPagesAndMarkdown()
    {
        using TestTempDirectory temp = new();
        string html = temp.GetPath("html");
        string markdown = temp.GetPath("job", "summary.md");

        (int exit, string output, string error) = Run("trx-summary", "--input", Fixture("attempt1"), "--html", html, "--markdown", markdown, "--title", "PR tests");

        Assert.AreEqual(0, exit, error);
        Assert.IsTrue(File.Exists(Path.Combine(html, "index.html")));
        Assert.IsTrue(File.Exists(Path.Combine(html, "PowerSharp.Alpha.Tests.html")));
        Assert.IsTrue(File.Exists(Path.Combine(html, "PowerSharp.Beta.Tests.html")));
        StringAssert.StartsWith(File.ReadAllText(markdown), "## PR tests\n");
        StringAssert.Contains(output, "11 tests in 2 suites, 3 failed, 0 flaky");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void TrxSummary_RetryDirectory_TurnsRecoveredFailuresIntoFlakyTests()
    {
        using TestTempDirectory temp = new();

        (int exit, string output, string error) = Run("trx-summary", "--input", Fixture("attempt1"), "--retry", Fixture("attempt2"), "--markdown", temp.GetPath("s.md"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "2 failed, 1 flaky");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void TrxSummary_RetryPathThatDoesNotExist_MeansNothingWasRetried()
    {
        using TestTempDirectory temp = new();

        (int exit, string output, string error) = Run("trx-summary", "--input", Fixture("attempt1"), "--retry", temp.GetPath("attempt2"), "--markdown", temp.GetPath("s.md"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "3 failed, 0 flaky");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void TrxSummary_SameInputTwice_WritesTheSameMarkdown()
    {
        using TestTempDirectory temp = new();

        Run("trx-summary", "--input", Fixture("attempt1"), "--markdown", temp.GetPath("a.md"));
        Run("trx-summary", "--input", Fixture("attempt1"), "--markdown", temp.GetPath("b.md"));

        Assert.AreEqual(File.ReadAllText(temp.GetPath("a.md")), File.ReadAllText(temp.GetPath("b.md")));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void TrxSummary_UsageErrors_ExitWithTwo()
    {
        using TestTempDirectory temp = new();
        string empty = temp.GetPath("empty");
        Directory.CreateDirectory(empty);
        string broken = temp.WriteAllText("broken/B_net10.0_x64.trx", "<nope");

        Assert.AreEqual(2, Run().Exit, "no command");
        Assert.AreEqual(2, Run("nope").Exit, "unknown command");
        Assert.AreEqual(2, Run("trx-summary", "--html", temp.Path).Exit, "no input");
        Assert.AreEqual(2, Run("trx-summary", "--input", Fixture("attempt1")).Exit, "no output");
        Assert.AreEqual(2, Run("trx-summary", "--input", Fixture("attempt1"), "--html").Exit, "option without a value");
        Assert.AreEqual(2, Run("trx-summary", "--input", Fixture("attempt1"), "--html", temp.Path, "--slowest", "many").Exit, "bad number");
        Assert.AreEqual(2, Run("trx-summary", "--input", Fixture("attempt1"), "--html", temp.Path, "--bogus", "x").Exit, "unknown option");
        Assert.AreEqual(2, Run("trx-summary", "--input", empty, "--html", temp.Path).Exit, "no results in the input");
        Assert.AreEqual(2, Run("trx-summary", "--input", Path.GetDirectoryName(broken)!, "--html", temp.Path).Exit, "malformed TRX");
        Assert.AreEqual(2, Run("trx-summary", "--input", temp.GetPath("missing"), "--html", temp.Path).Exit, "missing path");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void Help_PrintsTheUsageAndSucceeds()
    {
        (int exit, string output, _) = Run("help");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "trx-summary");
    }
}
