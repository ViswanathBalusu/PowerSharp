using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>Metadata of a recorded run. Nothing here is read from the clock or the environment, so the same inputs give the same file.</summary>
/// <param name="RunId">Identifier of the CI run, written to the file when given.</param>
/// <param name="Commit">Commit that was tested, written to the file when given.</param>
/// <param name="OmitPassed">Leave out the passed tests; the totals still count them.</param>
internal sealed record OutcomeMetadata(string? RunId, string? Commit, bool OmitPassed);

/// <summary>
/// Stores the outcomes of a test run (spec 36 section 6.8, FR-TST-460, FR-TST-463): every test is passed, failed
/// (failed in every attempt), flaky (failed, then passed on the retry) or skipped. The nightly job reads the
/// last 20 of these files per test (<see cref="QuarantineRules"/>).
/// </summary>
internal static class RecordOutcomes
{
    /// <summary>The value of the <c>schema</c> property of the JSON file.</summary>
    public const string Schema = "powersharp-test-outcomes/1";

    private const int MaxMessageCharacters = 2000;

    /// <summary>Gets the number of tests that did not pass in the end (failed in every attempt).</summary>
    /// <param name="tests">The merged tests.</param>
    /// <returns>The count; a run with a count above zero fails (FR-TST-463).</returns>
    public static int CountFailed(IEnumerable<TestRecord> tests)
    {
        return tests.Count(t => t.Outcome == TestOutcome.Failed);
    }

