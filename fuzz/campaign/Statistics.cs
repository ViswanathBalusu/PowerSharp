// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>What one target did in one campaign run, as the statistics keep it (FR-TST-242).</summary>
/// <param name="Target">The target name.</param>
/// <param name="Seconds">How long the target ran, in seconds, to two decimals.</param>
/// <param name="Executions">The inputs that ran, seeds included.</param>
/// <param name="ExecutionsPerSecond">The executions per second over the run of the target, to two decimals (NFR-TST-006).</param>
/// <param name="Behaviours">The distinct behaviour signatures seen.</param>
/// <param name="CorpusSize">The evolved inputs that the corpus folder of the target held after the run.</param>
/// <param name="Findings">The distinct findings of the run.</param>
/// <param name="NewFindings">The findings whose signature was not in the finding store yet.</param>
/// <param name="SecondsSinceLastFinding">The seconds from the last run with a finding of the target to the end of this run, or <see langword="null"/> when the target never had one; 0 when this run had one. <see cref="FuzzStatistics.Add"/> fills it.</param>
public sealed record FuzzTargetSample(
    string Target,
    double Seconds,
    long Executions,
    double ExecutionsPerSecond,
    int Behaviours,
    int CorpusSize,
    int Findings,
    int NewFindings,
    double? SecondsSinceLastFinding);

/// <summary>One campaign run in the statistics: the targets that ran, with their numbers.</summary>
/// <param name="Started">When the campaign started (UTC).</param>
/// <param name="Finished">When the campaign finished (UTC).</param>
/// <param name="Seed">The seed of the run.</param>
/// <param name="Engine">The engine name.</param>
/// <param name="EngineVersion">The engine version.</param>
/// <param name="Cancelled">Whether the run was cancelled before every target had its slice.</param>
/// <param name="Targets">The targets that ran, in the order they ran.</param>
public sealed record FuzzRunStatistics(
    DateTimeOffset Started,
    DateTimeOffset Finished,
    long Seed,
    string Engine,
    string EngineVersion,
    bool Cancelled,
    IReadOnlyList<FuzzTargetSample> Targets);

/// <summary>What all recorded runs add up to for one target: the numbers behind the 24 hour gate of FR-TST-243. They are never trimmed.</summary>
/// <param name="FuzzSeconds">The seconds the target ran in all recorded runs.</param>
/// <param name="Executions">The inputs that ran in all recorded runs.</param>
/// <param name="Runs">The number of runs in which the target ran.</param>
/// <param name="LastFinding">The end of the last run in which the target had a finding, or <see langword="null"/> for none.</param>
public sealed record FuzzCumulative(double FuzzSeconds, long Executions, int Runs, DateTimeOffset? LastFinding)
{
    /// <summary>Gets the time the target ran in all recorded runs.</summary>
    public TimeSpan FuzzTime => TimeSpan.FromSeconds(FuzzSeconds);
}

/// <summary>Which way the execution rate of a target went between its last two runs.</summary>
public enum FuzzRateTrend
{
    /// <summary>There is no earlier run to compare with.</summary>
    Unknown,

    /// <summary>The rate rose by more than <see cref="FuzzStatistics.SteadyBandPercent"/>.</summary>
    Rising,

    /// <summary>The rate changed by at most <see cref="FuzzStatistics.SteadyBandPercent"/>.</summary>
    Steady,

    /// <summary>The rate fell by more than <see cref="FuzzStatistics.SteadyBandPercent"/>.</summary>
    Falling,
}

/// <summary>How a target's numbers changed between its last two runs.</summary>
/// <param name="Target">The target name.</param>
/// <param name="Runs">The number of runs in which the target ran.</param>
/// <param name="Latest">The last sample, or <see langword="null"/> when the target never ran.</param>
/// <param name="Previous">The sample before it, or <see langword="null"/>.</param>
/// <param name="RateChangePercent">The change of the execution rate in percent of the previous rate, or <see langword="null"/> without a previous run or with a previous rate of 0.</param>
/// <param name="CorpusChange">The change of the corpus size, or <see langword="null"/> without a previous run.</param>
/// <param name="BehaviourChange">The change of the distinct behaviours, or <see langword="null"/> without a previous run.</param>
/// <param name="Rate">The direction of the rate.</param>
public sealed record FuzzTrend(
    string Target,
    int Runs,
    FuzzTargetSample? Latest,
    FuzzTargetSample? Previous,
    double? RateChangePercent,
    int? CorpusChange,
    int? BehaviourChange,
    FuzzRateTrend Rate);

