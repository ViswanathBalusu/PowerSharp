using System.Globalization;

namespace PowerSharp.Reports;

/// <summary>Command-line front end of <c>powersharp-reports</c>.</summary>
internal static class ReportsCli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code of <c>benchmark-gate</c> when a size or an allocation grew too much.</summary>
    public const int Regressed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    private const int DefaultSlowest = 10;

    private const string Usage = """
        Usage: powersharp-reports <command> [options]

        Commands:
          trx-summary   Convert TRX files into an HTML summary per suite and a Markdown job summary (FR-TST-480).
          snapshot-summary
                        List the golden files a pull request changes, for the job summary (FR-TST-303).
          dashboard     Aggregate the nightly results into a static dashboard page and the regression issues (FR-TST-482, FR-TST-483).
          benchmark-gate
                        Compare the nightly benchmarks with the previous night and fail when a size or an allocation grew too much (TR-SVG-013).
          help          Show this text.

        trx-summary options:
          --input <trx|dir>    A TRX file or a directory searched for *.trx files (repeatable, at least one).
                               The first attempt of a run: the full test run.
          --retry <trx|dir>    The results of a retry attempt (repeatable, one attempt per occurrence). A test that
                               failed in the input and passed in a retry is shown as flaky, not as failed. A path that
                               does not exist is skipped: that run had nothing to retry.
          --html <dir>         Write index.html and one <suite>.html per suite into the directory (created when missing).
          --markdown <file>    Write the Markdown job summary (a GitHub Actions step appends the file to $GITHUB_STEP_SUMMARY).
          --title <text>       Heading of the summaries. Default: Test results.
          --slowest <n>        Slowest tests listed per suite and in the Markdown summary. Default: 10.
          At least one of --html and --markdown is required.

        snapshot-summary options:
          --changes <file|->   The output of `git diff --name-status <base>...<head>` (or `--name-only`); `-` reads standard input.
                               Run git with `-c core.quotepath=false` so that paths with non-ASCII characters stay readable.
          --markdown <file>    Write the Markdown summary (a GitHub Actions step appends the file to $GITHUB_STEP_SUMMARY).
                               Without it the Markdown goes to standard output.
          --title <text>       Heading of the summary. Default: Changed snapshots.
          --max-listed <n>     Golden files listed in the Markdown. Default: 200; the counts always cover all of them.
          A golden file is any file below a folder named Snapshots. No change is not an error: the summary says so.

        dashboard options:
          --outcomes <file|dir>    outcomes.json of a test run (powersharp-flaky, powersharp-test-outcomes/1), or a directory searched for them
                                   (repeatable). The leg is the folder name without a test-results- prefix, for example the RID.
          --sarif <file|dir>       SARIF 2.1.0 logs of harnesses (*.sarif, *.sarif.json; repeatable). A log may record the number of files of its
                                   subset in invocations[0].properties.counts.files, which gives the pass rate; counts also feed the fuzz statistics.
          --coverage-gate <file>   The JSON of `powersharp-coverage gate --json`.
          --manifest <file|dir>    Corpus manifests (corpus/manifest). Only files marked redistributable show their part and message; every other
                                   corpus file is referenced by ID only (FR-TST-483). Without it every file is referenced by ID only.
          --previous <file>        dashboard.json of the previous night, for the comparison of pass rates and coverage. A missing file is skipped.
          --out <dir>              Write index.html, dashboard.json, dashboard.md, issues.json and issues/*.md into the directory (required).
          --markdown <file>        Write the Markdown summary here instead of <out>/dashboard.md.
          --title <text>           Heading of the page. Default: Nightly dashboard.
          --run-id <id>, --commit <sha>, --run-url <url>
                                   Identify the run on the page and in the issues.
          --max-listed <n>         Rows of the lists. Default: 50; dashboard.json lists all failed tests.
          At least one of --outcomes, --sarif and --coverage-gate is required. Regressions do not change the exit code: issues.json lists
          the issues that the workflow opens or updates (label nightly-regression, title as the key), and the fuzzing harness never gets one (FR-TST-503).

        benchmark-gate options:
          --current <file>     The results of this night: the file that the benchmarks append to (POWERSHARP_BENCHMARK) (required).
          --previous <file>    The results of the previous night. When the file is missing nothing is compared and the gate passes.
          --benchmark <name>   A benchmark to compare, the first word of its line (repeatable, at least one). Each must be in the results of this night.
          --limit <percent>    The growth that is still accepted. Default: 10.
          --markdown <file>    Write the Markdown summary (required). Times are compared too, but only give a warning: the runners differ.

        The suite of a result is the TRX file name without its _<tfm>_<arch> suffix. The output is deterministic:
        the same TRX files give byte-identical summaries, HTML-escaped, without timestamps.

        Run from source:
          dotnet run --project tools/reports -c Release -- trx-summary --input artifacts/test-results --html artifacts/test-summary
          git diff --name-status origin/main...HEAD | dotnet run --project tools/reports -c Release -- snapshot-summary --changes - --markdown artifacts/snapshots.md
          dotnet run --project tools/reports -c Release -- dashboard --outcomes artifacts/nightly --sarif artifacts/harness --out artifacts/dashboard

        Exit codes: 0 summary written (failed tests do not change it; the test step reports them), 1 a regression found by benchmark-gate, 2 usage or input errors.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="input">Standard input, read by <c>snapshot-summary --changes -</c>; <see langword="null"/> when there is none.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, TextReader? input = null)
    {
        if (args.Count == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Count == 0 ? error : output).Write(Usage + "\n");
            return args.Count == 0 ? UsageError : Success;
        }

        return args[0] switch
        {
            "trx-summary" => RunTrxSummary(args, output, error),
            "snapshot-summary" => RunSnapshotSummary(args, output, error, input),
            "dashboard" => RunDashboard(args, output, error),
            "benchmark-gate" => RunBenchmarkGate(args, output, error),
            _ => Fail(error, $"unknown command '{args[0]}'. Run 'powersharp-reports help'."),
        };
    }

    private static int RunDashboard(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> outcomes = [];
        List<string> sarif = [];
        List<string> manifests = [];
        string? coverageGate = null;
        string? previousPath = null;
        string? outDirectory = null;
        string? markdown = null;
        string title = "Nightly dashboard";
        string? runId = null;
        string? commit = null;
        string? runUrl = null;
        int maxListed = DashboardOptions.DefaultMaxListed;
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (option is not ("--outcomes" or "--sarif" or "--coverage-gate" or "--manifest" or "--previous" or "--out" or "--markdown" or "--title" or "--run-id" or "--commit" or "--run-url" or "--max-listed"))
            {
                return Fail(error, $"unknown option '{option}'");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{option} needs a value");
            }

            string value = args[++i];
            switch (option)
            {
                case "--outcomes":
                    outcomes.Add(value);
                    break;
                case "--sarif":
                    sarif.Add(value);
                    break;
                case "--manifest":
                    manifests.Add(value);
                    break;
                case "--coverage-gate":
                    coverageGate = value;
                    break;
                case "--previous":
                    previousPath = value;
                    break;
                case "--out":
                    outDirectory = value;
                    break;
                case "--markdown":
                    markdown = value;
                    break;
                case "--title":
                    title = value;
                    break;
                case "--run-id":
                    runId = value;
                    break;
                case "--commit":
                    commit = value;
                    break;
                case "--run-url":
                    runUrl = value;
                    break;
                default:
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxListed) || maxListed == 0)
                    {
                        return Fail(error, "--max-listed needs a number above zero");
                    }

                    break;
            }
        }

        if (outDirectory is null)
        {
            return Fail(error, "--out is required");
        }

        if (outcomes.Count == 0 && sarif.Count == 0 && coverageGate is null)
        {
            return Fail(error, "give at least one of --outcomes, --sarif and --coverage-gate");
        }

        try
        {
            TestResults tests = OutcomesReader.ReadAll(outcomes);
            CorpusManifestIndex index = HarnessReader.ReadManifests(manifests);
            IReadOnlyList<HarnessRun> harnesses = HarnessReader.ReadAll(sarif, index, maxListed);
            CoverageSummary? coverage = coverageGate is null ? null : CoverageReader.Read(coverageGate);
            PreviousDashboard previous = previousPath is not null && File.Exists(previousPath) ? PreviousDashboard.Read(previousPath) : PreviousDashboard.Empty;
            var dashboard = Dashboard.Create(new DashboardOptions(title, runId, commit, runUrl, maxListed), tests, harnesses, coverage, previous);
            IReadOnlyList<string> written = DashboardRender.Write(dashboard, outDirectory, markdown);
            output.Write($"dashboard: wrote {written.Count.ToString(CultureInfo.InvariantCulture)} files to {outDirectory}\n");
            output.Write($"dashboard: {tests.Legs.Count.ToString(CultureInfo.InvariantCulture)} test legs, {harnesses.Count.ToString(CultureInfo.InvariantCulture)} harness runs, "
                + $"{dashboard.Regressions.Count.ToString(CultureInfo.InvariantCulture)} regressions, flaky rate {(dashboard.FlakyRate * 100).ToString("0.000", CultureInfo.InvariantCulture)}%\n");
            foreach (Regression regression in dashboard.Regressions)
            {
                output.Write($"dashboard: regression: {regression.Title}\n");
            }

            return Success;
        }
        catch (DashboardInputException ex)
        {
            return Fail(error, ex.Message);
        }
        catch (IOException ex)
        {
            return Fail(error, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Fail(error, ex.Message);
        }
    }

    private static int RunSnapshotSummary(IReadOnlyList<string> args, TextWriter output, TextWriter error, TextReader? input)
    {
        string? changesPath = null;
        string? markdown = null;
        string title = "Changed snapshots";
        int maxListed = SnapshotSummary.DefaultMaxListed;
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (option is not ("--changes" or "--markdown" or "--title" or "--max-listed"))
            {
                return Fail(error, $"unknown option '{option}'");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{option} needs a value");
            }

            string value = args[++i];
            switch (option)
            {
                case "--changes":
                    changesPath = value;
                    break;
                case "--markdown":
                    markdown = value;
                    break;
                case "--title":
                    title = value;
                    break;
                default:
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxListed))
                    {
                        return Fail(error, "--max-listed needs a number");
                    }

                    break;
            }
        }

        if (changesPath is null)
        {
            return Fail(error, "--changes is required");
        }

        IReadOnlyList<string> lines;
        if (changesPath == "-")
        {
            if (input is null)
            {
                return Fail(error, "--changes - needs standard input");
            }

            lines = ReadLines(input);
        }
        else if (File.Exists(changesPath))
        {
            lines = File.ReadAllLines(changesPath);
        }
        else
        {
            return Fail(error, $"the --changes file '{changesPath}' does not exist");
        }

        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(lines);
        string text = SnapshotSummary.RenderMarkdown(changes, title, maxListed);
        if (markdown is null)
        {
            output.Write(text);
        }
        else
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(markdown));
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            TrxSummary.WriteText(markdown, text);
            output.Write($"snapshot-summary: wrote {markdown}\n");
        }

        output.Write($"snapshot-summary: {changes.Count.ToString(CultureInfo.InvariantCulture)} snapshot files changed ({SnapshotSummary.Counts(changes)})\n");
        return Success;
    }

    private static int RunBenchmarkGate(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? currentPath = null;
        string? previousPath = null;
        string? markdown = null;
        List<string> benchmarks = [];
        int limit = BenchmarkGate.DefaultLimit;
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (option is not ("--current" or "--previous" or "--benchmark" or "--limit" or "--markdown"))
            {
                return Fail(error, $"unknown option '{option}'");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{option} needs a value");
            }

            string value = args[++i];
            switch (option)
            {
                case "--current":
                    currentPath = value;
                    break;
                case "--previous":
                    previousPath = value;
                    break;
                case "--benchmark":
                    benchmarks.Add(value);
                    break;
                case "--markdown":
                    markdown = value;
                    break;
                default:
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out limit))
                    {
                        return Fail(error, "--limit needs a number");
                    }

                    break;
            }
        }

        if (currentPath is null || markdown is null || benchmarks.Count == 0)
        {
            return Fail(error, "--current, --markdown and at least one --benchmark are required");
        }

        try
        {
            SortedDictionary<string, BenchmarkValue> current = BenchmarkGate.Parse(File.ReadLines(currentPath), benchmarks);
            foreach (string benchmark in benchmarks)
            {
                if (!current.Keys.Any(name => name.StartsWith(benchmark + ".", StringComparison.Ordinal)))
                {
                    return Fail(error, $"the results of this night have no benchmark '{benchmark}'");
                }
            }

            bool hasPrevious = previousPath is not null && File.Exists(previousPath);
            SortedDictionary<string, BenchmarkValue> previous = hasPrevious ? BenchmarkGate.Parse(File.ReadLines(previousPath!), benchmarks) : [];
            IReadOnlyList<BenchmarkComparison> comparisons = BenchmarkGate.Compare(previous, current, limit);
            if (Path.GetDirectoryName(Path.GetFullPath(markdown)) is { } directory)
            {
                Directory.CreateDirectory(directory);
            }

            TrxSummary.WriteText(markdown, BenchmarkGate.RenderMarkdown(comparisons, hasPrevious, limit));
            foreach (BenchmarkComparison comparison in comparisons.Where(static c => c.Verdict is BenchmarkVerdict.Warning or BenchmarkVerdict.Regression))
            {
                output.Write($"benchmark-gate: {(comparison.Verdict == BenchmarkVerdict.Regression ? "regression" : "warning")}: {comparison.Name}\n");
            }

            int regressions = comparisons.Count(static c => c.Verdict == BenchmarkVerdict.Regression);
            output.Write($"benchmark-gate: {comparisons.Count.ToString(CultureInfo.InvariantCulture)} values, {regressions.ToString(CultureInfo.InvariantCulture)} regressions{(hasPrevious ? string.Empty : ", no previous night")}\n");
            return regressions == 0 ? Success : Regressed;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            return Fail(error, ex.Message);
        }
    }

    private static List<string> ReadLines(TextReader reader)
    {
        List<string> lines = [];
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }

    private static int RunTrxSummary(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> inputs = [];
        List<string> retries = [];
        string? html = null;
        string? markdown = null;
        string title = "Test results";
        int slowest = DefaultSlowest;
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (option is not ("--input" or "--retry" or "--html" or "--markdown" or "--title" or "--slowest"))
            {
                return Fail(error, $"unknown option '{option}'");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{option} needs a value");
            }

            string value = args[++i];
            switch (option)
            {
                case "--input":
                    inputs.Add(value);
                    break;
                case "--retry":
                    retries.Add(value);
                    break;
                case "--html":
                    html = value;
                    break;
                case "--markdown":
                    markdown = value;
                    break;
                case "--title":
                    title = value;
                    break;
                default:
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out slowest))
                    {
                        return Fail(error, "--slowest needs a number");
                    }

                    break;
            }
        }

        if (inputs.Count == 0)
        {
            return Fail(error, "--input is required");
        }

        if (html is null && markdown is null)
        {
            return Fail(error, "give --html, --markdown or both");
        }

        IReadOnlyList<TestRecord> tests;
        try
        {
            List<IReadOnlyList<TrxResult>> attempts = [TrxReader.ReadAll(inputs)];
            if (attempts[0].Count == 0)
            {
                return Fail(error, "no test results found in the --input paths");
            }

            attempts.AddRange(retries.Where(retry => File.Exists(retry) || Directory.Exists(retry)).Select(retry => TrxReader.ReadAll([retry])));
            tests = AttemptMerger.Merge(attempts);
        }
        catch (TrxFormatException ex)
        {
            return Fail(error, ex.Message);
        }

        IReadOnlyList<SuiteSummary> suites = TrxSummary.Build(tests);
        if (html is not null)
        {
            IReadOnlyList<string> written = TrxSummary.WriteHtml(suites, html, title, slowest);
            output.Write($"trx-summary: wrote {written.Count.ToString(CultureInfo.InvariantCulture)} HTML pages to {html}\n");
        }

        if (markdown is not null)
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(markdown));
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            TrxSummary.WriteText(markdown, TrxSummary.RenderMarkdown(suites, title, slowest));
            output.Write($"trx-summary: wrote {markdown}\n");
        }

        output.Write($"trx-summary: {suites.Sum(s => s.Total).ToString(CultureInfo.InvariantCulture)} tests in {suites.Count.ToString(CultureInfo.InvariantCulture)} suites, "
            + $"{suites.Sum(s => s.Failed).ToString(CultureInfo.InvariantCulture)} failed, {suites.Sum(s => s.Flaky).ToString(CultureInfo.InvariantCulture)} flaky\n");
        return Success;
    }

    private static int Fail(TextWriter error, string message)
    {
        error.Write($"powersharp-reports: {message}\n");
        return UsageError;
    }
}
