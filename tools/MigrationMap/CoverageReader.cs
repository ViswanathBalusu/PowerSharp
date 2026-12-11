using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.MigrationMap;

/// <summary>
/// Reads the feature coverage matrices (section 11) of every spec chapter (T37.05.01, FR-CMP-020, spec 37 section 6.1).
/// A matrix is every pipe table under a level-2 heading that contains "coverage"; the first column lists
/// comma-separated Aspose.Slides types (<c>—</c>, <c>n/a</c> or <c>none</c> marks a PowerSharp-only row).
/// </summary>
internal static partial class CoverageReader
{
    private static readonly string[] s_header = ["Aspose.Slides type", "PowerSharp equivalent", "Requirements", "Pri", "Notes"];

    /// <summary>Reads every <c>NN-*.md</c> chapter of a spec directory.</summary>
    /// <param name="specDirectory">Absolute path of <c>docs/spec</c>.</param>
    /// <param name="repositoryRoot">Repository root, used to form relative paths in findings.</param>
    /// <param name="findings">Receives the findings for malformed matrices.</param>
    /// <returns>The coverage rows in chapter order, then document order.</returns>
    public static IReadOnlyList<CoverageRow> ReadDirectory(string specDirectory, string repositoryRoot, FindingBag findings)
    {
        List<CoverageRow> rows = [];
        if (!Directory.Exists(specDirectory))
        {
            findings.Add("MM010", ToRelative(repositoryRoot, specDirectory), 0, "the spec directory does not exist");
            return rows;
        }

        foreach (string path in Directory.GetFiles(specDirectory, "*.md").Order(StringComparer.Ordinal))
        {
            string fileName = Path.GetFileName(path);
            if (!ChapterFileName().IsMatch(fileName))
            {
                continue;
            }

            rows.AddRange(ReadChapter(path, fileName, ToRelative(repositoryRoot, path), findings));
        }

        return rows;
    }

    /// <summary>Reads the coverage matrices of one chapter.</summary>
    /// <param name="path">Absolute path of the chapter.</param>
    /// <param name="fileName">Chapter file name, <c>NN-name.md</c>.</param>
    /// <param name="relativePath">Repository-relative path used in findings.</param>
    /// <param name="findings">Receives the findings for malformed matrices.</param>
    /// <returns>The chapter's coverage rows in document order.</returns>
    public static IReadOnlyList<CoverageRow> ReadChapter(string path, string fileName, string relativePath, FindingBag findings)
    {
        string[] lines = ReadLines(path);
        string chapterNumber = fileName[..2];
        List<CoverageRow> rows = [];
        string section = string.Empty;
        bool inFence = false;
        int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i];
            if (IsFence(line))
            {
                inFence = !inFence;
                i++;
                continue;
            }

            if (inFence)
            {
                i++;
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                section = line[3..].Trim();
                i++;
                continue;
            }

            if (!line.StartsWith('|'))
            {
                i++;
                continue;
            }

            int start = i;
            while (i < lines.Length && lines[i].StartsWith('|'))
            {
                i++;
            }

            if (!section.Contains("coverage", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ReadTable(lines, start, i, chapterNumber, fileName, relativePath, rows, findings);
        }

        return rows;
    }

