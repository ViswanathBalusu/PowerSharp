// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text.Json;

namespace PowerSharp.Bench;

/// <summary>The command line of the harness. A program with benchmarks passes its catalog.</summary>
public static class BenchmarkCli
{
    private const string Usage =
        "usage: powersharp-bench <command> [options]\n"
        + "  list | run          [--filter id] [--category c] [--tag t] [--size S] [--budget ID] [--quick]\n"
        + "  run                 [--out folder] [--parallel n] [--cold [--samples n]]\n"
        + "  --trace <id>        [--out folder]\n"
        + "  compare <baseline.json> <candidate.json>\n"
        + "  gate <baseline.json> <candidate.json> [--label l] [--description file]\n"
        + "  check-budgets       [--spec docs/spec/35-nfr-performance.md]\n"
        + "  startup             [--out folder] [--input deck]\n"
        + "exit codes: 0 success, 1 regressions, unmeasured budgets or skipped benchmarks, 2 usage error\n";

    public static int Run(IReadOnlyList<string> args, BenchmarkCatalog catalog, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        Dictionary<string, List<string>> options = new(StringComparer.Ordinal);
        List<string> words = [];
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is "--quick" or "--cold")
            {
                options[arg] = [];
            }
            else if (arg is "--filter" or "--category" or "--tag" or "--size" or "--budget" or "--out" or "--parallel" or "--samples" or "--spec" or "--input" or "--trace" or "--label" or "--description")
            {
                if (i + 1 >= args.Count)
                {
                    error.WriteLine($"powersharp-bench: {arg} needs a value");
                    return 2;
                }

                if (!options.TryGetValue(arg, out List<string>? values))
                {
                    options[arg] = values = [];
                }

                values.Add(args[++i]);
            }
            else
            {
                words.Add(arg);
            }
        }

        string folder = Value(options, "--out") ?? "artifacts/perf";
        if (Value(options, "--trace") is { } traced)
        {
            Directory.CreateDirectory(folder);
            return TraceCapture.Capture(Path.Combine(folder, traced + ".nettrace"), SelfCommand(["run", "--filter", traced, "--out", folder]), error);
        }

        BenchmarkFilter filter = new()
        {
            Ids = Values(options, "--filter"),
            Categories = Values(options, "--category"),
            Tags = Values(options, "--tag"),
            SizeClasses = Values(options, "--size"),
            Budgets = Values(options, "--budget"),
        };
        bool quick = options.ContainsKey("--quick");

        switch (words.Count == 0 ? string.Empty : words[0])
        {
            case "list":
                foreach (IBenchmark benchmark in catalog.Select(filter, quick))
                {
                    BenchmarkDescriptor descriptor = benchmark.Descriptor;
                    output.WriteLine($"{descriptor.Id}  {descriptor.Category}  {descriptor.SizeClass}  {string.Join(',', descriptor.Budgets)}");
                }

                return 0;

            case "run":
                return RunBenchmarks(args, options, catalog.Select(filter, quick), folder, output, error);

            case "cold-child" when words.Count == 2 && catalog.Select(new BenchmarkFilter { Ids = [words[1]] }) is [var single]:
                ColdRunner.RunChild(single, output);
                return 0;

            case "marker":
                output.WriteLine(ColdRunner.Marker + " 1 0");
                return 0;

            case "compare" when words.Count == 3:
                return CompareRuns(words[1], words[2], output, error);

            case "gate" when words.Count == 3:
                return RunGate(words[1], words[2], Values(options, "--label"), Value(options, "--description"), output, error);

            case "check-budgets":
                string spec = Value(options, "--spec") ?? "docs/spec/35-nfr-performance.md";
                IReadOnlyList<string> unmeasured = BudgetCoverageCheck.Unmeasured(File.ReadAllText(spec), catalog.Descriptors);
                foreach (string id in unmeasured)
                {
                    output.WriteLine($"no benchmark measures {id}");
                }

                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{unmeasured.Count} unmeasured budgets"));
                return unmeasured.Count == 0 ? 0 : 1;

            case "startup":
                return StartupPublisher.Run(folder, Value(options, "--input"), output, error);

            default:
                error.Write(Usage);
                return 2;
        }
    }

    private static int RunBenchmarks(
        IReadOnlyList<string> args,
        Dictionary<string, List<string>> options,
        IReadOnlyList<IBenchmark> selected,
        string folder,
        TextWriter output,
        TextWriter error)
    {
        if (!TryNumber(options, "--parallel", 1, out int degree) || !TryNumber(options, "--samples", ColdRunner.MinSamples, out int samples)
            || degree < 1 || samples < ColdRunner.MinSamples)
        {
            error.WriteLine("powersharp-bench: --parallel needs 1 or more and --samples 10 or more");
            return 2;
        }

        if (selected.Count == 0)
        {
            error.WriteLine("powersharp-bench: no benchmark matches");
            return 2;
        }

        // FR-NFR-007: parallel runs use server GC, which a process can only choose when it starts.
        if (degree > 1 && !GCSettings.IsServerGC)
        {
            IReadOnlyList<string> command = SelfCommand(args);
            ProcessStartInfo again = new(command[0], command.Skip(1));
            again.Environment["DOTNET_gcServer"] = "1";
            using Process child = Process.Start(again)!;
            child.WaitForExit();
            return child.ExitCode;
        }

        bool quick = options.ContainsKey("--quick");
        CatalogRun run;
        if (options.ContainsKey("--cold"))
        {
            List<BenchmarkResult> results = [];
            foreach (IBenchmark benchmark in selected)
            {
                IReadOnlyList<string> command = SelfCommand(["cold-child", benchmark.Descriptor.Id]);
                IReadOnlyList<ColdSample> cold = ColdRunner.Run(() => new ProcessStartInfo(command[0], command.Skip(1)), samples);
                results.Add(ColdRunner.Summarize(benchmark.Descriptor, cold, EnvironmentProbe.Capture(), TimeProvider.System.GetUtcNow()));
            }

            run = new CatalogRun(new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, results), []);
        }
        else
        {
            RunnerOptions runner = new() { DegreeOfParallelism = degree };
            run = BenchmarkCatalog.Run(selected, new BenchmarkRunner(quick ? BenchmarkCatalog.Quick(runner) : runner), quick ? BenchmarkCatalog.QuickDeadline : null);
        }

        ResultWriter.Write(run.Run, folder);
        output.Write(ResultWriter.ToMarkdown(run.Run));
        foreach (string id in run.Skipped)
        {
            error.WriteLine($"powersharp-bench: skipped {id}: the quick run reached its deadline");
        }

        return run.Skipped.Count == 0 ? 0 : 1;
    }

    private static int CompareRuns(string baseline, string candidate, TextWriter output, TextWriter error)
    {
        try
        {
            IReadOnlyList<ComparisonEntry> entries = Comparer.Compare(ResultWriter.FromJson(File.ReadAllText(baseline)), ResultWriter.FromJson(File.ReadAllText(candidate)));
            output.Write(Comparer.ToMarkdown(entries));
            return entries.Any(entry => entry.Verdict == ComparisonVerdict.Regression) ? 1 : 0;
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            error.WriteLine($"powersharp-bench: {exception.Message}");
            return 2;
        }
    }

    private static int RunGate(string baseline, string candidate, IReadOnlyList<string> labels, string? descriptionFile, TextWriter output, TextWriter error)
    {
        try
        {
            GateOutcome outcome = Gate.Judge(
                ResultWriter.FromJson(File.ReadAllText(baseline)),
                ResultWriter.FromJson(File.ReadAllText(candidate)),
                labels,
                descriptionFile is null ? null : File.ReadAllText(descriptionFile));
            output.Write(Comparer.ToMarkdown(outcome.Entries));
            output.WriteLine((outcome.Passed ? "gate passed: " : "gate failed: ") + outcome.Summary);
            return outcome.Passed ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            error.WriteLine($"powersharp-bench: {exception.Message}");
            return 2;
        }
    }

    /// <summary>The command that starts this program again with other arguments.</summary>
    private static IReadOnlyList<string> SelfCommand(IReadOnlyList<string> arguments)
    {
        string host = Environment.ProcessPath ?? "dotnet";
        return string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase)
            ? [host, Environment.GetCommandLineArgs()[0], .. arguments]
            : [host, .. arguments];
    }

    private static string? Value(Dictionary<string, List<string>> options, string name)
    {
        return options.TryGetValue(name, out List<string>? values) ? values[^1] : null;
    }

    private static List<string> Values(Dictionary<string, List<string>> options, string name)
    {
        return options.TryGetValue(name, out List<string>? values) ? values : [];
    }

    private static bool TryNumber(Dictionary<string, List<string>> options, string name, int fallback, out int number)
    {
        number = fallback;
        return Value(options, name) is not { } text || int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}
