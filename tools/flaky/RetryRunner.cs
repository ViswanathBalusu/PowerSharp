using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>The settings of the <c>run</c> command.</summary>
/// <param name="Results">Directory that holds the attempt directories.</param>
/// <param name="OutFile">The outcomes JSON file.</param>
/// <param name="Summary">The Markdown report file, or null.</param>
/// <param name="MaxRetry">The most failed test methods that are retried.</param>
/// <param name="DotnetArguments">The arguments for <c>dotnet test</c> that came after <c>--</c>.</param>
/// <param name="Metadata">Run metadata for the outcomes file.</param>
internal sealed record RunOptions(string Results, string OutFile, string? Summary, int MaxRetry, IReadOnlyList<string> DotnetArguments, OutcomeMetadata Metadata)
{
    /// <summary>Gets the quarantined tests, which the run leaves out (FR-TST-461).</summary>
    public IReadOnlyList<QuarantineEntry> Quarantined { get; init; } = [];
}

/// <summary>Runs <c>dotnet test</c> twice at most: the full run, then the failed tests once more (FR-TST-460).</summary>
internal static class RetryRunner
{
    /// <summary>The exit code of Microsoft.Testing.Platform for "no test matched", which a retry filter produces in every project that has none of the failed tests.</summary>
    private const int ZeroTestsExitCode = 8;

    /// <summary>
    /// The retry runs without code coverage (tests/Directory.Build.props, T36.11.01): it runs only the failed tests, and its
    /// partial Cobertura files would sit next to those of the full run and be taken for coverage of the run.
    /// </summary>
    private const string NoCoverage = "-p:PowerSharpCoverage=false";

    /// <summary>Runs the tests and records the outcomes.</summary>
    /// <param name="options">The settings.</param>
    /// <param name="dotnet">Starts <c>dotnet</c> with the given arguments and returns its exit code.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code of the command.</returns>
    public static int Run(RunOptions options, Func<IReadOnlyList<string>, int> dotnet, TextWriter output, TextWriter error)
    {
        string attempt1 = Path.Combine(options.Results, "attempt1");
        string attempt2 = Path.Combine(options.Results, "attempt2");
        ClearDirectory(attempt1);
        ClearDirectory(attempt2);

        int exit1 = dotnet(TestArguments(options.DotnetArguments, attempt1, [], QuarantineRunner.Exclude(options.Quarantined)));
        IReadOnlyList<TrxResult> first;
        try
        {
            first = Directory.Exists(attempt1) ? TrxReader.ReadAll([attempt1]) : [];
        }
        catch (TrxFormatException ex)
        {
            error.Write($"powersharp-flaky: {ex.Message}\n");
            return exit1 != 0 ? exit1 : FlakyCli.UsageError;
        }

        if (first.Count == 0)
        {
            error.Write($"powersharp-flaky: the test run (exit code {exit1}) produced no TRX results in {attempt1}; nothing to retry.\n");
            return exit1 != 0 ? exit1 : FlakyCli.UsageError;
        }

        IReadOnlyList<TestRecord> afterFirst = AttemptMerger.Merge([first]);
        List<TestRecord> failed = [.. afterFirst.Where(t => t.Outcome == TestOutcome.Failed)];
        if (failed.Count == 0)
        {
            FlakyCli.Publish(afterFirst, 1, options.OutFile, options.Summary, options.Metadata, output, options.Quarantined);
            return exit1;
        }

        int methods = RecordOutcomes.CountRetryMethods(failed);
        if (methods > options.MaxRetry)
        {
            output.Write($"powersharp-flaky: {methods} test methods failed, more than --max-retry {options.MaxRetry}; not retried.\n");
            FlakyCli.Publish(afterFirst, 1, options.OutFile, options.Summary, options.Metadata, output, options.Quarantined);
            return FlakyCli.TestsFailed;
        }

        output.Write($"powersharp-flaky: retrying {methods} failed test methods once.\n");
        string filter = RecordOutcomes.RetryFilter(failed);
        int exit2 = dotnet(TestArguments(
            options.DotnetArguments,
            attempt2,
            [NoCoverage],
            ["--filter", filter, "--ignore-exit-code", ZeroTestsExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
        IReadOnlyList<TrxResult> second;
        try
        {
            second = Directory.Exists(attempt2) ? TrxReader.ReadAll([attempt2]) : [];
        }
        catch (TrxFormatException ex)
        {
            error.Write($"powersharp-flaky: {ex.Message}\n");
            second = [];
        }

        IReadOnlyList<TestRecord> tests = AttemptMerger.Merge([first, second]);
        FlakyCli.Publish(tests, 2, options.OutFile, options.Summary, options.Metadata, output, options.Quarantined);
        if (RecordOutcomes.CountFailed(tests) > 0)
        {
            return FlakyCli.TestsFailed;
        }

        // Every failed test passed on the retry (flaky). A retry that itself exited with an error without a failed test
        // (a crash, a timeout of the host) is not hidden.
        return exit2;
    }

    /// <summary>Builds the arguments of one <c>dotnet test</c> run: the user's arguments, the results directory of the attempt and, after <c>--</c>, the extra arguments for the test application.</summary>
    /// <param name="userArguments">The arguments after <c>--</c> of the command line; they may hold their own <c>--</c>.</param>
    /// <param name="resultsDirectory">The results directory of the attempt.</param>
    /// <param name="extraArguments">Extra arguments for <c>dotnet test</c> itself (an MSBuild property), added before the results directory.</param>
    /// <param name="applicationArguments">Arguments for the test application (the retry filter).</param>
    /// <returns>The arguments of <c>dotnet</c>.</returns>
    public static IReadOnlyList<string> TestArguments(IReadOnlyList<string> userArguments, string resultsDirectory, IReadOnlyList<string> extraArguments, IReadOnlyList<string> applicationArguments)
    {
        int separator = IndexOf(userArguments, "--");
        List<string> arguments = ["test", .. separator < 0 ? userArguments : userArguments.Take(separator), .. extraArguments, "--results-directory", resultsDirectory];
        if (separator >= 0)
        {
            arguments.Add("--");
            arguments.AddRange(userArguments.Skip(separator + 1));
        }
        else if (applicationArguments.Count > 0)
        {
            arguments.Add("--");
        }

        arguments.AddRange(applicationArguments);
        return arguments;
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return i;
            }
        }

        return -1;
    }

    private static void ClearDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
