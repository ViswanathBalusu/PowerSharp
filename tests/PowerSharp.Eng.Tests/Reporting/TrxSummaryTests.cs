// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Reporting;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Reports;
using TrxSummary = PowerSharp.Eng.Reporting.TrxSummary;

namespace PowerSharp.Eng.Tests.Reporting;

/// <summary>
/// T02.03.04: <c>powersharp-eng summarize-trx</c> reads the TRX files of a run (a fixture with passed, failed and skipped
/// tests, plus a retry attempt) through tools/reports and appends the Markdown summary, with the failed tests (class,
/// method, first line of the message), to <c>$GITHUB_STEP_SUMMARY</c>.
/// </summary>
[TestClass]
public sealed class TrxSummaryTests
{
    private const string Header = """
        <?xml version="1.0" encoding="utf-8"?>
        <TestRun id="00000000-0000-0000-0000-000000000001" name="fixture" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
          <Results>
        """;

    // A real TRX file of Microsoft.Testing.Extensions.TrxReport has this shape: UnitTestResult elements under Results, the
    // class and method of each test in TestDefinitions/UnitTest/TestMethod, and the failure in Output/ErrorInfo/Message.
    private const string SampleTrx = Header + """

            <UnitTestResult executionId="e1" testId="t1" testName="Sdk_IsPinned" duration="00:00:00.0300000" outcome="Passed" />
            <UnitTestResult executionId="e2" testId="t2" testName="Parse_Fails" duration="00:00:00.0100000" outcome="Failed">
              <Output>
                <ErrorInfo>
                  <Message>Assert.AreEqual failed. Expected:&lt;3&gt;. Actual:&lt;4&gt;.
        Second line of the message.</Message>
                  <StackTrace>   at Fixture.Tests.ParserTests.Parse_Fails()</StackTrace>
                </ErrorInfo>
              </Output>
            </UnitTestResult>
            <UnitTestResult executionId="e3" testId="t3" testName="Culture_Skipped" duration="00:00:00.0000000" outcome="NotExecuted" />
            <UnitTestResult executionId="e4" testId="t4" testName="Rows (a | b)" duration="00:00:00.0200000" outcome="Failed">
              <Output>
                <ErrorInfo>
                  <Message>Row failed with a | pipe and `ticks`</Message>
                </ErrorInfo>
              </Output>
            </UnitTestResult>
          </Results>
          <TestDefinitions>
            <UnitTest name="Sdk_IsPinned" id="t1"><TestMethod className="Fixture.Tests.GlobalJsonTests" name="Sdk_IsPinned" /></UnitTest>
            <UnitTest name="Parse_Fails" id="t2"><TestMethod className="Fixture.Tests.ParserTests" name="Parse_Fails" /></UnitTest>
            <UnitTest name="Culture_Skipped" id="t3"><TestMethod className="Fixture.Tests.ParserTests" name="Culture_Skipped" /></UnitTest>
            <UnitTest name="Rows (a | b)" id="t4"><TestMethod className="Fixture.Tests.RowTests" name="Rows" /></UnitTest>
          </TestDefinitions>
        </TestRun>
        """;

    private const string RetryTrx = Header + """

            <UnitTestResult executionId="e5" testId="t4" testName="Rows (a | b)" duration="00:00:00.0200000" outcome="Passed" />
          </Results>
          <TestDefinitions>
            <UnitTest name="Rows (a | b)" id="t4"><TestMethod className="Fixture.Tests.RowTests" name="Rows" /></UnitTest>
          </TestDefinitions>
        </TestRun>
        """;

    private static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new SummarizeTrxCommand().Run(arguments, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FailedTests_AreListedWithClassMethodAndTheFirstMessageLine()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        string summary = folder.Combine("summary.md");

        (int exitCode, string output, string error) = Run("--input", folder.Combine("results"), "--summary", summary, "--title", "Test results linux-x64");

        Assert.AreEqual(0, exitCode, error);
        string markdown = Normalize(File.ReadAllText(summary));
        StringAssert.Contains(markdown, "## Test results linux-x64", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "| Fixture.Tests | 4 | 1 | 2 | 0 | 1 |", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "### Failed tests (2)", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "| Fixture.Tests.ParserTests.Parse\\_Fails | Assert.AreEqual failed. Expected:&lt;3&gt;. Actual:&lt;4&gt;. |", StringComparison.Ordinal);
        Assert.IsFalse(markdown.Contains("Second line of the message", StringComparison.Ordinal), "only the first line of the message is shown");
        StringAssert.Contains(output, "summarize-trx: 4 tests, 2 failed, 0 flaky", StringComparison.Ordinal);
    }

