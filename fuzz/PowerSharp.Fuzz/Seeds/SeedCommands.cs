// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Seeds;

/// <summary>The command line of the seed corpora (FR-TST-216): <c>seeds</c> builds the corpus of a target from files.</summary>
internal static class SeedCommands
{
    /// <summary>
    /// Runs <c>seeds &lt;target&gt; [--out &lt;folder&gt;] [--from &lt;file-or-folder&gt;]... [--zip &lt;file&gt;]... [--part &lt;suffix&gt;]...
    /// [--max-seed-bytes &lt;n&gt;] [--max-seeds &lt;n&gt;] [--budget &lt;n&gt;] [--no-minimize] [--no-distill]</c>.
    /// </summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The targets.</param>
    /// <returns>The exit code: 0 when the corpus was written, 2 for bad arguments.</returns>
    public static int Build(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry)
    {
        string? name = null;
        string? outFolder = null;
        List<string> from = [];
        List<string> zips = [];
        List<string> parts = [];
        int maxSeedBytes = FuzzCampaignOptions.DefaultMaxInputLength;
        int maxSeeds = SeedBuilderOptions.DefaultMaxSeeds;
        int budget = SeedBuilderOptions.DefaultMinimizeBudget;
        bool minimize = true;
        bool distill = true;

        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (name is not null)
                {
                    return Fail(error, $"unexpected argument '{arg}'; seeds takes one target name.");
                }

                name = arg;
                continue;
            }

            if (arg is "--no-minimize" or "--no-distill")
            {
                minimize &= arg != "--no-minimize";
                distill &= arg != "--no-distill";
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
                case "--out":
                    outFolder = value;
                    break;
                case "--from":
                    from.Add(value);
                    break;
                case "--zip":
                    zips.Add(value);
                    break;
                case "--part":
                    parts.Add(value);
                    break;
                case "--max-seed-bytes":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxSeedBytes) && maxSeedBytes > 0;
                    break;
                case "--max-seeds":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxSeeds) && maxSeeds > 0;
                    break;
                case "--budget":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out budget) && budget > 0;
                    break;
                default:
                    return Fail(error, $"unknown option '{arg}'.");
            }

            if (!valid)
            {
                return Fail(error, $"{arg} has the invalid value '{value}'.");
            }
        }

        if (name is null || !registry.TryGet(name, out IFuzzTarget? target))
        {
            return Fail(error, name is null ? "seeds needs a target name." : $"unknown target '{name}'. Run 'PowerSharp.Fuzz list'.");
        }

        if (from.Count + zips.Count == 0)
        {
            return Fail(error, "seeds needs at least one source: --from <file-or-folder> or --zip <file>.");
        }

        string? root = outFolder ?? SeedCorpus.FindDefaultRoot();
        if (outFolder is null && root is null)
        {
            return Fail(error, "no fuzz/seeds folder was found above the tool or the current directory; pass --out.");
        }

        string destination = outFolder ?? SeedCorpus.GetDirectory(root!, target.Name);
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxSeedBytes = maxSeedBytes, MaxSeeds = maxSeeds, MinimizeBudget = budget, Minimize = minimize, Distill = distill });
        foreach (string source in from)
        {
            if (Directory.Exists(source))
            {
                _ = builder.AddDirectory(source, recurse: true);
            }
            else if (File.Exists(source))
            {
                _ = builder.AddFile(source);
            }
            else
            {
                return Fail(error, $"the source '{source}' does not exist.");
            }
        }

        Func<string, bool>? includePart = parts.Count == 0
            ? null
            : entry => parts.Exists(suffix => entry.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        foreach (string zip in zips)
        {
            if (!File.Exists(zip))
            {
                return Fail(error, $"the ZIP file '{zip}' does not exist.");
            }

            _ = builder.AddZipFile(zip, includePart);
        }

        SeedSet set = builder.Build(target);
        _ = set.WriteTo(destination);
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{target.Name}: {set.Seeds.Count} seeds, {set.TotalBytes} bytes, from {set.Candidates} candidates, written to {destination}."));
        foreach (IGrouping<SeedRejectionReason, SeedRejection> group in set.Rejected.GroupBy(static rejection => rejection.Reason).OrderBy(static group => group.Key))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {group.Count()} {group.Key}"));
        }

        return Program.Success;
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return Program.UsageError;
    }
}
