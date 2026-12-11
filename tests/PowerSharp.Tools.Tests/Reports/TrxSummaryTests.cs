using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of the HTML and Markdown summaries of TRX results (T36.18.01, FR-TST-480).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TrxSummaryTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "Trx", .. parts]);
    }

    private static IReadOnlyList<SuiteSummary> SummariesOfFixtures(bool withRetry)
    {
        List<IReadOnlyList<TrxResult>> attempts = [TrxReader.ReadAll([Fixture("attempt1")])];
        if (withRetry)
        {
            attempts.Add(TrxReader.ReadAll([Fixture("attempt2")]));
        }

        return TrxSummary.Build(AttemptMerger.Merge(attempts));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void Build_Fixtures_CountsPerSuite()
    {
        IReadOnlyList<SuiteSummary> suites = SummariesOfFixtures(withRetry: false);

        Assert.HasCount(2, suites);
        Assert.AreEqual("PowerSharp.Alpha.Tests", suites[0].Name);
        Assert.AreEqual(9, suites[0].Total);
        Assert.AreEqual(5, suites[0].Passed);
        Assert.AreEqual(3, suites[0].Failed);
        Assert.AreEqual(0, suites[0].Flaky);
        Assert.AreEqual(1, suites[0].Skipped);
        Assert.AreEqual("PowerSharp.Beta.Tests", suites[1].Name);
        Assert.AreEqual(2, suites[1].Passed);
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void Build_WithRetryAttempt_ShowsTheRecoveredTestAsFlakyNotFailed()
    {
        IReadOnlyList<SuiteSummary> suites = SummariesOfFixtures(withRetry: true);

        SuiteSummary alpha = suites[0];
        Assert.AreEqual(1, alpha.Flaky);
        Assert.AreEqual(2, alpha.Failed, "AlwaysFails fails twice and the data row that the retry did not run stays failed");
        Assert.AreEqual("Flaky_Timing", alpha.FlakyTests.Single().Name);
        Assert.AreEqual("AlwaysFails|Writes_Rows (3,\"a<b\")", string.Join('|', alpha.Failures.Select(t => t.Name).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void RenderSuiteHtml_ListsCountsFailuresWithMessagesAndSlowestTests()
    {
        SuiteSummary alpha = SummariesOfFixtures(withRetry: false)[0];

        string html = TrxSummary.RenderSuiteHtml(alpha, slowest: 3);

        StringAssert.Contains(html, "<h1>PowerSharp.Alpha.Tests</h1>");
        StringAssert.Contains(html, "<td class=\"n\">9</td>");
        StringAssert.Contains(html, "Failures (3)");
        StringAssert.Contains(html, "PowerSharp.Alpha.Tests.Parsing.ReaderTests.AlwaysFails");
        StringAssert.Contains(html, "Second line of the message.");
        StringAssert.Contains(html, "ReaderTests.cs:line 42");

        int slowTable = html.IndexOf("<h2>Slowest tests</h2>", StringComparison.Ordinal);
        string slow = html[slowTable..];
        StringAssert.Contains(slow, "12.500 s");
        Assert.IsLessThan(slow.IndexOf("Flaky_Timing", StringComparison.Ordinal), slow.IndexOf("Parses_Slowly", StringComparison.Ordinal), "slowest first");
        Assert.AreEqual(3, slow.Split("<tr><td>", StringSplitOptions.None).Length - 1, "only the three slowest are listed");
        Assert.IsFalse(slow.Contains("Skipped_Test", StringComparison.Ordinal), "skipped tests have no duration");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void RenderSuiteHtml_MessagesAndNamesAreHtmlEscaped()
    {
        SuiteSummary alpha = SummariesOfFixtures(withRetry: false)[0];

        string html = TrxSummary.RenderSuiteHtml(alpha, slowest: 5);

        Assert.IsFalse(html.Contains("<script>", StringComparison.Ordinal), "no raw markup from a message");
        StringAssert.Contains(html, "&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; to be &#39;safe&#39;.");
        StringAssert.Contains(html, "Writes_Rows (3,&quot;a&lt;b&quot;)");
        StringAssert.Contains(html, "(a &amp; b | c)");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void RenderIndexHtml_LinksEverySuiteAndShowsTheTotals()
    {
        IReadOnlyList<SuiteSummary> suites = SummariesOfFixtures(withRetry: false);

        string html = TrxSummary.RenderIndexHtml(suites, "PR tests");

        StringAssert.Contains(html, "<title>PR tests</title>");
        StringAssert.Contains(html, "<a href=\"PowerSharp.Alpha.Tests.html\">PowerSharp.Alpha.Tests</a>");
        StringAssert.Contains(html, "<a href=\"PowerSharp.Beta.Tests.html\">PowerSharp.Beta.Tests</a>");
        StringAssert.Contains(html, "<th>All suites</th><td class=\"n\">11</td>");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void RenderMarkdown_ListsFailuresWithTheFirstMessageLineAndEscapesTableSyntax()
    {
        IReadOnlyList<SuiteSummary> suites = SummariesOfFixtures(withRetry: true);

        string md = TrxSummary.RenderMarkdown(suites, "Test results", slowest: 2);

        StringAssert.StartsWith(md, "## Test results\n\n| Suite | Total | Passed | Failed | Flaky | Skipped | Duration |");
        StringAssert.Contains(md, "| **All suites** | 11 | 7 | 2 | 1 | 1 |");
        StringAssert.Contains(md, "### Failed tests (2)");
        StringAssert.Contains(md, "| PowerSharp.Alpha.Tests.Parsing.ReaderTests.AlwaysFails | Assert.Fail failed. Expected &lt;script&gt;alert(\"x\")&lt;/script&gt; to be 'safe'. |");
        Assert.IsFalse(md.Contains("Second line of the message.", StringComparison.Ordinal), "only the first line goes into the job summary");
        StringAssert.Contains(md, "### Flaky tests (passed on the retry) (1)");
        StringAssert.Contains(md, "Flaky\\_Timing");
        StringAssert.Contains(md, "(a &amp; b \\| c)");
        StringAssert.Contains(md, "### Slowest tests");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void RenderMarkdown_ManyFailures_ListsTheFirstFiftyAndPointsToTheHtml()
    {
        FakeTest[] tests = [.. Enumerable.Range(0, 60).Select(i => FakeTest.Fail("T" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)))];
        using TestTempDirectory temp = new();
        TrxFiles.Write(temp.Path, "Many.Tests", tests);
        IReadOnlyList<SuiteSummary> suites = TrxSummary.Build(AttemptMerger.Merge([TrxReader.ReadAll([temp.Path])]));

        string md = TrxSummary.RenderMarkdown(suites, "Test results", slowest: 1);

        StringAssert.Contains(md, "Tests.Sample.T49 ");
        Assert.IsFalse(md.Contains("Tests.Sample.T50 ", StringComparison.Ordinal));
        StringAssert.Contains(md, "| and 10 more | see the HTML summary |");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void Output_IsIndependentOfTheOrderOfTheInputAndOfTheRun()
    {
        TrxResult[] results = [.. TrxReader.ReadAll([Fixture("attempt1")])];
        TrxResult[] reversed = [.. results.Reverse()];

        IReadOnlyList<SuiteSummary> first = TrxSummary.Build(AttemptMerger.Merge([results]));
        IReadOnlyList<SuiteSummary> second = TrxSummary.Build(AttemptMerger.Merge([reversed]));

        Assert.AreEqual(TrxSummary.RenderMarkdown(first, "t", 5), TrxSummary.RenderMarkdown(second, "t", 5));
        Assert.AreEqual(TrxSummary.RenderIndexHtml(first, "t"), TrxSummary.RenderIndexHtml(second, "t"));
        for (int i = 0; i < first.Count; i++)
        {
            Assert.AreEqual(TrxSummary.RenderSuiteHtml(first[i], 5), TrxSummary.RenderSuiteHtml(second[i], 5));
        }
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void WriteHtml_TwiceIntoTwoDirectories_WritesIdenticalBytesWithoutByteOrderMark()
    {
        using TestTempDirectory temp = new();
        IReadOnlyList<SuiteSummary> suites = SummariesOfFixtures(withRetry: true);

        IReadOnlyList<string> one = TrxSummary.WriteHtml(suites, temp.GetPath("one"), "Test results", 10);
        IReadOnlyList<string> two = TrxSummary.WriteHtml(suites, temp.GetPath("two"), "Test results", 10);

        Assert.HasCount(3, one);
        Assert.AreEqual("index.html", Path.GetFileName(one[0]));
        for (int i = 0; i < one.Count; i++)
        {
            byte[] bytes = File.ReadAllBytes(one[i]);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(two[i]), Path.GetFileName(one[i]));
            Assert.AreNotEqual((byte)0xEF, bytes[0], "no byte order mark");
            Assert.IsFalse(bytes.Contains((byte)'\r'), "line ends are \\n");
        }
    }

    [TestMethod]
    [DataRow("PowerSharp.Eng.Tests", "PowerSharp.Eng.Tests.html")]
    [DataRow("a/b c", "a_b_c.html")]
    [DataRow("..", "_...html")]
    [DataRow("", "_.html")]
    [DataRow("<x>&", "_x__.html")]
    [Requirement("FR-TST-480")]
    public void SuiteFileName_KeepsOnlySafeCharacters(string suite, string expected)
    {
        Assert.AreEqual(expected, TrxSummary.SuiteFileName(suite));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void Html_EscapesTheFiveCharactersAndKeepsUnicode()
    {
        Assert.AreEqual("&lt;a href=&quot;x&quot;&gt;&amp;&#39;é&lt;/a&gt;", TrxSummary.Html("<a href=\"x\">&'é</a>"));
    }
}
