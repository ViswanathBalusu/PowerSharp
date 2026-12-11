// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>The statistics after a campaign run was added to them: the history and the run that was just recorded.</summary>
/// <param name="Statistics">The history, saved in the corpus root.</param>
/// <param name="Run">The run as it is stored, with the time since the last finding of every target.</param>
internal sealed record RecordedStatistics(FuzzStatistics Statistics, FuzzRunStatistics Run);

/// <summary>
/// The link between a campaign and its statistics (T36.23.03, FR-TST-242): turns the report of a run into the numbers that
/// <see cref="FuzzStatistics"/> keeps, and writes them for the nightly dashboard as a SARIF 2.1.0 log of the harness <c>powersharp-fuzz</c>
/// (FR-TST-481, SR-TST-005), the form that <c>powersharp-reports dashboard</c> reads for its fuzzing section (FR-TST-482).
/// </summary>
public static class CampaignStatistics
{
    /// <summary>The name of the fuzzing harness in the SARIF log (<c>HarnessRules.FuzzHarness</c> of the test utilities).</summary>
    public const string HarnessName = "powersharp-fuzz";

    private const string SarifSchemaUri = "https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json";
    private const string RuleCrash = "PSH-FZ-001";
    private const string RuleHang = "PSH-FZ-002";
    private const string RuleResourceLimit = "PSH-FZ-003";

    /// <summary>The finding rules of the harness: the table of <c>HarnessRules.Fuzz</c> (id, name, short description, requirement), which a test keeps in step.</summary>
    internal static readonly IReadOnlyList<(string Id, string Name, string Description, string Requirement)> Rules =
    [
        (RuleCrash, "Crash", "The target crashed the process or threw an exception that is not a documented failure.", "FR-TST-210"),
        (RuleHang, "Hang", "The target did not finish within the time limit.", "FR-TST-210"),
        (RuleResourceLimit, "ResourceLimitExceeded", "The target used more memory or output than the limit allows.", "FR-TST-210"),
    ];

    /// <summary>Turns the report of a campaign into a run of the statistics: the targets that ran, with their numbers.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The run; <see cref="FuzzTargetSample.SecondsSinceLastFinding"/> stays empty until <see cref="FuzzStatistics.Add"/>.</returns>
    public static FuzzRunStatistics ToRun(CampaignReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new FuzzRunStatistics(
            report.Started,
            report.Finished,
            report.Seed,
            report.Engine,
            report.EngineVersion,
            report.Cancelled,
            [.. report.Targets.Where(static target => target.Ran).Select(static target => new FuzzTargetSample(
                target.Target,
                Math.Round(target.Elapsed.TotalSeconds, 2, MidpointRounding.ToEven),
                target.Executions,
                Math.Round(target.ExecutionsPerSecond, 2, MidpointRounding.ToEven),
                target.Behaviours,
                target.CorpusSaved,
                target.Findings,
                target.NewFindings,
                null))]);
    }

    /// <summary>The rule of the harness that a kind of finding belongs to: hangs and resource overruns have their own, everything else is a crash.</summary>
    /// <param name="kind">The kind of the finding.</param>
    /// <returns>The rule ID, <c>PSH-FZ-001</c> to <c>PSH-FZ-003</c>.</returns>
    public static string RuleOf(FindingKind kind)
    {
        return kind switch
        {
            FindingKind.TimeBudgetExceeded => RuleHang,
            FindingKind.MemoryBudgetExceeded => RuleResourceLimit,
            _ => RuleCrash,
        };
    }

