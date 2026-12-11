// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.CodeRegistry;

/// <summary>A registered code as the spec scan needs it.</summary>
/// <param name="Code">The code, such as <c>PS0411</c>.</param>
/// <param name="Chapter">The chapter the registry registers it for, or <see langword="null"/>.</param>
/// <param name="Active"><see langword="true"/> unless the code is retired.</param>
internal sealed record SpecScanEntry(string Code, int? Chapter, bool Active);

/// <summary>The outcome of <see cref="SpecScan.Scan"/>.</summary>
internal sealed class SpecScanResult
{
    /// <summary>Gets the findings in a deterministic order.</summary>
    public List<ValidationFinding> Findings { get; } = [];

    /// <summary>Gets what was scanned and what was allowed, for the report of a run that passes too.</summary>
    public List<string> Notes { get; } = [];

    /// <summary>Gets the registered codes that the spec text mentions, in ordinal order.</summary>
    public SortedSet<string> Mentioned { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the active registered codes that no chapter of the spec mentions, in ordinal order.</summary>
    public List<string> Unmentioned { get; } = [];
}

/// <summary>
/// The spec-wide code completeness scan of <c>CodeRegistry validate</c> (spec 05 FR-DIA-090, FR-DIA-086, T05.01.08). It reads every
/// <c>docs/spec/*.md</c> file, whatever the construct (table row, prose, list, code fence), for codes of the forms <c>PSnnnn</c>,
/// <c>PSAnnnn</c> and <c>PSLnnnn</c> and fails, with one finding per code, when a code
/// <list type="bullet">
/// <item><description>is not in the registry (<see cref="MissingFromRegistry"/>);</description></item>
/// <item><description>is registered more than once (<see cref="RegisteredTwice"/>);</description></item>
/// <item><description>is registered for another chapter than the one whose block contains it (<see cref="ChapterMismatch"/>; blocks 00 to 41 belong to the chapter of the same number, FR-DIA-081, and the others to the chapter that the block table names).</description></item>
/// </list>
/// Placeholders such as <c>PS04xx</c> do not have four digits and are not codes. Two kinds of mention allocate codes without defining
/// them and are therefore allowed to be unregistered: the bounds of a range that spans one block (<c>PS0301</c> to <c>PS0399</c>,
/// written with a dash, <c>..</c>, <c>to</c> or <c>through</c>), and a code on a line that says it is reserved, unless it starts a
/// table row. A registered code inside a range counts as mentioned. Registered active codes that no chapter mentions are reported
/// in <see cref="SpecScanResult.Unmentioned"/> and as a note, not as findings: the rule of FR-DIA-090 runs from the spec to the
/// registry. Local files only.
/// </summary>
internal static class SpecScan
{
    public const string MissingFromRegistry = "spec-scan-missing";
    public const string RegisteredTwice = "spec-scan-duplicate";
    public const string ChapterMismatch = "spec-scan-chapter";

    private const int MaximumListed = 5;

