// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Fuzz.Workers;

namespace PowerSharp.Fuzz;

/// <summary>
/// Entry point and command line of the fuzzer (spec 36 section 4.10): <c>list</c>, <c>smoke</c> (the PR run of FR-TST-218) and <c>run</c>
/// (a long campaign such as the nightly run), plus the internal <c>worker</c> command that runs inputs in a child process
/// (<see cref="WorkerServer"/>, FR-TST-217).
/// </summary>
internal static class Program
{
    /// <summary>Exit code when no target produced a finding.</summary>
    public const int Success = 0;

    /// <summary>Exit code when at least one target produced a finding.</summary>
    public const int FindingsFound = 1;

    /// <summary>Exit code for bad arguments.</summary>
    public const int UsageError = 2;

    /// <summary>The seed of <c>smoke</c> and <c>run</c> when none is given: a fixed seed keeps the PR smoke run repeatable.</summary>
    public const long DefaultSeed = 1;

    /// <summary>The duration of <c>run</c> when none is given: the nightly minimum of FR-TST-218.</summary>
    public static readonly TimeSpan DefaultRunDuration = TimeSpan.FromMinutes(10);

    private const string Usage = """
        Usage: PowerSharp.Fuzz <command> [options]

        Commands:
          list                 List the registered targets with their input formats.
          smoke                Run every target (or those named with --target) for 30 seconds or 100,000 inputs,
                               whichever comes first (the PR smoke run of FR-TST-218).
          run <target>...      Run the named targets for 10 minutes each with no input limit (a nightly campaign).
          help                 Show this text.

        Options of smoke and run:
          --target <name>      Run only this target (repeatable; smoke only, run names its targets directly).
          --seed <n>           Seed of the random generator. Default: 1. The same seed, options and engine version
                               produce the same inputs.
          --inputs <n>         Most inputs per target, seeds included.
          --seconds <n>        Most seconds per target.
          --max-length <n>     Longest input in bytes. Default: 4096.
          --findings <dir>     Write each finding to <dir>/<target>/<signature-hash>/ (input.bin, stack.txt, meta.json;
                               SR-TST-006). minimized.bin follows with the minimizer (T36.06.07).
          --in-process         Run the inputs in this process instead of worker processes (for debugging a target).

        Every input runs inside an operation scope with ResourceLimits.Untrusted, in a worker process that the tool
        starts with the internal 'worker' command (FR-TST-217). A watchdog kills a worker that hangs past the time
        budget plus a grace of 1 s or grows past the memory budget; a worker that crashes, overflows its stack or is
        killed becomes a finding for its input, and the next input starts a new worker.
        Exit codes: 0 no finding, 1 at least one finding, 2 usage errors.
        """;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        if (args.Length > 0 && args[0] == WorkerServer.Command)
        {
            // Standard input and output carry the frames of the worker protocol: a target that reads or writes the console must not
            // touch them.
            using var input = new BufferedStream(Console.OpenStandardInput());
            Stream output = Console.OpenStandardOutput();
            Console.SetIn(TextReader.Null);
            Console.SetOut(TextWriter.Null);
            return WorkerServer.Run(args, input, output, Console.Error);
        }

