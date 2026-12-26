using System.Globalization;
using System.Text;
using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>An issue about a quarantined test. The title never changes, so that the workflow finds the issue of the night before.</summary>
/// <param name="Title">The title.</param>
/// <param name="Body">The Markdown text.</param>
internal sealed record QuarantineIssue(string Title, string Body);

/// <summary>Writes what a night decided: the report, the text of the pull request and the issues.</summary>
internal static class QuarantineReport
{
    /// <summary>The label of the issues.</summary>
    public const string Label = "flaky-test";

    /// <summary>Writes the report of the night.</summary>
    /// <param name="decision">The decision.</param>
    /// <returns>The Markdown text.</returns>
    public static string ToMarkdown(QuarantineDecision decision)
    {
        StringBuilder md = new();
        md.Append("## Quarantine of flaky tests\n\n");
        foreach (QuarantinedTest test in decision.Quarantined.Where(static test => test.IsOverdue))
        {
            md.Append(CultureInfo.InvariantCulture, $"- **Too old:** {Name(test.Entry.Key)} is quarantined for {test.AgeInDays} days, {QuarantineRules.MaxAgeInDays} are allowed (FR-TST-462). Fix it or remove it.\n");
        }

        foreach (QuarantinedTest test in decision.Quarantined.Where(static test => test.IsUnobserved))
        {
            md.Append("- **Did not run:** ").Append(Name(test.Entry.Key)).Append(" has no result from the job of the quarantined tests.\n");
        }

        if (!decision.Passes)
        {
            md.Append('\n');
        }

        if (decision.Quarantined.Count == 0)
        {
            md.Append("No test is quarantined.\n\n");
        }
        else
        {
            md.Append("| Suite | Test | Since | Days | Tonight | Passed in a row |\n|---|---|---|---:|---|---:|\n");
            foreach (QuarantinedTest test in decision.Quarantined)
            {
                md.Append(CultureInfo.InvariantCulture, $"| {TrxSummary.Markdown(test.Entry.Key.Suite)} | {TrxSummary.Markdown(test.Entry.Key.Test)} | {QuarantineList.Date(test.Entry.Since)} | {test.AgeInDays} | {(test.Tonight is TestOutcome tonight ? RecordOutcomes.Word(tonight) : "no result")} | {test.Passes} |\n");
            }

            md.Append('\n');
        }

        AppendChanges(md, decision);
        return md.ToString();
    }

    /// <summary>Writes the text of the pull request that changes <c>tests/quarantine.json</c>.</summary>
    /// <param name="decision">The decision.</param>
    /// <param name="runUrl">The address of the nightly run, or <see langword="null"/>.</param>
    /// <returns>The Markdown text; empty when nothing changes.</returns>
    public static string ToPullRequest(QuarantineDecision decision, string? runUrl)
    {
        if (decision.Added.Count + decision.Released.Count == 0)
        {
            return string.Empty;
        }

        StringBuilder md = new();
        md.Append("Changes `tests/quarantine.json` by the rules of spec 36 section 6.8 (FR-TST-461).\n\n");
        AppendChanges(md, decision);
        md.Append("A quarantined test does not decide any more whether `ci` and `nightly` pass. The nightly job `quarantined-tests` runs it, and its issue stays open until it is fixed.\n");
        AppendRun(md, runUrl);
        md.Append("\nThe nightly workflow opened this request with its own token, for which GitHub starts no checks: close and reopen it to run them.\n");
        return md.ToString();
    }

    /// <summary>Writes one issue for each test that is quarantined or is to be.</summary>
    /// <param name="decision">The decision.</param>
    /// <param name="runUrl">The address of the nightly run, or <see langword="null"/>.</param>
    /// <returns>The issues, ordered by test.</returns>
    public static IReadOnlyList<QuarantineIssue> Issues(QuarantineDecision decision, string? runUrl)
    {
        return [.. decision.Quarantined.Select(static test => test.Entry).Concat(decision.Added).OrderBy(static entry => entry.Key).Select(entry => Issue(entry, runUrl))];
    }

    private static QuarantineIssue Issue(QuarantineEntry entry, string? runUrl)
    {
        StringBuilder md = new();
        md.Append("The test ").Append(Name(entry.Key)).Append(" fails now and then without a change of the code: ").Append(entry.Reason).Append(".\n\n");
        md.Append(CultureInfo.InvariantCulture, $"It is quarantined since {QuarantineList.Date(entry.Since)}. Fix it or remove it by {QuarantineList.Date(entry.Since.AddDays(QuarantineRules.MaxAgeInDays))}; after that day the nightly report fails (FR-TST-462).\n\n");
        md.Append(CultureInfo.InvariantCulture, $"The nightly job `quarantined-tests` still runs it. After {QuarantineRules.PassesForRelease} nights in a row in which it passes, a pull request proposes its release. Close this issue when that is merged.\n");
        AppendRun(md, runUrl);
        return new QuarantineIssue("Flaky test: " + entry.Key.Test, md.ToString());
    }

    private static void AppendChanges(StringBuilder md, QuarantineDecision decision)
    {
        if (decision.Added.Count > 0)
        {
            md.Append("### To quarantine\n\n");
            foreach (QuarantineEntry entry in decision.Added)
            {
                md.Append("- ").Append(Name(entry.Key)).Append(": ").Append(entry.Reason).Append('\n');
            }

            md.Append('\n');
        }

        if (decision.Released.Count > 0)
        {
            md.Append("### To release\n\n");
            foreach (QuarantinedTest test in decision.Released)
            {
                md.Append("- ").Append(Name(test.Entry.Key)).Append(test.IsGone ? ": there is no such test any more" : string.Create(CultureInfo.InvariantCulture, $": passed {test.Passes} nights in a row")).Append('\n');
            }

            md.Append('\n');
        }
    }

    private static void AppendRun(StringBuilder md, string? runUrl)
    {
        if (runUrl is not null)
        {
            md.Append("\nNightly run: ").Append(runUrl).Append('\n');
        }
    }

    private static string Name(TestKey key)
    {
        return "`" + key.Test + "` (" + key.Suite + ")";
    }
}
