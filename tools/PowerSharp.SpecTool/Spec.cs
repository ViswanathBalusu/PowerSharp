using System.Text.RegularExpressions;

namespace PowerSharp.SpecTool;

/// <summary>A spec chapter file and the area code the README chapter table assigns to it.</summary>
/// <param name="Number">Two-digit chapter number.</param>
/// <param name="FileName">File name, for example <c>13-tables.md</c>.</param>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Repository-relative path.</param>
/// <param name="Area">Area code, or empty when the chapter is not in the README table.</param>
internal sealed record Chapter(string Number, string FileName, string FullPath, string RelativePath, string Area);

/// <summary>A well-formed requirement row.</summary>
/// <param name="Id">Requirement ID, for example <c>FR-TBL-042</c>.</param>
/// <param name="Kind">Kind part (<c>FR</c>, <c>NFR</c>, <c>IR</c>, <c>SR</c>, <c>RR</c>, <c>TR</c>).</param>
/// <param name="Area">Area part.</param>
/// <param name="Number">Numeric part.</param>
/// <param name="Chapter">Defining chapter.</param>
/// <param name="Line">1-based line of the row.</param>
/// <param name="Priority">Priority cell (<c>P0</c>–<c>P3</c>), or empty when the row has no valid priority.</param>
/// <param name="Milestone">Milestone cell (<c>M2</c> or a range such as <c>M2–M4</c>), or empty when the row has none.</param>
/// <param name="Verify">Verify cell (letters such as <c>U, R</c>), or empty when the row has none.</param>
internal sealed record Requirement(string Id, string Kind, string Area, int Number, Chapter Chapter, int Line, string Priority = "", string Milestone = "", string Verify = "");

/// <summary>A data row of a chapter's feature coverage matrix.</summary>
/// <param name="Chapter">Chapter holding the row.</param>
/// <param name="Line">1-based line of the row.</param>
/// <param name="Names">Inventory type names from the first cell, relative to the <c>Aspose.Slides</c> namespace.</param>
/// <param name="PowerSharpOnly">Whether the first cell is <c>—</c>, <c>n/a</c> or <c>none</c>.</param>
internal sealed record CoverageRow(Chapter Chapter, int Line, IReadOnlyList<string> Names, bool PowerSharpOnly);

/// <summary>The parsed spec: chapters, requirement rows, coverage rows and the findings of <c>spec validate</c>.</summary>
internal sealed class SpecDocument
{
    private readonly Dictionary<string, Requirement> _byId;

    /// <summary>Initializes a new instance of the <see cref="SpecDocument"/> class.</summary>
    /// <param name="chapters">Chapters in file-name order.</param>
    /// <param name="requirementRowCount">Number of rows in requirement tables.</param>
    /// <param name="requirements">Well-formed requirement rows in document order.</param>
    /// <param name="coverageRows">Coverage matrix rows in document order.</param>
    /// <param name="diagnostics">Findings of the spec rules.</param>
    public SpecDocument(
        IReadOnlyList<Chapter> chapters,
        int requirementRowCount,
        IReadOnlyList<Requirement> requirements,
        IReadOnlyList<CoverageRow> coverageRows,
        DiagnosticBag diagnostics)
    {
        Chapters = chapters;
        RequirementRowCount = requirementRowCount;
        Requirements = requirements;
        CoverageRows = coverageRows;
        Diagnostics = diagnostics;
        _byId = new Dictionary<string, Requirement>(StringComparer.Ordinal);
        foreach (Requirement requirement in requirements)
        {
            _byId.TryAdd(requirement.Id, requirement);
        }
    }

    /// <summary>Gets the chapters in file-name order.</summary>
    public IReadOnlyList<Chapter> Chapters { get; }

    /// <summary>Gets the number of rows in requirement tables, well-formed or not.</summary>
    public int RequirementRowCount { get; }

    /// <summary>Gets the well-formed requirement rows in document order.</summary>
    public IReadOnlyList<Requirement> Requirements { get; }

    /// <summary>Gets the coverage matrix rows in document order.</summary>
    public IReadOnlyList<CoverageRow> CoverageRows { get; }

    /// <summary>Gets the findings of the spec rules.</summary>
    public DiagnosticBag Diagnostics { get; }

