// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Reports;
using ReportsTrxSummary = PowerSharp.Reports.TrxSummary;

namespace PowerSharp.Eng.Reporting;

/// <summary>What <see cref="TrxSummary.Write"/> found and wrote.</summary>
/// <param name="Tests">The number of tests (after merging the retry attempts).</param>
/// <param name="Failed">The number of tests that failed on every attempt.</param>
/// <param name="Flaky">The number of tests that failed and then passed on the retry.</param>
/// <param name="Markdown">The Markdown text that was written or printed.</param>
/// <param name="Annotations">The failed tests as workflow commands of GitHub Actions (<see cref="TestAnnotations"/>).</param>
internal sealed record TrxSummaryResult(int Tests, int Failed, int Flaky, string Markdown, string Annotations);

/// <summary>
/// The job summary of the test results (T02.03.04, FR-PLT-053), a thin wrapper around <c>tools/reports</c> (T36.18.01):
/// the TRX files of the attempts of a run (<c>powersharp-flaky run</c> writes <c>attempt1</c> and <c>attempt2</c>) are
/// read and merged by that tool's reader, and its Markdown report (counts per suite, failed and flaky tests with the
/// first line of the message, slowest tests) is appended to the file named by <c>$GITHUB_STEP_SUMMARY</c>. The HTML
/// pages of the same results are optional. This class adds only what a CI step needs: defaults, a missing result
/// folder that is not an error (the step runs after a failed build too) and the append.
/// </summary>
internal static class TrxSummary
{
    /// <summary>The results folder of <c>powersharp-flaky run</c>, and so of the CI test step.</summary>
    public const string DefaultResults = "artifacts/test-results";

    /// <summary>The first attempt of a run: the full test run.</summary>
    public const string DefaultInput = DefaultResults + "/attempt1";

    /// <summary>The retry attempt: the failed tests once more. It does not exist when nothing failed.</summary>
    public const string DefaultRetry = DefaultResults + "/attempt2";

    /// <summary>The slowest tests listed in the summary.</summary>
    public const int Slowest = 10;

    /// <summary>Renders the summary of the given attempts, appends it to <paramref name="summaryFile"/> (or writes it to <paramref name="output"/>) and writes the HTML pages.</summary>
    /// <param name="inputs">TRX files or directories of the first attempt. Paths that do not exist are skipped.</param>
    /// <param name="retries">TRX files or directories of retry attempts, in order. Paths that do not exist are skipped.</param>
    /// <param name="title">The heading.</param>
    /// <param name="summaryFile">The file to append to, or <see langword="null"/> for standard output.</param>
    /// <param name="htmlDirectory">Where to write the HTML pages, or <see langword="null"/> for none.</param>
    /// <param name="output">Standard output.</param>
    /// <returns>The counts and the Markdown.</returns>
    /// <exception cref="TrxFormatException">A TRX file cannot be read.</exception>
    /// <exception cref="IOException">The summary file or the HTML directory cannot be written.</exception>
    public static TrxSummaryResult Write(IReadOnlyList<string> inputs, IReadOnlyList<string> retries, string title, string? summaryFile, string? htmlDirectory, TextWriter output)
    {
        List<string> existing = [.. inputs.Where(static p => File.Exists(p) || Directory.Exists(p))];
        IReadOnlyList<TrxResult> first = existing.Count == 0 ? [] : TrxReader.ReadAll(existing);

        string markdown;
        IReadOnlyList<SuiteSummary> suites = [];
        if (first.Count == 0)
        {
            markdown = "## " + ReportsTrxSummary.Markdown(title) + "\n\nNo TRX test results were found in " + string.Join(", ", inputs.Select(static p => "`" + p + "`")) + ".\n";
        }
        else
        {
            List<IReadOnlyList<TrxResult>> attempts = [first];
            attempts.AddRange(retries.Where(static p => File.Exists(p) || Directory.Exists(p)).Select(static p => TrxReader.ReadAll([p])));
            suites = ReportsTrxSummary.Build(AttemptMerger.Merge(attempts));
            markdown = ReportsTrxSummary.RenderMarkdown(suites, title, Slowest);
        }

        if (htmlDirectory is not null && suites.Count > 0)
        {
            ReportsTrxSummary.WriteHtml(suites, htmlDirectory, title, Slowest);
        }

        if (string.IsNullOrEmpty(summaryFile))
        {
            output.Write(markdown);
        }
        else
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(summaryFile));
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            // A job summary is appended to: every step of a job writes its own section.
            File.AppendAllText(summaryFile, markdown + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        return new TrxSummaryResult(suites.Sum(static s => s.Total), suites.Sum(static s => s.Failed), suites.Sum(static s => s.Flaky), markdown, TestAnnotations.Render(suites, title));
    }

    /// <summary>Formats the one status line the command prints.</summary>
    /// <param name="result">The result.</param>
    /// <returns>For example <c>summarize-trx: 120 tests, 1 failed, 0 flaky</c>.</returns>
    public static string StatusLine(TrxSummaryResult result)
    {
        return string.Create(CultureInfo.InvariantCulture, $"summarize-trx: {result.Tests} tests, {result.Failed} failed, {result.Flaky} flaky");
    }
}
