// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The comparison of CompareHashes.cs (T36.16.03; FR-TST-280), in a file of its own so that the tests compile it in.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PowerSharp.Tools.Determinism;

/// <summary>
/// Compares the output hashes of the RIDs: one file per RID, one line <c>subject TAB input TAB sha256</c> per output. A line whose subject is <c>subject &gt; name</c> is one part of a package. It gives
/// no message of its own, because a part cannot differ without its package; the message of the package names the first part that differs.
/// </summary>
internal static class HashComparison
{
    private const string Part = " > ";
    private const int ShownHash = 12;

    /// <summary>Returns one message for every subject, input and RID pair that differs, and for every RID or output that is missing.</summary>
    /// <param name="hashes">The lines of each RID's file, by RID.</param>
    /// <param name="expected">The RIDs that must be there.</param>
    public static List<string> Compare(IReadOnlyDictionary<string, IReadOnlyList<string>> hashes, IReadOnlyList<string> expected)
    {
        var failures = new List<string>();
        foreach (string rid in expected.Where(rid => !hashes.ContainsKey(rid)))
        {
            failures.Add($"no hashes of {rid}");
        }

        var outputs = new SortedDictionary<(string Subject, string Input), SortedDictionary<string, string>>();
        var parts = new Dictionary<(string Subject, string Input), Dictionary<string, Dictionary<string, string>>>();
        foreach ((string rid, IReadOnlyList<string> lines) in hashes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (lines.All(string.IsNullOrWhiteSpace))
            {
                failures.Add($"the hashes of {rid} are empty");
            }

            foreach (string line in lines.Where(line => !string.IsNullOrWhiteSpace(line)))
            {
                string[] fields = line.Split('\t');
                if (fields.Length != 3)
                {
                    failures.Add($"{rid}: a line is not 'subject<TAB>input<TAB>sha256': {line}");
                    continue;
                }

                if (fields[0].IndexOf(Part, StringComparison.Ordinal) is > 0 and int at)
                {
                    AddPart(parts, (fields[0][..at], fields[1]), fields[0][(at + Part.Length)..], rid, fields[2]);
                    continue;
                }

                if (!outputs.TryGetValue((fields[0], fields[1]), out SortedDictionary<string, string>? byRid))
                {
                    outputs.Add((fields[0], fields[1]), byRid = new SortedDictionary<string, string>(StringComparer.Ordinal));
                }

                byRid[rid] = fields[2];
            }
        }

        foreach (((string subject, string input), SortedDictionary<string, string> byRid) in outputs)
        {
            (string first, string hash) = byRid.First();
            foreach ((string rid, string other) in byRid.Skip(1).Where(pair => pair.Value != hash))
            {
                failures.Add($"subject '{subject}', input '{input}': {first} and {rid} differ ({Short(hash)} and {Short(other)}){DescribeParts(parts, (subject, input), first, rid)}");
            }

            foreach (string rid in hashes.Keys.Where(rid => !byRid.ContainsKey(rid)).Order(StringComparer.Ordinal))
            {
                failures.Add($"subject '{subject}', input '{input}': {rid} has no hash");
            }
        }

        return failures;
    }

    /// <summary>Gives one line with the number of failures and every subject that has one, for a report that has room for only some of the messages.</summary>
    /// <param name="failures">The messages of <see cref="Compare"/>.</param>
    public static string Summarize(IReadOnlyList<string> failures)
    {
        IEnumerable<string> subjects = failures.Where(static failure => failure.StartsWith("subject '", StringComparison.Ordinal)).Select(static failure => failure.Split('\'')[1]).Distinct();
        return $"{failures.Count} difference(s) in: {string.Join(", ", subjects.DefaultIfEmpty("no subject"))}";
    }

    /// <summary>Reads every <c>*.tsv</c> below a folder; the file name is the RID.</summary>
    public static Dictionary<string, IReadOnlyList<string>> Read(string folder)
    {
        return Directory.EnumerateFiles(folder, "*.tsv", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), path => (IReadOnlyList<string>)File.ReadAllLines(path), StringComparer.Ordinal);
    }

    private static string Short(string hash)
    {
        return hash[..Math.Min(hash.Length, ShownHash)];
    }

    // The parts stay in the order in which they were read, which is that of the package.
    private static void AddPart(Dictionary<(string Subject, string Input), Dictionary<string, Dictionary<string, string>>> parts, (string Subject, string Input) package, string name, string rid, string hash)
    {
        if (!parts.TryGetValue(package, out Dictionary<string, Dictionary<string, string>>? byName))
        {
            parts.Add(package, byName = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal));
        }

        if (!byName.TryGetValue(name, out Dictionary<string, string>? byRid))
        {
            byName.Add(name, byRid = new Dictionary<string, string>(StringComparer.Ordinal));
        }

        byRid[rid] = hash;
    }

    private static string DescribeParts(
        Dictionary<(string Subject, string Input), Dictionary<string, Dictionary<string, string>>> parts, (string Subject, string Input) package, string first, string second)
    {
        if (!parts.TryGetValue(package, out Dictionary<string, Dictionary<string, string>>? byName))
        {
            return string.Empty;
        }

        string[] different = [.. byName.Where(part => part.Value.GetValueOrDefault(first) != part.Value.GetValueOrDefault(second)).Select(static part => part.Key)];
        return different.Length == 0
            ? "; the parts are the same, their order or their compression is not"
            : $"; the first part that differs is '{different[0]}' ({different.Length} of {byName.Count} parts)";
    }
}