    /// <summary>
    /// Writes the run for the dashboard: one run of the SARIF log per target that ran. The target is the subset and the date of the campaign
    /// its version; the statistics are the <c>counts</c> of the invocation; each finding is a result that carries its rule and a fixed text
    /// and nothing else: no input, stack, message or location of a finding is in the log (FR-TST-503).
    /// </summary>
    /// <param name="report">The report of the campaign.</param>
    /// <param name="recorded">The statistics that the run was added to, or <see langword="null"/> when no target ran (the log then has no run).</param>
    /// <returns>The JSON text, indented, with <c>\n</c> line ends and a final line end.</returns>
    internal static string ToSarif(CampaignReport report, RecordedStatistics? recorded)
    {
        ArgumentNullException.ThrowIfNull(report);
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", SarifSchemaUri);
            writer.WriteString("version", "2.1.0");
            writer.WriteStartArray("runs");
            if (recorded is not null)
            {
                foreach (FuzzTargetSample sample in recorded.Run.Targets)
                {
                    CampaignTargetReport? target = report.Targets.FirstOrDefault(item => item.Ran && string.Equals(item.Target, sample.Target, StringComparison.Ordinal));
                    if (target is not null)
                    {
                        WriteRun(writer, report, recorded, sample, target);
                    }
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Adds a run to the statistics in the corpus root and saves them; a problem with the file is a warning, never the end of the night.</summary>
    /// <param name="corpusRoot">The corpus root.</param>
    /// <param name="report">The report of the campaign.</param>
    /// <param name="error">Receives the warnings.</param>
    /// <returns>The statistics, or <see langword="null"/> when no target ran or the statistics could not be saved.</returns>
    internal static RecordedStatistics? Record(string corpusRoot, CampaignReport report, TextWriter error)
    {
        FuzzRunStatistics run = ToRun(report);
        if (run.Targets.Count == 0)
        {
            return null;
        }

        var statistics = FuzzStatistics.Load(corpusRoot);
        if (statistics.WasDamaged)
        {
            error.WriteLine($"PowerSharp.Fuzz: warning: {FuzzStatistics.FileName} could not be read; the history starts again and the file is kept as {FuzzStatistics.DamagedFileName}.");
        }

        FuzzRunStatistics stored = statistics.Add(run);
        try
        {
            statistics.Save(corpusRoot);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"PowerSharp.Fuzz: warning: the statistics could not be saved: {exception.Message}");
            return null;
        }

        return new RecordedStatistics(statistics, stored);
    }

    private static void WriteRun(Utf8JsonWriter writer, CampaignReport report, RecordedStatistics recorded, FuzzTargetSample sample, CampaignTargetReport target)
    {
        writer.WriteStartObject();
        writer.WriteStartObject("tool");
        writer.WriteStartObject("driver");
        writer.WriteString("name", HarnessName);
        writer.WriteString("version", report.EngineVersion);
        writer.WriteStartArray("rules");
        foreach ((string id, string name, string description, string requirement) in Rules)
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            writer.WriteString("name", name);
            writer.WriteStartObject("shortDescription");
            writer.WriteString("text", description);
            writer.WriteEndObject();
            writer.WriteStartObject("defaultConfiguration");
            writer.WriteString("level", "error");
            writer.WriteEndObject();
            writer.WriteStartObject("properties");
            writer.WriteString("requirement", requirement);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndObject();

        writer.WriteStartArray("invocations");
        writer.WriteStartObject();
        writer.WriteBoolean("executionSuccessful", target.StopReason != CampaignStopReason.Cancelled);
        writer.WriteString("startTimeUtc", report.Started.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        writer.WriteString("endTimeUtc", report.Finished.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        writer.WriteStartObject("properties");
        writer.WriteStartObject("counts");
        foreach ((string key, double value) in Counts(recorded.Statistics, sample, target))
        {
            writer.WriteNumber(key, value);
        }

        writer.WriteEndObject();
        writer.WriteStartObject("subset");
        writer.WriteString("name", sample.Target);
        writer.WriteString("version", report.Finished.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        writer.WriteEndObject();
        writer.WriteStartObject("toolVersions");
        writer.WriteString("engine", report.Engine + " " + report.EngineVersion);
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndArray();

        writer.WriteStartArray("results");
        foreach (string rule in target.FindingKinds.Select(RuleOf).Order(StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("ruleId", rule);
            writer.WriteNumber("ruleIndex", RuleIndex(rule));
            writer.WriteString("level", "error");
            writer.WriteStartObject("message");
            writer.WriteString("text", "The target made a finding in the campaign; it is handled through the private reporting process.");
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static int RuleIndex(string rule)
    {
        for (int i = 0; i < Rules.Count; i++)
        {
            if (string.Equals(Rules[i].Id, rule, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return 0;
    }

    private static SortedDictionary<string, double> Counts(FuzzStatistics statistics, FuzzTargetSample sample, CampaignTargetReport target)
    {
        FuzzCumulative? total = statistics.CumulativeOf(sample.Target);
        SortedDictionary<string, double> counts = new(StringComparer.Ordinal)
        {
            ["behaviours"] = sample.Behaviours,
            ["corpusRestored"] = target.CorpusRestored,
            ["corpusSize"] = sample.CorpusSize,
            ["cumulativeFuzzSeconds"] = total?.FuzzSeconds ?? sample.Seconds,
            ["executions"] = sample.Executions,
            ["executionsPerSecond"] = sample.ExecutionsPerSecond,
            ["findings"] = sample.Findings,
            ["fuzzSeconds"] = sample.Seconds,
            ["newFindings"] = sample.NewFindings,
            ["workerRestarts"] = target.WorkerRestarts,
        };
        if (sample.SecondsSinceLastFinding is { } since)
        {
            counts["secondsSinceLastFinding"] = since;
        }

        return counts;
    }
}
