// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace PowerSharp.Agent.Tests.Suite;

/// <summary>Compares the decks that the levels of a scenario saved (T36.10.03, FR-TST-412): the files have to be the same, byte for byte.</summary>
internal static class CrossLevelConsistency
{
    // How much of a part is shown around the first difference.
    private const int Context = 40;

    /// <summary>Says how two decks differ.</summary>
    /// <param name="expected">The one deck.</param>
    /// <param name="actual">The other deck.</param>
    /// <returns>The first part that differs, with the place in it, and the names of the others; <see langword="null"/> when the files are the same.</returns>
    internal static string? FindDifference(byte[] expected, byte[] actual)
    {
        if (expected.AsSpan().SequenceEqual(actual))
        {
            return null;
        }

        Dictionary<string, byte[]> before = Parts(expected);
        Dictionary<string, byte[]> after = Parts(actual);
        string[] names = Differing(before, after);
        if (names.Length == 0)
        {
            return "the parts are the same, but the files are not.";
        }

        string first = names[0];
        string place = (before.GetValueOrDefault(first), after.GetValueOrDefault(first)) switch
        {
            (null, _) => first + " is new",
            (_, null) => first + " is missing",
            (byte[] one, byte[] two) => Describe(first, one, two),
        };
        return place + (names.Length == 1 ? "." : ". Other parts: " + string.Join(", ", names.Skip(1)) + ".");
    }

    /// <summary>Lists the parts that only one of two decks has or that differ.</summary>
    /// <param name="expected">The one deck.</param>
    /// <param name="actual">The other deck.</param>
    /// <returns>The names in ordinal order.</returns>
    internal static IReadOnlyList<string> DifferingParts(byte[] expected, byte[] actual)
    {
        return Differing(Parts(expected), Parts(actual));
    }

    private static string[] Differing(Dictionary<string, byte[]> before, Dictionary<string, byte[]> after)
    {
        return
        [
            .. before.Keys.Union(after.Keys)
                .Where(name => !before.TryGetValue(name, out byte[]? one) || !after.TryGetValue(name, out byte[]? two) || !one.AsSpan().SequenceEqual(two))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string Describe(string name, byte[] expected, byte[] actual)
    {
        int place = expected.AsSpan().CommonPrefixLength(actual);
        string at = string.Create(CultureInfo.InvariantCulture, $"{name} differs at byte {place}");
        return Path.GetExtension(name) is ".xml" or ".rels" ? $"{at}: expected \"{Show(expected, place)}\", found \"{Show(actual, place)}\"" : at;
    }

    private static string Show(byte[] part, int place)
    {
        int start = Math.Max(0, place - Context);
        return Encoding.UTF8.GetString(part, start, Math.Min(part.Length, place + Context) - start);
    }

    private static Dictionary<string, byte[]> Parts(byte[] deck)
    {
        using var zip = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(static entry => entry.FullName, Read, StringComparer.Ordinal);

        static byte[] Read(ZipArchiveEntry entry)
        {
            using Stream part = entry.Open();
            using var bytes = new MemoryStream();
            part.CopyTo(bytes);
            return bytes.ToArray();
        }
    }
}
