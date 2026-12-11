// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Fuzz.Seeds;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>The evolved corpus of a target as <see cref="CampaignCorpus.Restore"/> read it.</summary>
/// <param name="Inputs">The inputs, in ordinal order of their file names.</param>
/// <param name="Skipped">The number of files that were left out because they are larger than <see cref="SeedCorpus.MaxFileBytes"/>.</param>
public sealed record CorpusRestore(IReadOnlyList<ReadOnlyMemory<byte>> Inputs, int Skipped);

/// <summary>What <see cref="CampaignCorpus.Save"/> did.</summary>
/// <param name="Saved">The number of inputs that the folder holds now.</param>
/// <param name="Added">The number of files written: inputs that were not there.</param>
/// <param name="Removed">The number of files removed: inputs that are not in the corpus any more.</param>
public sealed record CorpusSave(int Saved, int Added, int Removed);

/// <summary>
/// The evolved corpora on disk (FR-TST-240): <c>&lt;corpus root&gt;/&lt;target&gt;/&lt;hash&gt;.bin</c>, the layout of the seed corpora
/// (<see cref="SeedCorpus"/>), so a corpus can be used as a seed folder. The nightly workflow keeps the folder between runs.
/// </summary>
public static class CampaignCorpus
{
    /// <summary>Reads the evolved corpus of a target; a file that is not a valid corpus input is left out, not an error, so one damaged cache entry does not stop the night.</summary>
    /// <param name="root">The corpus root.</param>
    /// <param name="target">The target name.</param>
    /// <returns>The inputs, empty when the folder does not exist.</returns>
    public static CorpusRestore Restore(string root, string target)
    {
        string directory = SeedCorpus.GetDirectory(root, target);
        if (!Directory.Exists(directory))
        {
            return new CorpusRestore([], 0);
        }

        List<ReadOnlyMemory<byte>> inputs = [];
        int skipped = 0;
        foreach (string file in Directory.GetFiles(directory, "*" + SeedCorpus.FileExtension).Order(StringComparer.Ordinal))
        {
            if (!string.Equals(Path.GetExtension(file), SeedCorpus.FileExtension, StringComparison.Ordinal))
            {
                continue;
            }

            if (new FileInfo(file).Length > SeedCorpus.MaxFileBytes)
            {
                skipped++;
                continue;
            }

            inputs.Add(File.ReadAllBytes(file));
        }

        return new CorpusRestore(inputs, skipped);
    }

