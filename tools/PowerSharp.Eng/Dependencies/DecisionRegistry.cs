// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Dependencies;

/// <summary>
/// The owner decisions of <c>docs/decisions.md</c> (ID and whether the status is still <c>pending</c>). The
/// allow-list uses it to warn about entries that wait for a decision and to reject references to unknown ones.
/// </summary>
internal sealed partial class DecisionRegistry
{
    /// <summary>The path of the decisions file relative to the repository root.</summary>
    public const string DefaultRelativePath = "docs/decisions.md";

    private readonly Dictionary<string, bool> _pendingById;

    private DecisionRegistry(Dictionary<string, bool> pendingById)
    {
        _pendingById = pendingById;
    }

    /// <summary>Creates a registry from explicit data (used by tests of other components).</summary>
    public static DecisionRegistry Create(IEnumerable<string> pendingIds, IEnumerable<string>? decidedIds = null)
    {
        Dictionary<string, bool> map = new(StringComparer.Ordinal);
        foreach (string id in pendingIds)
        {
            map[id] = true;
        }

        foreach (string id in decidedIds ?? [])
        {
            map[id] = false;
        }

        return new DecisionRegistry(map);
    }

    /// <summary>Reads a decisions file: rows of the table that start with <c>| D-NNN |</c>, the status is the fifth cell.</summary>
    public static DecisionRegistry Load(string file)
    {
        return FromMarkdown(File.ReadAllText(file));
    }

    /// <summary>Reads the decisions table from Markdown text.</summary>
    public static DecisionRegistry FromMarkdown(string markdown)
    {
        Dictionary<string, bool> map = new(StringComparer.Ordinal);
        foreach (string line in markdown.Split('\n'))
        {
            Match match = RowPattern().Match(line.TrimEnd('\r'));
            if (!match.Success)
            {
                continue;
            }

            string[] cells = line.Split('|');
            if (cells.Length < 6)
            {
                continue;
            }

            string status = cells[5].Trim();
            map[match.Groups["id"].Value] = status.StartsWith("pending", StringComparison.OrdinalIgnoreCase);
        }

        return new DecisionRegistry(map);
    }

    public bool Contains(string id)
    {
        return _pendingById.ContainsKey(id);
    }

    public bool IsPending(string id)
    {
        return _pendingById.TryGetValue(id, out bool pending) && pending;
    }

    [GeneratedRegex(@"^\|\s*(?<id>D-[0-9]{3})\s*\|", RegexOptions.CultureInvariant)]
    private static partial Regex RowPattern();
}
