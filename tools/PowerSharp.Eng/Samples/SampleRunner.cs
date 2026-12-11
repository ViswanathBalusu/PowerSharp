// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Eng.Samples;

/// <summary>How the samples are built and run.</summary>
/// <param name="Configuration">The build configuration, for example <c>Release</c>.</param>
/// <param name="NoBuild">Run the output of an earlier build (<c>dotnet run --no-build</c>) instead of building each sample first.</param>
/// <param name="Timeout">The longest time that one build or one run of a sample may take.</param>
internal sealed record SampleRunOptions(string Configuration, bool NoBuild, TimeSpan Timeout);

/// <summary>What happened when a sample was built and run.</summary>
internal enum SampleExecutionStatus
{
    /// <summary>The sample ran to its end; <see cref="SampleExecution.ExitCode"/> says how.</summary>
    Completed,

    /// <summary>The build of the sample failed; <see cref="SampleExecution.StandardError"/> holds the build output.</summary>
    BuildFailed,

    /// <summary>The build or the run took longer than the timeout and the process tree was killed.</summary>
    TimedOut,

    /// <summary>The <c>dotnet</c> executable could not be started.</summary>
    CannotStart,
}

/// <summary>The result of building and running one sample.</summary>
internal sealed record SampleExecution(SampleExecutionStatus Status, int ExitCode, string StandardOutput, string StandardError)
{
    public static SampleExecution Completed(int exitCode, string standardOutput, string standardError)
    {
        return new SampleExecution(SampleExecutionStatus.Completed, exitCode, standardOutput, standardError);
    }
}

/// <summary>Builds (unless told not to) and runs one sample. The real one starts <c>dotnet</c>; tests replace it.</summary>
internal delegate SampleExecution SampleExecutor(SampleProject sample, SampleRunOptions options);

/// <summary>The verdict for one sample.</summary>
internal enum SampleOutcome
{
    Passed,
    Differs,
    Crashed,
    MissingExpected,
    BuildFailed,
    TimedOut,
    CannotStart,
}

/// <summary>The verdict for one sample and the text that explains it.</summary>
/// <param name="Sample">The sample.</param>
/// <param name="Outcome">The verdict.</param>
/// <param name="Detail">The first difference, the exit code with the end of the error output, or a short reason; empty when it passed.</param>
internal sealed record SampleResult(SampleProject Sample, SampleOutcome Outcome, string Detail)
{
    public bool Passed => Outcome == SampleOutcome.Passed;
}

/// <summary>Runs samples through a <see cref="SampleExecutor"/> and compares their output with the expected transcripts.</summary>
internal static class SampleRunner
{
    /// <summary>The number of lines of error output that a report shows for a failed sample.</summary>
    private const int ErrorLines = 20;

    /// <summary>Runs every sample in the given order and returns one result each; <paramref name="completed"/> sees each result as soon as it is known. A sample without an expected file is not run.</summary>
    public static IReadOnlyList<SampleResult> Run(
        IReadOnlyList<SampleProject> samples,
        SampleRunOptions options,
        SampleExecutor executor,
        Action<SampleResult>? completed = null)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(executor);

        List<SampleResult> results = [];
        foreach (SampleProject sample in samples)
        {
            SampleResult result = RunOne(sample, options, executor);
            results.Add(result);
            completed?.Invoke(result);
        }

        return results;
    }

    /// <summary>Runs one sample and compares its standard output with the sibling expected file.</summary>
    public static SampleResult RunOne(SampleProject sample, SampleRunOptions options, SampleExecutor executor)
    {
        if (!File.Exists(sample.ExpectedPath))
        {
            return new SampleResult(
                sample,
                SampleOutcome.MissingExpected,
                $"the expected transcript {Path.GetFileName(sample.ExpectedPath)} does not exist next to the project; run the sample and save its standard output there");
        }

        SampleExecution execution = executor(sample, options);
        switch (execution.Status)
        {
            case SampleExecutionStatus.BuildFailed:
                return new SampleResult(sample, SampleOutcome.BuildFailed, "the build failed" + Tail(execution.StandardOutput + "\n" + execution.StandardError));
            case SampleExecutionStatus.TimedOut:
                return new SampleResult(
                    sample,
                    SampleOutcome.TimedOut,
                    string.Create(CultureInfo.InvariantCulture, $"the sample did not finish within {options.Timeout.TotalSeconds:0} seconds") + Tail(execution.StandardOutput + "\n" + execution.StandardError));
            case SampleExecutionStatus.CannotStart:
                return new SampleResult(sample, SampleOutcome.CannotStart, "dotnet could not be started" + Tail(execution.StandardError));
        }

        if (execution.ExitCode != 0)
        {
            return new SampleResult(
                sample,
                SampleOutcome.Crashed,
                string.Create(CultureInfo.InvariantCulture, $"the sample exited with code {execution.ExitCode}") + Tail(execution.StandardError));
        }

        string expected = File.ReadAllText(sample.ExpectedPath, new UTF8Encoding(false));
        string? difference = SampleOutput.FirstDifference(
            expected,
            execution.StandardOutput,
            Path.GetFileName(sample.ExpectedPath),
            "standard output of " + Path.GetFileName(sample.ProjectPath));
        return difference is null
            ? new SampleResult(sample, SampleOutcome.Passed, string.Empty)
            : new SampleResult(sample, SampleOutcome.Differs, difference);
    }

    /// <summary>The label of an outcome in the report.</summary>
    public static string Describe(SampleOutcome outcome)
    {
        return outcome switch
        {
            SampleOutcome.Passed => "PASS",
            SampleOutcome.Differs => "FAIL (output differs)",
            SampleOutcome.Crashed => "FAIL (crashed)",
            SampleOutcome.MissingExpected => "FAIL (no expected file)",
            SampleOutcome.BuildFailed => "FAIL (build failed)",
            SampleOutcome.TimedOut => "FAIL (timed out)",
            _ => "FAIL (cannot start)",
        };
    }

    /// <summary>The last lines of the text as an indented block introduced by a colon; empty when the text is blank.</summary>
    private static string Tail(string output)
    {
        string text = SampleOutput.Normalize(output);
        if (text.Length == 0)
        {
            return string.Empty;
        }

        string[] lines = text.Split('\n');
        int skipped = Math.Max(0, lines.Length - ErrorLines);
        StringBuilder block = new();
        block.Append(":\n");
        if (skipped > 0)
        {
            block.Append(string.Create(CultureInfo.InvariantCulture, $"    ... {skipped} earlier lines omitted\n"));
        }

        for (int i = skipped; i < lines.Length; i++)
        {
            block.Append("    ").Append(lines[i]).Append('\n');
        }

        return block.ToString().TrimEnd('\n');
    }
}