/// <summary>
/// The statistics of the nightly campaigns (T36.23.03, FR-TST-242): per run and per target the executions, the executions per second, the
/// corpus size, the findings and the time since the last finding, kept in <c>campaign-statistics.json</c> next to the evolved corpora (the cache
/// of the nightly workflow keeps the folder, so each night adds to the history), with the cumulative fuzzing time per target that the release gate
/// of FR-TST-243 reads.
/// </summary>
/// <remarks>
/// The file keeps the newest <see cref="MaxRuns"/> runs; the cumulative numbers are kept for good. The output is the same for the same
/// statistics: indented, <c>\n</c> line ends, targets in ordinal order, times in UTC to the second. A file that cannot be read starts an
/// empty history (<see cref="WasDamaged"/>), and the next <see cref="Save"/> moves it aside to <see cref="DamagedFileName"/> first, so a night is
/// never lost to a damaged cache entry and the damaged file is still there to look at.
/// </remarks>
public sealed class FuzzStatistics
{
    /// <summary>The name of the file in the corpus root.</summary>
    public const string FileName = "campaign-statistics.json";

    /// <summary>The name that a file that could not be read is moved to.</summary>
    public const string DamagedFileName = "campaign-statistics.damaged.json";

    /// <summary>The version of the file layout.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The most runs that the file keeps; the newest stay.</summary>
    public const int MaxRuns = 120;

    /// <summary>The change of the execution rate between two runs, in percent, that still counts as steady.</summary>
    public const double SteadyBandPercent = 10;

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";
    private const long MaxFileBytes = 32L * 1024 * 1024;

    private readonly List<FuzzRunStatistics> _runs = [];
    private readonly SortedDictionary<string, FuzzCumulative> _cumulative = new(StringComparer.Ordinal);
    private bool _damagedFileMoved;

    /// <summary>Gets a value indicating whether the file existed but could not be read, so the statistics started empty.</summary>
    public bool WasDamaged { get; private set; }

    /// <summary>Gets the recorded runs, oldest first.</summary>
    public IReadOnlyList<FuzzRunStatistics> Runs => _runs;

    /// <summary>Gets what all recorded runs add up to, by target name.</summary>
    public IReadOnlyDictionary<string, FuzzCumulative> Cumulative => _cumulative;

