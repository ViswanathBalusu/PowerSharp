// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Reporting;
using TrxFormatException = PowerSharp.Reports.TrxFormatException;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng summarize-trx [--input path]... [--retry path]... [--summary file] [--html dir] [--title text] [--annotate]</c>:
/// appends the Markdown summary of the test results, with the failed tests (class, method, first line of the message),
/// to the job summary of a GitHub Actions step (T02.03.04, FR-PLT-053). A thin wrapper around <c>tools/reports</c>
/// (T36.18.01). The defaults are the folders of <c>powersharp-flaky run</c>, which the CI test step uses:
/// <c>artifacts/test-results/attempt1</c> and the retry <c>artifacts/test-results/attempt2</c>. The summary goes to
/// <c>--summary</c>, else to the file named by <c>$GITHUB_STEP_SUMMARY</c>, else to standard output. Failed tests are
/// reported, not judged: the exit code is 0 unless an input cannot be read or an output cannot be written (2), because
/// the test step decides whether the job fails. Missing result folders are not an error: the step also runs after a
/// failed build. With <c>--annotate</c> the failed tests are also printed as workflow commands, which GitHub shows as annotations.
/// </summary>
internal sealed class SummarizeTrxCommand : Command
{
    public const string SummaryVariable = "GITHUB_STEP_SUMMARY";

    public override string Name => "summarize-trx";

    public override string Summary => "write the failed tests of TRX files to the GitHub job summary";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> inputs = [];
        List<string> retries = [];
        string? summaryFile = null;
        string? htmlDirectory = null;
        string title = "Test results";
        bool annotate = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is "--help" or "-h")
            {
                WriteUsage(output);
                return ExitOk;
            }

            if (arg == "--annotate")
            {
                annotate = true;
                continue;
            }

            if (arg is not ("--input" or "--retry" or "--summary" or "--html" or "--title"))
            {
                error.WriteLine($"powersharp-eng summarize-trx: unknown option '{arg}'");
                return ExitUsage;
            }

            if (i + 1 >= args.Count)
            {
                error.WriteLine($"powersharp-eng summarize-trx: {arg} needs a value");
                return ExitUsage;
            }

            string value = args[++i];
            switch (arg)
            {
                case "--input":
                    inputs.Add(value);
                    break;
                case "--retry":
                    retries.Add(value);
                    break;
                case "--summary":
                    summaryFile = value;
                    break;
                case "--html":
                    htmlDirectory = value;
                    break;
                default:
                    title = value;
                    break;
            }
        }

        if (inputs.Count == 0)
        {
            inputs.Add(TrxSummary.DefaultInput);
            if (retries.Count == 0)
            {
                retries.Add(TrxSummary.DefaultRetry);
            }
        }

        summaryFile ??= Environment.GetEnvironmentVariable(SummaryVariable);
        try
        {
            TrxSummaryResult result = TrxSummary.Write(inputs, retries, title, summaryFile, htmlDirectory, output);
            if (annotate)
            {
                output.Write(result.Annotations);
            }

            output.WriteLine(TrxSummary.StatusLine(result));
            return ExitOk;
        }
        catch (TrxFormatException exception)
        {
            error.WriteLine($"powersharp-eng summarize-trx: {exception.Message}");
            return ExitUsage;
        }
        catch (IOException exception)
        {
            error.WriteLine($"powersharp-eng summarize-trx: {exception.Message}");
            return ExitUsage;
        }
        catch (UnauthorizedAccessException exception)
        {
            error.WriteLine($"powersharp-eng summarize-trx: {exception.Message}");
            return ExitUsage;
        }
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng summarize-trx [--input <trx|dir>]... [--retry <trx|dir>]... [--summary <file>] [--html <dir>] [--title <text>] [--annotate]");
        output.WriteLine("  --input    TRX files or directories of the first attempt (default: artifacts/test-results/attempt1)");
        output.WriteLine("  --retry    TRX files or directories of a retry attempt (default: artifacts/test-results/attempt2 when no --input is given)");
        output.WriteLine("  --summary  file the Markdown is appended to (default: $GITHUB_STEP_SUMMARY, else standard output)");
        output.WriteLine("  --html     also write index.html and one page per suite into this directory");
        output.WriteLine("  --title    heading of the summary (default: Test results)");
        output.WriteLine("  --annotate  also print the failed tests as annotations of a GitHub Actions step");
        output.WriteLine("The summary is rendered by tools/reports (powersharp-reports trx-summary).");
    }
}
