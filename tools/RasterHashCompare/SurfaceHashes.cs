// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The files and the comparison of RasterHashCompare.cs (T25.13.04; TR-RAS-015), in a file of its own so that the tests compile it in.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PowerSharp.Tools.RasterHashCompare;

/// <summary>
/// The hashes of the surfaces of one RID: a JSON file <c>&lt;rid&gt;.json</c> with <c>format</c>, <c>version</c> and <c>surfaces</c>, an object from <c>&lt;dpi&gt;/&lt;scene&gt;</c> to the SHA-256 of
/// the pixels, as in <c>tests/scenes/golden/hashes.json</c>.
/// </summary>
internal static class SurfaceHashes
{
    private const string Format = "powersharp-raster-hashes";
    private const int Version = 1;

    /// <summary>Writes the file of a RID.</summary>
    /// <param name="path">The file.</param>
    /// <param name="surfaces">The hashes by <c>&lt;dpi&gt;/&lt;scene&gt;</c>.</param>
    public static void Write(string path, IEnumerable<KeyValuePair<string, string>> surfaces)
    {
        using FileStream file = File.Create(path);
        using var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true, NewLine = "\n" });
        writer.WriteStartObject();
        writer.WriteString("format", Format);
        writer.WriteNumber("version", Version);
        writer.WriteStartObject("surfaces");
        foreach ((string surface, string hash) in surfaces.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteString(surface, hash);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Compares every <c>*.json</c> below a folder; the name of a file is its RID.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="expected">The RIDs that must be there.</param>
    /// <returns>One message for each fault, or none when the surfaces are the same.</returns>
    public static List<string> CompareFolder(string folder, IReadOnlyList<string> expected)
    {
        var failures = new List<string>();
        var hashes = new SortedDictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string rid = Path.GetFileNameWithoutExtension(path);
            if (Read(path) is not { } surfaces)
            {
                failures.Add($"{rid}: the file is not one of {Format} version {Version}");
            }
            else if (!hashes.TryAdd(rid, surfaces))
            {
                failures.Add($"{rid}: there are two files");
            }
        }

        failures.AddRange(Compare(hashes, expected));
        return failures;
    }

    /// <summary>Compares the hashes of the RIDs.</summary>
    /// <param name="hashes">The hashes of each RID, by <c>&lt;dpi&gt;/&lt;scene&gt;</c>.</param>
    /// <param name="expected">The RIDs that must be there.</param>
    /// <returns>One message for each surface that is not the same everywhere, with the RIDs of each hash, for each surface that a RID lacks and for each RID that is missing.</returns>
    public static List<string> Compare(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> hashes, IReadOnlyList<string> expected)
    {
        List<string> failures = [.. expected.Where(rid => !hashes.ContainsKey(rid)).Select(static rid => $"{rid}: there are no hashes")];
        failures.AddRange(hashes.Where(static pair => pair.Value.Count == 0).Select(static pair => $"{pair.Key}: the file has no surface"));
        string[] rids = [.. hashes.Keys.Order(StringComparer.Ordinal)];
        foreach (string surface in hashes.Values.SelectMany(static surfaces => surfaces.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            string[] with = [.. rids.Where(rid => hashes[rid].ContainsKey(surface))];
            IGrouping<string, string>[] groups = [.. with.GroupBy(rid => hashes[rid][surface], StringComparer.Ordinal)];
            if (groups.Length > 1)
            {
                failures.Add($"{Name(surface)}: {string.Join("; ", groups.Select(static group => $"{string.Join(", ", group)} {group.Key}"))}");
            }

            if (with.Length < rids.Length)
            {
                failures.Add($"{Name(surface)}: no hash of {string.Join(", ", rids.Except(with, StringComparer.Ordinal))}");
            }
        }

        return failures;
    }

    // <dpi>/<scene> in words.
    private static string Name(string surface)
    {
        int slash = surface.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? surface : $"{surface[(slash + 1)..]} at {surface[..slash]} dpi";
    }

    private static SortedDictionary<string, string>? Read(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            JsonElement root = document.RootElement;
            if (root.GetProperty("format").GetString() != Format || root.GetProperty("version").GetInt32() != Version)
            {
                return null;
            }

            var surfaces = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonProperty surface in root.GetProperty("surfaces").EnumerateObject())
            {
                surfaces[surface.Name] = surface.Value.GetString()!;
            }

            return surfaces;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
