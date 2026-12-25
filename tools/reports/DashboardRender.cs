using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PowerSharp.Reports;

/// <summary>The JSON form of the dashboard, which the next night reads back as the previous night.</summary>
internal static class DashboardJson
{
    /// <summary>The value of the <c>schema</c> property.</summary>
    public const string Schema = "powersharp-nightly-dashboard/1";

    /// <summary>Renders the dashboard as indented JSON with <c>\n</c> line ends and a final line end. There are no timestamps: the same inputs give the same bytes.</summary>
    /// <param name="dashboard">The dashboard.</param>
    /// <returns>The JSON text.</returns>
    public static string Render(Dashboard dashboard)
    {
        using MemoryStream stream = new();
        JsonWriterOptions options = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (Utf8JsonWriter json = new(stream, options))
        {
            json.WriteStartObject();
            json.WriteString("schema", Schema);
            json.WriteString("title", dashboard.Options.Title);
            json.WriteStartObject("run");
            WriteOptional(json, "id", dashboard.Options.RunId);
            WriteOptional(json, "commit", dashboard.Options.Commit);
            WriteOptional(json, "url", dashboard.Options.RunUrl);
            json.WriteEndObject();

            WriteTests(json, dashboard);
            WriteHarnesses(json, dashboard);
            WriteCoverage(json, dashboard.Coverage);

            json.WriteStartArray("regressions");
            foreach (Regression regression in dashboard.Regressions)
            {
                json.WriteStartObject();
                json.WriteString("key", regression.Key);
                json.WriteString("title", regression.Title);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteNumber("privateFindings", dashboard.FuzzFindings);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteTests(Utf8JsonWriter json, Dashboard dashboard)
    {
        json.WriteStartObject("tests");
        json.WriteNumber("executions", dashboard.Executions);
        json.WriteNumber("flakyTests", dashboard.FlakyTests);
        json.WriteNumber("flakyRate", Math.Round(dashboard.FlakyRate, 8, MidpointRounding.AwayFromZero));

        json.WriteStartArray("legs");
        foreach (TestLeg leg in dashboard.Tests.Legs)
        {
            json.WriteStartObject();
            json.WriteString("leg", leg.Leg);
            WriteOptional(json, "runId", leg.RunId);
            WriteOptional(json, "commit", leg.Commit);
            json.WriteNumber("attempts", leg.Attempts);
            json.WriteNumber("total", leg.Total);
            json.WriteNumber("passed", leg.Passed);
            json.WriteNumber("failed", leg.Failed);
            json.WriteNumber("flaky", leg.Flaky);
            json.WriteNumber("skipped", leg.Skipped);
            json.WriteNumber("executions", leg.Executions);
            json.WriteBoolean("passedOmitted", leg.PassedOmitted);
            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("suites");
        foreach (SuiteRow suite in dashboard.Tests.Suites)
        {
            json.WriteStartObject();
            json.WriteString("leg", suite.Leg);
            json.WriteString("suite", suite.Suite);
            json.WriteNumber("total", suite.Total);
            json.WriteNumber("passed", suite.Passed);
            json.WriteNumber("failed", suite.Failed);
            json.WriteNumber("flaky", suite.Flaky);
            json.WriteNumber("skipped", suite.Skipped);
            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("problems");
        foreach (TestProblem problem in dashboard.Tests.Problems)
        {
            json.WriteStartObject();
            json.WriteString("leg", problem.Leg);
            json.WriteString("suite", problem.Suite);
            json.WriteString("test", problem.Test);
            json.WriteString("outcome", problem.Outcome);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteHarnesses(Utf8JsonWriter json, Dashboard dashboard)
    {
        json.WriteStartArray("harnesses");
        foreach (HarnessRun run in dashboard.Harnesses)
        {
            json.WriteStartObject();
            json.WriteString("harness", run.Harness);
            json.WriteString("subset", run.Subset);
            WriteOptional(json, "subsetVersion", run.SubsetVersion);
            json.WriteString("kind", run.Kind.ToString().ToLowerInvariant());
            json.WriteBoolean("executionSuccessful", run.ExecutionSuccessful);
            json.WriteStartObject("counts");
            foreach (KeyValuePair<string, double> count in run.Counts)
            {
                json.WriteNumber(count.Key, count.Value);
            }

            json.WriteEndObject();
            json.WriteNumber("errors", run.Errors);
            json.WriteNumber("warnings", run.Warnings);
            json.WriteNumber("notes", run.Notes);
            json.WriteNumber("failingFiles", run.FailingFiles);
            if (run.PassRate is { } rate)
            {
                json.WriteNumber("passRate", rate);
            }

            json.WriteStartArray("rules");
            foreach (RuleCount rule in run.Rules)
            {
                json.WriteStartObject();
                json.WriteString("ruleId", rule.RuleId);
                json.WriteString("ruleName", rule.RuleName);
                json.WriteNumber("count", rule.Count);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("metrics");
            foreach (MetricDistribution metric in run.Metrics)
            {
                json.WriteStartObject();
                json.WriteString("name", metric.Name);
                json.WriteNumber("count", metric.Count);
                json.WriteNumber("min", metric.Min);
                json.WriteNumber("median", metric.Median);
                json.WriteNumber("mean", metric.Mean);
                json.WriteNumber("max", metric.Max);
                json.WriteEndObject();
            }

            json.WriteEndArray();

            // Findings of the fuzzing harness stay out of the dashboard: they are handled privately (FR-TST-503).
            json.WriteStartArray("findings");
            foreach (FindingRow finding in run.Kind == HarnessKind.Fuzz ? [] : run.Findings)
            {
                json.WriteStartObject();
                json.WriteString("ruleId", finding.RuleId);
                json.WriteString("ruleName", finding.RuleName);
                json.WriteString("level", finding.Level);
                WriteOptional(json, "corpusId", finding.CorpusId);
                WriteOptional(json, "part", finding.Part);
                WriteOptional(json, "message", finding.Message);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("failingCorpusIds");
            foreach (string id in run.Kind == HarnessKind.Fuzz ? [] : run.FailingCorpusIds)
            {
                json.WriteStringValue(id);
            }

            json.WriteEndArray();
            if (run.AcceptedLosses.Count > 0)
            {
                json.WriteStartArray("acceptedLosses");
                foreach (AcceptedLoss loss in run.AcceptedLosses)
                {
                    json.WriteStartObject();
                    json.WriteString("ruleId", loss.RuleId);
                    json.WriteString("description", loss.Description);
                    json.WriteNumber("files", loss.Files);
                    json.WriteNumber("differences", loss.Differences);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    private static void WriteCoverage(Utf8JsonWriter json, CoverageSummary? coverage)
    {
        if (coverage is null)
        {
            return;
        }

        json.WriteStartObject("coverage");
        json.WriteBoolean("passed", coverage.Passed);
        json.WriteBoolean("enforced", coverage.Enforced);
        json.WriteNumber("errors", coverage.Errors);
        json.WriteNumber("warnings", coverage.Warnings);
        json.WriteStartArray("assemblies");
        foreach (CoverageRow row in coverage.Assemblies)
        {
            WriteCoverageRow(json, row);
        }

        json.WriteEndArray();
        if (coverage.Overall is { } overall)
        {
            json.WritePropertyName("overall");
            WriteCoverageRow(json, overall);
        }

        json.WriteEndObject();
    }

    private static void WriteCoverageRow(Utf8JsonWriter json, CoverageRow row)
    {
        json.WriteStartObject();
        json.WriteString("name", row.Name);
        json.WriteNumber("linesCovered", row.LinesCovered);
        json.WriteNumber("linesValid", row.LinesValid);
        if (row.LinePercent is { } line)
        {
            json.WriteNumber("linePercent", line);
        }

        if (row.BranchPercent is { } branch)
        {
            json.WriteNumber("branchPercent", branch);
        }

        if (row.LineTarget is { } target)
        {
            json.WriteNumber("lineTarget", target);
        }

        json.WriteEndObject();
    }

    private static void WriteOptional(Utf8JsonWriter json, string name, string? value)
    {
        if (value is not null)
        {
            json.WriteString(name, value);
        }
    }
}

/// <summary>Renders the dashboard as a static HTML page, as a Markdown job summary and as the issue files (FR-TST-482).</summary>
internal static class DashboardRender
{
    /// <summary>The label of every issue that the nightly job opens.</summary>
    public const string IssueLabel = "nightly-regression";

    private const string Style = """
        body{font-family:system-ui,sans-serif;margin:2rem;color:#1b1f24}
        table{border-collapse:collapse;margin:1rem 0}
        th,td{border:1px solid #d0d7de;padding:.3rem .7rem;text-align:left;vertical-align:top}
        th{background:#f6f8fa}
        td.n{text-align:right;font-variant-numeric:tabular-nums}
        .bad{color:#b42318;font-weight:600}
        .warn{color:#9a6700;font-weight:600}
        .good{color:#1a7f37}
        code{background:#f6f8fa;padding:0 .2rem}
        """;

    /// <summary>Renders the static dashboard page.</summary>
    /// <param name="dashboard">The dashboard.</param>
    /// <returns>The HTML document.</returns>
    public static string RenderHtml(Dashboard dashboard)
    {
        StringBuilder html = new();
        string title = dashboard.Options.Title;
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>").Append(TrxSummary.Html(title)).Append("</title>\n<style>\n")
            .Append(Style).Append("\n</style>\n</head>\n<body>\n");
        html.Append("<h1>").Append(TrxSummary.Html(title)).Append("</h1>\n");
        AppendRunHtml(html, dashboard.Options);

        html.Append("<h2>Regressions</h2>\n");
        if (dashboard.Regressions.Count == 0)
        {
            html.Append("<p class=\"good\">No regressions.</p>\n");
        }
        else
        {
            html.Append("<ul>\n");
            foreach (Regression regression in dashboard.Regressions)
            {
                html.Append("<li class=\"bad\">").Append(TrxSummary.Html(regression.Title)).Append("</li>\n");
            }

            html.Append("</ul>\n");
        }

        AppendTestsHtml(html, dashboard);
        AppendHarnessesHtml(html, dashboard);
        AppendCoverageHtml(html, dashboard.Coverage);
        html.Append("<p>Corpus files are referenced by corpus ID only; their content is never part of this page (FR-TST-483).</p>\n</body>\n</html>\n");
        return html.ToString();
    }

    /// <summary>Renders the Markdown job summary.</summary>
    /// <param name="dashboard">The dashboard.</param>
    /// <returns>The Markdown text.</returns>
    public static string RenderMarkdown(Dashboard dashboard)
    {
        StringBuilder md = new();
        md.Append("## ").Append(TrxSummary.Markdown(dashboard.Options.Title)).Append("\n\n");
        if (dashboard.Options.RunId is not null || dashboard.Options.Commit is not null)
        {
            md.Append("Run ").Append(dashboard.Options.RunId is null ? "(unknown)" : "`" + dashboard.Options.RunId + "`")
                .Append(", commit ").Append(dashboard.Options.Commit is null ? "(unknown)" : "`" + dashboard.Options.Commit + "`").Append("\n\n");
        }

        md.Append("### Regressions\n\n");
        if (dashboard.Regressions.Count == 0)
        {
            md.Append("No regressions.\n\n");
        }
        else
        {
            foreach (Regression regression in dashboard.Regressions)
            {
                md.Append("- ").Append(TrxSummary.Markdown(regression.Title)).Append('\n');
            }

            md.Append('\n');
        }

        md.Append("### Test results\n\n| Leg | Total | Passed | Failed | Flaky | Skipped |\n|---|---:|---:|---:|---:|---:|\n");
        foreach (TestLeg leg in dashboard.Tests.Legs)
        {
            md.Append("| ").Append(TrxSummary.Markdown(leg.Leg)).Append(" | ").Append(Count(leg.Total)).Append(" | ").Append(Count(leg.Passed)).Append(" | ")
                .Append(Count(leg.Failed)).Append(" | ").Append(Count(leg.Flaky)).Append(" | ").Append(Count(leg.Skipped)).Append(" |\n");
        }

        md.Append("\nFlaky rate: ").Append((dashboard.FlakyRate * 100).ToString("0.000", CultureInfo.InvariantCulture)).Append("% (")
            .Append(Count(dashboard.FlakyTests)).Append(" flaky tests in ").Append(Count(dashboard.Executions)).Append(" test executions; limit 0.1%).\n\n");

        AppendProblemsMarkdown(md, dashboard);

        List<HarnessRun> corpus = [.. dashboard.Harnesses.Where(h => h.Kind == HarnessKind.Corpus)];
        if (corpus.Count > 0)
        {
            md.Append("### Corpus subsets\n\n| Harness | Subset | Files | Failing files | Pass rate | Errors | Warnings |\n|---|---|---:|---:|---:|---:|---:|\n");
            foreach (HarnessRun run in corpus)
            {
                md.Append("| ").Append(TrxSummary.Markdown(run.Harness)).Append(" | ").Append(TrxSummary.Markdown(run.Subset)).Append(" | ").Append(FilesText(run)).Append(" | ")
                    .Append(Count(run.FailingFiles)).Append(" | ").Append(Dashboard.Percent(run.PassRate)).Append(" | ").Append(Count(run.Errors)).Append(" | ").Append(Count(run.Warnings)).Append(" |\n");
            }

            md.Append('\n');
        }

        if (dashboard.Harnesses.Any(h => h.AcceptedLosses.Count > 0))
        {
            md.Append("### Accepted losses of other formats\n\n| Harness | Subset | Rule | Loss | Files | Differences |\n|---|---|---|---|---:|---:|\n");
            foreach (HarnessRun run in dashboard.Harnesses)
            {
                foreach (AcceptedLoss loss in run.AcceptedLosses)
                {
                    md.Append("| ").Append(TrxSummary.Markdown(run.Harness)).Append(" | ").Append(TrxSummary.Markdown(run.Subset)).Append(" | ").Append(TrxSummary.Markdown(loss.RuleId)).Append(" | ")
                        .Append(TrxSummary.Markdown(loss.Description)).Append(" | ").Append(Count(loss.Files)).Append(" | ").Append(Dashboard.Number(loss.Differences)).Append(" |\n");
                }
            }

            md.Append('\n');
        }

        List<HarnessRun> visual = [.. dashboard.Harnesses.Where(h => h.Kind == HarnessKind.Visual)];
        if (visual.Count > 0)
        {
            md.Append("### Visual and parity metrics\n\n| Harness | Subset | Metric | Count | Min | Median | Mean | Max |\n|---|---|---|---:|---:|---:|---:|---:|\n");
            foreach (HarnessRun run in visual)
            {
                foreach (MetricDistribution metric in run.Metrics)
                {
                    md.Append("| ").Append(TrxSummary.Markdown(run.Harness)).Append(" | ").Append(TrxSummary.Markdown(run.Subset)).Append(" | ").Append(TrxSummary.Markdown(metric.Name)).Append(" | ")
                        .Append(Count(metric.Count)).Append(" | ").Append(Dashboard.Number(metric.Min)).Append(" | ").Append(Dashboard.Number(metric.Median)).Append(" | ")
                        .Append(Dashboard.Number(metric.Mean)).Append(" | ").Append(Dashboard.Number(metric.Max)).Append(" |\n");
                }
            }

            md.Append('\n');
        }

        List<HarnessRun> fuzz = [.. dashboard.Harnesses.Where(h => h.Kind == HarnessKind.Fuzz)];
        if (fuzz.Count > 0)
        {
            md.Append("### Fuzzing\n\n| Harness | Subset | Findings | Statistics |\n|---|---|---:|---|\n");
            foreach (HarnessRun run in fuzz)
            {
                md.Append("| ").Append(TrxSummary.Markdown(run.Harness)).Append(" | ").Append(TrxSummary.Markdown(run.Subset)).Append(" | ").Append(Count(run.Errors + run.Warnings + run.Notes))
                    .Append(" | ").Append(TrxSummary.Markdown(CountsText(run))).Append(" |\n");
            }

            md.Append("\nFuzz findings are handled through the private reporting process and are not listed (FR-TST-503).\n\n");
        }

        if (dashboard.Coverage is { } coverage)
        {
            md.Append("### Coverage\n\n| Assembly | Lines | Line coverage | Branch coverage | Line target |\n|---|---:|---:|---:|---:|\n");
            foreach (CoverageRow row in coverage.Assemblies)
            {
                AppendCoverageMarkdown(md, row);
            }

            if (coverage.Overall is { } overall)
            {
                AppendCoverageMarkdown(md, overall);
            }

            md.Append('\n');
        }

        md.Append("Corpus files are referenced by corpus ID only (FR-TST-483).\n");
        return md.ToString();
    }

    /// <summary>Writes the page, the JSON, the Markdown summary and the issue files into a directory.</summary>
    /// <param name="dashboard">The dashboard.</param>
    /// <param name="directory">The output directory, created when missing. <c>issues</c> below it is cleared first.</param>
    /// <param name="markdownPath">Where the Markdown goes; <see langword="null"/> for <c>dashboard.md</c> in the directory.</param>
    /// <returns>The paths written, in a fixed order.</returns>
    public static IReadOnlyList<string> Write(Dashboard dashboard, string directory, string? markdownPath)
    {
        Directory.CreateDirectory(directory);
        List<string> written = [];

        string index = Path.Combine(directory, "index.html");
        TrxSummary.WriteText(index, RenderHtml(dashboard));
        written.Add(index);

        string json = Path.Combine(directory, "dashboard.json");
        TrxSummary.WriteText(json, DashboardJson.Render(dashboard));
        written.Add(json);

        string markdown = markdownPath ?? Path.Combine(directory, "dashboard.md");
        string? markdownDirectory = Path.GetDirectoryName(Path.GetFullPath(markdown));
        if (markdownDirectory is not null)
        {
            Directory.CreateDirectory(markdownDirectory);
        }

        TrxSummary.WriteText(markdown, RenderMarkdown(dashboard));
        written.Add(markdown);

        written.AddRange(WriteIssues(dashboard, directory));
        return written;
    }

    /// <summary>Gets the file name of the body of a regression issue: <c>issues/&lt;key with every character outside A-Za-z0-9._-  replaced by _&gt;.md</c>.</summary>
    /// <param name="key">The key of the regression.</param>
    /// <returns>The file name below the output directory, with a forward slash.</returns>
    public static string IssueFileName(string key)
    {
        StringBuilder name = new("issues/", 7 + key.Length + 3);
        foreach (char c in key)
        {
            name.Append(c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' ? c : '_');
        }

        return name.Append(".md").ToString();
    }

    /// <summary>Renders the body of the issue of a regression, with the marker that identifies it.</summary>
    /// <param name="dashboard">The dashboard.</param>
    /// <param name="regression">The regression.</param>
    /// <returns>The Markdown body.</returns>
    public static string RenderIssueBody(Dashboard dashboard, Regression regression)
    {
        StringBuilder body = new();
        body.Append("<!-- powersharp-regression: ").Append(MarkerText(regression.Key)).Append(" -->\n");
        foreach (string line in regression.Lines)
        {
            body.Append(line).Append('\n');
        }

        body.Append('\n');
        if (dashboard.Options.RunUrl is { } url)
        {
            body.Append("Nightly run: ").Append(url).Append('\n');
        }

        if (dashboard.Options.Commit is { } commit)
        {
            body.Append("Commit: `").Append(commit).Append("`\n");
        }

        body.Append("\nOpened by the nightly workflow. The workflow updates this issue while the regression lasts and does not close it. Corpus files are referenced by corpus ID only (FR-TST-483).\n");
        return body.ToString();
    }

    private static List<string> WriteIssues(Dashboard dashboard, string directory)
    {
        string issuesDirectory = Path.Combine(directory, "issues");
        if (Directory.Exists(issuesDirectory))
        {
            Directory.Delete(issuesDirectory, recursive: true);
        }

        List<string> written = [];
        if (dashboard.Regressions.Count > 0)
        {
            Directory.CreateDirectory(issuesDirectory);
        }

        using MemoryStream stream = new();
        using (Utf8JsonWriter json = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("schema", "powersharp-regression-issues/1");
            json.WriteString("label", IssueLabel);
            json.WriteStartArray("issues");
            foreach (Regression regression in dashboard.Regressions)
            {
                string relative = IssueFileName(regression.Key);
                string file = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
                TrxSummary.WriteText(file, RenderIssueBody(dashboard, regression));
                written.Add(file);
                json.WriteStartObject();
                json.WriteString("key", regression.Key);
                json.WriteString("title", regression.Title);
                json.WriteString("bodyFile", relative);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        string issues = Path.Combine(directory, "issues.json");
        TrxSummary.WriteText(issues, Encoding.UTF8.GetString(stream.ToArray()) + "\n");
        written.Insert(0, issues);
        return written;
    }

    private static string MarkerText(string key)
    {
        return key.Replace("--", "- -", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    private static string Count(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string FilesText(HarnessRun run)
    {
        return run.Counts.TryGetValue("files", out double files) ? Dashboard.Number(files) : "n/a";
    }

    private static string CountsText(HarnessRun run)
    {
        return run.Counts.Count == 0 ? "none recorded" : string.Join(", ", run.Counts.Select(c => c.Key + " " + Dashboard.Number(c.Value)));
    }

    private static void AppendRunHtml(StringBuilder html, DashboardOptions options)
    {
        if (options.RunId is null && options.Commit is null && options.RunUrl is null)
        {
            return;
        }

        html.Append("<p>");
        if (options.RunId is not null)
        {
            html.Append("Run <code>").Append(TrxSummary.Html(options.RunId)).Append("</code> ");
        }

        if (options.Commit is not null)
        {
            html.Append("Commit <code>").Append(TrxSummary.Html(options.Commit)).Append("</code>");
        }

        html.Append("</p>\n");
    }

    private static void AppendTestsHtml(StringBuilder html, Dashboard dashboard)
    {
        html.Append("<h2>Test results</h2>\n<table>\n<tr><th>Leg</th><th>Total</th><th>Passed</th><th>Failed</th><th>Flaky</th><th>Skipped</th><th>Executions</th></tr>\n");
        foreach (TestLeg leg in dashboard.Tests.Legs)
        {
            html.Append("<tr><td>").Append(TrxSummary.Html(leg.Leg)).Append("</td>")
                .Append(Cell(leg.Total)).Append(Cell(leg.Passed)).Append(Cell(leg.Failed, "bad")).Append(Cell(leg.Flaky, "warn")).Append(Cell(leg.Skipped)).Append(Cell(leg.Executions))
                .Append("</tr>\n");
        }

        html.Append("</table>\n");
        html.Append("<p>Flaky rate: ").Append((dashboard.FlakyRate * 100).ToString("0.000", CultureInfo.InvariantCulture)).Append("% (")
            .Append(Count(dashboard.FlakyTests)).Append(" flaky tests in ").Append(Count(dashboard.Executions)).Append(" test executions; the limit is 0.1%).</p>\n");
        if (dashboard.Tests.Legs.Any(l => l.PassedOmitted))
        {
            html.Append("<p>At least one outcomes file omits the passed tests, so its suite counts below list failed, flaky and skipped tests only.</p>\n");
        }

        html.Append("<h3>Suites</h3>\n<table>\n<tr><th>Leg</th><th>Suite</th><th>Total</th><th>Passed</th><th>Failed</th><th>Flaky</th><th>Skipped</th></tr>\n");
        foreach (SuiteRow suite in dashboard.Tests.Suites)
        {
            html.Append("<tr><td>").Append(TrxSummary.Html(suite.Leg)).Append("</td><td>").Append(TrxSummary.Html(suite.Suite)).Append("</td>")
                .Append(Cell(suite.Total)).Append(Cell(suite.Passed)).Append(Cell(suite.Failed, "bad")).Append(Cell(suite.Flaky, "warn")).Append(Cell(suite.Skipped)).Append("</tr>\n");
        }

        html.Append("</table>\n");
        if (dashboard.Tests.Problems.Count > 0)
        {
            html.Append("<h3>Failed and flaky tests</h3>\n<table>\n<tr><th>Suite</th><th>Test</th><th>Leg</th><th>Outcome</th></tr>\n");
            foreach (TestProblem problem in dashboard.Tests.Problems.Take(dashboard.Options.MaxListed))
            {
                html.Append("<tr><td>").Append(TrxSummary.Html(problem.Suite)).Append("</td><td>").Append(TrxSummary.Html(problem.Test)).Append("</td><td>").Append(TrxSummary.Html(problem.Leg))
                    .Append("</td><td class=\"").Append(problem.Outcome == "failed" ? "bad" : "warn").Append("\">").Append(problem.Outcome).Append("</td></tr>\n");
            }

            html.Append("</table>\n");
            if (dashboard.Tests.Problems.Count > dashboard.Options.MaxListed)
            {
                html.Append("<p>and ").Append(Count(dashboard.Tests.Problems.Count - dashboard.Options.MaxListed)).Append(" more; dashboard.json lists all of them.</p>\n");
            }
        }
    }

    private static void AppendHarnessesHtml(StringBuilder html, Dashboard dashboard)
    {
        List<HarnessRun> corpus = [.. dashboard.Harnesses.Where(h => h.Kind == HarnessKind.Corpus)];
        html.Append("<h2>Corpus subsets</h2>\n");
        if (corpus.Count == 0)
        {
            html.Append("<p>No corpus harness results were given.</p>\n");
        }
        else
        {
            html.Append("<table>\n<tr><th>Harness</th><th>Subset</th><th>Files</th><th>Failing files</th><th>Pass rate</th><th>Errors</th><th>Warnings</th><th>Complete</th></tr>\n");
            foreach (HarnessRun run in corpus)
            {
                html.Append("<tr><td>").Append(TrxSummary.Html(run.Harness)).Append("</td><td>").Append(TrxSummary.Html(run.Subset)).Append("</td><td class=\"n\">").Append(FilesText(run)).Append("</td>")
                    .Append(Cell(run.FailingFiles, "bad")).Append("<td class=\"n\">").Append(Dashboard.Percent(run.PassRate)).Append("</td>")
                    .Append(Cell(run.Errors, "bad")).Append(Cell(run.Warnings, "warn")).Append("<td>").Append(run.ExecutionSuccessful ? "yes" : "<span class=\"bad\">no</span>").Append("</td></tr>\n");
            }

            html.Append("</table>\n");
        }

        if (dashboard.Harnesses.Any(h => h.AcceptedLosses.Count > 0))
        {
            html.Append("<h2>Accepted losses of other formats</h2>\n<table>\n<tr><th>Harness</th><th>Subset</th><th>Rule</th><th>Loss</th><th>Files</th><th>Differences</th></tr>\n");
            foreach (HarnessRun run in dashboard.Harnesses)
            {
                foreach (AcceptedLoss loss in run.AcceptedLosses)
                {
                    html.Append("<tr><td>").Append(TrxSummary.Html(run.Harness)).Append("</td><td>").Append(TrxSummary.Html(run.Subset)).Append("</td><td>").Append(TrxSummary.Html(loss.RuleId)).Append("</td><td>")
                        .Append(TrxSummary.Html(loss.Description)).Append("</td><td class=\"n\">").Append(Count(loss.Files)).Append("</td><td class=\"n\">").Append(Dashboard.Number(loss.Differences)).Append("</td></tr>\n");
                }
            }

            html.Append("</table>\n");
        }

        List<HarnessRun> visual = [.. dashboard.Harnesses.Where(h => h.Kind == HarnessKind.Visual)];
        html.Append("<h2>Visual and parity metrics</h2>\n");
        if (visual.Count == 0)
        {
            html.Append("<p>No visual or parity results were given.</p>\n");
        }
        else
        {
            html.Append("<table>\n<tr><th>Harness</th><th>Subset</th><th>Metric</th><th>Count</th><th>Min</th><th>Median</th><th>Mean</th><th>Max</th></tr>\n");
            foreach (HarnessRun run in visual)
            {
                foreach (MetricDistribution metric in run.Metrics)
                {
                    html.Append("<tr><td>").Append(TrxSummary.Html(run.Harness)).Append("</td><td>").Append(TrxSummary.Html(run.Subset)).Append("</td><td>").Append(TrxSummary.Html(metric.Name)).Append("</td>")
                        .Append(Cell(metric.Count)).Append("<td class=\"n\">").Append(Dashboard.Number(metric.Min)).Append("</td><td class=\"n\">").Append(Dashboard.Number(metric.Median))
                        .Append("</td><td class=\"n\">").Append(Dashboard.Number(metric.Mean)).Append("</td><td class=\"n\">").Append(Dashboard.Number(metric.Max)).Append("</td></tr>\n");
                }
            }

            html.Append("</table>\n<p>The metrics are those of the failing pages: a harness writes a result only for a page that failed.</p>\n");
        }

        List<HarnessRun> fuzz = [.. dashboard.Harnesses.Where(h => h.Kind == HarnessKind.Fuzz)];
        html.Append("<h2>Fuzzing</h2>\n");
        if (fuzz.Count == 0)
        {
            html.Append("<p>No fuzzing results were given.</p>\n");
        }
        else
        {
            html.Append("<table>\n<tr><th>Harness</th><th>Subset</th><th>Findings</th><th>Statistics</th></tr>\n");
            foreach (HarnessRun run in fuzz)
            {
                html.Append("<tr><td>").Append(TrxSummary.Html(run.Harness)).Append("</td><td>").Append(TrxSummary.Html(run.Subset)).Append("</td>")
                    .Append(Cell(run.Errors + run.Warnings + run.Notes, "bad")).Append("<td>").Append(TrxSummary.Html(CountsText(run))).Append("</td></tr>\n");
            }

            html.Append("</table>\n<p>Fuzz findings are handled through the private reporting process and are not listed here (FR-TST-503).</p>\n");
        }

        List<HarnessRun> listed = [.. dashboard.Harnesses.Where(h => h.Kind != HarnessKind.Fuzz && h.Findings.Count > 0)];
        if (listed.Count > 0)
        {
            html.Append("<h2>Findings</h2>\n<table>\n<tr><th>Harness</th><th>Subset</th><th>Rule</th><th>Level</th><th>File</th><th>Message</th></tr>\n");
            foreach (HarnessRun run in listed)
            {
                foreach (FindingRow finding in run.Findings)
                {
                    html.Append("<tr><td>").Append(TrxSummary.Html(run.Harness)).Append("</td><td>").Append(TrxSummary.Html(run.Subset)).Append("</td><td>")
                        .Append(TrxSummary.Html(finding.RuleId + (finding.RuleName.Length == 0 ? string.Empty : " " + finding.RuleName))).Append("</td><td>").Append(TrxSummary.Html(finding.Level)).Append("</td><td>")
                        .Append(finding.CorpusId is null ? "(no corpus reference)" : "<code>" + TrxSummary.Html(Dashboard.CorpusReference(finding.CorpusId, finding.Part)) + "</code>")
                        .Append("</td><td>").Append(finding.Message is null ? string.Empty : TrxSummary.Html(finding.Message)).Append("</td></tr>\n");
                }
            }

            html.Append("</table>\n");
        }
    }

    private static void AppendCoverageHtml(StringBuilder html, CoverageSummary? coverage)
    {
        html.Append("<h2>Coverage</h2>\n");
        if (coverage is null)
        {
            html.Append("<p>No coverage result was given.</p>\n");
            return;
        }

        html.Append("<table>\n<tr><th>Assembly</th><th>Lines</th><th>Line coverage</th><th>Branch coverage</th><th>Line target</th></tr>\n");
        foreach (CoverageRow row in coverage.Assemblies.Concat(coverage.Overall is { } overall ? [overall] : []))
        {
            html.Append("<tr><td>").Append(TrxSummary.Html(row.Name)).Append("</td><td class=\"n\">").Append(Count(row.LinesCovered)).Append(" / ").Append(Count(row.LinesValid))
                .Append("</td><td class=\"n\">").Append(Dashboard.Percent(row.LinePercent)).Append("</td><td class=\"n\">").Append(Dashboard.Percent(row.BranchPercent))
                .Append("</td><td class=\"n\">").Append(row.LineTarget is { } target ? Dashboard.Percent(target) : string.Empty).Append("</td></tr>\n");
        }

        html.Append("</table>\n<p>Targets are ").Append(coverage.Enforced ? "enforced" : "reported only").Append("; the gate found ").Append(Count(coverage.Errors)).Append(" errors and ").Append(Count(coverage.Warnings)).Append(" warnings.</p>\n");
    }

    private static void AppendProblemsMarkdown(StringBuilder md, Dashboard dashboard)
    {
        if (dashboard.Tests.Problems.Count == 0)
        {
            return;
        }

        md.Append("### Failed and flaky tests\n\n| Suite | Test | Leg | Outcome |\n|---|---|---|---|\n");
        foreach (TestProblem problem in dashboard.Tests.Problems.Take(dashboard.Options.MaxListed))
        {
            md.Append("| ").Append(TrxSummary.Markdown(problem.Suite)).Append(" | ").Append(TrxSummary.Markdown(problem.Test)).Append(" | ").Append(TrxSummary.Markdown(problem.Leg)).Append(" | ").Append(problem.Outcome).Append(" |\n");
        }

        if (dashboard.Tests.Problems.Count > dashboard.Options.MaxListed)
        {
            md.Append("| and ").Append(Count(dashboard.Tests.Problems.Count - dashboard.Options.MaxListed)).Append(" more | see dashboard.json | | |\n");
        }

        md.Append('\n');
    }

    private static void AppendCoverageMarkdown(StringBuilder md, CoverageRow row)
    {
        md.Append("| ").Append(TrxSummary.Markdown(row.Name)).Append(" | ").Append(Count(row.LinesCovered)).Append(" / ").Append(Count(row.LinesValid)).Append(" | ").Append(Dashboard.Percent(row.LinePercent))
            .Append(" | ").Append(Dashboard.Percent(row.BranchPercent)).Append(" | ").Append(row.LineTarget is { } target ? Dashboard.Percent(target) : string.Empty).Append(" |\n");
    }

    private static string Cell(int value, string? cssClass = null)
    {
        return "<td class=\"n" + (cssClass is not null && value > 0 ? " " + cssClass : string.Empty) + "\">" + value.ToString(CultureInfo.InvariantCulture) + "</td>";
    }
}
