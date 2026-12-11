// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>What one target did in a campaign (FR-TST-240, NFR-TST-006).</summary>
public sealed class CampaignTargetReport
{
    internal CampaignTargetReport(
        string target,
        FuzzInputFormat format,
        long weight,
        int recentFindings,
        TimeSpan allocated,
        FuzzCampaignResult result,
        int corpusRestored,
        CorpusSave corpus,
        int newFindings,
        string note)
    {
        Target = target;
        Format = format;
        Weight = weight;
        RecentFindings = recentFindings;
        Allocated = allocated;
        Executions = result.Executions;
        Behaviours = result.Behaviours;
        Elapsed = result.Elapsed;
        StopReason = result.StopReason;
        Findings = result.Findings.Count;
        NewFindings = newFindings;
        FindingKinds = [.. result.Findings.Select(static finding => finding.Kind)];
        WorkerRestarts = result.WorkerRestarts;
        CorpusRestored = corpusRestored;
        CorpusSaved = corpus.Saved;
        CorpusAdded = corpus.Added;
        CorpusRemoved = corpus.Removed;
        Note = note;
        Ran = true;
    }

    private CampaignTargetReport(string target, FuzzInputFormat format, long weight, int recentFindings, int corpusRestored, string note)
    {
        Target = target;
        Format = format;
        Weight = weight;
        RecentFindings = recentFindings;
        CorpusRestored = corpusRestored;
        CorpusSaved = corpusRestored;
        Note = note;
    }

    /// <summary>Gets the target name.</summary>
    public string Target { get; }

    /// <summary>Gets the input format of the target.</summary>
    public FuzzInputFormat Format { get; }

    /// <summary>Gets the weight that the plan used (<see cref="CampaignPlanner"/>).</summary>
    public long Weight { get; }

    /// <summary>Gets the findings of the target in the recent window before the run.</summary>
    public int RecentFindings { get; }

    /// <summary>Gets the time slice the target was given.</summary>
    public TimeSpan Allocated { get; }

    /// <summary>Gets a value indicating whether the target ran; it did not when the campaign was cancelled or out of time.</summary>
    public bool Ran { get; }

    /// <summary>Gets the inputs that ran, seeds included.</summary>
    public long Executions { get; }

    /// <summary>Gets the distinct behaviour signatures seen.</summary>
    public int Behaviours { get; }

    /// <summary>Gets how long the target ran.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>Gets why the target's run stopped.</summary>
    public CampaignStopReason StopReason { get; }

    /// <summary>Gets the executions per second over the whole run of the target, worker processes included; 0 when it did not run.</summary>
    public double ExecutionsPerSecond => Elapsed > TimeSpan.Zero ? Executions / Elapsed.TotalSeconds : 0;

    /// <summary>Gets the distinct findings of the run.</summary>
    public int Findings { get; }

    /// <summary>Gets the findings whose signature was not in the finding store yet (all of them when there is no store).</summary>
    public int NewFindings { get; }

    /// <summary>Gets the kind of each finding of the run (T36.23.03: the statistics write the rule of each, never anything else of a finding).</summary>
    public IReadOnlyList<FindingKind> FindingKinds { get; } = [];

    /// <summary>Gets the worker processes started to replace one that crashed or was killed.</summary>
    public int WorkerRestarts { get; }

    /// <summary>Gets the evolved inputs that were restored before the run.</summary>
    public int CorpusRestored { get; }

    /// <summary>Gets the evolved inputs that the corpus folder holds after the run.</summary>
    public int CorpusSaved { get; }

    /// <summary>Gets the corpus files written.</summary>
    public int CorpusAdded { get; }

    /// <summary>Gets the corpus files removed.</summary>
    public int CorpusRemoved { get; }

    /// <summary>Gets a remark such as a skipped corpus file or why the target did not run; empty for none.</summary>
    public string Note { get; }

    internal static CampaignTargetReport NotRun(string target, FuzzInputFormat format, long weight, int recentFindings, int corpusRestored, string reason)
    {
        return new CampaignTargetReport(target, format, weight, recentFindings, corpusRestored, reason);
    }

    internal string ToLogLine()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Target}: {Executions} inputs in {Elapsed.TotalSeconds:F1} s ({ExecutionsPerSecond:F1}/s), {Behaviours} behaviours, corpus {CorpusRestored} -> {CorpusSaved}, {Findings} findings ({NewFindings} new); stopped at the {Describe(StopReason)}, slice {Allocated.TotalSeconds:F0} s, weight {Weight}.");
    }

    internal static string Describe(CampaignStopReason reason)
    {
        return reason switch
        {
            CampaignStopReason.InputLimit => "input limit",
            CampaignStopReason.TimeLimit => "time limit",
            CampaignStopReason.FindingLimit => "finding limit",
            _ => "cancellation",
        };
    }
}

/// <summary>The result of a campaign: what each target did, in a form that the dashboard and the statistics read (<see cref="ToJson"/>).</summary>
public sealed class CampaignReport
{
    /// <summary>The version of the JSON layout.</summary>
    public const int SchemaVersion = 1;

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    internal CampaignReport(
        string engine,
        string engineVersion,
        long seed,
        TimeSpan requested,
        DateTimeOffset started,
        DateTimeOffset finished,
        TimeSpan elapsed,
        bool cancelled,
        IReadOnlyList<CampaignTargetReport> targets)
    {
        Engine = engine;
        EngineVersion = engineVersion;
        Seed = seed;
        Requested = requested;
        Started = started;
        Finished = finished;
        Elapsed = elapsed;
        Cancelled = cancelled;
        Targets = targets;
    }

