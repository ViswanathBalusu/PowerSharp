// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.DocChecks;

/// <summary>
/// The links of the threat model (T35.11.02, FR-NFR-111, TR-NFR-009): every mitigation names a requirement that a table row of the linked chapter defines, and a test, fuzz target or CI check that is
/// in the repository. The conventions are those of section 1 of <c>docs/security/threat-model.md</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A path that is not there is a finding, unless the backlog task beside it is still open: then it is planned, and the report counts it. When the task is done, the path has to be right.</item>
/// <item>A row whose mitigation starts with <c>Gap — proposed:</c> needs neither; the entry of section 9 that it names has to exist.</item>
/// </list>
/// </remarks>
internal static partial class ThreatModelLinks
{
    public const string DocumentPath = "docs/security/threat-model.md";

    private const string GapMarker = "Gap — proposed:";
    private const string DoneStatus = "done";

    /// <summary>Checks the document of a repository.</summary>
    /// <param name="root">The root of the repository.</param>
    /// <returns>The number of mitigations, the number of tests that open tasks still have to add, and what is wrong.</returns>
    public static (int Mitigations, int Planned, IReadOnlyList<string> Findings) Check(string root)
    {
        return new Checker(Path.GetFullPath(root)).Run();
    }

    [GeneratedRegex(@"^(?:C\d{2}\.\d+|R\d+)$")]
    private static partial Regex RowId();

    [GeneratedRegex(@"\[(?<id>[A-Z]+-[A-Z]+-\d+)\]\((?<file>[^)#]*)(?:#(?<anchor>[^)]*))?\)")]
    private static partial Regex RequirementLink();

    // `path` ([T00.00.00](../backlog/E00.md#anchor)); the task is optional.
    [GeneratedRegex(@"`(?<path>[^`]+)`(?:\s*\(\[(?<task>T\d{2}\.\d{2}\.\d{2})\]\((?<file>[^)#]*)(?:#(?<anchor>[^)]*))?\)\))?")]
    private static partial Regex TestLink();

    [GeneratedRegex(@"\bG-\d{2}\b")]
    private static partial Regex GapId();

    [GeneratedRegex(@"^#### (?<task>T\d{2}\.\d{2}\.\d{2})\b")]
    private static partial Regex TaskHeading();

    private sealed class Checker(string root)
    {
        private readonly List<string> _findings = [];
        private readonly Dictionary<string, string[]?> _files = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> _anchors = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> _rows = new(StringComparer.Ordinal);
        private HashSet<string> _gaps = [];
        private int _planned;

        public (int Mitigations, int Planned, IReadOnlyList<string> Findings) Run()
        {
            string[]? lines = Lines(DocumentPath);
            if (lines is null)
            {
                return (0, 0, [DocumentPath + " does not exist."]);
            }

            _gaps = RowsOf(DocumentPath);
            int mitigations = 0;
            int requirements = -1;
            int tests = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cells = Cells(lines[i]);
                if (cells.Length == 0)
                {
                    (requirements, tests) = (-1, -1);
                    continue;
                }

                if (requirements < 0 && Array.IndexOf(cells, "Requirements") is var column and >= 0)
                {
                    (requirements, tests) = (column, Array.IndexOf(cells, "Tests"));
                    continue;
                }

                string id = cells[0].Split(' ')[0];
                if (!RowId().IsMatch(id))
                {
                    continue;
                }

                mitigations++;
                string place = string.Create(CultureInfo.InvariantCulture, $"{DocumentPath}:{i + 1}: {id}: ");
                if (tests < 0 || Math.Max(requirements, tests) >= cells.Length)
                {
                    _findings.Add(place + "the row is in no table with the columns Requirements and Tests.");
                    continue;
                }

                CheckRow(place, cells, cells[requirements], cells[tests]);
            }

            if (mitigations == 0)
            {
                _findings.Add(DocumentPath + ": no mitigation was found.");
            }

            return (mitigations, _planned, _findings);
        }

        private void CheckRow(string place, string[] cells, string requirements, string tests)
        {
            bool isGap = false;
            foreach (string cell in cells)
            {
                if (cell.Replace("*", string.Empty, StringComparison.Ordinal).StartsWith(GapMarker, StringComparison.Ordinal))
                {
                    isGap = true;
                    MatchCollection gaps = GapId().Matches(cell);
                    if (gaps.Count == 0 || gaps.Any(gap => !_gaps.Contains(gap.Value)))
                    {
                        _findings.Add(place + "the gap names no entry of section 9.");
                    }
                }
            }

            MatchCollection required = RequirementLink().Matches(requirements);
            if (required.Count == 0 && !isGap)
            {
                _findings.Add(place + "no requirement is linked.");
            }

            foreach (Match link in required)
            {
                string file = Resolve(link.Groups["file"].Value);
                if (Lines(file) is null)
                {
                    _findings.Add(place + link.Groups["id"].Value + " links to " + file + ", which does not exist.");
                    continue;
                }

                if (!RowsOf(file).Contains(link.Groups["id"].Value))
                {
                    _findings.Add(place + link.Groups["id"].Value + " is not defined in " + file + ".");
                }

                CheckAnchor(place, file, link.Groups["anchor"]);
            }

            MatchCollection tested = TestLink().Matches(tests);
            if (tested.Count == 0 && !isGap)
            {
                _findings.Add(place + "no test is named.");
            }

            foreach (Match link in tested)
            {
                CheckTest(place, link);
            }
        }