        return Run(args, Console.Out, Console.Error, TargetRegistry.CreateDefault(), WorkerOptions.DefaultRegistry);
    }

    /// <summary>Runs a command.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The targets.</param>
    /// <param name="workerRegistry">
    /// The name of the registry that worker processes load the same targets from (<see cref="WorkerOptions.Registry"/>), or
    /// <see langword="null"/> to run every input in this process (a registry that a worker cannot name, as in tests).
    /// </param>
    /// <returns>The exit code.</returns>
    internal static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry, string? workerRegistry = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(registry);

        if (args.Count == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Count == 0 ? error : output).Write(Usage + "\n");
            return args.Count == 0 ? UsageError : Success;
        }

        switch (args[0])
        {
            case "list":
                if (args.Count > 1)
                {
                    return Fail(error, "list takes no options.");
                }

                foreach (IFuzzTarget target in registry.Targets)
                {
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{target.Name}\t{target.InputFormat}"));
                }

                return Success;

            case "smoke":
            case "run":
                return RunCampaigns(args, output, error, registry, workerRegistry);

            default:
                return Fail(error, $"unknown command '{args[0]}'. Run 'PowerSharp.Fuzz help'.");
        }
    }

    private static int RunCampaigns(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry, string? workerRegistry)
    {
        bool isSmoke = args[0] == "smoke";
        List<string> names = [];
        long seed = DefaultSeed;
        long? inputs = null;
        double? seconds = null;
        int maxLength = FuzzCampaignOptions.DefaultMaxInputLength;
        string? findingsRoot = null;
        bool inProcess = workerRegistry is null;

        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (isSmoke)
                {
                    return Fail(error, $"unexpected argument '{arg}'; smoke selects targets with --target.");
                }

                names.Add(arg);
                continue;
            }

            if (arg == "--in-process")
            {
                inProcess = true;
                continue;
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{arg} needs a value.");
            }

            string value = args[++i];
            bool valid = true;
            switch (arg)
            {
                case "--target" when isSmoke:
                    names.Add(value);
                    break;
                case "--seed":
                    valid = long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out seed);
                    break;
                case "--inputs":
                    valid = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long count) && count > 0;
                    inputs = count;
                    break;
                case "--seconds":
                    valid = double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double duration) && duration > 0 && duration <= TimeSpan.MaxValue.TotalSeconds / 2;
                    seconds = duration;
                    break;
                case "--max-length":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxLength) && maxLength > 0;
                    break;
                case "--findings":
                    findingsRoot = value;
                    break;
                default:
                    return Fail(error, $"unknown option '{arg}'.");
            }

            if (!valid)
            {
                return Fail(error, $"{arg} has the invalid value '{value}'.");
            }
        }

        if (!isSmoke && names.Count == 0)
        {
            return Fail(error, "run needs at least one target name. Run 'PowerSharp.Fuzz list'.");
        }

        List<IFuzzTarget> targets = [];
        foreach (string name in names.Distinct(StringComparer.Ordinal))
        {
            if (!registry.TryGet(name, out IFuzzTarget? target))
            {
                return Fail(error, $"unknown target '{name}'. Run 'PowerSharp.Fuzz list'.");
            }

            targets.Add(target);
        }

        if (targets.Count == 0)
        {
            targets.AddRange(registry.Targets);
        }

        var options = new FuzzCampaignOptions
        {
            Seed = seed,
            MaxInputs = inputs ?? (isSmoke ? FuzzCampaignOptions.DefaultMaxInputs : long.MaxValue),
            MaxDuration = seconds is { } limit ? TimeSpan.FromSeconds(limit) : isSmoke ? FuzzCampaignOptions.DefaultMaxDuration : DefaultRunDuration,
            MaxInputLength = maxLength,
            Workers = inProcess ? null : new WorkerOptions { Registry = workerRegistry! },
        };

        var engine = new Engine();
        int findings = 0;
        foreach (IFuzzTarget target in targets)
        {
            FuzzCampaignResult result = engine.Run(target, options);
            string restarts = inProcess ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {result.WorkerRestarts} worker restarts");
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{result.Target}: {result.Executions} inputs, {result.Behaviours} behaviours, corpus {result.Corpus.Count}, {result.Findings.Count} findings{restarts}; stopped at the {Describe(result.StopReason)} after {result.Elapsed.TotalSeconds:F1} s (seed {result.Seed})."));
            foreach (Finding finding in result.Findings)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {finding.Kind} {finding.Signature.Hash}: {finding.Message}"));
                if (findingsRoot is not null)
                {
                    output.WriteLine("    written to " + WriteFinding(findingsRoot, finding));
                }
            }

            findings += result.Findings.Count;
        }

        return findings == 0 ? Success : FindingsFound;
    }

    /// <summary>Writes the files of a finding in the layout of SR-TST-006 and returns the folder.</summary>
    private static string WriteFinding(string root, Finding finding)
    {
        string directory = FindingLayout.GetDirectory(root, finding.Target, finding.Signature);
        _ = Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, FindingLayout.InputFileName), finding.Input.ToArray());
        if (finding.Minimized is { } minimized)
        {
            File.WriteAllBytes(Path.Combine(directory, FindingLayout.MinimizedFileName), minimized.ToArray());
        }

        File.WriteAllText(Path.Combine(directory, FindingLayout.StackFileName), finding.Signature.Text + "\n");
        File.WriteAllText(Path.Combine(directory, FindingLayout.MetadataFileName), finding.ToMetadata().ToJson());
        return directory;
    }

    private static string Describe(CampaignStopReason reason)
    {
        return reason switch
        {
            CampaignStopReason.InputLimit => "input limit",
            CampaignStopReason.TimeLimit => "time limit",
            CampaignStopReason.FindingLimit => "finding limit",
            _ => "cancellation",
        };
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return UsageError;
    }
}
