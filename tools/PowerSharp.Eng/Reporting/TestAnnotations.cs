// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Reports;

namespace PowerSharp.Eng.Reporting;

/// <summary>
/// The failed tests as annotations of a GitHub Actions step (FR-PLT-053). Logs and artifacts can be read only after signing in, annotations by everybody
/// through the public API (<c>/check-runs/{job}/annotations</c>), so a failed run says there what failed. GitHub keeps ten errors of a step: nine failed
/// tests with their message, first one of each suite, then the names of the rest.
/// </summary>
internal static class TestAnnotations
{
    /// <summary>The errors of one step that GitHub keeps.</summary>
    public const int MaxErrors = 10;

    /// <summary>The characters of one annotation; GitHub cuts longer ones.</summary>
    public const int MaxCharacters = 3500;

    private const int MaxMessageCharacters = 1500;

    /// <summary>Renders the workflow commands: an error for each failed test, a warning with the flaky ones and a notice with the time of each suite.</summary>
    /// <param name="suites">The suites of the run.</param>
    /// <param name="title">The heading of the summary, for example the runtime identifier of the job.</param>
    /// <returns>One command on each line.</returns>
    public static string Render(IReadOnlyList<SuiteSummary> suites, string title)
    {
        List<TestRecord> failed = [.. suites
            .SelectMany(static suite => suite.Failures.Select(static (test, index) => (Test: test, Index: index)))
            .OrderBy(static item => item.Index)
            .ThenBy(static item => item.Test.Suite, StringComparer.Ordinal)
            .Select(static item => item.Test)];
        StringBuilder text = new();
        int single = failed.Count > MaxErrors ? MaxErrors - 1 : failed.Count;
        foreach (TestRecord test in failed.Take(single))
        {
            Append(text, "error", test.Suite + ": " + test.FullName, Message(test));
        }

        if (failed.Count > single)
        {
            Append(text, "error", Count(failed.Count - single, "more failed tests"), Names(failed.Skip(single)));
        }

        List<TestRecord> flaky = [.. suites.SelectMany(static suite => suite.FlakyTests)];
        if (flaky.Count > 0)
        {
            Append(text, "warning", Count(flaky.Count, "tests failed and passed on the retry"), Names(flaky));
        }

        if (suites.Count > 0)
        {
            StringBuilder times = new();
            foreach (SuiteSummary suite in suites.OrderByDescending(static suite => suite.Duration).ThenBy(static suite => suite.Name, StringComparer.Ordinal))
            {
                times.Append(CultureInfo.InvariantCulture, $"{suite.Name}: {suite.Total} tests, {suite.Failed} failed, {suite.Flaky} flaky, {suite.Skipped} skipped, {suite.Duration.TotalSeconds:F0} s\n");
            }

            Append(text, "notice", title, times.ToString());
        }

        return text.ToString();
    }

    private static string Count(int number, string what)
    {
        return number.ToString(CultureInfo.InvariantCulture) + " " + what;
    }

    // The message and the first place in the stack that has a file of the repository.
    private static string Message(TestRecord test)
    {
        string message = Cut((test.Message ?? "No message.").Trim(), MaxMessageCharacters);
        string? place = test.StackTrace?.Split('\n').FirstOrDefault(static line => line.Contains(".cs:line ", StringComparison.Ordinal))
            ?? test.StackTrace?.Split('\n').FirstOrDefault(static line => line.Trim().Length > 0);
        return place is null ? message : message + "\n" + place.Trim();
    }

    private static string Names(IEnumerable<TestRecord> tests)
    {
        return string.Join('\n', tests.Select(static test => test.Suite + ": " + test.FullName));
    }

    private static void Append(StringBuilder text, string level, string title, string message)
    {
        text.Append("::").Append(level).Append(" title=").Append(EscapeProperty(Cut(title, 200))).Append("::").Append(EscapeData(Cut(message.TrimEnd(), MaxCharacters))).Append('\n');
    }

    private static string Cut(string text, int length)
    {
        return text.Length > length ? text[..length] + " ..." : text;
    }

    private static string EscapeData(string text)
    {
        return text.Replace("%", "%25", StringComparison.Ordinal).Replace("\r", "%0D", StringComparison.Ordinal).Replace("\n", "%0A", StringComparison.Ordinal);
    }

    private static string EscapeProperty(string text)
    {
        return EscapeData(text).Replace(":", "%3A", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
    }
}
