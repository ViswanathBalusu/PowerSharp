// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Eng.Budgets;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng measure &lt;id&gt; --seconds &lt;time&gt; --commit &lt;sha&gt; --out &lt;file&gt;</c> (T02.09.01): judges a time by <c>eng/build-budgets.json</c> and writes it as a result file for the trend
/// store, also when it fails.
/// </summary>
internal sealed class MeasureCommand : Command
{
    public override string Name => "measure";

    public override string Summary => "judge a build time by its budget and write it for the trend store";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        const string Usage = "usage: powersharp-eng measure <id> --seconds <time> --commit <sha> --out <file> [--budgets eng/build-budgets.json]";
        if (args is ["--help" or "-h"])
        {
            output.WriteLine(Usage);
            return ExitOk;
        }

        List<string> ids = [];
        Dictionary<string, string> options = new(StringComparer.Ordinal) { ["--budgets"] = "eng/build-budgets.json" };
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] is "--seconds" or "--commit" or "--out" or "--budgets" && i + 1 < args.Count)
            {
                options[args[i]] = args[++i];
            }
            else
            {
                ids.Add(args[i]);
            }
        }

        if (ids is not [var id] || id.StartsWith('-') || !options.TryGetValue("--commit", out string? commit) || !options.TryGetValue("--out", out string? file)
            || !double.TryParse(options.GetValueOrDefault("--seconds"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds) || !double.IsFinite(seconds))
        {
            error.WriteLine(Usage);
            return ExitUsage;
        }

        try
        {
            if (BuildBudgets.Parse(File.ReadAllText(options["--budgets"])).FirstOrDefault(budget => budget.Id == id) is not { } budget)
            {
                error.WriteLine($"powersharp-eng measure: {options["--budgets"]} has no budget '{id}'");
                return ExitUsage;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.WriteAllText(file, MeasurementWriter.ToJson(budget, seconds, commit, TimeProvider.System.GetUtcNow()));
            BudgetVerdict verdict = budget.Judge(seconds);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{verdict.ToString().ToLowerInvariant()}: {id} took {seconds:0.#} s; {budget.Requirement} wants less than {budget.Seconds:0.#} s"));
            return verdict == BudgetVerdict.Fail ? ExitFindings : ExitOk;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            error.WriteLine($"powersharp-eng measure: {exception.Message}");
            return ExitUsage;
        }
    }
}
