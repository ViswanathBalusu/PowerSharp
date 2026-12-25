// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Bench;

/// <summary>One area of the repository: the files below <paramref name="Paths"/> and the benchmarks that run their code.</summary>
/// <param name="Paths">Prefixes of repository-relative paths with forward slashes.</param>
/// <param name="Benchmarks">IDs, where a star at the end stands for any rest. The star alone is every benchmark that is not in <see cref="BenchmarkAreas.LeftOut"/>.</param>
public sealed record BenchmarkArea(IReadOnlyList<string> Paths, IReadOnlyList<string> Benchmarks);

/// <summary>
/// Which benchmarks the pull-request gate runs (FR-NFR-070): not all of them fit into the ten minutes of a quick run (FR-NFR-024), so <c>eng/benchmark-areas.json</c> says what a changed file can
/// make slower. The area with the longest matching path counts; a file that is in none has no benchmarks.
/// </summary>
public sealed class BenchmarkAreas
{
    private const string Everything = "*";

    /// <summary>Creates the map.</summary>
    /// <param name="areas">The areas.</param>
    /// <param name="leftOut">IDs or patterns that <c>*</c> does not stand for, because they take too long for a change that touches everything.</param>
    public BenchmarkAreas(IReadOnlyList<BenchmarkArea> areas, IReadOnlyList<string> leftOut)
    {
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(leftOut);
        Areas = areas;
        LeftOut = leftOut;
    }

    /// <summary>Gets the areas.</summary>
    public IReadOnlyList<BenchmarkArea> Areas { get; }

    /// <summary>Gets what <c>*</c> does not stand for.</summary>
    public IReadOnlyList<string> LeftOut { get; }

    /// <summary>Reads the map.</summary>
    /// <param name="json">The text of <c>eng/benchmark-areas.json</c>.</param>
    /// <returns>The map.</returns>
    /// <exception cref="JsonException">The text is no such map.</exception>
    public static BenchmarkAreas Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            return new BenchmarkAreas(
                [.. root.GetProperty("areas").EnumerateArray().Select(static area => new BenchmarkArea(Strings(area, "paths"), Strings(area, "benchmarks")))],
                Strings(root, "leftOut"));
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException)
        {
            throw new JsonException("The map of the benchmark areas is not valid: " + exception.Message, exception);
        }
    }

    /// <summary>Whether <paramref name="pattern"/> is <paramref name="id"/> or its beginning followed by a star.</summary>
    public static bool Matches(string pattern, string id)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(id);
        return pattern.EndsWith('*') ? id.StartsWith(pattern[..^1], StringComparison.Ordinal) : string.Equals(pattern, id, StringComparison.Ordinal);
    }

    /// <summary>The benchmarks among <paramref name="ids"/> that run the code of the changed files, in the order of <paramref name="ids"/>.</summary>
    public IReadOnlyList<string> Select(IEnumerable<string> changedFiles, IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(changedFiles);
        ArgumentNullException.ThrowIfNull(ids);
        HashSet<string> patterns = [.. changedFiles.Where(IsMeasured).SelectMany(file => Find(file)?.Benchmarks ?? [])];
        return [.. ids.Where(id => patterns.Any(pattern => pattern == Everything ? !LeftOut.Any(slow => Matches(slow, id)) : Matches(pattern, id)))];
    }

    /// <summary>The patterns of the map that stand for none of <paramref name="ids"/>: benchmarks that were renamed or removed.</summary>
    public IReadOnlyList<string> Unknown(IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return [.. Areas.SelectMany(static area => area.Benchmarks).Concat(LeftOut).Distinct(StringComparer.Ordinal).Where(pattern => !ids.Any(id => Matches(pattern, id)))];
    }

    private static List<string> Strings(JsonElement owner, string name)
    {
        return [.. owner.GetProperty(name).EnumerateArray().Select(static item => item.GetString() ?? throw new InvalidOperationException("null"))];
    }

    // Texts beside the code change no program.
    private static bool IsMeasured(string file)
    {
        string name = file[(file.LastIndexOf('/') + 1)..];
        return !name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !(name.StartsWith("PublicAPI.", StringComparison.Ordinal) && name.EndsWith(".txt", StringComparison.Ordinal));
    }

    private BenchmarkArea? Find(string file)
    {
        BenchmarkArea? best = null;
        int length = -1;
        foreach (BenchmarkArea area in Areas)
        {
            foreach (string path in area.Paths)
            {
                if (path.Length > length && file.StartsWith(path, StringComparison.Ordinal))
                {
                    (best, length) = (area, path.Length);
                }
            }
        }

        return best;
    }
}
