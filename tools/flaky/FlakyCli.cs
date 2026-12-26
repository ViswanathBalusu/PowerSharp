using System.Globalization;
using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>Command-line front end of <c>powersharp-flaky</c>.</summary>
internal static class FlakyCli
{
    /// <summary>Exit code for success: no test failed on every attempt.</summary>
    public const int Success = 0;

    /// <summary>Exit code when a test failed on every attempt (FR-TST-463).</summary>
    public const int TestsFailed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    /// <summary>The default for <c>--max-retry</c>.</summary>
    public const int DefaultMaxRetry = 100;

    private const string Usage = """
        Usage: powersharp-flaky <command> [options]

        Commands:
          run              Run `dotnet test`, retry each failed test once, record the outcomes (FR-TST-460, FR-TST-463).
          record           Classify the TRX files of the attempts of a run and record the outcomes.
          run-quarantined  Run the quarantined tests only, for the record (FR-TST-461).
          quarantine       Decide which tests are quarantined and which are released (FR-TST-461, FR-TST-462).
          help             Show this text.

        An outcome is passed, skipped, failed (the test failed on every attempt) or flaky (it failed, then passed on
        the retry). Flaky tests are reported separately and do not fail the run; a test that fails on both attempts does.
        Retries never hide a crash: when a test run exits with an error and no failed test explains it, that exit
        code is the result.

        run [options] -- <dotnet test arguments>
          Everything after -- is given to `dotnet test`, for example:
            dotnet run --project tools/flaky -c Release -- run --out artifacts/test-results/outcomes.json -- --solution PowerSharp.slnx -c Release --no-build
          Attempt 1 runs with --results-directory <results>/attempt1. When tests failed, attempt 2 runs the same command with
          --results-directory <results>/attempt2 and a filter that selects the failed test methods
          (a data-driven test is retried with all its rows); projects without a matching test are not an error.
          The retry runs without code coverage (-p:PowerSharpCoverage=false), so the Cobertura files of the run come from attempt 1 only.
          --results <dir>     Where the attempt directories go. Default: artifacts/test-results. The attempt directories are cleared first.
          --max-retry <n>     More failed test methods than this are not retried (a failure of that size is not flakiness).
                              Default: 100.
          --quarantine <file> Leaves out the tests of this file (tests/quarantine.json) and lists them in the output and the summary; the nightly job
                              of the quarantined tests runs them. Not together with a --filter of your own.

        record [options]
          --attempt <trx|dir> The TRX files of one attempt (repeatable, in attempt order; the first is the full run).

        Options of both commands:
          --out <file>        Write the outcomes of the run as JSON (powersharp-test-outcomes/1). Default for run: <results>/outcomes.json.
          --summary <file>    Write the Markdown report of the retried tests (append it to $GITHUB_STEP_SUMMARY in CI).
          --run-id <text>     Run identifier to store in the JSON file, for example $GITHUB_RUN_ID.
          --commit <text>     Commit to store in the JSON file, for example $GITHUB_SHA.
          --omit-passed       Leave the passed tests out of the JSON file (the totals still count them).

        The JSON file is deterministic: it holds no time and no machine data, only what the TRX files and the options say.
        Exit codes: 0 no test failed on every attempt, 1 at least one did, 2 usage or input errors; run also passes through the
        exit code of a test run that failed without a failed test.


        """ + QuarantineCli.Usage;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="dotnet">Starts <c>dotnet</c> with the given arguments and returns its exit code; replaced in tests.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, Func<IReadOnlyList<string>, int> dotnet)
    {
        if (args.Count == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Count == 0 ? error : output).Write(Usage + "\n");
            return args.Count == 0 ? UsageError : Success;
        }

        if (args[0] is "run-quarantined" or "quarantine")
        {
            return QuarantineCli.Run(args, output, error, dotnet);
        }

        if (args[0] is not ("run" or "record"))
        {
            return Fail(error, $"unknown command '{args[0]}'. Run 'powersharp-flaky help'.");
        }

        bool isRun = args[0] == "run";
        List<string> attempts = [];
        List<string> dotnetArguments = [];
        string? results = null;
        string? outFile = null;
        string? summary = null;
        string? runId = null;
        string? commit = null;
        string? quarantine = null;
        bool omitPassed = false;
        int maxRetry = DefaultMaxRetry;
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (option == "--")
            {
                if (!isRun)
                {
                    return Fail(error, "-- is only for the run command");
                }

                dotnetArguments.AddRange(args.Skip(i + 1));
                break;
            }

            if (option == "--omit-passed")
            {
                omitPassed = true;
                continue;
            }

            bool known = option is "--out" or "--summary" or "--run-id" or "--commit" || (isRun && option is "--results" or "--max-retry" or "--quarantine") || (!isRun && option == "--attempt");
            if (!known)
            {
                return Fail(error, $"unknown option '{option}' for {args[0]}");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{option} needs a value");
            }

            string value = args[++i];
            switch (option)
            {
                case "--attempt":
                    attempts.Add(value);
                    break;
                case "--results":
                    results = value;
                    break;
                case "--out":
                    outFile = value;
                    break;
                case "--summary":
                    summary = value;
                    break;
                case "--run-id":
                    runId = value;
                    break;
                case "--commit":
                    commit = value;
                    break;
                case "--quarantine":
                    quarantine = value;
                    break;
                default:
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxRetry))
                    {
                        return Fail(error, "--max-retry needs a number");
                    }

                    break;
            }
        }

        OutcomeMetadata metadata = new(runId, commit, omitPassed);
        if (!isRun)
        {
            return Record(attempts, outFile, summary, metadata, output, error);
        }

        results ??= Path.Combine("artifacts", "test-results");
        outFile ??= Path.Combine(results, "outcomes.json");
        IReadOnlyList<QuarantineEntry> quarantined;
        try
        {
            quarantined = quarantine is null ? [] : QuarantineList.Read(quarantine);
        }
        catch (QuarantineFormatException ex)
        {
            return Fail(error, ex.Message);
        }

        // The platform takes one filter only.
        return quarantined.Count > 0 && dotnetArguments.Contains("--filter")
            ? Fail(error, "--quarantine does not go together with a --filter for dotnet test")
            : RetryRunner.Run(new RunOptions(results, outFile, summary, maxRetry, dotnetArguments, metadata) { Quarantined = quarantined }, dotnet, output, error);
    }

    /// <summary>Writes the outcomes file and the summary, and prints the report; shared by <c>record</c> and <c>run</c>.</summary>
    /// <param name="tests">The merged tests.</param>
    /// <param name="attempts">The number of attempts made.</param>
    /// <param name="outFile">The JSON file, or null for none.</param>
    /// <param name="summary">The Markdown file, or null for none.</param>
    /// <param name="metadata">Run metadata.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="quarantined">The tests that were left out of the run.</param>
    public static void Publish(IReadOnlyList<TestRecord> tests, int attempts, string? outFile, string? summary, OutcomeMetadata metadata, TextWriter output, IReadOnlyList<QuarantineEntry>? quarantined = null)
    {
        foreach (TestRecord test in tests.Where(t => t.Outcome == TestOutcome.Failed))
        {
            output.Write($"failed: {test.Suite} {test.FullName}\n");
        }

        foreach (TestRecord test in tests.Where(t => t.Outcome == TestOutcome.Flaky))
        {
            output.Write($"flaky: {test.Suite} {test.FullName}\n");
        }

        foreach (QuarantineEntry entry in quarantined ?? [])
        {
            output.Write($"quarantined, not part of this run: {entry.Key.Suite} {entry.Key.Test}\n");
        }

        output.Write(string.Create(
            CultureInfo.InvariantCulture,
            $"outcomes: {tests.Count} tests, {tests.Count(t => t.Outcome == TestOutcome.Passed)} passed, {tests.Count(t => t.Outcome == TestOutcome.Failed)} failed, {tests.Count(t => t.Outcome == TestOutcome.Flaky)} flaky, {tests.Count(t => t.Outcome == TestOutcome.Skipped)} skipped\n"));
        if (outFile is not null)
        {
            WriteFile(outFile, RecordOutcomes.ToJson(tests, attempts, metadata));
            output.Write($"outcomes: wrote {outFile}\n");
        }

        if (summary is not null)
        {
            WriteFile(summary, RecordOutcomes.ToMarkdown(tests) + RecordOutcomes.LeftOutMarkdown(quarantined ?? []));
        }
    }

    private static int Record(List<string> attempts, string? outFile, string? summary, OutcomeMetadata metadata, TextWriter output, TextWriter error)
    {
        if (attempts.Count == 0)
        {
            return Fail(error, "--attempt is required");
        }

        try
        {
            List<IReadOnlyList<TrxResult>> results = [.. attempts.Select(attempt => TrxReader.ReadAll([attempt]))];
            if (results[0].Count == 0)
            {
                return Fail(error, "no test results found in the first --attempt");
            }

            IReadOnlyList<TestRecord> tests = AttemptMerger.Merge(results);
            Publish(tests, attempts.Count, outFile, summary, metadata, output);
            return RecordOutcomes.CountFailed(tests) > 0 ? TestsFailed : Success;
        }
        catch (TrxFormatException ex)
        {
            return Fail(error, ex.Message);
        }
    }

    /// <summary>Writes a text file and makes its directory.</summary>
    /// <param name="path">The file.</param>
    /// <param name="text">The text.</param>
    public static void WriteFile(string path, string text)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        TrxSummary.WriteText(path, text);
    }

    /// <summary>Reports a usage or input error.</summary>
    /// <param name="error">Standard error.</param>
    /// <param name="message">What is wrong.</param>
    /// <returns>The exit code.</returns>
    public static int Fail(TextWriter error, string message)
    {
        error.Write($"powersharp-flaky: {message}\n");
        return UsageError;
    }
}
