using System.Globalization;
using System.Text;

namespace PowerSharp.Reports;

/// <summary>The merged results of one suite (one test assembly).</summary>
/// <param name="Name">The suite name, for example <c>PowerSharp.Eng.Tests</c>.</param>
/// <param name="Tests">Its tests, ordered by class and name.</param>
internal sealed record SuiteSummary(string Name, IReadOnlyList<TestRecord> Tests)
{
    /// <summary>Gets the number of tests.</summary>
    public int Total => Tests.Count;

    /// <summary>Gets the number of passed tests.</summary>
    public int Passed => Count(TestOutcome.Passed);

    /// <summary>Gets the number of failed tests.</summary>
    public int Failed => Count(TestOutcome.Failed);

    /// <summary>Gets the number of flaky tests (failed, then passed on the retry).</summary>
    public int Flaky => Count(TestOutcome.Flaky);

    /// <summary>Gets the number of skipped tests.</summary>
    public int Skipped => Count(TestOutcome.Skipped);

    /// <summary>Gets the summed execution time of the tests.</summary>
    public TimeSpan Duration => TimeSpan.FromTicks(Tests.Sum(t => t.Duration.Ticks));

    /// <summary>Gets the failed tests.</summary>
    public IReadOnlyList<TestRecord> Failures => [.. Tests.Where(t => t.Outcome == TestOutcome.Failed)];

    /// <summary>Gets the flaky tests.</summary>
    public IReadOnlyList<TestRecord> FlakyTests => [.. Tests.Where(t => t.Outcome == TestOutcome.Flaky)];

    /// <summary>Returns the slowest executed tests, slowest first; equal times are ordered by name.</summary>
    /// <param name="count">How many tests.</param>
    /// <returns>The tests.</returns>
    public IReadOnlyList<TestRecord> Slowest(int count)
    {
        return TrxSummary.Slowest(Tests, count);
    }

    private int Count(TestOutcome outcome)
    {
        return Tests.Count(t => t.Outcome == outcome);
    }
}

/// <summary>Builds the HTML summary per suite and the Markdown job summary from TRX results (FR-TST-480).</summary>
internal static class TrxSummary
{
    /// <summary>Failures listed per suite in the Markdown job summary; GitHub limits a job summary to 1 MiB, the HTML summary lists all.</summary>
    public const int MaxMarkdownFailures = 50;

    private const int MaxMessageCharacters = 20_000;
    private const int MaxMarkdownMessageCharacters = 300;

    private const string Style = """
        body{font-family:system-ui,sans-serif;margin:2rem;color:#1b1f24}
        table{border-collapse:collapse;margin:1rem 0}
        th,td{border:1px solid #d0d7de;padding:.3rem .7rem;text-align:left;vertical-align:top}
        th{background:#f6f8fa}
        td.n{text-align:right;font-variant-numeric:tabular-nums}
        .failed{color:#b42318;font-weight:600}
        .flaky{color:#9a6700;font-weight:600}
        .passed{color:#1a7f37}
        pre{background:#f6f8fa;padding:.6rem;overflow-x:auto;white-space:pre-wrap}
        """;

    /// <summary>Groups merged tests by suite.</summary>
    /// <param name="tests">The merged tests.</param>
    /// <returns>One summary per suite, ordered by suite name (ordinal).</returns>
    public static IReadOnlyList<SuiteSummary> Build(IEnumerable<TestRecord> tests)
    {
        return [.. tests
            .GroupBy(t => t.Suite, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SuiteSummary(g.Key, [.. g.OrderBy(t => t.ClassName, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal)]))];
    }

    /// <summary>Returns the slowest executed tests, slowest first; equal times are ordered by suite and name.</summary>
    /// <param name="tests">The tests.</param>
    /// <param name="count">How many tests.</param>
    /// <returns>The tests.</returns>
    public static IReadOnlyList<TestRecord> Slowest(IEnumerable<TestRecord> tests, int count)
    {
        return [.. tests
            .Where(t => t.Outcome != TestOutcome.Skipped)
            .OrderByDescending(t => t.Duration)
            .ThenBy(t => t.Suite, StringComparer.Ordinal)
            .ThenBy(t => t.FullName, StringComparer.Ordinal)
            .Take(count)];
    }