    /// <summary>Gets the engine name.</summary>
    public string Engine { get; }

    /// <summary>Gets the engine version.</summary>
    public string EngineVersion { get; }

    /// <summary>Gets the seed of the run.</summary>
    public long Seed { get; }

    /// <summary>Gets the time the campaign was asked to spread over its targets.</summary>
    public TimeSpan Requested { get; }

    /// <summary>Gets when the campaign started (UTC).</summary>
    public DateTimeOffset Started { get; }

    /// <summary>Gets when the campaign finished (UTC).</summary>
    public DateTimeOffset Finished { get; }

    /// <summary>Gets the wall-clock time of the whole run, minimizing the findings included.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>Gets a value indicating whether the run was cancelled before every target had its slice.</summary>
    public bool Cancelled { get; }

    /// <summary>Gets what each target did, in the order they ran.</summary>
    public IReadOnlyList<CampaignTargetReport> Targets { get; }

    /// <summary>Gets the time that the targets fuzzed: the sum of their run times, which is what the 24 hour gate of FR-TST-243 counts.</summary>
    public TimeSpan FuzzTime => TimeSpan.FromTicks(Targets.Sum(static target => target.Elapsed.Ticks));

    /// <summary>Gets the inputs that ran in all targets.</summary>
    public long Executions => Targets.Sum(static target => target.Executions);

    /// <summary>Gets the distinct findings of all targets.</summary>
    public int Findings => Targets.Sum(static target => target.Findings);

    /// <summary>Gets the new findings of all targets.</summary>
    public int NewFindings => Targets.Sum(static target => target.NewFindings);

    /// <summary>
    /// Writes the report as JSON: indented, <c>\n</c> line ends, a final line end, property order fixed, times in UTC to the second,
    /// rates and seconds rounded to two decimals.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", SchemaVersion);
            writer.WriteString("engine", Engine);
            writer.WriteString("engineVersion", EngineVersion);
            writer.WriteNumber("seed", Seed);
            writer.WriteString("started", Started.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));
            writer.WriteString("finished", Finished.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));
            writer.WriteNumber("requestedSeconds", Seconds(Requested));
            writer.WriteNumber("elapsedSeconds", Seconds(Elapsed));
            writer.WriteNumber("fuzzSeconds", Seconds(FuzzTime));
            writer.WriteBoolean("cancelled", Cancelled);
            writer.WriteNumber("executions", Executions);
            writer.WriteNumber("findings", Findings);
            writer.WriteNumber("newFindings", NewFindings);
            writer.WriteStartArray("targets");
            foreach (CampaignTargetReport target in Targets)
            {
                writer.WriteStartObject();
                writer.WriteString("name", target.Target);
                writer.WriteString("format", target.Format.ToString());
                writer.WriteBoolean("ran", target.Ran);
                writer.WriteNumber("weight", target.Weight);
                writer.WriteNumber("recentFindings", target.RecentFindings);
                writer.WriteNumber("allocatedSeconds", Seconds(target.Allocated));
                writer.WriteNumber("elapsedSeconds", Seconds(target.Elapsed));
                writer.WriteString("stopReason", target.Ran ? target.StopReason.ToString() : "NotRun");
                writer.WriteNumber("executions", target.Executions);
                writer.WriteNumber("executionsPerSecond", Math.Round(target.ExecutionsPerSecond, 2, MidpointRounding.ToEven));
                writer.WriteNumber("behaviours", target.Behaviours);
                writer.WriteNumber("corpusRestored", target.CorpusRestored);
                writer.WriteNumber("corpusSaved", target.CorpusSaved);
                writer.WriteNumber("corpusAdded", target.CorpusAdded);
                writer.WriteNumber("corpusRemoved", target.CorpusRemoved);
                writer.WriteNumber("findings", target.Findings);
                writer.WriteNumber("newFindings", target.NewFindings);
                writer.WriteNumber("workerRestarts", target.WorkerRestarts);
                writer.WriteString("note", target.Note);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Writes a Markdown summary (a table of the targets) for the job summary of the workflow.</summary>
    /// <returns>The Markdown text.</returns>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        _ = text.Append("### Fuzzing campaign\n\n");
        _ = text.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"{Targets.Count} targets, {FuzzTime.TotalHours:F2} h of fuzzing in {Elapsed.TotalHours:F2} h (asked for {Requested.TotalHours:F2} h), {Executions} inputs, {Findings} findings ({NewFindings} new), seed {Seed}, engine {Engine} {EngineVersion}.{(Cancelled ? " Cancelled." : string.Empty)}\n\n"));
        _ = text.Append("| Target | Format | Slice (s) | Ran (s) | Inputs | Inputs/s | Behaviours | Corpus | Findings | Stopped at |\n");
        _ = text.Append("|---|---|---:|---:|---:|---:|---:|---:|---:|---|\n");
        foreach (CampaignTargetReport target in Targets)
        {
            _ = text.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"| {target.Target} | {target.Format} | {target.Allocated.TotalSeconds:F0} | {target.Elapsed.TotalSeconds:F0} | {target.Executions} | {target.ExecutionsPerSecond:F1} | {target.Behaviours} | {target.CorpusRestored} -> {target.CorpusSaved} | {target.Findings} ({target.NewFindings} new) | {(target.Ran ? CampaignTargetReport.Describe(target.StopReason) : target.Note)} |\n"));
        }

        return text.ToString();
    }

    private static double Seconds(TimeSpan time)
    {
        return Math.Round(time.TotalSeconds, 2, MidpointRounding.ToEven);
    }
}
