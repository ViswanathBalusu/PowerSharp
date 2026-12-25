// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Bench;

/// <summary>One run in the store: what was measured, from which commit and branch, and on which computer.</summary>
/// <param name="SchemaVersion">The version of this record, <see cref="TrendStore.CurrentSchemaVersion"/>.</param>
/// <param name="Commit">The commit that was built.</param>
/// <param name="Branch">The branch it was built from.</param>
/// <param name="Computer">The folder of the computer, <see cref="TrendStore.ComputerOf"/>.</param>
/// <param name="Timestamp">When the last benchmark of the run ended.</param>
/// <param name="Run">The results, with the samples, which a comparison needs.</param>
public sealed record TrendRecord(string SchemaVersion, string Commit, string Branch, string Computer, DateTimeOffset Timestamp, BenchmarkRun Run);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n", RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(TrendRecord))]
internal sealed partial class TrendJsonContext : JsonSerializerContext
{
}

/// <summary>
/// The history of the benchmark results (T35.09.06, FR-NFR-071): a folder with one folder per computer and one file per run, so that it can live in a branch, in an artifact or on a disk, and two
/// runs never change the same file. Runs are only added. A baseline is made from runs of the main branch on the same computer and from nothing else (FR-NFR-074).
/// </summary>
/// <param name="folder">The folder of the store. The first <see cref="Append"/> creates it.</param>
public sealed class TrendStore(string folder)
{
    /// <summary>The version of <see cref="TrendRecord"/>.</summary>
    public const string CurrentSchemaVersion = "1.0";

    /// <summary>The branch whose results become baselines.</summary>
    public const string MainBranch = "main";

    /// <summary>
    /// The name of the folder of a computer: profile, system, processor and cores. The hosted runners of one profile have different processors, and their times cannot be compared.
    /// </summary>
    /// <exception cref="ArgumentException">The computer has no profile (<see cref="EnvironmentProbe.MachineVariable"/>), so it cannot be told from another one of the same model.</exception>
    public static string ComputerOf(EnvironmentInfo environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.Machine is "" or "unregistered")
        {
            throw new ArgumentException($"the results name no computer; set {EnvironmentProbe.MachineVariable} to its profile (docs/perf/machines.md)", nameof(environment));
        }

        StringBuilder name = new();
        foreach (char c in string.Create(CultureInfo.InvariantCulture, $"{environment.Machine} {environment.Rid} {environment.Cpu} {environment.LogicalCores}"))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                name.Append(char.ToLowerInvariant(c));
            }
            else if (name.Length > 0 && name[^1] != '-')
            {
                name.Append('-');
            }
        }

        return name.ToString().Trim('-');
    }

    /// <summary>Adds a run and returns the path of its file. The same run again changes nothing.</summary>
    /// <param name="run">The results of one commit on one computer.</param>
    /// <param name="branch">The branch of the commit.</param>
    /// <exception cref="ArgumentException">The run is empty, is of several commits or computers, or does not tell its commit or computer.</exception>
    /// <exception cref="IOException">The store has another run of this commit, computer and time: a run is never replaced.</exception>
    public string Append(BenchmarkRun run, string branch)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);
        string[] commits = [.. run.Results.Select(static result => result.CommitSha).Distinct(StringComparer.Ordinal)];
        string[] computers = [.. run.Results.Select(static result => ComputerOf(result.Environment)).Distinct(StringComparer.Ordinal)];
        if (commits is not [var commit] || computers is not [var computer])
        {
            throw new ArgumentException("a run in the store has results, all of one commit and one computer", nameof(run));
        }

        if (commit.Length == 0 || !commit.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException($"the results name no commit but '{commit}'; build them from a checkout", nameof(run));
        }

        DateTimeOffset timestamp = run.Results.Max(static result => result.Timestamp).ToUniversalTime();
        TrendRecord record = new(CurrentSchemaVersion, commit, branch, computer, timestamp, run);
        string json = JsonSerializer.Serialize(record, TrendJsonContext.Default.TrendRecord) + "\n";
        string path = Path.Combine(folder, computer, string.Create(CultureInfo.InvariantCulture, $"{timestamp:yyyyMMdd'T'HHmmss'Z'}-{commit[..Math.Min(12, commit.Length)]}.json"));
        if (File.Exists(path) && File.ReadAllText(path) == json)
        {
            return path;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(Encoding.UTF8.GetBytes(json));
        return path;
    }

    /// <summary>The runs of a computer, oldest first; none when the store does not know it.</summary>
    /// <param name="computer">The computer, <see cref="ComputerOf"/>.</param>
    /// <exception cref="JsonException">A file is no record of this version, or is in the folder of another computer.</exception>
    public IReadOnlyList<TrendRecord> Read(string computer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(computer);
        string runs = Path.Combine(folder, computer);
        return Directory.Exists(runs)
            ? [.. Directory.EnumerateFiles(runs, "*.json").Select(path => ReadRecord(path, computer)).OrderBy(static record => record.Timestamp).ThenBy(static record => record.Commit, StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// The baseline for a run: of each benchmark the newest result of the main branch on the same computer that is older than the run, because a run need not have every benchmark.
    /// <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="candidate">The run to judge.</param>
    /// <exception cref="ArgumentException">The run is empty or names no computer.</exception>
    public BenchmarkRun? Baseline(BenchmarkRun candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Results.Count == 0)
        {
            throw new ArgumentException("the run has no results", nameof(candidate));
        }

        DateTimeOffset start = candidate.Results.Min(static result => result.Timestamp);
        SortedDictionary<string, BenchmarkResult> newest = new(StringComparer.Ordinal);
        foreach (TrendRecord record in Read(ComputerOf(candidate.Results[0].Environment)).Where(record => record.Branch == MainBranch && record.Timestamp < start))
        {
            foreach (BenchmarkResult result in record.Run.Results)
            {
                newest[result.Id] = result;
            }
        }

        return newest.Count == 0 ? null : new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [.. newest.Values]);
    }

    private static TrendRecord ReadRecord(string path, string computer)
    {
        try
        {
            TrendRecord record = JsonSerializer.Deserialize(File.ReadAllText(path), TrendJsonContext.Default.TrendRecord) ?? throw new JsonException("it is empty");
            return record.SchemaVersion != CurrentSchemaVersion ? throw new JsonException($"it has schema version '{record.SchemaVersion}', not '{CurrentSchemaVersion}'")
                : record.Computer != computer ? throw new JsonException($"it is a run of the computer '{record.Computer}'")
                : record;
        }
        catch (JsonException exception)
        {
            throw new JsonException($"{path} is no run of the trend store: {exception.Message}", exception);
        }
    }
}
