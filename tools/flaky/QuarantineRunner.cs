using System.Globalization;
using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>
/// Runs the quarantined tests, and nothing else (FR-TST-461). Each runs once, without a retry: a test that needs one is not stable. Whatever they do, the
/// result is a file of outcomes and not a failed job, and a test without a result is in that file too.
/// </summary>
internal static class QuarantineRunner
{
    /// <summary>The exit code of Microsoft.Testing.Platform when no test matches the filter.</summary>
    private const int ZeroTestsExitCode = 8;

    private static readonly string[] s_projectFolders = ["tests", "tools"];

    /// <summary>Selects everything but the quarantined tests, for the gating run.</summary>
    /// <param name="entries">The quarantined tests.</param>
    /// <returns>The arguments of the test application; none when no test is quarantined.</returns>
    public static IReadOnlyList<string> Exclude(IReadOnlyList<QuarantineEntry> entries)
    {
        return entries.Count == 0 ? [] : ["--filter", string.Join('&', entries.Select(static entry => "FullyQualifiedName!=" + RecordOutcomes.EscapeFilterValue(entry.Key.Test)))];
    }

    /// <summary>Runs the quarantined tests of each suite.</summary>
    /// <param name="entries">The quarantined tests.</param>
    /// <param name="root">The repository; the project of a suite is below <c>tests</c> or <c>tools</c>.</param>
    /// <param name="results">The directory for the results; cleared first.</param>
    /// <param name="dotnetArguments">Further arguments of <c>dotnet test</c>.</param>
    /// <param name="dotnet">Starts <c>dotnet</c> with the given arguments and returns its exit code.</param>
    /// <param name="output">Standard output.</param>
    /// <returns>One record for each result, and one for each entry without a result.</returns>
    /// <exception cref="TrxFormatException">A TRX file cannot be read.</exception>
    public static IReadOnlyList<TestRecord> Run(
        IReadOnlyList<QuarantineEntry> entries,
        string root,
        string results,
        IReadOnlyList<string> dotnetArguments,
        Func<IReadOnlyList<string>, int> dotnet,
        TextWriter output)
    {
        if (Directory.Exists(results))
        {
            Directory.Delete(results, recursive: true);
        }

        List<TestRecord> records = [];
        foreach (IGrouping<string, QuarantineEntry> suite in entries.GroupBy(static entry => entry.Key.Suite).OrderBy(static suite => suite.Key, StringComparer.Ordinal))
        {
            string? project = FindProject(root, suite.Key);
            IReadOnlyList<TestRecord> found = [];
            int exit = ZeroTestsExitCode;
            if (project is null)
            {
                output.Write($"powersharp-flaky: there is no project {suite.Key}.\n");
            }
            else
            {
                string folder = Path.Combine(results, suite.Key);
                string filter = string.Join('|', suite.Select(static entry => "FullyQualifiedName=" + RecordOutcomes.EscapeFilterValue(entry.Key.Test)));
                exit = dotnet(RetryRunner.TestArguments(["--project", project, .. dotnetArguments], folder, [], ["--filter", filter]));
                found = Directory.Exists(folder) && TrxReader.FindFiles(folder).Count > 0 ? AttemptMerger.Merge([TrxReader.ReadAll([folder])]) : [];
            }

            records.AddRange(found);
            HashSet<string> seen = [.. found.Select(RecordOutcomes.MethodName)];
            foreach (QuarantineEntry entry in suite.Where(entry => !seen.Contains(entry.Key.Test)))
            {
                // The suite ran and has no such test, or it did not get so far. Only the first is a reason to take the test off the list.
                bool gone = exit is ZeroTestsExitCode || (exit == 0 && found.Count > 0);
                int dot = entry.Key.Test.LastIndexOf('.');
                string name = entry.Key.Test[(dot + 1)..];
                TestOutcome outcome = gone ? TestOutcome.NotRun : TestOutcome.Failed;
                string? message = gone ? null : string.Create(CultureInfo.InvariantCulture, $"The test run ended with exit code {exit} and has no result of this test.");
                records.Add(new TestRecord(suite.Key, dot < 0 ? string.Empty : entry.Key.Test[..dot], name, name, outcome, [outcome], TimeSpan.Zero, message, null));
            }
        }

        return records;
    }

    private static string? FindProject(string root, string suite)
    {
        return s_projectFolders
            .Select(folder => Path.Combine(root, folder, suite, suite + ".csproj"))
            .FirstOrDefault(File.Exists);
    }
}