    /// <summary>Splits a pipe-table row into trimmed cells. <c>\|</c> is an escaped pipe inside a cell.</summary>
    /// <param name="line">The row text.</param>
    /// <returns>The cells.</returns>
    public static IReadOnlyList<string> SplitRow(string line)
    {
        string text = line.Trim();
        if (text.StartsWith('|'))
        {
            text = text[1..];
        }

        if (text.EndsWith('|') && !text.EndsWith("\\|", StringComparison.Ordinal))
        {
            text = text[..^1];
        }

        List<string> cells = [];
        StringBuilder current = new();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] == '|')
            {
                current.Append('|');
                i++;
            }
            else if (c == '|')
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        cells.Add(current.ToString().Trim());
        return cells;
    }

    private static void ReadTable(
        string[] lines,
        int start,
        int end,
        string chapterNumber,
        string chapterFile,
        string relativePath,
        List<CoverageRow> rows,
        FindingBag findings)
    {
        IReadOnlyList<string> header = SplitRow(lines[start]);
        if (!HeaderMatches(header))
        {
            findings.Add("MM011", relativePath, start + 1, "a table in a coverage section must have the columns 'Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes'");
            return;
        }

        int first = start + 1;
        if (first < end && IsDelimiterRow(SplitRow(lines[first])))
        {
            first++;
        }

        for (int index = first; index < end; index++)
        {
            int lineNumber = index + 1;
            IReadOnlyList<string> cells = SplitRow(lines[index]);
            if (cells.Count != s_header.Length)
            {
                findings.Add("MM012", relativePath, lineNumber, FormattableString.Invariant($"coverage row has {cells.Count} columns; expected {s_header.Length}"));
                continue;
            }

            string firstCell = cells[0].Trim().Trim('`').Trim();
            if (firstCell is "—" or "-" || firstCell.Equals("n/a", StringComparison.OrdinalIgnoreCase) || firstCell.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(new CoverageRow(chapterNumber, chapterFile, relativePath, lineNumber, [], true, cells[1], [], cells[3], cells[4]));
                continue;
            }

            List<string> types = [];
            bool valid = true;
            foreach (string part in cells[0].Split(','))
            {
                string name = CatalogReader.NormalizeTypeName(part);
                if (name.Length == 0)
                {
                    findings.Add("MM013", relativePath, lineNumber, "coverage row has an empty type name");
                    valid = false;
                }
                else
                {
                    types.Add(name);
                }
            }

            List<string> requirements = ReadRequirements(cells[2], relativePath, lineNumber, findings, ref valid);
            if (!PriorityPattern().IsMatch(cells[3]))
            {
                findings.Add("MM015", relativePath, lineNumber, FormattableString.Invariant($"priority '{cells[3]}' is not P0 to P3"));
                valid = false;
            }

            if (valid)
            {
                rows.Add(new CoverageRow(chapterNumber, chapterFile, relativePath, lineNumber, types, false, cells[1], requirements, cells[3], cells[4]));
            }
        }
    }

    private static List<string> ReadRequirements(string cell, string relativePath, int lineNumber, FindingBag findings, ref bool valid)
    {
        List<string> ids = [];
        string text = cell.Trim();
        if (text.Length == 0 || text is "—" or "-")
        {
            return ids;
        }

        foreach (string part in text.Split(','))
        {
            string id = part.Trim().Trim('`').Trim();
            if (RequirementPattern().IsMatch(id))
            {
                ids.Add(id);
            }
            else
            {
                findings.Add("MM014", relativePath, lineNumber, FormattableString.Invariant($"'{id}' is not a requirement ID or range such as FR-TXT-042 or FR-TXT-042..050"));
                valid = false;
            }
        }

        return ids;
    }

    private static bool HeaderMatches(IReadOnlyList<string> header)
    {
        if (header.Count != s_header.Length)
        {
            return false;
        }

        for (int i = 0; i < s_header.Length; i++)
        {
            if (!string.Equals(header[i], s_header[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDelimiterRow(IReadOnlyList<string> cells)
    {
        if (cells.Count == 0)
        {
            return false;
        }

        foreach (string cell in cells)
        {
            if (cell.Length == 0 || cell.Any(c => c is not ('-' or ':' or ' ')))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsFence(string line)
    {
        string trimmed = line.TrimStart();
        return trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);
    }

    private static string[] ReadLines(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }

        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (text.EndsWith('\n'))
        {
            text = text[..^1];
        }

        return text.Length == 0 ? [] : text.Split('\n');
    }

    private static string ToRelative(string root, string path)
    {
        return Path.GetRelativePath(root, path).Replace('\\', '/');
    }

    [GeneratedRegex(@"^\d{2}-.+\.md$")]
    private static partial Regex ChapterFileName();

    [GeneratedRegex("^P[0-3]$")]
    private static partial Regex PriorityPattern();

    [GeneratedRegex(@"^(?:FR|NFR|IR|SR|RR|TR)-[A-Z]+-[0-9]{3}(?:\.\.[0-9]{3})?$")]
    private static partial Regex RequirementPattern();
}
