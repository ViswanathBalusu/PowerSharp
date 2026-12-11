// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Samples;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng run-samples [--configuration &lt;c&gt;] [--no-build] [--samples &lt;dir&gt;] [--timeout &lt;seconds&gt;]</c>: runs every
/// <c>samples/**/*.csproj</c> and compares its standard output with the sibling <c>&lt;Name&gt;.expected.txt</c> transcript (the
/// "CI runs the sample and checks its output" of the sample tasks). Line endings and whitespace at the end of the text do not
/// count. A sample that differs, crashes, does not build, does not finish or has no expected file fails the run (exit code 1).
/// </summary>
internal sealed class RunSamplesCommand : Command
{
    /// <summary>The default time limit of one build or run, in seconds.</summary>
    public const int DefaultTimeoutSeconds = 300;

    private readonly SampleExecutor _executor;

    public RunSamplesCommand()
        : this(DotnetSampleExecutor.Execute)
    {
    }

    /// <summary>Creates the command with another way to build and run a sample (tests pass a fake that starts no process).</summary>
    public RunSamplesCommand(SampleExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(executor);
        _executor = executor;
    }

    public override string Name => "run-samples";

    public override string Summary => "run the samples and compare their output with the expected transcripts";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string configuration = "Release";
        bool noBuild = false;
        string? samplesFolder = null;
        int timeoutSeconds = DefaultTimeoutSeconds;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--no-build":
                    noBuild = true;
                    break;
                case "--configuration" or "-c" or "--samples" or "--timeout":
                    if (i + 1 >= args.Count)
                    {
                        error.WriteLine($"powersharp-eng run-samples: {arg} needs a value");
                        return ExitUsage;
                    }

                    i++;
                    string value = args[i];
                    if (arg == "--samples")
                    {
                        samplesFolder = value;
                    }
                    else if (arg == "--timeout")
                    {
                        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out timeoutSeconds) || timeoutSeconds < 1)
                        {
                            error.WriteLine($"powersharp-eng run-samples: --timeout needs a whole number of seconds, not '{value}'");
                            return ExitUsage;
                        }
                    }
                    else
                    {
                        configuration = value;
                    }

                    break;
                default:
                    error.WriteLine($"powersharp-eng run-samples: unknown argument '{arg}'");
                    return ExitUsage;
            }
        }

        if (samplesFolder is null)
        {
            string? root = SampleDiscovery.FindRepositoryRoot(Directory.GetCurrentDirectory());
            if (root is null)
            {
                error.WriteLine("powersharp-eng run-samples: PowerSharp.slnx was not found above the current directory; run from the repository or pass --samples");
                return ExitUsage;
            }

            samplesFolder = Path.Combine(root, "samples");
        }

        if (!Directory.Exists(samplesFolder))
        {
            error.WriteLine($"powersharp-eng run-samples: the samples folder '{samplesFolder}' does not exist");
            return ExitUsage;
        }

        IReadOnlyList<SampleProject> samples = SampleDiscovery.Find(samplesFolder);
        SampleRunOptions options = new(configuration, noBuild, TimeSpan.FromSeconds(timeoutSeconds));
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"run-samples: {samples.Count} samples, configuration {configuration}, {(noBuild ? "no build" : "build first")}"));

        IReadOnlyList<SampleResult> results = SampleRunner.Run(samples, options, _executor, result => Report(result, output));

        int failed = results.Count(static result => !result.Passed);
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"run-samples: {results.Count} samples, {results.Count - failed} passed, {failed} failed"));
        return failed == 0 ? ExitOk : ExitFindings;
    }

    private static void Report(SampleResult result, TextWriter output)
    {
        output.WriteLine($"{SampleRunner.Describe(result.Outcome)} {result.Sample.Name}");
        if (result.Detail.Length == 0)
        {
            return;
        }

        foreach (string line in result.Detail.Split('\n'))
        {
            output.WriteLine("    " + line);
        }
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng run-samples [--configuration <c>] [--no-build] [--samples <dir>] [--timeout <seconds>]");
        output.WriteLine("  --configuration, -c <c>   the build configuration of the samples (default: Release)");
        output.WriteLine("  --no-build                run the output of an earlier build of the samples (dotnet run --no-build); without it each sample is built first");
        output.WriteLine("  --samples <dir>           the folder searched for *.csproj (default: samples at the repository root)");
        output.WriteLine("  --timeout <seconds>       the longest time of one build or run of a sample (default: 300)");
        output.WriteLine();
        output.WriteLine("Every samples/**/<Name>.csproj is run with its folder as the working directory and its standard output is compared with");
        output.WriteLine("<Name>.expected.txt next to it. Line endings and whitespace at the end of the text are ignored. The first difference is");
        output.WriteLine("printed as a unified-style hunk. A sample that differs, exits with a code other than 0, fails to build, does not finish");
        output.WriteLine("in time or has no expected file fails the run: exit code 1 (2 for a usage error).");
    }
}
