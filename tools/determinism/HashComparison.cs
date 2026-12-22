// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The comparison of CompareHashes.cs (T36.16.03; FR-TST-280), in a file of its own so that the tests compile it in.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PowerSharp.Tools.Determinism;

/// <summary>Compares the output hashes of the RIDs: one file per RID, one line <c>subject TAB input TAB sha256</c> per output.</summary>
internal static class HashComparison
{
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
                failures.Add($"subject '{subject}', input '{input}': {first} and {rid} differ ({hash} and {other})");
            }

            foreach (string rid in hashes.Keys.Where(rid => !byRid.ContainsKey(rid)).Order(StringComparer.Ordinal))
            {
                failures.Add($"subject '{subject}', input '{input}': {rid} has no hash");
            }
        }

        return failures;
    }

    /// <summary>Reads every <c>*.tsv</c> below a folder; the file name is the RID.</summary>
    public static Dictionary<string, IReadOnlyList<string>> Read(string folder)
    {
        return Directory.EnumerateFiles(folder, "*.tsv", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), path => (IReadOnlyList<string>)File.ReadAllLines(path), StringComparer.Ordinal);
    }
}
