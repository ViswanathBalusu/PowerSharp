using System.Globalization;
using System.Text;

namespace PowerSharp.Reports;

/// <summary>Settings of one dashboard.</summary>
/// <param name="Title">The heading of the page.</param>
/// <param name="RunId">The CI run identifier, written to the page and to the issues.</param>
/// <param name="Commit">The commit that was tested.</param>
/// <param name="RunUrl">The URL of the CI run, linked from the issues.</param>
/// <param name="MaxListed">How many tests, findings and corpus IDs a list holds.</param>
internal sealed record DashboardOptions(string Title, string? RunId, string? Commit, string? RunUrl, int MaxListed)
{
    /// <summary>The default for <c>--max-listed</c>.</summary>
    public const int DefaultMaxListed = 50;
}

/// <summary>
/// A regression of the night: a condition that an issue is opened or updated for. The <see cref="Key"/> is stable, so the
/// issue is found again the next night; the <see cref="Title"/> is derived from it and is what the workflow deduplicates by.
/// </summary>
/// <param name="Key">The stable key, for example <c>tests:PowerSharp.Eng.Tests</c>.</param>
/// <param name="Title">The issue title.</param>
/// <param name="Lines">The lines of the issue body (Markdown), without heading and footer.</param>
internal sealed record Regression(string Key, string Title, IReadOnlyList<string> Lines);