    /// <summary>Renders the outcomes of a run as indented JSON with <c>\n</c> line ends. The tests are written in the order given, which is the order of <see cref="AttemptMerger.Merge"/>: suite, class and name (ordinal).</summary>
    /// <param name="tests">The merged tests of the run.</param>
    /// <param name="attempts">The number of attempts the run made.</param>
    /// <param name="metadata">Run identification and options.</param>
    /// <returns>The JSON text, with a final line end.</returns>
    public static string ToJson(IReadOnlyList<TestRecord> tests, int attempts, OutcomeMetadata metadata)
    {
        using MemoryStream stream = new();
        JsonWriterOptions options = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (Utf8JsonWriter json = new(stream, options))
        {
            json.WriteStartObject();
            json.WriteString("schema", Schema);
            json.WriteStartObject("run");
            if (metadata.RunId is not null)
            {
                json.WriteString("id", metadata.RunId);
            }

            if (metadata.Commit is not null)
            {
                json.WriteString("commit", metadata.Commit);
            }

            json.WriteNumber("attempts", attempts);
            json.WriteEndObject();

            json.WriteStartObject("summary");
            json.WriteNumber("total", tests.Count);
            json.WriteNumber("passed", tests.Count(t => t.Outcome == TestOutcome.Passed));
            json.WriteNumber("failed", tests.Count(t => t.Outcome == TestOutcome.Failed));
            json.WriteNumber("flaky", tests.Count(t => t.Outcome == TestOutcome.Flaky));
            json.WriteNumber("skipped", tests.Count(t => t.Outcome == TestOutcome.Skipped));
            json.WriteEndObject();

            json.WriteStartArray("tests");
            foreach (TestRecord test in tests)
            {
                if (metadata.OmitPassed && test.Outcome == TestOutcome.Passed)
                {
                    continue;
                }

                json.WriteStartObject();
                json.WriteString("suite", test.Suite);
                json.WriteString("test", test.FullName);
                if (MethodName(test) != test.FullName)
                {
                    // The rows of a data-driven test and tests with a display name: the quarantine works by method.
                    json.WriteString("method", MethodName(test));
                }

                json.WriteString("outcome", Word(test.Outcome));
                json.WriteStartArray("attempts");
                foreach (TestOutcome attempt in test.Attempts)
                {
                    json.WriteStringValue(Word(attempt));
                }

                json.WriteEndArray();
                if (test.Message is not null && test.Outcome is TestOutcome.Failed or TestOutcome.Flaky)
                {
                    json.WriteString("message", test.Message.Length > MaxMessageCharacters ? test.Message[..MaxMessageCharacters] : test.Message);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Renders the flaky report as Markdown for the job summary: the tests that failed twice, then the flaky tests.</summary>
    /// <param name="tests">The merged tests of the run.</param>
    /// <returns>The Markdown text.</returns>
    public static string ToMarkdown(IReadOnlyList<TestRecord> tests)
    {
        List<TestRecord> failed = [.. tests.Where(t => t.Outcome == TestOutcome.Failed)];
        List<TestRecord> flaky = [.. tests.Where(t => t.Outcome == TestOutcome.Flaky)];
        StringBuilder md = new();
        md.Append("## Retried tests\n\n");
        if (failed.Count == 0 && flaky.Count == 0)
        {
            md.Append("No test failed in this run.\n");
            return md.ToString();
        }

        AppendTable(md, "Failed on every attempt (the run fails)", failed);
        AppendTable(md, "Flaky: failed, then passed on the retry (reported, the run passes)", flaky);
        return md.ToString();
    }

    /// <summary>Renders the tests that a run left out because they are quarantined, so that nobody takes the run for a run of all tests.</summary>
    /// <param name="entries">The quarantined tests.</param>
    /// <returns>The Markdown text; empty when there are none.</returns>
    public static string LeftOutMarkdown(IReadOnlyList<QuarantineEntry> entries)
    {
        return entries.Count == 0 ? string.Empty : "\n### Quarantined, not part of this run\n\nThe nightly job `quarantined-tests` runs them (tests/quarantine.json).\n\n"
            + string.Concat(entries.Select(static entry => $"- `{entry.Key.Test}` ({entry.Key.Suite}), since {QuarantineList.Date(entry.Since)}\n"));
    }

    /// <summary>Builds the Microsoft.Testing.Platform filter that selects the given failed tests for the retry: one <c>FullyQualifiedName</c> term per test method, joined with <c>|</c>.</summary>
    /// <param name="tests">The failed tests of the first attempt.</param>
    /// <returns>The filter expression; a data-driven test is retried with all its rows.</returns>
    public static string RetryFilter(IEnumerable<TestRecord> tests)
    {
        return string.Join('|', tests
            .Select(MethodName)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(name => "FullyQualifiedName=" + EscapeFilterValue(name)));
    }

    /// <summary>Gets the full name of the method of a test, by which the test platform selects it.</summary>
    /// <param name="test">The test.</param>
    /// <returns>The class, a dot and the method.</returns>
    public static string MethodName(TestRecord test)
    {
        return test.ClassName.Length == 0 ? test.MethodName : test.ClassName + "." + test.MethodName;
    }

    /// <summary>Renders the outcomes of the quarantined tests as Markdown for the job summary.</summary>
    /// <param name="tests">The quarantined tests.</param>
    /// <returns>The Markdown text.</returns>
    public static string ToQuarantinedMarkdown(IReadOnlyList<TestRecord> tests)
    {
        StringBuilder md = new();
        md.Append("## Quarantined tests\n\n");
        if (tests.Count == 0)
        {
            return md.Append("No test is quarantined.\n").ToString();
        }

        foreach (IGrouping<TestOutcome, TestRecord> group in tests.GroupBy(static test => test.Outcome).OrderByDescending(static group => group.Key == TestOutcome.Failed))
        {
            AppendTable(md, char.ToUpperInvariant(Word(group.Key)[0]) + Word(group.Key)[1..], [.. group]);
        }

        return md.ToString();
    }

    /// <summary>Gets the number of distinct test methods the retry would run.</summary>
    /// <param name="tests">The failed tests of the first attempt.</param>
    /// <returns>The count.</returns>
    public static int CountRetryMethods(IEnumerable<TestRecord> tests)
    {
        return tests.Select(t => t.ClassName + "." + t.MethodName).Distinct(StringComparer.Ordinal).Count();
    }

    /// <summary>The lower-case word of an outcome as written to the JSON file.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The word.</returns>
    public static string Word(TestOutcome outcome)
    {
        return outcome switch
        {
            TestOutcome.Passed => "passed",
            TestOutcome.Failed => "failed",
            TestOutcome.Flaky => "flaky",
            TestOutcome.Skipped => "skipped",
            _ => "notrun",
        };
    }

    /// <summary>Escapes a value of a test filter.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The value with a backslash before each character that the filter would read as its own.</returns>
    public static string EscapeFilterValue(string value)
    {
        StringBuilder escaped = new(value.Length + 4);
        foreach (char c in value)
        {
            if (c is '\\' or '(' or ')' or '&' or '|' or '=' or '!' or '~')
            {
                escaped.Append('\\');
            }

            escaped.Append(c);
        }

        return escaped.ToString();
    }

    private static void AppendTable(StringBuilder md, string heading, List<TestRecord> tests)
    {
        if (tests.Count == 0)
        {
            return;
        }

        md.Append("### ").Append(heading).Append(" (").Append(tests.Count.ToString(CultureInfo.InvariantCulture)).Append(")\n\n| Suite | Test | Attempts |\n|---|---|---|\n");
        foreach (TestRecord test in tests)
        {
            md.Append("| ").Append(TrxSummary.Markdown(test.Suite)).Append(" | ").Append(TrxSummary.Markdown(test.FullName)).Append(" | ")
                .Append(string.Join(", ", test.Attempts.Select(Word))).Append(" |\n");
        }

        md.Append('\n');
    }
}