    /// <summary>Reads the statistics; a missing file is an empty history, and a damaged file is an empty history with <see cref="WasDamaged"/> set.</summary>
    /// <param name="root">The corpus root.</param>
    /// <returns>The statistics.</returns>
    public static FuzzStatistics Load(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        var statistics = new FuzzStatistics();
        string path = Path.Combine(root, FileName);
        if (!File.Exists(path))
        {
            return statistics;
        }

        try
        {
            if (new FileInfo(path).Length > MaxFileBytes)
            {
                throw new InvalidDataException("The statistics file is too large.");
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            JsonElement rootElement = document.RootElement;
            if (rootElement.GetProperty("schema").GetInt32() != SchemaVersion)
            {
                throw new InvalidDataException("The statistics file has another schema.");
            }

            foreach (JsonProperty target in rootElement.GetProperty("cumulative").EnumerateObject())
            {
                JsonElement value = target.Value;
                DateTimeOffset? last = value.TryGetProperty("lastFinding", out JsonElement lastElement) ? ParseTime(lastElement) : null;
                statistics._cumulative[RequireName(target.Name)] = new FuzzCumulative(
                    NonNegative(value.GetProperty("fuzzSeconds").GetDouble()),
                    NonNegative(value.GetProperty("executions").GetInt64()),
                    (int)NonNegative(value.GetProperty("runs").GetInt32()),
                    last);
            }

            foreach (JsonElement run in rootElement.GetProperty("runs").EnumerateArray())
            {
                statistics._runs.Add(ReadRun(run));
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            statistics._runs.Clear();
            statistics._cumulative.Clear();
            statistics.WasDamaged = true;
        }

        return statistics;
    }

    /// <summary>
    /// Records a run: appends it, adds its targets to the cumulative numbers, notes which targets had a finding (the end of the run is their
    /// time of the last finding), and drops the oldest runs beyond <see cref="MaxRuns"/>.
    /// </summary>
    /// <param name="run">The run; the <see cref="FuzzTargetSample.SecondsSinceLastFinding"/> of its samples is ignored and calculated here.</param>
    /// <returns>The run as it is stored, with the time since the last finding of every target.</returns>
    /// <exception cref="ArgumentException">A target occurs twice in the run, or a number is negative or not finite.</exception>
    public FuzzRunStatistics Add(FuzzRunStatistics run)
    {
        ArgumentNullException.ThrowIfNull(run);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (FuzzTargetSample sample in run.Targets)
        {
            if (string.IsNullOrEmpty(sample.Target) || !names.Add(sample.Target))
            {
                throw new ArgumentException($"The run names the target '{sample.Target}' empty or twice.", nameof(run));
            }

            if (!double.IsFinite(sample.Seconds) || !double.IsFinite(sample.ExecutionsPerSecond)
                || sample.Seconds < 0 || sample.ExecutionsPerSecond < 0 || sample.Executions < 0
                || sample.Behaviours < 0 || sample.CorpusSize < 0 || sample.Findings < 0 || sample.NewFindings < 0)
            {
                throw new ArgumentException($"The numbers of the target '{sample.Target}' are negative or not finite.", nameof(run));
            }
        }

        DateTimeOffset finished = run.Finished.ToUniversalTime();
        List<FuzzTargetSample> stored = [];
        foreach (FuzzTargetSample sample in run.Targets)
        {
            FuzzCumulative before = _cumulative.GetValueOrDefault(sample.Target) ?? new FuzzCumulative(0, 0, 0, null);
            DateTimeOffset? last = sample.Findings > 0 ? finished : before.LastFinding;
            _cumulative[sample.Target] = new FuzzCumulative(
                Math.Round(before.FuzzSeconds + sample.Seconds, 2, MidpointRounding.ToEven),
                before.Executions + sample.Executions,
                before.Runs + 1,
                last);
            stored.Add(sample with { SecondsSinceLastFinding = last is { } time ? Math.Round(Math.Max(0, (finished - time).TotalSeconds), 2, MidpointRounding.ToEven) : null });
        }

        FuzzRunStatistics added = run with { Started = run.Started.ToUniversalTime(), Finished = finished, Targets = stored };
        _runs.Add(added);
        if (_runs.Count > MaxRuns)
        {
            _runs.RemoveRange(0, _runs.Count - MaxRuns);
        }

        return added;
    }

    /// <summary>Gets what the recorded runs add up to for a target.</summary>
    /// <param name="target">The target name.</param>
    /// <returns>The cumulative numbers, or <see langword="null"/> when the target never ran.</returns>
    public FuzzCumulative? CumulativeOf(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return _cumulative.GetValueOrDefault(target);
    }

    /// <summary>Gets the time from the last finding of a target to a moment.</summary>
    /// <param name="target">The target name.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The time, 0 when the finding is not before <paramref name="now"/>, or <see langword="null"/> when the target never had a finding.</returns>
    public TimeSpan? SinceLastFinding(string target, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(target);
        return CumulativeOf(target)?.LastFinding is { } last ? TimeSpan.FromTicks(Math.Max(0, (now - last).Ticks)) : null;
    }

    /// <summary>Compares the last two runs of a target.</summary>
    /// <param name="target">The target name.</param>
    /// <returns>The trend; its samples are <see langword="null"/> for runs that do not exist.</returns>
    public FuzzTrend TrendOf(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        FuzzTargetSample? latest = null;
        FuzzTargetSample? previous = null;
        int count = 0;
        foreach (FuzzRunStatistics run in _runs)
        {
            FuzzTargetSample? sample = run.Targets.FirstOrDefault(item => string.Equals(item.Target, target, StringComparison.Ordinal));
            if (sample is null)
            {
                continue;
            }

            count++;
            previous = latest;
            latest = sample;
        }

        if (latest is null || previous is null)
        {
            return new FuzzTrend(target, count, latest, previous, null, null, null, FuzzRateTrend.Unknown);
        }

        double? change = previous.ExecutionsPerSecond > 0
            ? Math.Round((latest.ExecutionsPerSecond - previous.ExecutionsPerSecond) / previous.ExecutionsPerSecond * 100, 2, MidpointRounding.ToEven)
            : null;
        FuzzRateTrend rate = change switch
        {
            null => FuzzRateTrend.Unknown,
            > SteadyBandPercent => FuzzRateTrend.Rising,
            < -SteadyBandPercent => FuzzRateTrend.Falling,
            _ => FuzzRateTrend.Steady,
        };
        return new FuzzTrend(target, count, latest, previous, change, latest.CorpusSize - previous.CorpusSize, latest.Behaviours - previous.Behaviours, rate);
    }

    /// <summary>Writes the statistics as JSON, in the form <see cref="Save"/> stores and <see cref="Load"/> reads.</summary>
    /// <returns>The JSON text with a final line end.</returns>
    public string ToJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", SchemaVersion);
            writer.WriteStartObject("cumulative");
            foreach ((string target, FuzzCumulative total) in _cumulative)
            {
                writer.WriteStartObject(target);
                writer.WriteNumber("fuzzSeconds", total.FuzzSeconds);
                writer.WriteNumber("executions", total.Executions);
                writer.WriteNumber("runs", total.Runs);
                if (total.LastFinding is { } last)
                {
                    writer.WriteString("lastFinding", last.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteStartArray("runs");
            foreach (FuzzRunStatistics run in _runs)
            {
                writer.WriteStartObject();
                writer.WriteString("started", run.Started.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));
                writer.WriteString("finished", run.Finished.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));
                writer.WriteNumber("seed", run.Seed);
                writer.WriteString("engine", run.Engine);
                writer.WriteString("engineVersion", run.EngineVersion);
                writer.WriteBoolean("cancelled", run.Cancelled);
                writer.WriteStartArray("targets");
                foreach (FuzzTargetSample sample in run.Targets)
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", sample.Target);
                    writer.WriteNumber("seconds", sample.Seconds);
                    writer.WriteNumber("executions", sample.Executions);
                    writer.WriteNumber("executionsPerSecond", sample.ExecutionsPerSecond);
                    writer.WriteNumber("behaviours", sample.Behaviours);
                    writer.WriteNumber("corpusSize", sample.CorpusSize);
                    writer.WriteNumber("findings", sample.Findings);
                    writer.WriteNumber("newFindings", sample.NewFindings);
                    if (sample.SecondsSinceLastFinding is { } since)
                    {
                        writer.WriteNumber("secondsSinceLastFinding", since);
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Writes the statistics to <see cref="FileName"/> in the corpus root, through a temporary file; a damaged file that was not read is moved aside first.</summary>
    /// <param name="root">The corpus root.</param>
    public void Save(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        _ = Directory.CreateDirectory(root);
        string path = Path.Combine(root, FileName);
        if (WasDamaged && !_damagedFileMoved && File.Exists(path))
        {
            File.Move(path, Path.Combine(root, DamagedFileName), overwrite: true);
            _damagedFileMoved = true;
        }

        string temporary = path + ".tmp";
        File.WriteAllText(temporary, ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Writes the statistics of the last run as a Markdown table for the job summary (the dashboard of FR-TST-482 shows the same numbers): per
    /// target the executions per second and their change since the previous run, the corpus size and its change, the behaviours, the findings,
    /// the time since the last finding and the time the target ran in all recorded runs.
    /// </summary>
    /// <returns>The Markdown text.</returns>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        _ = text.Append("### Fuzzing statistics\n\n");
        if (_runs.Count == 0)
        {
            _ = text.Append("No campaign has been recorded yet.\n");
            return text.ToString();
        }

        FuzzRunStatistics run = _runs[^1];
        _ = text.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"Latest run: {run.Finished.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}. Targets: {run.Targets.Count}. Runs recorded: {_runs.Count}.\n\n"));
        _ = text.Append("| Target | Inputs/s | Change | Corpus | Change | Behaviours | Findings | Since last finding | Fuzzed in all runs |\n");
        _ = text.Append("|---|---:|---:|---:|---:|---:|---:|---|---:|\n");
        foreach (FuzzTargetSample sample in run.Targets)
        {
            FuzzTrend trend = TrendOf(sample.Target);
            FuzzCumulative total = _cumulative.GetValueOrDefault(sample.Target) ?? new FuzzCumulative(sample.Seconds, sample.Executions, 1, null);
            _ = text.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"| {Escape(sample.Target)} | {sample.ExecutionsPerSecond:F1} | {FormatPercent(trend.RateChangePercent)} | {sample.CorpusSize} | {FormatChange(trend.CorpusChange)} | {sample.Behaviours} | {sample.Findings} ({sample.NewFindings} new) | {FormatSince(sample.SecondsSinceLastFinding)} | {total.FuzzTime.TotalHours:F2} h |\n"));
        }

        return text.ToString();
    }

    /// <summary>Formats the time since the last finding for a table.</summary>
    /// <param name="seconds">The seconds, or <see langword="null"/> for a target that never had a finding.</param>
    /// <returns><c>never</c>, <c>this run</c>, or the time in minutes, hours or days with one decimal.</returns>
    public static string FormatSince(double? seconds)
    {
        if (seconds is not { } value)
        {
            return "never";
        }

        return value switch
        {
            <= 0 => "this run",
            < 3600 => string.Create(CultureInfo.InvariantCulture, $"{value / 60:F1} min"),
            < 172800 => string.Create(CultureInfo.InvariantCulture, $"{value / 3600:F1} h"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{value / 86400:F1} d"),
        };
    }

    private static string FormatPercent(double? percent)
    {
        return percent is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value:+0.0;-0.0;0.0}%") : "n/a";
    }

    private static string FormatChange(int? change)
    {
        return change is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value:+0;-0;0}") : "n/a";
    }

    private static string Escape(string text)
    {
        return text.Replace("|", "\\|", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
    }

    private static string RequireName(string name)
    {
        return name.Length == 0 ? throw new InvalidDataException("A target name is empty.") : name;
    }

    private static double NonNegative(double value)
    {
        return double.IsFinite(value) && value >= 0 ? value : throw new InvalidDataException("A number is negative or not finite.");
    }

    private static long NonNegative(long value)
    {
        return value >= 0 ? value : throw new InvalidDataException("A number is negative.");
    }

    private static DateTimeOffset ParseTime(JsonElement element)
    {
        return DateTimeOffset.ParseExact(
            element.GetString() ?? string.Empty,
            TimeFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }

    private static FuzzRunStatistics ReadRun(JsonElement run)
    {
        List<FuzzTargetSample> targets = [];
        foreach (JsonElement sample in run.GetProperty("targets").EnumerateArray())
        {
            targets.Add(new FuzzTargetSample(
                RequireName(sample.GetProperty("name").GetString() ?? string.Empty),
                NonNegative(sample.GetProperty("seconds").GetDouble()),
                NonNegative(sample.GetProperty("executions").GetInt64()),
                NonNegative(sample.GetProperty("executionsPerSecond").GetDouble()),
                (int)NonNegative(sample.GetProperty("behaviours").GetInt32()),
                (int)NonNegative(sample.GetProperty("corpusSize").GetInt32()),
                (int)NonNegative(sample.GetProperty("findings").GetInt32()),
                (int)NonNegative(sample.GetProperty("newFindings").GetInt32()),
                sample.TryGetProperty("secondsSinceLastFinding", out JsonElement since) ? NonNegative(since.GetDouble()) : null));
        }

        return new FuzzRunStatistics(
            ParseTime(run.GetProperty("started")),
            ParseTime(run.GetProperty("finished")),
            run.GetProperty("seed").GetInt64(),
            run.GetProperty("engine").GetString() ?? string.Empty,
            run.GetProperty("engineVersion").GetString() ?? string.Empty,
            run.GetProperty("cancelled").GetBoolean(),
            targets);
    }
}
