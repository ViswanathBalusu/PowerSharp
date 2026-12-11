// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Fuzz.Workers;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>The command line of the nightly campaign, <c>campaign</c> (T36.23.01, FR-TST-240).</summary>
internal static class CampaignCommand
{
    /// <summary>The usage text of the command, for the help of the tool.</summary>
    public const string Usage = """
        Options of campaign:
          --corpus <dir>       The folder of the evolved corpora (<dir>/<target>/<hash>.bin) and of campaign-state.json. Required.
                               Each target's evolved corpus is restored from it before the target runs and saved to it after.
          --hours <n>          The time to spread over the targets. Default: 4 (FR-TST-240). Fractions are allowed.
          --seconds <n>        The same in seconds (a short run on a branch); not together with --hours.
          --seed <n>           Seed of the random generator. Default: the UTC date as yyyyMMdd, so each night mutates differently.
          --target <name>      Run only this target (repeatable). Default: every registered target.
          --seeds <dir>        The committed seed corpora (fuzz/seeds): their inputs run before the evolved corpus and are not copied into it.
          --findings <dir>     Store each finding in <dir>/<target>/<signature-hash>/ (as for run).
          --stats <file>       Write the report of the run as JSON: per target the slice, run time, executions, executions per
                               second, behaviours, corpus sizes and findings.
          --markdown <file>    Write the same as a Markdown table (for the job summary), followed by the statistics table.
          --statistics <file>  Write the statistics history (every recorded run, cumulative fuzzing time per target) as JSON. The history is
                               kept in <corpus>/campaign-statistics.json whether or not this option is given.
          --sarif <file>       Write the statistics of this run as a SARIF log of the harness powersharp-fuzz, which the dashboard reads.
          --max-length <n>     Longest input in bytes. Default: 4096.
          --max-corpus <n>     Most inputs per target in the evolved corpus. Default: 2048.
          --recent-days <n>    Findings of the last n days raise a target's share of the time. Default: 14.
          --no-minimize        Store findings as found instead of minimizing them first.
          --budget <n>         Most runs of the target per minimized finding. Default: 2000.
          --minimize-seconds <n>  Most seconds per minimized finding. Default: 120.
          --in-process         Run the inputs in this process instead of worker processes (for debugging a target).
        The time is shared out by weight (size of the target's input set times one plus its recent findings, at least a quarter of the
        mean weight); a target that stops early leaves its time to the ones after it. Ctrl+C or SIGTERM stops the run at the current
        target after it saved its corpus. Exit codes: 0 no finding, 1 at least one finding, 2 usage errors.
        """;

    /// <summary>Runs <c>campaign</c>.</summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The targets.</param>
    /// <param name="workerRegistry">The registry that the worker processes load their target from, or <see langword="null"/> to run in process.</param>
    /// <param name="cancellation">Stops the campaign at the running target.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry, string? workerRegistry, CancellationToken cancellation = default)
    {
        string? corpus = null;
        string? seeds = null;
        string? findings = null;
        string? stats = null;
        string? markdown = null;
        string? statisticsFile = null;
        string? sarif = null;
        double? hours = null;
        double? seconds = null;
        long? seed = null;
        int maxLength = FuzzCampaignOptions.DefaultMaxInputLength;
        int maxCorpus = FuzzCampaignOptions.DefaultMaxCorpusSize;
        double recentDays = CampaignSettings.DefaultRecentWindow.TotalDays;
        int budget = MinimizerOptions.DefaultMaxExecutions;
        double minimizeSeconds = 120;
        bool minimize = true;
        bool inProcess = workerRegistry is null;
        List<string> targets = [];

        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--no-minimize":
                    minimize = false;
                    continue;
                case "--in-process":
                    inProcess = true;
                    continue;
                default:
                    break;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                return Fail(error, $"unexpected argument '{arg}'; campaign selects targets with --target.");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{arg} needs a value.");
            }