/// <summary>The nightly dashboard (spec 36 section 4.18, FR-TST-482, FR-TST-483): everything one night produced, in one value.</summary>
/// <param name="Options">The settings.</param>
/// <param name="Tests">The test results of all legs.</param>
/// <param name="FlakyTests">Flaky tests of all legs.</param>
/// <param name="Executions">Test executions of all legs.</param>
/// <param name="Harnesses">The harness runs.</param>
/// <param name="Coverage">The coverage, or <see langword="null"/> when none was given.</param>
/// <param name="Regressions">The regressions, ordered by key.</param>
internal sealed record Dashboard(
    DashboardOptions Options,
    TestResults Tests,
    int FlakyTests,
    int Executions,
    IReadOnlyList<HarnessRun> Harnesses,
    CoverageSummary? Coverage,
    IReadOnlyList<Regression> Regressions)
{
    /// <summary>The flaky rate above which the night has a regression: 0.1% of the test executions (NFR-TST-003).</summary>
    public const double FlakyRateLimit = 0.001;

    /// <summary>The loss of line coverage of an assembly between two nights that is a regression: 0.5 points (FR-TST-442).</summary>
    public const double CoverageDropPoints = 0.5;

    /// <summary>The loss of a pass rate between two nights that is a regression: more than 0.01 points.</summary>
    public const double PassRateDropPoints = 0.01;

    /// <summary>Gets the flaky rate: flaky tests divided by test executions (FR-TST-464).</summary>
    public double FlakyRate => Executions == 0 ? 0 : (double)FlakyTests / Executions;

    /// <summary>Gets the number of findings of the fuzzing harness, which are never published (FR-TST-503).</summary>
    public int FuzzFindings => Harnesses.Where(h => h.Kind == HarnessKind.Fuzz).Sum(h => h.Errors + h.Warnings + h.Notes);

    /// <summary>Builds the dashboard and detects the regressions.</summary>
    /// <param name="options">The settings.</param>
    /// <param name="tests">The test results of all legs.</param>
    /// <param name="harnesses">The harness runs.</param>
    /// <param name="coverage">The coverage, or <see langword="null"/>.</param>
    /// <param name="previous">The previous night, or <see cref="PreviousDashboard.Empty"/>.</param>
    /// <returns>The dashboard.</returns>
    public static Dashboard Create(DashboardOptions options, TestResults tests, IReadOnlyList<HarnessRun> harnesses, CoverageSummary? coverage, PreviousDashboard previous)
    {
        int flaky = tests.Legs.Sum(l => l.Flaky);
        int executions = tests.Legs.Sum(l => l.Executions);
        Dashboard dashboard = new(options, tests, flaky, executions, harnesses, coverage, []);
        return dashboard with { Regressions = DetectRegressions(dashboard, previous) };
    }

    /// <summary>Formats a percentage with two decimals, culture-invariant.</summary>
    /// <param name="value">The percentage, or <see langword="null"/>.</param>
    /// <returns>For example <c>92.50%</c>, or <c>n/a</c>.</returns>
    public static string Percent(double? value)
    {
        return value is null ? "n/a" : value.Value.ToString("0.00", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>Formats a number: integers without decimals, other numbers with up to six.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The text.</returns>
    public static string Number(double value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    /// <summary>Gets the text of a corpus reference: the ID, with the part when the file may be shown.</summary>
    /// <param name="id">The corpus ID.</param>
    /// <param name="part">The part, or <see langword="null"/>.</param>
    /// <returns>The <c>corpus://</c> URI.</returns>
    public static string CorpusReference(string id, string? part)
    {
        StringBuilder uri = new("corpus://");
        uri.Append(Uri.EscapeDataString(id));
        if (!string.IsNullOrEmpty(part))
        {
            foreach (string segment in part.Split('/'))
            {
                uri.Append('/').Append(Uri.EscapeDataString(segment));
            }
        }

        return uri.ToString();
    }

    private static List<Regression> DetectRegressions(Dashboard dashboard, PreviousDashboard previous)
    {
        List<Regression> regressions = [];
        DetectTestFailures(dashboard, previous, regressions);
        DetectFlakyRate(dashboard, regressions);
        DetectCoverage(dashboard, previous, regressions);
        DetectHarnesses(dashboard, previous, regressions);
        return [.. regressions.OrderBy(r => r.Key, StringComparer.Ordinal)];
    }

    private static void DetectTestFailures(Dashboard dashboard, PreviousDashboard previous, List<Regression> regressions)
    {
        foreach (IGrouping<string, TestProblem> suite in dashboard.Tests.Problems.Where(p => p.Outcome == "failed").GroupBy(p => p.Suite, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            List<IGrouping<string, TestProblem>> tests = [.. suite.GroupBy(p => p.Test, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)];
            List<string> lines =
            [
                $"{tests.Count.ToString(CultureInfo.InvariantCulture)} test{(tests.Count == 1 ? string.Empty : "s")} of `{CodeSpan(suite.Key)}` failed on every attempt in the nightly run.",
                string.Empty,
                "| Test | Legs | Since |",
                "|---|---|---|",
            ];
            foreach (IGrouping<string, TestProblem> test in tests.Take(dashboard.Options.MaxListed))
            {
                string since = previous.FailedTests.Contains(suite.Key + "|" + test.Key) ? "still failing" : "new";
                lines.Add($"| {TrxSummary.Markdown(test.Key)} | {TrxSummary.Markdown(string.Join(", ", test.Select(p => p.Leg).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))} | {since} |");
            }

            if (tests.Count > dashboard.Options.MaxListed)
            {
                lines.Add($"| and {(tests.Count - dashboard.Options.MaxListed).ToString(CultureInfo.InvariantCulture)} more | | |");
            }

            regressions.Add(new Regression("tests:" + suite.Key, $"Nightly regression: failing tests in {suite.Key}", lines));
        }
    }

    private static void DetectFlakyRate(Dashboard dashboard, List<Regression> regressions)
    {
        if (dashboard.FlakyRate <= FlakyRateLimit)
        {
            return;
        }

        List<string> lines =
        [
            $"{dashboard.FlakyTests.ToString(CultureInfo.InvariantCulture)} flaky test{(dashboard.FlakyTests == 1 ? string.Empty : "s")} in {dashboard.Executions.ToString(CultureInfo.InvariantCulture)} test executions: "
                + $"a flaky rate of {(dashboard.FlakyRate * 100).ToString("0.000", CultureInfo.InvariantCulture)}%, above the limit of {(FlakyRateLimit * 100).ToString("0.0", CultureInfo.InvariantCulture)}% (NFR-TST-003).",
            string.Empty,
            "| Test | Legs |",
            "|---|---|",
        ];
        List<IGrouping<string, TestProblem>> tests = [.. dashboard.Tests.Problems
            .Where(p => p.Outcome == "flaky")
            .GroupBy(p => p.Suite + "." + p.Test, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)];
        foreach (IGrouping<string, TestProblem> test in tests.Take(dashboard.Options.MaxListed))
        {
            lines.Add($"| {TrxSummary.Markdown(test.Key)} | {TrxSummary.Markdown(string.Join(", ", test.Select(p => p.Leg).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))} |");
        }

        if (tests.Count > dashboard.Options.MaxListed)
        {
            lines.Add($"| and {(tests.Count - dashboard.Options.MaxListed).ToString(CultureInfo.InvariantCulture)} more | |");
        }

        regressions.Add(new Regression("flaky-rate", "Nightly regression: flaky rate above 0.1%", lines));
    }

    private static void DetectCoverage(Dashboard dashboard, PreviousDashboard previous, List<Regression> regressions)
    {
        if (dashboard.Coverage is not { } coverage)
        {
            return;
        }

        List<string> lines = [];
        foreach (string message in coverage.ErrorMessages.Take(dashboard.Options.MaxListed))
        {
            lines.Add("- " + TrxSummary.Markdown(message));
        }

        foreach (CoverageRow assembly in coverage.Assemblies)
        {
            if (assembly.LinePercent is { } now
                && previous.LinePercents.TryGetValue(assembly.Name, out double before)
                && before - now > CoverageDropPoints)
            {
                lines.Add($"- {TrxSummary.Markdown(assembly.Name)}: line coverage fell from {Percent(before)} to {Percent(now)} since the previous night ({(before - now).ToString("0.00", CultureInfo.InvariantCulture)} points; at most {CoverageDropPoints.ToString("0.0", CultureInfo.InvariantCulture)} are allowed).");
            }
        }

        if (lines.Count > 0)
        {
            regressions.Insert(0, new Regression("coverage", "Nightly regression: code coverage", ["The coverage gate of the nightly run reports:", string.Empty, .. lines]));
        }
    }

    private static void DetectHarnesses(Dashboard dashboard, PreviousDashboard previous, List<Regression> regressions)
    {
        // The fuzzing harness is left out on purpose: crashes and hangs of the parsers may be security-relevant, and those findings
        // go through the private reporting process, never into a public issue (FR-TST-503). They are counted on the dashboard.
        foreach (HarnessRun run in dashboard.Harnesses.Where(h => h.Kind != HarnessKind.Fuzz))
        {
            if (!run.ExecutionSuccessful)
            {
                regressions.Add(new Regression(
                    "harness-incomplete:" + run.Key,
                    $"Nightly regression: {run.Harness} did not complete on {run.Subset}",
                    [$"The harness `{CodeSpan(run.Harness)}` reported that its run on the subset `{CodeSpan(run.Subset)}` did not complete."]));
            }

            if (run.PassRate is { } rate && previous.PassRates.TryGetValue(run.Key, out double before) && before - rate > PassRateDropPoints)
            {
                List<string> lines =
                [
                    $"The pass rate of `{CodeSpan(run.Harness)}` on the subset `{CodeSpan(run.Subset)}` fell from {Percent(before)} to {Percent(rate)} since the previous night.",
                    string.Empty,
                    $"{run.FailingFiles.ToString(CultureInfo.InvariantCulture)} corpus files have a result of level error. Files are referenced by corpus ID only (FR-TST-483):",
                    string.Empty,
                ];
                foreach (string id in run.FailingCorpusIds.Take(dashboard.Options.MaxListed))
                {
                    lines.Add("- `" + CodeSpan(CorpusReference(id, null)) + "`");
                }

                if (run.FailingCorpusIds.Count > dashboard.Options.MaxListed)
                {
                    lines.Add($"- and {(run.FailingCorpusIds.Count - dashboard.Options.MaxListed).ToString(CultureInfo.InvariantCulture)} more");
                }

                regressions.Add(new Regression("harness:" + run.Key, $"Nightly regression: {run.Harness} pass rate on {run.Subset}", lines));
            }
        }
    }

    private static string CodeSpan(string text)
    {
        return text.Replace('`', '\'').Replace('\r', ' ').Replace('\n', ' ');
    }
}