    private static readonly Regex s_code = new(@"(?<![A-Za-z0-9_])(?<code>PS[AL]?[0-9]{4})(?![A-Za-z0-9_])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    private static readonly Regex s_range = new(
        @"(?<![A-Za-z0-9_])(?<from>PS[AL]?[0-9]{4})`?(?:\s*(?:–|—|-|\.\.)\s*|\s+(?:to|through)\s+)`?(?<to>PS[AL]?[0-9]{4})(?![A-Za-z0-9_])",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    /// <summary>Scans the spec chapters and compares what they mention with the registry.</summary>
    /// <param name="specDirectory">The directory <c>docs/spec</c>; every <c>*.md</c> file directly in it is scanned.</param>
    /// <param name="registry">The registered codes, one entry per registration.</param>
    /// <param name="blockOwners">The chapter that owns each block above 41, by two-digit block key; <see langword="null"/> for a block that no chapter owns yet.</param>
    /// <returns>The findings, notes and mentioned codes.</returns>
    public static SpecScanResult Scan(string specDirectory, IReadOnlyList<SpecScanEntry> registry, IReadOnlyDictionary<string, int?> blockOwners)
    {
        ArgumentNullException.ThrowIfNull(specDirectory);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(blockOwners);

        var result = new SpecScanResult();
        var byCode = new Dictionary<string, List<SpecScanEntry>>(StringComparer.Ordinal);
        foreach (SpecScanEntry entry in registry)
        {
            if (!byCode.TryGetValue(entry.Code, out List<SpecScanEntry>? entries))
            {
                entries = [];
                byCode.Add(entry.Code, entries);
            }

            entries.Add(entry);
        }

        var unregistered = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var registered = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var ranges = new List<(string From, string To)>();
        int files = 0;
        int mentions = 0;
        int rangeBounds = 0;
        int reservations = 0;
        foreach (string file in Directory.GetFiles(specDirectory, "*.md").Order(StringComparer.Ordinal))
        {
            files++;
            string name = Path.GetFileName(file);
            string[] lines = File.ReadAllLines(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.IndexOf("PS", StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                HashSet<int> bounds = FindRangeBounds(line, ranges);
                bool reserved = line.Contains("reserved", StringComparison.OrdinalIgnoreCase);
                int firstCellEnd = FirstCellEnd(line);
                foreach (Match match in s_code.Matches(line))
                {
                    mentions++;
                    string code = match.Groups["code"].Value;
                    string where = "docs/spec/" + name + ":" + (i + 1).ToString(CultureInfo.InvariantCulture);
                    if (byCode.ContainsKey(code))
                    {
                        AddLocation(registered, code, where);
                        result.Mentioned.Add(code);
                    }
                    else if (bounds.Contains(match.Groups["code"].Index))
                    {
                        rangeBounds++;
                    }
                    else if (reserved && match.Groups["code"].Index >= firstCellEnd)
                    {
                        reservations++;
                    }
                    else
                    {
                        AddLocation(unregistered, code, where);
                    }
                }
            }
        }

        MarkRangeInteriors(ranges, registry, result.Mentioned);

        foreach (KeyValuePair<string, List<string>> pair in unregistered)
        {
            result.Findings.Add(new ValidationFinding(MissingFromRegistry, pair.Key + " is mentioned in " + Describe(pair.Value) + " and is not in the registry (FR-DIA-090); register it in eng/diagnostics/registry.json, or correct the spec text."));
        }

        foreach (KeyValuePair<string, List<string>> pair in registered)
        {
            List<SpecScanEntry> entries = byCode[pair.Key];
            if (entries.Count > 1)
            {
                result.Findings.Add(new ValidationFinding(RegisteredTwice, Format($"{pair.Key} is mentioned in {Describe(pair.Value)} and is registered {entries.Count} times (FR-DIA-090).")));
            }

            int? owner = OwnerOf(pair.Key, blockOwners);
            SpecScanEntry first = entries[0];
            if (owner is not null && first.Chapter != owner)
            {
                string block = pair.Key.Substring(pair.Key.Length - 4, 2);
                result.Findings.Add(new ValidationFinding(ChapterMismatch, Format($"{pair.Key} is mentioned in {Describe(pair.Value)} and is registered for {DescribeChapter(first.Chapter)}, but it lies in block {block}, which chapter {owner} owns (FR-DIA-090).")));
            }
        }

        result.Unmentioned.AddRange(registry.Where(e => e.Active && !result.Mentioned.Contains(e.Code)).Select(e => e.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        result.Notes.Add(Format($"{files} spec files scanned for codes: {mentions} mentions, {result.Mentioned.Count} registered codes mentioned; {rangeBounds} range bounds and {reservations} reserved codes outside the registry were allowed."));
        if (result.Unmentioned.Count > 0)
        {
            string listed = string.Join(", ", result.Unmentioned.Take(20));
            string more = result.Unmentioned.Count > 20 ? Format($" and {result.Unmentioned.Count - 20} more") : string.Empty;
            result.Notes.Add(Format($"{result.Unmentioned.Count} registered active codes are not mentioned in docs/spec (not a finding; FR-DIA-090 runs from the spec to the registry): {listed}{more}."));
        }

        return result;
    }

    private static HashSet<int> FindRangeBounds(string line, List<(string From, string To)> ranges)
    {
        var bounds = new HashSet<int>();
        foreach (Match match in s_range.Matches(line))
        {
            string from = match.Groups["from"].Value;
            string to = match.Groups["to"].Value;
            if (!IsRange(from, to))
            {
                continue;
            }

            bounds.Add(match.Groups["from"].Index);
            bounds.Add(match.Groups["to"].Index);
            ranges.Add((from, to));
        }

        return bounds;
    }

    /// <summary>A range spans one prefix and one block and runs upward.</summary>
    private static bool IsRange(string from, string to)
    {
        return string.Equals(Prefix(from), Prefix(to), StringComparison.Ordinal)
            && string.Equals(Digits(from).Substring(0, 2), Digits(to).Substring(0, 2), StringComparison.Ordinal)
            && string.CompareOrdinal(Digits(from), Digits(to)) < 0;
    }

    private static void MarkRangeInteriors(List<(string From, string To)> ranges, IReadOnlyList<SpecScanEntry> registry, SortedSet<string> mentioned)
    {
        foreach ((string from, string to) in ranges)
        {
            foreach (SpecScanEntry entry in registry)
            {
                if (string.Equals(Prefix(entry.Code), Prefix(from), StringComparison.Ordinal)
                    && string.CompareOrdinal(Digits(entry.Code), Digits(from)) >= 0
                    && string.CompareOrdinal(Digits(entry.Code), Digits(to)) <= 0)
                {
                    mentioned.Add(entry.Code);
                }
            }
        }
    }

    private static int? OwnerOf(string code, IReadOnlyDictionary<string, int?> blockOwners)
    {
        string block = Digits(code).Substring(0, 2);
        int number = int.Parse(block, CultureInfo.InvariantCulture);
        if (number <= 41)
        {
            return number;
        }

        return blockOwners.TryGetValue(block, out int? owner) ? owner : null;
    }

    /// <summary>The index after the first cell of a table row, so that a code that starts a row is a definition, not a mention; 0 for a line that is not a row.</summary>
    private static int FirstCellEnd(string line)
    {
        string trimmed = line.TrimStart();
        if (!trimmed.StartsWith('|'))
        {
            return 0;
        }

        int open = line.IndexOf('|', StringComparison.Ordinal);
        int close = line.IndexOf('|', open + 1);
        return close < 0 ? line.Length : close;
    }

    private static void AddLocation(SortedDictionary<string, List<string>> locations, string code, string where)
    {
        if (!locations.TryGetValue(code, out List<string>? list))
        {
            list = [];
            locations.Add(code, list);
        }

        list.Add(where);
    }

    private static string Describe(List<string> locations)
    {
        string listed = string.Join(", ", locations.Take(MaximumListed));
        return locations.Count > MaximumListed ? Format($"{listed} and {locations.Count - MaximumListed} more places") : listed;
    }

    private static string DescribeChapter(int? chapter)
    {
        return chapter is null ? "no chapter" : Format($"chapter {chapter.Value}");
    }

    private static string Prefix(string code)
    {
        return code.Substring(0, code.Length - 4);
    }

    private static string Digits(string code)
    {
        return code.Substring(code.Length - 4);
    }

    private static string Format(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }
}