    [TestMethod]
    public void MarkdownSpecialCharacters_InNamesAndMessages_AreEscaped()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        string summary = folder.Combine("summary.md");

        Run("--input", folder.Combine("results"), "--summary", summary);

        string markdown = Normalize(File.ReadAllText(summary));
        StringAssert.Contains(markdown, "Row failed with a \\| pipe and \\`ticks\\`", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ARetryThatPasses_MakesTheTestFlakyNotFailed()
    {
        using TempFolder folder = new();
        folder.Write("results/attempt1/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        folder.Write("results/attempt2/Fixture.Tests_net10.0_x64.trx", RetryTrx);
        string summary = folder.Combine("summary.md");

        (int exitCode, string output, _) = Run("--input", folder.Combine("results", "attempt1"), "--retry", folder.Combine("results", "attempt2"), "--summary", summary);

        Assert.AreEqual(0, exitCode);
        string markdown = Normalize(File.ReadAllText(summary));
        StringAssert.Contains(markdown, "### Failed tests (1)", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "### Flaky tests (passed on the retry) (1)", StringComparison.Ordinal);
        StringAssert.Contains(output, "1 failed, 1 flaky", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheSummaryIsAppended_NotOverwritten()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        string summary = folder.Write("summary.md", "### Earlier step\n\n");

        Run("--input", folder.Combine("results"), "--summary", summary, "--title", "First");
        Run("--input", folder.Combine("results"), "--summary", summary, "--title", "Second");

        string markdown = Normalize(File.ReadAllText(summary));
        Assert.IsTrue(markdown.StartsWith("### Earlier step\n\n## First", StringComparison.Ordinal), markdown);
        StringAssert.Contains(markdown, "## Second", StringComparison.Ordinal);
    }

    [TestMethod]
    public void WithoutASummaryFile_TheMarkdownGoesToStandardOutput()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        string? previous = Environment.GetEnvironmentVariable(SummarizeTrxCommand.SummaryVariable);
        try
        {
            Environment.SetEnvironmentVariable(SummarizeTrxCommand.SummaryVariable, null);

            (int exitCode, string output, _) = Run("--input", folder.Combine("results"));

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "### Failed tests (2)", StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SummarizeTrxCommand.SummaryVariable, previous);
        }
    }

    [TestMethod]
    public void TheSummaryFileOfTheEnvironment_IsUsedWhenNoFileIsGiven()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        string summary = folder.Combine("env-summary.md");
        string? previous = Environment.GetEnvironmentVariable(SummarizeTrxCommand.SummaryVariable);
        try
        {
            Environment.SetEnvironmentVariable(SummarizeTrxCommand.SummaryVariable, summary);

            (int exitCode, string output, _) = Run("--input", folder.Combine("results"));

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(File.ReadAllText(summary), "### Failed tests (2)", StringComparison.Ordinal);
            Assert.IsFalse(output.Contains("### Failed tests", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SummarizeTrxCommand.SummaryVariable, previous);
        }
    }

    [TestMethod]
    public void AllTestsPassed_SaysSoWithoutAFailureTable()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", RetryTrx);
        string summary = folder.Combine("summary.md");

        (int exitCode, _, _) = Run("--input", folder.Combine("results"), "--summary", summary);

        Assert.AreEqual(0, exitCode);
        string markdown = File.ReadAllText(summary);
        Assert.IsFalse(markdown.Contains("Failed tests", StringComparison.Ordinal));
        StringAssert.Contains(markdown, "| Fixture.Tests | 1 | 1 | 0 | 0 | 0 |", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Annotate_PrintsAnErrorForEachFailedTest_WithItsMessageAndPlace()
    {
        using TempFolder folder = new();
        folder.Write("results/attempt1/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        folder.Write("results/attempt2/Fixture.Tests_net10.0_x64.trx", RetryTrx);

        (int exitCode, string output, _) = Run(
            "--input", folder.Combine("results", "attempt1"), "--retry", folder.Combine("results", "attempt2"), "--summary", folder.Combine("summary.md"), "--title", "Test results win-x64", "--annotate");

        Assert.AreEqual(0, exitCode);
        string[] lines = [.. Normalize(output).Split('\n').Where(static line => line.StartsWith("::", StringComparison.Ordinal))];
        Assert.HasCount(3, lines);
        Assert.AreEqual(
            "::error title=Fixture.Tests%3A Fixture.Tests.ParserTests.Parse_Fails::Assert.AreEqual failed. Expected:<3>. Actual:<4>.%0ASecond line of the message.%0Aat Fixture.Tests.ParserTests.Parse_Fails()",
            lines[0]);
        Assert.AreEqual("::warning title=1 tests failed and passed on the retry::Fixture.Tests: Fixture.Tests.RowTests.Rows (a | b)", lines[1]);
        Assert.AreEqual("::notice title=Test results win-x64::Fixture.Tests: 4 tests, 1 failed, 1 flaky, 1 skipped, 0 s", lines[2]);
    }

    [TestMethod]
    public void Annotate_WithMoreFailuresThanGitHubKeeps_NamesTheRestInTheLastError()
    {
        static SuiteSummary Suite(string name, int failed)
        {
            return new SuiteSummary(name, [.. Enumerable.Range(0, failed).Select(index => new TestRecord(
                name, "C", "M", "M" + index.ToString("D2", CultureInfo.InvariantCulture), TestOutcome.Failed, [TestOutcome.Failed], TimeSpan.Zero, "100% wrong", null))]);
        }

        string[] lines = TestAnnotations.Render([Suite("A", 11), Suite("B", 1)], "t").Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.HasCount(TestAnnotations.MaxErrors + 1, lines);
        Assert.AreEqual("::error title=A%3A C.M00::100%25 wrong", lines[0]);
        Assert.AreEqual("::error title=B%3A C.M00::100%25 wrong", lines[1]);
        Assert.AreEqual("::error title=3 more failed tests::A: C.M08%0AA: C.M09%0AA: C.M10", lines[9]);
    }

    [TestMethod]
    public void NoResultsFolder_IsNotAnError_AndSaysSo()
    {
        using TempFolder folder = new();
        string summary = folder.Combine("summary.md");

        (int exitCode, string output, string error) = Run("--input", folder.Combine("missing"), "--summary", summary);

        Assert.AreEqual(0, exitCode, error);
        StringAssert.Contains(File.ReadAllText(summary), "No TRX test results were found", StringComparison.Ordinal);
        StringAssert.Contains(output, "summarize-trx: 0 tests, 0 failed, 0 flaky", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AMalformedTrxFile_ExitsWithTwoAndNamesTheFile()
    {
        using TempFolder folder = new();
        folder.Write("results/Broken_net10.0_x64.trx", "<TestRun><Results>");

        (int exitCode, _, string error) = Run("--input", folder.Combine("results"), "--summary", folder.Combine("summary.md"));

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "Broken_net10.0_x64.trx", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheHtmlPagesAreWrittenOnRequest()
    {
        using TempFolder folder = new();
        folder.Write("results/Fixture.Tests_net10.0_x64.trx", SampleTrx);
        string html = folder.Combine("html");

        (int exitCode, _, _) = Run("--input", folder.Combine("results"), "--summary", folder.Combine("summary.md"), "--html", html);

        Assert.AreEqual(0, exitCode);
        Assert.IsTrue(File.Exists(Path.Combine(html, "index.html")));
        Assert.IsTrue(File.Exists(Path.Combine(html, "Fixture.Tests.html")));
    }

    [TestMethod]
    [DataRow("--bogus")]
    [DataRow("--input")]
    public void UnknownOptionOrMissingValue_ExitsWithTwo(string argument)
    {
        (int exitCode, _, string error) = Run(argument);

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "powersharp-eng summarize-trx:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheDefaults_AreTheFoldersOfTheFlakyWrapper()
    {
        Assert.AreEqual("artifacts/test-results/attempt1", TrxSummary.DefaultInput);
        Assert.AreEqual("artifacts/test-results/attempt2", TrxSummary.DefaultRetry);
        Assert.AreEqual("summarize-trx: 3 tests, 1 failed, 0 flaky", TrxSummary.StatusLine(new TrxSummaryResult(3, 1, 0, string.Empty, string.Empty)));
    }
}