    /// <summary>Gets the file name of the HTML page of a suite: the suite name with every character outside <c>A-Za-z0-9._-</c> replaced by an underscore, plus <c>.html</c>.</summary>
    /// <param name="suite">The suite name.</param>
    /// <returns>The file name.</returns>
    public static string SuiteFileName(string suite)
    {
        StringBuilder name = new(suite.Length + 5);
        foreach (char c in suite)
        {
            name.Append(c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' ? c : '_');
        }

        if (name.Length == 0 || name.ToString() is "." or "..")
        {
            name.Insert(0, '_');
        }

        name.Append(".html");
        return name.ToString();
    }

    /// <summary>Renders the page that lists all suites.</summary>
    /// <param name="suites">The suites.</param>
    /// <param name="title">The page title.</param>
    /// <returns>The HTML document.</returns>
    public static string RenderIndexHtml(IReadOnlyList<SuiteSummary> suites, string title)
    {
        StringBuilder html = new();
        AppendHead(html, title);
        html.Append("<h1>").Append(Html(title)).Append("</h1>\n");
        html.Append("<table>\n<tr><th>Suite</th><th>Total</th><th>Passed</th><th>Failed</th><th>Flaky</th><th>Skipped</th><th>Duration</th></tr>\n");
        foreach (SuiteSummary suite in suites)
        {
            html.Append("<tr><td><a href=\"").Append(Html(SuiteFileName(suite.Name))).Append("\">").Append(Html(suite.Name)).Append("</a></td>");
            AppendCounts(html, suite.Total, suite.Passed, suite.Failed, suite.Flaky, suite.Skipped, suite.Duration);
            html.Append("</tr>\n");
        }

        html.Append("<tr><th>All suites</th>");
        AppendCounts(
            html,
            suites.Sum(s => s.Total),
            suites.Sum(s => s.Passed),
            suites.Sum(s => s.Failed),
            suites.Sum(s => s.Flaky),
            suites.Sum(s => s.Skipped),
            TimeSpan.FromTicks(suites.Sum(s => s.Duration.Ticks)));
        html.Append("</tr>\n</table>\n</body>\n</html>\n");
        return html.ToString();
    }

    /// <summary>Renders the page of one suite: counts, failures with messages, flaky tests and the slowest tests.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="slowest">How many slowest tests to list.</param>
    /// <returns>The HTML document.</returns>
    public static string RenderSuiteHtml(SuiteSummary suite, int slowest)
    {
        StringBuilder html = new();
        AppendHead(html, suite.Name);
        html.Append("<p><a href=\"index.html\">All suites</a></p>\n");
        html.Append("<h1>").Append(Html(suite.Name)).Append("</h1>\n");
        html.Append("<table>\n<tr><th>Total</th><th>Passed</th><th>Failed</th><th>Flaky</th><th>Skipped</th><th>Duration</th></tr>\n<tr>");
        AppendCounts(html, suite.Total, suite.Passed, suite.Failed, suite.Flaky, suite.Skipped, suite.Duration);
        html.Append("</tr>\n</table>\n");

        IReadOnlyList<TestRecord> failures = suite.Failures;
        html.Append("<h2>Failures (").Append(failures.Count.ToString(CultureInfo.InvariantCulture)).Append(")</h2>\n");
        if (failures.Count == 0)
        {
            html.Append("<p>No failed tests.</p>\n");
        }

        foreach (TestRecord test in failures)
        {
            AppendDetail(html, test, "failed");
        }

        IReadOnlyList<TestRecord> flaky = suite.FlakyTests;
        if (flaky.Count > 0)
        {
            html.Append("<h2>Flaky tests (").Append(flaky.Count.ToString(CultureInfo.InvariantCulture)).Append(")</h2>\n");
            html.Append("<p>These tests failed and passed on the retry.</p>\n");
            foreach (TestRecord test in flaky)
            {
                AppendDetail(html, test, "flaky");
            }
        }

        html.Append("<h2>Slowest tests</h2>\n<table>\n<tr><th>Test</th><th>Outcome</th><th>Duration</th></tr>\n");
        foreach (TestRecord test in suite.Slowest(slowest))
        {
            html.Append("<tr><td>").Append(Html(test.FullName)).Append("</td><td class=\"").Append(OutcomeClass(test.Outcome)).Append("\">")
                .Append(OutcomeWord(test.Outcome)).Append("</td><td class=\"n\">").Append(FormatDuration(test.Duration)).Append("</td></tr>\n");
        }

        html.Append("</table>\n</body>\n</html>\n");
        return html.ToString();
    }

    /// <summary>Renders the Markdown job summary: counts per suite, the failed and flaky tests with the first line of their message, and the slowest tests.</summary>
    /// <param name="suites">The suites.</param>
    /// <param name="title">The heading.</param>
    /// <param name="slowest">How many slowest tests to list.</param>
    /// <returns>The Markdown text.</returns>
    public static string RenderMarkdown(IReadOnlyList<SuiteSummary> suites, string title, int slowest)
    {
        StringBuilder md = new();
        md.Append("## ").Append(Markdown(title)).Append("\n\n");
        md.Append("| Suite | Total | Passed | Failed | Flaky | Skipped | Duration |\n|---|---:|---:|---:|---:|---:|---:|\n");
        foreach (SuiteSummary suite in suites)
        {
            AppendCountRow(md, Markdown(suite.Name), suite.Total, suite.Passed, suite.Failed, suite.Flaky, suite.Skipped, suite.Duration);
        }

        AppendCountRow(
            md,
            "**All suites**",
            suites.Sum(s => s.Total),
            suites.Sum(s => s.Passed),
            suites.Sum(s => s.Failed),
            suites.Sum(s => s.Flaky),
            suites.Sum(s => s.Skipped),
            TimeSpan.FromTicks(suites.Sum(s => s.Duration.Ticks)));
        md.Append('\n');

        AppendMarkdownTests(md, "Failed tests", suites, s => s.Failures);
        AppendMarkdownTests(md, "Flaky tests (passed on the retry)", suites, s => s.FlakyTests);

        md.Append("### Slowest tests\n\n| Suite | Test | Duration |\n|---|---|---:|\n");
        foreach (TestRecord test in Slowest(suites.SelectMany(s => s.Tests), slowest))
        {
            md.Append("| ").Append(Markdown(test.Suite)).Append(" | ").Append(Markdown(test.FullName)).Append(" | ").Append(FormatDuration(test.Duration)).Append(" |\n");
        }

        return md.ToString();
    }

    /// <summary>Writes the HTML pages (<c>index.html</c> and one page per suite) of the given suites.</summary>
    /// <param name="suites">The suites.</param>
    /// <param name="directory">Output directory; created when missing.</param>
    /// <param name="title">The title of the index page.</param>
    /// <param name="slowest">How many slowest tests each page lists.</param>
    /// <returns>The paths of the files written, index first, then in suite order.</returns>
    public static IReadOnlyList<string> WriteHtml(IReadOnlyList<SuiteSummary> suites, string directory, string title, int slowest)
    {
        Directory.CreateDirectory(directory);
        List<string> written = [];
        string index = Path.Combine(directory, "index.html");
        WriteText(index, RenderIndexHtml(suites, title));
        written.Add(index);
        foreach (SuiteSummary suite in suites)
        {
            string page = Path.Combine(directory, SuiteFileName(suite.Name));
            WriteText(page, RenderSuiteHtml(suite, slowest));
            written.Add(page);
        }

        return written;
    }

    /// <summary>Writes a text file as UTF-8 without byte order mark and with <c>\n</c> line ends only.</summary>
    /// <param name="path">The file.</param>
    /// <param name="text">The text, with <c>\n</c> line ends.</param>
    public static void WriteText(string path, string text)
    {
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>Formats a duration as seconds with three decimals, culture-invariant.</summary>
    /// <param name="duration">The duration.</param>
    /// <returns>For example <c>1.234 s</c>.</returns>
    public static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " s";
    }

    /// <summary>Escapes text for HTML content and attribute values.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    public static string Html(string text)
    {
        StringBuilder escaped = new(text.Length + 16);
        foreach (char c in text)
        {
            switch (c)
            {
                case '&':
                    escaped.Append("&amp;");
                    break;
                case '<':
                    escaped.Append("&lt;");
                    break;
                case '>':
                    escaped.Append("&gt;");
                    break;
                case '"':
                    escaped.Append("&quot;");
                    break;
                case '\'':
                    escaped.Append("&#39;");
                    break;
                default:
                    escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    /// <summary>Escapes text for one line of a Markdown table cell: HTML and Markdown specials are escaped and line breaks become spaces.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    public static string Markdown(string text)
    {
        StringBuilder escaped = new(text.Length + 16);
        foreach (char c in text)
        {
            switch (c)
            {
                case '&':
                    escaped.Append("&amp;");
                    break;
                case '<':
                    escaped.Append("&lt;");
                    break;
                case '>':
                    escaped.Append("&gt;");
                    break;
                case '\\' or '`' or '*' or '_' or '[' or ']' or '|' or '#' or '~':
                    escaped.Append('\\').Append(c);
                    break;
                case '\r' or '\n' or '\t':
                    escaped.Append(' ');
                    break;
                default:
                    escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    private static void AppendHead(StringBuilder html, string title)
    {
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>").Append(Html(title)).Append("</title>\n<style>\n")
            .Append(Style).Append("\n</style>\n</head>\n<body>\n");
    }

    private static void AppendCounts(StringBuilder html, int total, int passed, int failed, int flaky, int skipped, TimeSpan duration)
    {
        html.Append("<td class=\"n\">").Append(total.ToString(CultureInfo.InvariantCulture)).Append("</td>")
            .Append("<td class=\"n passed\">").Append(passed.ToString(CultureInfo.InvariantCulture)).Append("</td>")
            .Append("<td class=\"n").Append(failed > 0 ? " failed" : string.Empty).Append("\">").Append(failed.ToString(CultureInfo.InvariantCulture)).Append("</td>")
            .Append("<td class=\"n").Append(flaky > 0 ? " flaky" : string.Empty).Append("\">").Append(flaky.ToString(CultureInfo.InvariantCulture)).Append("</td>")
            .Append("<td class=\"n\">").Append(skipped.ToString(CultureInfo.InvariantCulture)).Append("</td>")
            .Append("<td class=\"n\">").Append(FormatDuration(duration)).Append("</td>");
    }

    private static void AppendDetail(StringBuilder html, TestRecord test, string cssClass)
    {
        html.Append("<h3 class=\"").Append(cssClass).Append("\">").Append(Html(test.FullName)).Append("</h3>\n");
        if (test.Message is not null)
        {
            html.Append("<pre>").Append(Html(Truncate(test.Message))).Append("</pre>\n");
        }

        if (test.StackTrace is not null)
        {
            html.Append("<details><summary>Stack trace</summary><pre>").Append(Html(Truncate(test.StackTrace))).Append("</pre></details>\n");
        }
    }

    private static void AppendCountRow(StringBuilder md, string name, int total, int passed, int failed, int flaky, int skipped, TimeSpan duration)
    {
        md.Append("| ").Append(name)
            .Append(" | ").Append(total.ToString(CultureInfo.InvariantCulture))
            .Append(" | ").Append(passed.ToString(CultureInfo.InvariantCulture))
            .Append(" | ").Append(failed.ToString(CultureInfo.InvariantCulture))
            .Append(" | ").Append(flaky.ToString(CultureInfo.InvariantCulture))
            .Append(" | ").Append(skipped.ToString(CultureInfo.InvariantCulture))
            .Append(" | ").Append(FormatDuration(duration))
            .Append(" |\n");
    }

    private static void AppendMarkdownTests(StringBuilder md, string heading, IReadOnlyList<SuiteSummary> suites, Func<SuiteSummary, IReadOnlyList<TestRecord>> select)
    {
        int total = suites.Sum(s => select(s).Count);
        if (total == 0)
        {
            return;
        }

        md.Append("### ").Append(heading).Append(" (").Append(total.ToString(CultureInfo.InvariantCulture)).Append(")\n\n");
        foreach (SuiteSummary suite in suites)
        {
            IReadOnlyList<TestRecord> tests = select(suite);
            if (tests.Count == 0)
            {
                continue;
            }

            md.Append("**").Append(Markdown(suite.Name)).Append("**\n\n| Test | Message |\n|---|---|\n");
            foreach (TestRecord test in tests.Take(MaxMarkdownFailures))
            {
                md.Append("| ").Append(Markdown(test.FullName)).Append(" | ").Append(Markdown(FirstLine(test.Message))).Append(" |\n");
            }

            if (tests.Count > MaxMarkdownFailures)
            {
                md.Append("| and ").Append((tests.Count - MaxMarkdownFailures).ToString(CultureInfo.InvariantCulture)).Append(" more | see the HTML summary |\n");
            }

            md.Append('\n');
        }
    }

    private static string FirstLine(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return string.Empty;
        }

        string trimmed = message.TrimStart();
        int end = trimmed.IndexOf('\n', StringComparison.Ordinal);
        string line = (end < 0 ? trimmed : trimmed[..end]).TrimEnd();
        return line.Length > MaxMarkdownMessageCharacters ? line[..MaxMarkdownMessageCharacters] + "..." : line;
    }

    private static string Truncate(string text)
    {
        return text.Length > MaxMessageCharacters ? text[..MaxMessageCharacters] + "\n... (truncated)" : text;
    }

    private static string OutcomeWord(TestOutcome outcome)
    {
        return outcome switch
        {
            TestOutcome.Passed => "Passed",
            TestOutcome.Failed => "Failed",
            TestOutcome.Flaky => "Flaky",
            _ => "Skipped",
        };
    }

    private static string OutcomeClass(TestOutcome outcome)
    {
        return outcome switch
        {
            TestOutcome.Passed => "passed",
            TestOutcome.Failed => "failed",
            TestOutcome.Flaky => "flaky",
            _ => "skipped",
        };
    }
}
