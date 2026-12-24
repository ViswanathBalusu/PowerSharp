// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using PowerSharp.Fuzz.Campaign;
using PowerSharp.Fuzz.Regressions;
using PowerSharp.Fuzz.Seeds;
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
          minimize <dir>       Minimize the findings stored in <dir> that have no minimized.bin yet (FR-TST-214).
          regress              Run the regression inputs of fuzz/regressions/<target>/ against their targets (FR-TST-215).
          promote <dir>        Add the findings stored in <dir> as regression inputs once the bug is fixed (FR-TST-215).
          seeds <target>       Build the seed corpus of a target from files, ZIP parts and folders (FR-TST-216).
          campaign             Run all targets for hours, weighted by recent findings and size, with persistent evolved
                               corpora (the nightly campaign, FR-TST-240; options at the end of this text).
          report-findings      Plan the issues and draft security advisories for the findings of a campaign (T36.23.02).
          gate                 Check the release gate: 24 cumulative campaign hours and no open findings per target (T36.23.04).
          help                 Show this text.

        Options of smoke and run:
          --target <name>      Run only this target (repeatable; smoke only, run names its targets directly).
          --seed <n>           Seed of the random generator. Default: 1. The same seed, options and engine version
                               produce the same inputs.
          --inputs <n>         Most inputs per target, seeds included.
          --seconds <n>        Most seconds per target.
          --max-length <n>     Longest input in bytes. Default: 4096.
          --findings <dir>     Store each finding in <dir>/<target>/<signature-hash>/ (input.bin, minimized.bin, stack.txt,
                               meta.json; SR-TST-006). A signature that is already there is not written again: the folder
                               keeps the smaller input and the first and last time seen.
          --minimize           Minimize each finding before it is stored (the options of minimize below, except --target
                               and --force, apply).
          --seeds <dir>        Also run the seed files of <dir>/<target>/*.bin (the seed corpora of fuzz/seeds) first.
          --in-process         Run the inputs in this process instead of worker processes (for debugging a target).

        Options of minimize:
          --target <name>      Only the findings of this target (repeatable).
          --signature <hash>   Only the finding with this signature hash (repeatable).
          --budget <n>         Most runs of the target per finding. Default: 2000.
          --minimize-seconds <n>  Most seconds per finding. Default: no limit. A limit makes the result depend on the
                               speed of the machine; the budget does not.
          --force              Minimize again findings that have a minimized.bin.
          --in-process         Run the candidates in this process. Crashes, stack overflows, hangs and memory overruns
                               are minimized in worker processes only.

        Options of regress:
          --dir <dir>          The regression folder. Default: fuzz/regressions above the tool or the current directory.
          --target <name>      Only the inputs of this target (repeatable).
        Options of promote:
          --dir <dir>          The regression folder (as for regress).
          --target <name>      Only the findings of this target (repeatable).
          --signature <hash>   Only the finding with this signature hash (repeatable).
          --force              Add an input that still fails (a finding that stays open on purpose).
        promote writes the minimized input of a finding (or its input) as <target>/<signature>-<content>.bin with the
        finding's meta.json as <target>/<signature>-<content>.json, after checking that the target accepts it now.

        Options of seeds:
          --out <dir>          The seed folder of the target. Default: fuzz/seeds/<target> above the tool or the current directory.
          --from <path>        A file or a folder (all files below it) to take seeds from (repeatable).
          --zip <file>         A ZIP package whose entries become seeds (repeatable).
          --part <suffix>      Only the ZIP entries whose name ends with <suffix> (repeatable), such as .xml.
          --max-seed-bytes <n> Longest seed. Default: 4096.
          --max-seeds <n>      Most seeds. Default: 256.
          --budget <n>         Most runs of the target to minimize one seed. Default: 500.
          --no-minimize        Do not shrink the seeds.
          --no-distill         Keep every seed that passes, not one per behaviour.
        seeds runs every candidate under the oracle, sets the failing ones aside, keeps the smallest input per behaviour, shrinks
        each while its behaviour stays the same and writes <hash>.bin files; the other .bin files of the folder are removed.
        Every input runs inside an operation scope with ResourceLimits.Untrusted, in a worker process that the tool
        starts with the internal 'worker' command (FR-TST-217). A watchdog kills a worker that hangs past the time
        budget plus a grace of 1 s or grows past the memory budget; a worker that crashes, overflows its stack or is
        killed becomes a finding for its input, and the next input starts a new worker.
        Minimizing keeps the stack signature of the finding: structure-aware passes (ZIP entries, XML nodes, CFB
        entries, records, text lines) first, then byte-level delta debugging, deterministic and bounded by --budget.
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

        if (args.Length > 0 && args[0] == WorkerParentProbe.Command)
        {
            return WorkerParentProbe.Run(Console.Out);
        }

        // Ctrl+C and SIGTERM (a cancelled workflow run) stop a campaign at the running target, after it saved its corpus.
        // The other commands keep the default behaviour of the signals.
        using var cancellation = new CancellationTokenSource();
        void Cancel(PosixSignalContext context)
        {
            context.Cancel = true;
            cancellation.Cancel();
        }

        bool isCampaign = args.Length > 0 && args[0] == "campaign";
        using PosixSignalRegistration? interrupt = isCampaign ? PosixSignalRegistration.Create(PosixSignal.SIGINT, Cancel) : null;
        using PosixSignalRegistration? terminate = isCampaign ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, Cancel) : null;
        return Run(args, Console.Out, Console.Error, TargetRegistry.CreateDefault(), WorkerOptions.DefaultRegistry, cancellation.Token);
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
    /// <param name="cancellation">Stops a <c>campaign</c> at the running target; the other commands ignore it.</param>
    /// <returns>The exit code.</returns>
    internal static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry, string? workerRegistry = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(registry);

        if (args.Count == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Count == 0 ? error : output).Write(Usage + "\n" + CampaignCommand.Usage + "\n" + CancelCommand.Usage + "\n" + ReportFindingsCommand.Usage + "\n" + FuzzGateCommand.Usage + "\n");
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

            case "minimize":
                return MinimizeStored(args, output, error, registry, workerRegistry);

            case "regress":
                return RegressionCommands.Regress(args, output, error, registry);

            case "promote":
                return RegressionCommands.Promote(args, output, error, registry);

            case "seeds":
                return SeedCommands.Build(args, output, error, registry);

            case "campaign":
                return CampaignCommand.Run(args, output, error, registry, workerRegistry, cancellation);

            case CancelCommand.Name:
                return CancelCommand.Run(args, output, error, registry);

            case ReportFindingsCommand.Name:
                return ReportFindingsCommand.Run(args, output, error);

            case FuzzGateCommand.Name:
                return FuzzGateCommand.Run(args, output, error, registry);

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
        bool minimize = false;
        int budget = MinimizerOptions.DefaultMaxExecutions;
        double? minimizeSeconds = null;
        string? seedsRoot = null;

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

            if (arg == "--minimize")
            {
                minimize = true;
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
                case "--budget":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out budget) && budget > 0;
                    break;
                case "--minimize-seconds":
                    valid = TryParseSeconds(value, out double limit);
                    minimizeSeconds = limit;
                    break;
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
                    valid = TryParseSeconds(value, out double duration);
                    seconds = duration;
                    break;
                case "--max-length":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxLength) && maxLength > 0;
                    break;
                case "--findings":
                    findingsRoot = value;
                    break;
                case "--seeds":
                    seedsRoot = value;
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

        if (seedsRoot is not null)
        {
            if (!Directory.Exists(seedsRoot))
            {
                return Fail(error, $"the seed folder '{seedsRoot}' does not exist.");
            }

            try
            {
                registry = registry.WithSeeds(seedsRoot);
            }
            catch (InvalidDataException exception)
            {
                return Fail(error, exception.Message);
            }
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
            MaxDuration = seconds is { } campaignSeconds ? TimeSpan.FromSeconds(campaignSeconds) : isSmoke ? FuzzCampaignOptions.DefaultMaxDuration : DefaultRunDuration,
            MaxInputLength = maxLength,
            Workers = inProcess ? null : new WorkerOptions { Registry = workerRegistry! },
        };

        var engine = new Engine();
        FindingStore? store = findingsRoot is null ? null : new FindingStore(findingsRoot);
        WorkerOptions? workers = inProcess ? null : new WorkerOptions { Registry = workerRegistry! };
        var minimizer = new MinimizerOptions
        {
            MaxExecutions = budget,
            MaxDuration = minimizeSeconds is { } minimizeLimit ? TimeSpan.FromSeconds(minimizeLimit) : Timeout.InfiniteTimeSpan,
            Workers = workers,
        };
        int findings = 0;
        foreach (IFuzzTarget target in targets)
        {
            FuzzCampaignResult result = engine.Run(target, options);
            string restarts = inProcess ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {result.WorkerRestarts} worker restarts");
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{result.Target}: {result.Executions} inputs, {result.Behaviours} behaviours, corpus {result.Corpus.Count}, {result.Findings.Count} findings{restarts}; stopped at the {Describe(result.StopReason)} after {result.Elapsed.TotalSeconds:F1} s (seed {result.Seed})."));
            foreach (Finding found in result.Findings)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {found.Kind} {found.Signature.Hash}: {found.Message}"));
                Finding finding = minimize ? MinimizeFinding(target, found, minimizer, output) : found;
                if (store is not null)
                {
                    FindingStoreResult stored = store.Add(finding);
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    {Describe(stored.Action)} {stored.Directory}"));
                }
            }

            findings += result.Findings.Count;
        }

        return findings == 0 ? Success : FindingsFound;
    }

    private static bool TryParseSeconds(string value, out double seconds)
    {
        return double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds) && seconds > 0 && seconds <= TimeSpan.MaxValue.TotalSeconds / 2;
    }

    /// <summary>Minimizes one finding and reports what happened; a finding that cannot be minimized is returned as it is.</summary>
    private static Finding MinimizeFinding(IFuzzTarget target, Finding finding, MinimizerOptions options, TextWriter output)
    {
        if (options.Workers is null && Minimizer.RequiresWorkers(finding.Kind))
        {
            output.WriteLine($"    not minimized: a {finding.Kind} finding needs worker processes (drop --in-process)");
            return finding;
        }

        MinimizationResult result = Minimizer.Minimize(target, finding, options);
        output.WriteLine(result.Reproduced
            ? string.Create(CultureInfo.InvariantCulture, $"    minimized {result.OriginalLength} -> {result.MinimizedLength} bytes in {result.Executions} runs ({Describe(result.Stop)})")
            : string.Create(CultureInfo.InvariantCulture, $"    not minimized: the input did not reproduce the signature in {result.Executions} runs"));
        return result.ApplyTo(finding);
    }

    private static int MinimizeStored(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry, string? workerRegistry)
    {
        string? root = null;
        List<string> targets = [];
        List<string> signatures = [];
        int budget = MinimizerOptions.DefaultMaxExecutions;
        double? seconds = null;
        bool force = false;
        bool inProcess = workerRegistry is null;

        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (root is not null)
                {
                    return Fail(error, $"unexpected argument '{arg}'; minimize takes one findings folder.");
                }

                root = arg;
                continue;
            }

            if (arg is "--force" or "--in-process")
            {
                force |= arg == "--force";
                inProcess |= arg == "--in-process";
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
                case "--target":
                    targets.Add(value);
                    break;
                case "--signature":
                    signatures.Add(value);
                    break;
                case "--budget":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out budget) && budget > 0;
                    break;
                case "--minimize-seconds":
                    valid = TryParseSeconds(value, out double limit);
                    seconds = limit;
                    break;
                default:
                    return Fail(error, $"unknown option '{arg}'.");
            }

            if (!valid)
            {
                return Fail(error, $"{arg} has the invalid value '{value}'.");
            }
        }

        if (root is null)
        {
            return Fail(error, "minimize needs the findings folder.");
        }

        if (!Directory.Exists(root))
        {
            return Fail(error, $"the findings folder '{root}' does not exist.");
        }

        var store = new FindingStore(root);
        var options = new MinimizerOptions
        {
            MaxExecutions = budget,
            MaxDuration = seconds is { } secondLimit ? TimeSpan.FromSeconds(secondLimit) : Timeout.InfiniteTimeSpan,
            Workers = inProcess ? null : new WorkerOptions { Registry = workerRegistry! },
        };

        int minimized = 0;
        foreach (StoredFinding stored in store.Load())
        {
            if ((targets.Count > 0 && !targets.Contains(stored.Metadata.Target, StringComparer.Ordinal))
                || (signatures.Count > 0 && !signatures.Contains(stored.Metadata.Signature, StringComparer.Ordinal))
                || (stored.Minimized is not null && !force))
            {
                continue;
            }

            string label = stored.Metadata.Target + "/" + stored.Metadata.Signature;
            if (!registry.TryGet(stored.Metadata.Target, out IFuzzTarget? target))
            {
                output.WriteLine($"{label}: skipped, the target is not registered");
                continue;
            }

            var finding = stored.ToFinding();
            if (options.Workers is null && Minimizer.RequiresWorkers(finding.Kind))
            {
                output.WriteLine($"{label}: skipped, a {finding.Kind} finding needs worker processes (drop --in-process)");
                continue;
            }

            MinimizationResult result = Minimizer.Minimize(target, finding, options);
            if (!result.Reproduced)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}: did not reproduce in {result.Executions} runs"));
                continue;
            }

            _ = store.SetMinimized(stored, result.Minimized);
            minimized++;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}: minimized {result.OriginalLength} -> {result.MinimizedLength} bytes in {result.Executions} runs ({Describe(result.Stop)})"));
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{minimized} findings minimized."));
        return Success;
    }

    private static string Describe(MinimizationStop stop)
    {
        return stop switch
        {
            MinimizationStop.Completed => "nothing left to remove",
            MinimizationStop.ExecutionBudget => "budget used",
            MinimizationStop.TimeLimit => "time limit",
            _ => "cancelled",
        };
    }

    private static string Describe(FindingStoreAction action)
    {
        return action switch
        {
            FindingStoreAction.Created => "stored in",
            FindingStoreAction.Updated => "merged into",
            _ => "already stored in",
        };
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