        private void CheckTest(string place, Match link)
        {
            string path = link.Groups["path"].Value;
            bool isThere = Exists(path);
            if (!link.Groups["task"].Success)
            {
                if (!isThere)
                {
                    _findings.Add(place + path + " does not exist.");
                }

                return;
            }

            string task = link.Groups["task"].Value;
            string file = Resolve(link.Groups["file"].Value);
            string? status = StatusOf(file, task);
            if (status is null)
            {
                _findings.Add(place + task + " is no task of " + file + ".");
                return;
            }

            CheckAnchor(place, file, link.Groups["anchor"]);
            if (isThere)
            {
                return;
            }

            if (status == DoneStatus)
            {
                _findings.Add(place + path + " does not exist, and " + task + " is done.");
            }
            else
            {
                _planned++;
            }
        }

        private void CheckAnchor(string place, string file, Group anchor)
        {
            if (anchor.Success && !AnchorsOf(file).Contains(anchor.Value))
            {
                _findings.Add(place + file + " has no heading #" + anchor.Value + ".");
            }
        }

        // A path below the root, with '*' in the name of the file.
        private bool Exists(string path)
        {
            string full = Path.GetFullPath(Path.Combine(root, path));
            if (!full.StartsWith(root, StringComparison.Ordinal))
            {
                return false;
            }

            if (!path.Contains('*', StringComparison.Ordinal))
            {
                return File.Exists(full) || Directory.Exists(full);
            }

            string folder = Path.GetDirectoryName(full)!;
            return Directory.Exists(folder) && Directory.EnumerateFiles(folder, Path.GetFileName(full)).Any();
        }

        // The links are relative to the folder of the document.
        private string Resolve(string link)
        {
            string full = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(DocumentPath)!, link));
            return Path.GetRelativePath(root, full).Replace('\\', '/');
        }

        private string[]? Lines(string file)
        {
            if (!_files.TryGetValue(file, out string[]? lines))
            {
                string path = Path.Combine(root, file);
                lines = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8) : null;
                _files.Add(file, lines);
            }

            return lines;
        }

        // The first cells of all tables of a file: the identifiers that it defines.
        private HashSet<string> RowsOf(string file)
        {
            if (!_rows.TryGetValue(file, out HashSet<string>? rows))
            {
                rows = [.. Lines(file)!.Select(Cells).Where(static cells => cells.Length > 1).Select(static cells => cells[0])];
                _rows.Add(file, rows);
            }

            return rows;
        }

        private HashSet<string> AnchorsOf(string file)
        {
            if (!_anchors.TryGetValue(file, out HashSet<string>? anchors))
            {
                anchors = [.. Lines(file)!.Where(static line => line.StartsWith('#')).Select(static line => Anchor(line.TrimStart('#').Trim()))];
                _anchors.Add(file, anchors);
            }

            return anchors;
        }

        private string? StatusOf(string file, string task)
        {
            string[] lines = Lines(file) ?? [];
            int heading = Array.FindIndex(lines, line => TaskHeading().Match(line) is { Success: true } match && match.Groups["task"].Value == task);
            if (heading < 0)
            {
                return null;
            }

            const string Field = "- Status: ";
            string? status = lines.Skip(heading + 1).TakeWhile(static line => !line.StartsWith('#')).FirstOrDefault(static line => line.StartsWith(Field, StringComparison.Ordinal));
            return status?[Field.Length..].Split(' ')[0];
        }
    }

    // The anchor that GitHub gives a heading: lower case, spaces become hyphens, and letters, digits, hyphens and underscores stay.
    private static string Anchor(string heading)
    {
        var anchor = new StringBuilder(heading.Length);
        foreach (char c in heading)
        {
            if (c == ' ')
            {
                _ = anchor.Append('-');
            }
            else if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                _ = anchor.Append(char.ToLowerInvariant(c));
            }
        }

        return anchor.ToString();
    }

    private static string[] Cells(string line)
    {
        const string Escaped = "\\|";
        const string Placeholder = "\u0001";
        string text = line.Trim();
        return text.Length > 1 && text[0] == '|' && text[^1] == '|'
            ? [.. text[1..^1].Replace(Escaped, Placeholder, StringComparison.Ordinal).Split('|').Select(static cell => cell.Replace(Placeholder, "|", StringComparison.Ordinal).Trim())]
            : [];
    }
}
