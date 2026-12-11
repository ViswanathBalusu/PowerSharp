// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Fuzz.Regressions;

/// <summary>The command line of the regression inputs (FR-TST-215): <c>regress</c> runs them, <c>promote</c> turns fixed findings into them.</summary>
internal static class RegressionCommands
{
    /// <summary>Runs <c>regress [--dir &lt;folder&gt;] [--target &lt;name&gt;]...</c>.</summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The targets.</param>
    /// <returns>The exit code: 0 when every input passes, 1 for a failing input or a layout problem, 2 for bad arguments.</returns>
    public static int Regress(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry)
    {
        string? directory = null;
        List<string> targets = [];
        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is not ("--dir" or "--target") || i + 1 >= args.Count)
            {
                return Fail(error, arg is "--dir" or "--target" ? $"{arg} needs a value." : $"unknown argument '{arg}'.");
            }

            string value = args[++i];
            if (arg == "--dir")
            {
                directory = value;
            }
            else if (registry.TryGet(value, out _))
            {
                targets.Add(value);
            }
            else
            {
                return Fail(error, $"unknown target '{value}'. Run 'PowerSharp.Fuzz list'.");
            }
        }

        if (!TryOpen(directory, error, out RegressionCorpus? corpus))
        {
            return Program.UsageError;
        }

        List<RegressionResult> results = [];
        SortedSet<string> problems = new(StringComparer.Ordinal);
        foreach (string? target in targets.Count == 0 ? new string?[] { null } : [.. targets.Distinct(StringComparer.Ordinal)])
        {
            RegressionReport report = corpus.Run(registry, target);
            results.AddRange(report.Results);
            problems.UnionWith(report.Problems);
        }

        var combined = new RegressionReport(results, [.. problems]);
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{results.Count} regression inputs run, {combined.Failures.Count} failed, {problems.Count} problems ({corpus.Root})."));
        output.Write(combined.Describe());
        return combined.Succeeded ? Program.Success : Program.FindingsFound;
    }

    /// <summary>Runs <c>promote &lt;findings-folder&gt; [--dir &lt;folder&gt;] [--target &lt;name&gt;]... [--signature &lt;hash&gt;]... [--force]</c>.</summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The targets.</param>
    /// <returns>The exit code: 0 when every selected finding was added or is there already, 1 when one still fails, 2 for bad arguments.</returns>
    public static int Promote(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry)
    {
        string? findings = null;
        string? directory = null;
        List<string> targets = [];
        List<string> signatures = [];
        bool force = false;
        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (findings is not null)
                {
                    return Fail(error, $"unexpected argument '{arg}'; promote takes one findings folder.");
                }

                findings = arg;
                continue;
            }

            if (arg == "--force")
            {
                force = true;
                continue;
            }

            if (arg is not ("--dir" or "--target" or "--signature") || i + 1 >= args.Count)
            {
                return Fail(error, arg is "--dir" or "--target" or "--signature" ? $"{arg} needs a value." : $"unknown option '{arg}'.");
            }

            string value = args[++i];
            switch (arg)
            {
                case "--dir":
                    directory = value;
                    break;
                case "--target":
                    targets.Add(value);
                    break;
                default:
                    signatures.Add(value);
                    break;
            }
        }

        if (findings is null)
        {
            return Fail(error, "promote needs the findings folder.");
        }

        if (!Directory.Exists(findings))
        {
            return Fail(error, $"the findings folder '{findings}' does not exist.");
        }

        if (!TryOpen(directory, error, out RegressionCorpus? corpus))
        {
            return Program.UsageError;
        }

        int added = 0;
        int open = 0;
        foreach (StoredFinding stored in new FindingStore(findings).Load())
        {
            if ((targets.Count > 0 && !targets.Contains(stored.Metadata.Target, StringComparer.Ordinal))
                || (signatures.Count > 0 && !signatures.Contains(stored.Metadata.Signature, StringComparer.Ordinal)))
            {
                continue;
            }

            string label = stored.Metadata.Target + "/" + stored.Metadata.Signature;
            if (!registry.TryGet(stored.Metadata.Target, out IFuzzTarget? target))
            {
                output.WriteLine($"{label}: skipped, the target is not registered");
                continue;
            }

            RegressionAddResult result = corpus.Add(target, stored, allowFailing: force);
            switch (result.Action)
            {
                case RegressionAction.Added:
                    added++;
                    output.WriteLine($"{label}: added {result.Path}");
                    break;
                case RegressionAction.AlreadyPresent:
                    output.WriteLine($"{label}: already there as {result.Path}");
                    break;
                default:
                    open++;
                    output.WriteLine($"{label}: still fails ({result.Execution.Verdict.Primary?.Kind}); not added. Fix the bug first, or pass --force to add a failing input on purpose.");
                    break;
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{added} regression inputs added, {open} findings still fail."));
        return open == 0 ? Program.Success : Program.FindingsFound;
    }

    private static bool TryOpen(string? directory, TextWriter error, [NotNullWhen(true)] out RegressionCorpus? corpus)
    {
        string? root = directory ?? RegressionCorpus.FindDefaultRoot();
        if (root is null)
        {
            _ = Fail(error, "no fuzz/regressions folder was found above the tool or the current directory; pass --dir.");
            corpus = null;
            return false;
        }

        if (!Directory.Exists(root))
        {
            _ = Fail(error, $"the regression folder '{root}' does not exist.");
            corpus = null;
            return false;
        }

        corpus = new RegressionCorpus(root);
        return true;
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return Program.UsageError;
    }
}
