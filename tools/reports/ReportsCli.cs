using System.Globalization;

namespace PowerSharp.Reports;

/// <summary>Command-line front end of <c>powersharp-reports</c>.</summary>
internal static class ReportsCli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    private const int DefaultSlowest = 10;

    private const string Usage = """
        Usage: powersharp-reports <command> [options]

        Commands:
          trx-summary   Convert TRX files into an HTML summary per suite and a Markdown job summary (FR-TST-480).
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

        The suite of a result is the TRX file name without its _<tfm>_<arch> suffix. The output is deterministic:
        the same TRX files give byte-identical summaries, HTML-escaped, without timestamps.

        Run from source:
          dotnet run --project tools/reports -c Release -- trx-summary --input artifacts/test-results --html artifacts/test-summary

        Exit codes: 0 summary written (failed tests do not change it; the test step reports them), 2 usage or input errors.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        if (args.Count == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Count == 0 ? error : output).Write(Usage + "\n");
            return args.Count == 0 ? UsageError : Success;
        }

        if (args[0] != "trx-summary")
        {
            error.Write($"powersharp-reports: unknown command '{args[0]}'. Run 'powersharp-reports help'.\n");
            return UsageError;
        }

        return RunTrxSummary(args, output, error);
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