            string value = args[++i];
            bool valid = true;
            switch (arg)
            {
                case "--corpus":
                    corpus = value;
                    break;
                case "--seeds":
                    seeds = value;
                    break;
                case "--findings":
                    findings = value;
                    break;
                case "--stats":
                    stats = value;
                    break;
                case "--markdown":
                    markdown = value;
                    break;
                case "--statistics":
                    statisticsFile = value;
                    break;
                case "--sarif":
                    sarif = value;
                    break;
                case "--target":
                    targets.Add(value);
                    break;
                case "--hours":
                    valid = TryParsePositive(value, out double hoursValue);
                    hours = hoursValue;
                    break;
                case "--seconds":
                    valid = TryParsePositive(value, out double secondsValue);
                    seconds = secondsValue;
                    break;
                case "--seed":
                    valid = long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long seedValue);
                    seed = seedValue;
                    break;
                case "--max-length":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxLength) && maxLength > 0;
                    break;
                case "--max-corpus":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxCorpus) && maxCorpus > 0;
                    break;
                case "--recent-days":
                    valid = TryParsePositive(value, out recentDays);
                    break;
                case "--budget":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out budget) && budget > 0;
                    break;
                case "--minimize-seconds":
                    valid = TryParsePositive(value, out minimizeSeconds);
                    break;
                default:
                    return Fail(error, $"unknown option '{arg}'.");
            }

            if (!valid)
            {
                return Fail(error, $"{arg} has the invalid value '{value}'.");
            }
        }

        if (corpus is null)
        {
            return Fail(error, "campaign needs --corpus <dir>.");
        }

        if (hours is not null && seconds is not null)
        {
            return Fail(error, "give --hours or --seconds, not both.");
        }

        foreach (string name in targets)
        {
            if (!registry.TryGet(name, out _))
            {
                return Fail(error, $"unknown target '{name}'. Run 'PowerSharp.Fuzz list'.");
            }
        }

        if (seeds is not null && !Directory.Exists(seeds))
        {
            return Fail(error, $"the seed folder '{seeds}' does not exist.");
        }

        TimeSpan duration = seconds is { } secondsLimit ? TimeSpan.FromSeconds(secondsLimit) : hours is { } hoursLimit ? TimeSpan.FromHours(hoursLimit) : CampaignSettings.DefaultDuration;
        CampaignSettings settings;
        try
        {
            settings = new CampaignSettings
            {
                CorpusRoot = Path.GetFullPath(corpus),
                SeedsRoot = seeds is null ? null : Path.GetFullPath(seeds),
                FindingsRoot = findings is null ? null : Path.GetFullPath(findings),
                Targets = targets,
                Seed = seed ?? DateSeed(DateTimeOffset.UtcNow),
                Duration = duration,
                MaxInputLength = maxLength,
                MaxCorpusSize = maxCorpus,
                RecentWindow = TimeSpan.FromDays(recentDays),
                Minimize = minimize,
                MinimizeBudget = budget,
                MinimizeDuration = TimeSpan.FromSeconds(minimizeSeconds),
                Workers = inProcess ? null : new WorkerOptions { Registry = workerRegistry! },
            };
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return Fail(error, "a value is out of range: " + exception.ParamName);
        }

        CampaignReport report;
        try
        {
            report = new CampaignRunner(new Engine(), registry).Run(settings, output, cancellation);
        }
        catch (InvalidDataException exception)
        {
            return Fail(error, exception.Message);
        }

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"campaign: {report.Targets.Count} targets, {report.FuzzTime.TotalSeconds:F0} s of fuzzing, {report.Executions} inputs, {report.Findings} findings ({report.NewFindings} new){(report.Cancelled ? ", cancelled" : string.Empty)}."));
        RecordedStatistics? recorded = CampaignStatistics.Record(settings.CorpusRoot, report, error);
        if (stats is not null)
        {
            WriteFile(stats, report.ToJson());
        }

        if (statisticsFile is not null && recorded is not null)
        {
            WriteFile(statisticsFile, recorded.Statistics.ToJson());
        }

        if (sarif is not null)
        {
            WriteFile(sarif, CampaignStatistics.ToSarif(report, recorded));
        }

        if (markdown is not null)
        {
            WriteFile(markdown, recorded is null ? report.ToMarkdown() : report.ToMarkdown() + "\n" + recorded.Statistics.ToMarkdown());
        }

        return report.Findings == 0 ? Program.Success : Program.FindingsFound;
    }

    /// <summary>Gets the default seed of a night: the UTC date as a number, such as 20261211.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The seed.</returns>
    internal static long DateSeed(DateTimeOffset time)
    {
        DateTime utc = time.UtcDateTime;
        return (utc.Year * 10000L) + (utc.Month * 100L) + utc.Day;
    }

    private static void WriteFile(string path, string content)
    {
        string full = Path.GetFullPath(path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static bool TryParsePositive(string value, out double number)
    {
        return double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) && number > 0 && number <= 100_000;
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return Program.UsageError;
    }
}