    /// <summary>
    /// Makes the folder of a target hold exactly the given inputs: writes the missing ones, removes the corpus files that are not in the
    /// list. The files of other names stay. Each file is written to a temporary file first and moved into place.
    /// </summary>
    /// <param name="root">The corpus root.</param>
    /// <param name="target">The target name.</param>
    /// <param name="inputs">The inputs to keep, in the order of preference: when there are more than <paramref name="limit"/> distinct inputs, the first ones stay.</param>
    /// <param name="limit">The most inputs the folder holds.</param>
    /// <returns>What changed.</returns>
    public static CorpusSave Save(string root, string target, IEnumerable<ReadOnlyMemory<byte>> inputs, int limit)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        string directory = SeedCorpus.GetDirectory(root, target);
        SortedSet<string> wanted = new(StringComparer.Ordinal);
        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal);
        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            if (wanted.Count >= limit)
            {
                break;
            }

            string name = SeedCorpus.FileNameOf(input.Span);
            if (wanted.Add(name))
            {
                content.Add(name, input);
            }
        }

        if (wanted.Count == 0 && !Directory.Exists(directory))
        {
            return new CorpusSave(0, 0, 0);
        }

        _ = Directory.CreateDirectory(directory);
        int added = 0;
        int removed = 0;
        foreach (string file in Directory.GetFiles(directory, "*" + SeedCorpus.FileExtension))
        {
            string name = Path.GetFileName(file);
            if (IsCorpusFileName(name) && !wanted.Contains(name))
            {
                File.Delete(file);
                removed++;
            }
        }

        foreach (string name in wanted)
        {
            string path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                continue;
            }

            string temporary = path + ".tmp";
            File.WriteAllBytes(temporary, content[name].Span);
            File.Move(temporary, path, overwrite: true);
            added++;
        }

        return new CorpusSave(wanted.Count, added, removed);
    }

    /// <summary>Tells whether a file name is one that <see cref="Save"/> makes: <see cref="SeedCorpus.HashLength"/> lowercase hexadecimal characters and <c>.bin</c>.</summary>
    /// <param name="name">The file name.</param>
    /// <returns><see langword="true"/> for a corpus file.</returns>
    public static bool IsCorpusFileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length != SeedCorpus.HashLength + SeedCorpus.FileExtension.Length || !name.EndsWith(SeedCorpus.FileExtension, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in name.AsSpan(0, SeedCorpus.HashLength))
        {
            if (!char.IsAsciiHexDigitLower(c))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// What the campaign remembers between runs, in <c>campaign-state.json</c> next to the corpora: when each target found a finding, so that
/// the recent findings can weight the next night's time (<see cref="CampaignPlanner"/>). The file is part of the cached corpus folder.
/// </summary>
public sealed class CampaignState
{
    /// <summary>The name of the file in the corpus root.</summary>
    public const string FileName = "campaign-state.json";

    /// <summary>The version of the file layout.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The most findings per target that the file keeps; the newest stay.</summary>
    public const int MaxFindingsPerTarget = 64;

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    private readonly SortedDictionary<string, List<DateTimeOffset>> _findings = new(StringComparer.Ordinal);

    /// <summary>Gets a value indicating whether the file existed but could not be read, so the state started empty.</summary>
    public bool WasDamaged { get; private set; }

    /// <summary>Reads the state; a missing file is an empty state, and a damaged file is an empty state with <see cref="WasDamaged"/> set.</summary>
    /// <param name="root">The corpus root.</param>
    /// <returns>The state.</returns>
    public static CampaignState Load(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        var state = new CampaignState();
        string path = Path.Combine(root, FileName);
        if (!File.Exists(path))
        {
            return state;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            foreach (JsonProperty target in document.RootElement.GetProperty("findings").EnumerateObject())
            {
                List<DateTimeOffset> times = [];
                foreach (JsonElement time in target.Value.EnumerateArray())
                {
                    times.Add(DateTimeOffset.ParseExact(time.GetString() ?? string.Empty, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal));
                }

                state._findings[target.Name] = times;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or IOException)
        {
            state._findings.Clear();
            state.WasDamaged = true;
        }

        return state;
    }

    /// <summary>Counts the findings of a target made within a window before a time.</summary>
    /// <param name="target">The target name.</param>
    /// <param name="now">The end of the window.</param>
    /// <param name="window">The length of the window.</param>
    /// <returns>The number of findings.</returns>
    public int RecentFindings(string target, DateTimeOffset now, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(target);
        return _findings.TryGetValue(target, out List<DateTimeOffset>? times) ? times.Count(time => time > now - window && time <= now) : 0;
    }

    /// <summary>Records a finding of a target.</summary>
    /// <param name="target">The target name.</param>
    /// <param name="time">When it was made.</param>
    public void AddFinding(string target, DateTimeOffset time)
    {
        ArgumentException.ThrowIfNullOrEmpty(target);
        if (!_findings.TryGetValue(target, out List<DateTimeOffset>? times))
        {
            times = [];
            _findings.Add(target, times);
        }

        times.Add(time.ToUniversalTime());
    }

    /// <summary>
    /// Writes the state: findings older than four windows are dropped, and so are all but the newest <see cref="MaxFindingsPerTarget"/> of a
    /// target. The output is the same for the same state: indented, <c>\n</c> line ends, targets in ordinal order, times in UTC to the second.
    /// </summary>
    /// <param name="root">The corpus root.</param>
    /// <param name="now">The time of the call.</param>
    /// <param name="window">The recent window.</param>
    public void Save(string root, DateTimeOffset now, TimeSpan window)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        _ = Directory.CreateDirectory(root);
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", SchemaVersion);
            writer.WriteStartObject("findings");
            foreach ((string target, List<DateTimeOffset> times) in _findings)
            {
                DateTimeOffset[] kept = [.. times.Where(time => time > now - (window * 4)).Order().TakeLast(MaxFindingsPerTarget)];
                if (kept.Length == 0)
                {
                    continue;
                }

                writer.WriteStartArray(target);
                foreach (DateTimeOffset time in kept)
                {
                    writer.WriteStringValue(time.ToString(TimeFormat, CultureInfo.InvariantCulture));
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        string path = Path.Combine(root, FileName);
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, [.. stream.ToArray(), (byte)'\n']);
        File.Move(temporary, path, overwrite: true);
    }
}