    /// <summary>Returns whether a requirement with this ID is defined.</summary>
    /// <param name="id">Requirement ID.</param>
    /// <returns><see langword="true"/> when defined.</returns>
    public bool Defines(string id)
    {
        return _byId.ContainsKey(id);
    }
}

/// <summary>Reads <c>docs/spec</c> and applies the requirement-row rules of docs/spec/README.md.</summary>
internal static partial class SpecParser
{
    /// <summary>Requirement kinds allowed by the README.</summary>
    public static readonly IReadOnlySet<string> Kinds = new HashSet<string>(StringComparer.Ordinal) { "FR", "NFR", "IR", "SR", "RR", "TR" };

    private const string VerifyLetters = "URVCBFAM";

    /// <summary>Loads and validates the spec.</summary>
    /// <param name="layout">Repository layout.</param>
    /// <returns>The parsed spec with its findings.</returns>
    public static SpecDocument Load(RepositoryLayout layout)
    {
        DiagnosticBag diagnostics = new();
        Dictionary<string, string> areaByFile = ReadAreaTable(layout, diagnostics);

        List<Chapter> chapters = [];
        if (Directory.Exists(layout.SpecDirectory))
        {
            foreach (string path in Directory.GetFiles(layout.SpecDirectory, "*.md").Order(StringComparer.Ordinal))
            {
                string fileName = Path.GetFileName(path);
                if (!ChapterFileName().IsMatch(fileName))
                {
                    continue;
                }

                string relative = layout.Relative(path);
                if (!areaByFile.TryGetValue(fileName, out string? area))
                {
                    diagnostics.Error("SPEC001", relative, 0, "chapter file is not listed in the chapter table of docs/spec/README.md");
                    area = string.Empty;
                }

                chapters.Add(new Chapter(fileName[..2], fileName, path, relative, area));
            }
        }

        foreach (string listed in areaByFile.Keys.Order(StringComparer.Ordinal))
        {
            if (!chapters.Any(c => string.Equals(c.FileName, listed, StringComparison.Ordinal)))
            {
                diagnostics.Error("SPEC001", layout.Relative(layout.SpecIndexPath), 0, FormattableString.Invariant($"the chapter table lists {listed}, which does not exist"));
            }
        }

        int rowCount = 0;
        List<Requirement> requirements = [];
        Dictionary<string, Requirement> firstById = new(StringComparer.Ordinal);
        List<CoverageRow> coverage = [];
        foreach (Chapter chapter in chapters)
        {
            IReadOnlyList<MarkdownTable> tables = MarkdownText.ReadTables(MarkdownText.ReadLines(chapter.FullPath));
            foreach (MarkdownTable table in tables)
            {
                if (IsRequirementTable(table))
                {
                    foreach (TableRow row in table.Rows)
                    {
                        rowCount++;
                        Requirement? requirement = ValidateRequirementRow(chapter, row, diagnostics);
                        if (requirement is null)
                        {
                            continue;
                        }

                        if (firstById.TryGetValue(requirement.Id, out Requirement? first))
                        {
                            diagnostics.Error("SPEC005", chapter.RelativePath, row.Line, FormattableString.Invariant(
                                $"duplicate requirement ID {requirement.Id} (first defined at {first.Chapter.RelativePath}({first.Line}))"));
                            continue;
                        }

                        firstById.Add(requirement.Id, requirement);
                        requirements.Add(requirement);
                    }
                }
                else if (table.Section.Contains("coverage", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (TableRow row in table.Rows)
                    {
                        coverage.Add(ReadCoverageRow(chapter, row));
                    }
                }
            }
        }

        return new SpecDocument(chapters, rowCount, requirements, coverage, diagnostics);
    }

    /// <summary>Strips backticks and the <c>Aspose.Slides.</c> prefix from a coverage-cell type name.</summary>
    /// <param name="name">Raw name.</param>
    /// <returns>The name relative to the <c>Aspose.Slides</c> namespace.</returns>
    public static string NormalizeTypeName(string name)
    {
        string trimmed = name.Trim().Trim('`').Trim();
        const string Prefix = "Aspose.Slides.";
        return trimmed.StartsWith(Prefix, StringComparison.Ordinal) ? trimmed[Prefix.Length..] : trimmed;
    }

    private static bool IsRequirementTable(MarkdownTable table)
    {
        IReadOnlyList<string> header = table.Header.Cells;
        return header.Count >= 2
            && string.Equals(header[0], "ID", StringComparison.Ordinal)
            && string.Equals(header[1], "Requirement", StringComparison.Ordinal);
    }

    private static Dictionary<string, string> ReadAreaTable(RepositoryLayout layout, DiagnosticBag diagnostics)
    {
        Dictionary<string, string> areaByFile = new(StringComparer.Ordinal);
        string relative = layout.Relative(layout.SpecIndexPath);
        if (!File.Exists(layout.SpecIndexPath))
        {
            diagnostics.Error("SPEC001", relative, 0, "docs/spec/README.md is missing");
            return areaByFile;
        }

        foreach (MarkdownTable table in MarkdownText.ReadTables(MarkdownText.ReadLines(layout.SpecIndexPath)))
        {
            IReadOnlyList<string> header = table.Header.Cells;
            int numberColumn = IndexOf(header, "#");
            int chapterColumn = IndexOf(header, "Chapter");
            int areaColumn = IndexOf(header, "Area code");
            if (numberColumn < 0 || chapterColumn < 0 || areaColumn < 0)
            {
                continue;
            }

            foreach (TableRow row in table.Rows)
            {
                if (row.Cells.Count <= Math.Max(numberColumn, Math.Max(chapterColumn, areaColumn)))
                {
                    diagnostics.Error("SPEC001", relative, row.Line, "chapter table row has too few columns");
                    continue;
                }

                Match link = MarkdownLink().Match(row.Cells[chapterColumn]);
                string area = row.Cells[areaColumn];
                if (!link.Success || !AreaCode().IsMatch(area))
                {
                    diagnostics.Error("SPEC001", relative, row.Line, "chapter table row needs a [title](NN-file.md) link and an upper-case area code");
                    continue;
                }

                string fileName = Path.GetFileName(link.Groups["target"].Value);
                if (!areaByFile.TryAdd(fileName, area))
                {
                    diagnostics.Error("SPEC001", relative, row.Line, FormattableString.Invariant($"chapter {fileName} is listed twice"));
                }
            }
        }

        if (areaByFile.Count == 0)
        {
            diagnostics.Error("SPEC001", relative, 0, "no chapter table with '#', 'Chapter' and 'Area code' columns was found");
        }

        return areaByFile;
    }

    private static int IndexOf(IReadOnlyList<string> cells, string text)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            if (string.Equals(cells[i], text, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static Requirement? ValidateRequirementRow(Chapter chapter, TableRow row, DiagnosticBag diagnostics)
    {
        string file = chapter.RelativePath;
        IReadOnlyList<string> cells = row.Cells;
        string id = cells[0];
        if (cells.Count != 5)
        {
            diagnostics.Error("SPEC002", file, row.Line, FormattableString.Invariant(
                $"requirement row {id} has {cells.Count} columns; expected 5 (ID | Requirement | Pri | MS | Verify)"));
        }

        Requirement? requirement = null;
        Match match = RequirementId().Match(id);
        if (!match.Success)
        {
            diagnostics.Error("SPEC003", file, row.Line, FormattableString.Invariant($"'{id}' is not a requirement ID of the form KIND-AREA-NNN"));
        }
        else
        {
            string kind = match.Groups["kind"].Value;
            string area = match.Groups["area"].Value;
            string number = match.Groups["number"].Value;
            bool valid = true;
            if (!Kinds.Contains(kind))
            {
                diagnostics.Error("SPEC003", file, row.Line, FormattableString.Invariant($"{id}: unknown requirement kind '{kind}' (expected FR, NFR, IR, SR, RR or TR)"));
                valid = false;
            }

            if (number.Length != 3)
            {
                diagnostics.Error("SPEC003", file, row.Line, FormattableString.Invariant($"{id}: the number must have exactly three digits"));
                valid = false;
            }

            if (chapter.Area.Length > 0 && !string.Equals(area, chapter.Area, StringComparison.Ordinal))
            {
                diagnostics.Error("SPEC004", file, row.Line, FormattableString.Invariant($"{id}: area code {area} does not match the chapter's area code {chapter.Area}"));
                valid = false;
            }

            if (valid)
            {
                requirement = new Requirement(
                    id,
                    kind,
                    area,
                    int.Parse(number, System.Globalization.CultureInfo.InvariantCulture),
                    chapter,
                    row.Line,
                    cells.Count >= 3 && Priority().IsMatch(cells[2]) ? cells[2] : string.Empty,
                    cells.Count >= 4 ? cells[3] : string.Empty,
                    cells.Count >= 5 ? cells[4] : string.Empty);
            }
        }

        if (cells.Count >= 2 && !NormativeKeyword().IsMatch(cells[1]))
        {
            diagnostics.Error("SPEC009", file, row.Line, FormattableString.Invariant($"{id}: the requirement text has no RFC 2119 keyword (MUST, SHOULD, MAY, ...)"));
        }

        if (cells.Count >= 3 && !Priority().IsMatch(cells[2]))
        {
            diagnostics.Error("SPEC006", file, row.Line, FormattableString.Invariant($"{id}: priority '{cells[2]}' is not P0–P3"));
        }

        if (cells.Count >= 4)
        {
            ValidateMilestone(id, cells[3], file, row.Line, diagnostics);
        }

        if (cells.Count >= 5)
        {
            ValidateVerify(id, cells[4], file, row.Line, diagnostics);
        }

        return requirement;
    }

    private static void ValidateMilestone(string id, string text, string file, int line, DiagnosticBag diagnostics)
    {
        Match match = MilestoneCell().Match(text);
        if (!match.Success)
        {
            diagnostics.Error("SPEC007", file, line, FormattableString.Invariant($"{id}: milestone '{text}' is not M0–M7 or a range such as M2–M4"));
            return;
        }

        if (match.Groups["to"].Success && match.Groups["to"].Value[0] <= match.Groups["from"].Value[0])
        {
            diagnostics.Error("SPEC007", file, line, FormattableString.Invariant($"{id}: milestone range '{text}' must run from an earlier to a later milestone"));
        }
    }

    private static void ValidateVerify(string id, string text, string file, int line, DiagnosticBag diagnostics)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        string[] letters = text.Split(',', StringSplitOptions.TrimEntries);
        foreach (string letter in letters)
        {
            if (letter.Length != 1 || !VerifyLetters.Contains(letter[0], StringComparison.Ordinal))
            {
                diagnostics.Error("SPEC008", file, line, FormattableString.Invariant($"{id}: verify method '{letter}' is not one of U, R, V, C, B, F, A, M"));
            }
            else if (!seen.Add(letter))
            {
                diagnostics.Error("SPEC008", file, line, FormattableString.Invariant($"{id}: verify method '{letter}' is listed twice"));
            }
        }
    }

    private static CoverageRow ReadCoverageRow(Chapter chapter, TableRow row)
    {
        string first = row.Cells[0].Trim().Trim('`').Trim();
        if (first is "—" or "-" || first.Equals("n/a", StringComparison.OrdinalIgnoreCase) || first.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return new CoverageRow(chapter, row.Line, [], PowerSharpOnly: true);
        }

        List<string> names = [];
        foreach (string part in row.Cells[0].Split(','))
        {
            names.Add(NormalizeTypeName(part));
        }

        return new CoverageRow(chapter, row.Line, names, PowerSharpOnly: false);
    }

    [GeneratedRegex(@"^\d{2}-.+\.md$")]
    private static partial Regex ChapterFileName();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+\.md)\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex("^[A-Z]{2,5}$")]
    private static partial Regex AreaCode();

    [GeneratedRegex(@"^(?<kind>[A-Z]+)-(?<area>[A-Z]+)-(?<number>[0-9]+)$")]
    private static partial Regex RequirementId();

    [GeneratedRegex("^P[0-3]$")]
    private static partial Regex Priority();

    [GeneratedRegex(@"^M(?<from>[0-7])(?:\s*(?:–|—|-|\.\.)\s*M(?<to>[0-7]))?$")]
    private static partial Regex MilestoneCell();

    [GeneratedRegex(@"\b(?:MUST|SHALL|SHOULD|MAY|REQUIRED|RECOMMENDED|OPTIONAL)\b")]
    private static partial Regex NormativeKeyword();
}
