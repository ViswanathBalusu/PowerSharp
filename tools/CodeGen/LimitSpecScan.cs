// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The spec scan of tools/CodeGen/Limits.cs (T05.02.08, FR-DIA-139): reads the limit tables of every docs/spec/NN-*.md chapter (tables
// whose first header cell is `Limit`) and compares them with the limit catalog eng/limits/limits.json. It is compiled into the
// file-based app with #:include and into tests/PowerSharp.Tools.Tests.
//
// The rules (each is a finding that fails the check):
//   Missing           a limit named in a limit table is not in the catalog
//   Duplicate         a limit is registered by two rows of the limit tables of the chapters other than 05, or twice in chapter 05
//   DifferentDefault  the default of a row is not the Server value of the catalog (a limit that equals another limit, such as
//                     MaxPerSlideOutputs, must name it)
//   NotListedByOwner  a limit that the catalog assigns to a chapter other than 05 is not in the limit table of that chapter
// Chapter 05 is the catalog index (section 8.1): its rows are compared with the catalog but are not registrations, so a limit that
// chapter 05 and its owning chapter both list is not a duplicate.
//
// A baseline (eng/limits/spec-scan-baseline.json) lists the known gaps that the owners of the chapters have not yet fixed, each with
// a reason. A baselined finding is reported as a warning, a new finding fails, and a baseline entry that no longer matches a finding
// fails too, so the baseline only shrinks.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.CodeGen;

/// <summary>The kind of a spec scan finding.</summary>
internal enum LimitFindingKind
{
    Missing,
    Duplicate,
    DifferentDefault,
    NotListedByOwner,
}

/// <summary>A spec chapter: its number, its path relative to the repository root (with forward slashes) and its text.</summary>
internal sealed record SpecChapter(int Number, string Path, string Text);

/// <summary>One named limit of a limit table: the text of its default cell (for a row that names several limits, the part that belongs to this one).</summary>
internal sealed record SpecLimitRow(int Chapter, string Path, int Line, string Name, string DefaultText);

/// <summary>One finding of the scan.</summary>
internal sealed record LimitFinding(LimitFindingKind Kind, int Chapter, string Limit, string Path, int Line, string Message);

/// <summary>A known gap of the baseline. <see cref="Limit"/> is a limit name, or <c>*</c> (only for <see cref="LimitFindingKind.Missing"/>) for every limit of the chapter.</summary>
internal sealed record KnownGap(int Chapter, LimitFindingKind Kind, string Limit, string Reason);

/// <summary>The known gaps of the spec chapters.</summary>
internal sealed class LimitScanBaseline
{
    private static readonly HashSet<string> s_rootKeys = ["version", "comment", "known"];

    private static readonly HashSet<string> s_entryKeys = ["chapter", "kind", "limit", "reason"];

    /// <summary>Gets a baseline without entries.</summary>
    public static LimitScanBaseline Empty { get; } = new([]);

    private LimitScanBaseline(IReadOnlyList<KnownGap> entries)
    {
        Entries = entries;
    }

    /// <summary>Gets the entries in file order.</summary>
    public IReadOnlyList<KnownGap> Entries { get; }

    /// <summary>Parses and validates a baseline.</summary>
    /// <exception cref="InvalidDataException">The text is not valid JSON or breaks a rule of the baseline.</exception>
    public static LimitScanBaseline Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The baseline is not valid JSON: " + exception.Message, exception);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            RequireKeys(root, s_rootKeys, "the baseline");
            if (!root.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number != 1)
            {
                throw new InvalidDataException("The baseline needs \"version\": 1.");
            }

            if (!root.TryGetProperty("known", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("The baseline needs a \"known\" array.");
            }

            List<KnownGap> entries = [];
            HashSet<(int, LimitFindingKind, string)> seen = [];
            foreach (JsonElement element in array.EnumerateArray())
            {
                string context = $"known[{entries.Count.ToString(CultureInfo.InvariantCulture)}]";
                RequireKeys(element, s_entryKeys, context);
                if (!element.TryGetProperty("chapter", out JsonElement chapterValue) || !chapterValue.TryGetInt32(out int chapter) || chapter < 0 || chapter > 99)
                {
                    throw new InvalidDataException($"{context}: chapter must be a chapter number.");
                }

                string kindText = RequireString(element, "kind", context);
                if (!Enum.TryParse(kindText, ignoreCase: false, out LimitFindingKind kind) || !Enum.IsDefined(kind))
                {
                    throw new InvalidDataException($"{context}: kind must be Missing, Duplicate, DifferentDefault or NotListedByOwner, not '{kindText}'.");
                }

                string limit = RequireString(element, "limit", context);
                if (limit == "*" ? kind != LimitFindingKind.Missing : !LimitNames.IsName(limit))
                {
                    throw new InvalidDataException($"{context}: limit must be a limit name, or '*' for a Missing entry, not '{limit}'.");
                }

                string reason = RequireString(element, "reason", context);
                if (reason.Trim().Length == 0)
                {
                    throw new InvalidDataException($"{context}: the reason must not be empty.");
                }

                if (!seen.Add((chapter, kind, limit)))
                {
                    throw new InvalidDataException($"{context}: chapter {chapter.ToString(CultureInfo.InvariantCulture)}, {kind} and {limit} are listed twice.");
                }

                entries.Add(new KnownGap(chapter, kind, limit, reason));
            }

            return new LimitScanBaseline(entries);
        }
    }

    private static void RequireKeys(JsonElement element, HashSet<string> allowed, string context)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{context} must be a JSON object.");
        }

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                throw new InvalidDataException($"{context} has the unknown key '{property.Name}'.");
            }
        }
    }

    private static string RequireString(JsonElement element, string key, string context)
    {
        if (!element.TryGetProperty(key, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException($"{context}: '{key}' must be a string.");
        }

        return value.GetString()!;
    }
}

/// <summary>The result of a scan: the findings that fail it, the baselined findings and the baseline entries that match nothing.</summary>
internal sealed record LimitScanResult(
    int Chapters,
    int Rows,
    IReadOnlyList<LimitFinding> Unexpected,
    IReadOnlyList<(KnownGap Gap, IReadOnlyList<LimitFinding> Findings)> Known,
    IReadOnlyList<KnownGap> Stale)
{
    /// <summary>Gets a value that says whether the scan found nothing that fails it.</summary>
    public bool Succeeded => Unexpected.Count == 0 && Stale.Count == 0;
}

/// <summary>Reads the limit tables of the spec chapters and compares them with the catalog.</summary>
internal static partial class LimitSpecScan
{
    /// <summary>The path of the baseline, relative to the repository root.</summary>
    public const string BaselinePath = "eng/limits/spec-scan-baseline.json";

    private const string SpecFolder = "docs/spec";

    private const int CatalogChapter = 5;

    /// <summary>Reads the chapters (<c>NN-*.md</c> directly in the spec folder), ordered by number.</summary>
    public static IReadOnlyList<SpecChapter> ReadChapters(string root)
    {
        string folder = Path.Combine(root, "docs", "spec");
        List<SpecChapter> chapters = [];
        foreach (string file in Directory.GetFiles(folder, "*.md", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(file);
            Match match = ChapterFileName().Match(name);
            if (match.Success)
            {
                chapters.Add(new SpecChapter(int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture), $"{SpecFolder}/{name}", File.ReadAllText(file).ReplaceLineEndings("\n")));
            }
        }

        chapters.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return chapters;
    }

    /// <summary>Reads the named limits of the limit tables of the chapters.</summary>
    public static IReadOnlyList<SpecLimitRow> ReadRows(IEnumerable<SpecChapter> chapters)
    {
        List<SpecLimitRow> rows = [];
        foreach (SpecChapter chapter in chapters)
        {
            ReadRows(chapter, rows);
        }

        return rows;
    }

    /// <summary>Compares the rows of the limit tables with the catalog.</summary>
    public static IReadOnlyList<LimitFinding> Check(LimitCatalog catalog, IReadOnlyList<SpecChapter> chapters)
    {
        IReadOnlyList<SpecLimitRow> rows = ReadRows(chapters);
        var byName = catalog.Limits.ToDictionary(l => l.Name, StringComparer.Ordinal);
        List<LimitFinding> findings = [];

        foreach (SpecLimitRow row in rows)
        {
            if (!byName.TryGetValue(row.Name, out LimitDefinition? limit))
            {
                findings.Add(new LimitFinding(LimitFindingKind.Missing, row.Chapter, row.Name, row.Path, row.Line, $"{row.Path}:{Number(row.Line)}: the limit {row.Name} is not in eng/limits/limits.json (FR-DIA-139)."));
                continue;
            }

            string? mismatch = DefaultMismatch(limit, row.DefaultText);
            if (mismatch is not null)
            {
                findings.Add(new LimitFinding(LimitFindingKind.DifferentDefault, row.Chapter, row.Name, row.Path, row.Line, $"{row.Path}:{Number(row.Line)}: {row.Name} {mismatch} (FR-DIA-139)."));
            }
        }

        foreach (IGrouping<(bool Index, string Name), SpecLimitRow> group in rows.GroupBy(r => (r.Chapter == CatalogChapter, r.Name)))
        {
            SpecLimitRow[] registrations = [.. group];
            for (int i = 1; i < registrations.Length; i++)
            {
                SpecLimitRow first = registrations[0];
                SpecLimitRow again = registrations[i];
                findings.Add(new LimitFinding(LimitFindingKind.Duplicate, again.Chapter, again.Name, again.Path, again.Line, $"{again.Path}:{Number(again.Line)}: the limit {again.Name} is registered twice; the first registration is at {first.Path}:{Number(first.Line)} (FR-DIA-139)."));
            }
        }

        foreach (LimitDefinition limit in catalog.Limits)
        {
            if (limit.Owner == CatalogChapter || rows.Any(r => r.Chapter == limit.Owner && r.Name == limit.Name))
            {
                continue;
            }

            string path = chapters.FirstOrDefault(c => c.Number == limit.Owner)?.Path ?? $"{SpecFolder}/{limit.Owner.ToString("00", CultureInfo.InvariantCulture)}-*.md";
            findings.Add(new LimitFinding(LimitFindingKind.NotListedByOwner, limit.Owner, limit.Name, path, 0, $"{path}: the owner of {limit.Name} does not list it in a limit table (FR-DIA-139)."));
        }

        findings.Sort((a, b) =>
        {
            int order = a.Chapter.CompareTo(b.Chapter);
            order = order != 0 ? order : a.Line.CompareTo(b.Line);
            order = order != 0 ? order : a.Kind.CompareTo(b.Kind);
            return order != 0 ? order : string.CompareOrdinal(a.Limit, b.Limit);
        });
        return findings;
    }

    /// <summary>Scans the chapters and splits the findings by the baseline.</summary>
    public static LimitScanResult Scan(LimitCatalog catalog, IReadOnlyList<SpecChapter> chapters, LimitScanBaseline baseline)
    {
        IReadOnlyList<LimitFinding> findings = Check(catalog, chapters);
        List<LimitFinding> unexpected = [];
        var known = baseline.Entries.ToDictionary(e => e, _ => new List<LimitFinding>());
        foreach (LimitFinding finding in findings)
        {
            KnownGap? gap = baseline.Entries.FirstOrDefault(e => e.Chapter == finding.Chapter && e.Kind == finding.Kind && (e.Limit == finding.Limit || e.Limit == "*"));
            if (gap is null)
            {
                unexpected.Add(finding);
            }
            else
            {
                known[gap].Add(finding);
            }
        }

        return new LimitScanResult(
            chapters.Count,
            ReadRows(chapters).Count,
            unexpected,
            [.. baseline.Entries.Where(e => known[e].Count > 0).Select(e => (e, (IReadOnlyList<LimitFinding>)known[e]))],
            [.. baseline.Entries.Where(e => known[e].Count == 0)]);
    }

    /// <summary>Runs the scan over <c>docs/spec</c> of the repository and writes the report; returns the number of failures.</summary>
    public static int Run(string root, LimitCatalog catalog, TextWriter output, TextWriter error)
    {
        string folder = Path.Combine(root, "docs", "spec");
        if (!Directory.Exists(folder))
        {
            output.WriteLine("No docs/spec folder: the spec scan was skipped.");
            return 0;
        }

        string baselineFile = Path.Combine(root, BaselinePath.Replace('/', Path.DirectorySeparatorChar));
        LimitScanBaseline baseline;
        try
        {
            baseline = File.Exists(baselineFile) ? LimitScanBaseline.Parse(File.ReadAllText(baselineFile)) : LimitScanBaseline.Empty;
        }
        catch (InvalidDataException exception)
        {
            error.WriteLine($"{BaselinePath}: {exception.Message}");
            return 1;
        }

        LimitScanResult result = Scan(catalog, ReadChapters(root), baseline);
        foreach ((KnownGap gap, IReadOnlyList<LimitFinding> findings) in result.Known)
        {
            string names = gap.Limit == "*" ? string.Join(", ", findings.Take(5).Select(f => f.Limit)) + (findings.Count > 5 ? $" and {Number(findings.Count - 5)} more" : string.Empty) : gap.Limit;
            output.WriteLine($"warning: known gap, chapter {gap.Chapter.ToString("00", CultureInfo.InvariantCulture)}, {gap.Kind}, {Number(findings.Count)} finding(s): {names}. {gap.Reason}");
        }

        foreach (LimitFinding finding in result.Unexpected)
        {
            error.WriteLine("error: " + finding.Message);
        }

        foreach (KnownGap gap in result.Stale)
        {
            error.WriteLine($"error: {BaselinePath}: the entry for chapter {gap.Chapter.ToString("00", CultureInfo.InvariantCulture)}, {gap.Kind} and {gap.Limit} matches no finding; remove it.");
        }

        int known = result.Known.Sum(k => k.Findings.Count);
        output.WriteLine($"Spec scan: {Number(result.Rows)} limit rows in {Number(result.Chapters)} chapters, {Number(result.Unexpected.Count)} new finding(s), {Number(known)} known gap finding(s) in the baseline, {Number(result.Stale.Count)} stale baseline entrie(s).");
        return result.Unexpected.Count + result.Stale.Count;
    }

    // A limit table: a header whose first cell is "Limit", a separator row and the rows. Fenced code blocks are skipped.
    private static void ReadRows(SpecChapter chapter, List<SpecLimitRow> rows)
    {
        string[] lines = chapter.Text.Split('\n');
        bool fenced = false;
        bool inTable = false;
        int defaultColumn = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                inTable = false;
                continue;
            }

            if (fenced)
            {
                continue;
            }

            if (!line.StartsWith('|'))
            {
                inTable = false;
                continue;
            }

            List<string> cells = SplitCells(line);
            if (!inTable)
            {
                inTable = true;
                defaultColumn = -1;
                if (cells.Count > 0 && Plain(cells[0]) == "Limit")
                {
                    defaultColumn = cells.FindIndex(c => Plain(c) == "Default" || Plain(c).StartsWith("Server", StringComparison.Ordinal));
                }

                continue;
            }

            if (defaultColumn < 0 || SeparatorRow().IsMatch(line))
            {
                continue;
            }

            List<string> names = ExtractNames(cells[0]);
            if (names.Count == 0)
            {
                continue;
            }

            string cell = defaultColumn < cells.Count ? cells[defaultColumn] : string.Empty;
            string[] parts = names.Count > 1 ? cell.Split(" / ") : [cell];
            for (int n = 0; n < names.Count; n++)
            {
                rows.Add(new SpecLimitRow(chapter.Number, chapter.Path, i + 1, names[n], parts.Length == names.Count ? parts[n].Trim() : cell));
            }
        }
    }

    // The limit names of the first cell: every code span that is an identifier, or the whole cell when it is one bare identifier.
    private static List<string> ExtractNames(string cell)
    {
        List<string> names = [];
        foreach (Match match in CodeSpan().Matches(cell))
        {
            if (LimitNames.IsQualifiedName(match.Groups["code"].Value))
            {
                names.Add(match.Groups["code"].Value);
            }
        }

        if (names.Count == 0 && !cell.Contains('`', StringComparison.Ordinal) && LimitNames.IsQualifiedName(cell.Trim()))
        {
            names.Add(cell.Trim());
        }

        return names;
    }

    // Splits a table row at the pipes that are neither escaped nor inside a code span.
    private static List<string> SplitCells(string line)
    {
        List<string> cells = [];
        System.Text.StringBuilder current = new();
        bool code = false;
        string body = line.Trim();
        for (int i = 1; i < body.Length; i++)
        {
            char c = body[i];
            if (c == '\\' && i + 1 < body.Length && body[i + 1] == '|')
            {
                current.Append('|');
                i++;
            }
            else if (c == '`')
            {
                code = !code;
                current.Append(c);
            }
            else if (c == '|' && !code)
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.ToString().Trim().Length > 0)
        {
            cells.Add(current.ToString().Trim());
        }

        return cells;
    }

    private static string Plain(string cell)
    {
        return cell.Trim().Trim('`', '*').Trim();
    }

    // Null when the default of the row is the Server value of the limit, else what differs.
    private static string? DefaultMismatch(LimitDefinition limit, string defaultText)
    {
        string text = Plain(defaultText);
        if (limit.DerivedFrom is { } source)
        {
            return text.StartsWith(source, StringComparison.Ordinal) || text.StartsWith("equals " + source, StringComparison.Ordinal) ? null : $"gives the default '{text}', but the limit equals {source} in eng/limits/limits.json";
        }

        string catalogText = limit.Server?.Text ?? "none";
        if (string.Equals(text, "none", StringComparison.OrdinalIgnoreCase))
        {
            return limit.Server is null ? null : $"gives the default 'none', but the Server value in eng/limits/limits.json is {catalogText}";
        }

        Match match = SpecQuantity().Match(text);
        if (!match.Success)
        {
            return $"gives the default '{text}', which is not a number, a size or 'none'; the Server value in eng/limits/limits.json is {catalogText}";
        }

        double number = double.Parse(match.Groups["n"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture) * match.Groups["u"].Value switch
        {
            "Ki" or "KiB" => 1024d,
            "Mi" or "MiB" => 1024d * 1024,
            "Gi" or "GiB" => 1024d * 1024 * 1024,
            "M" => 1_000_000d,
            "s" => 1000d,
            _ => 1d,
        };
        return limit.Server is { } server && server.Number == number ? null : $"gives the default '{text}', but the Server value in eng/limits/limits.json is {catalogText}";
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^(?<n>[0-9][0-9,]*(?:\.[0-9]+)?)(?:\s*(?<u>KiB|MiB|GiB|Ki|Mi|Gi|M|s)(?![A-Za-z]))?", RegexOptions.CultureInvariant)]
    private static partial Regex SpecQuantity();

    [GeneratedRegex(@"`(?<code>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"^\|[\s:|-]+\|\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorRow();

    [GeneratedRegex(@"^(?<n>[0-9]{2})-.+\.md$", RegexOptions.CultureInvariant)]
    private static partial Regex ChapterFileName();
}

/// <summary>The shape of limit names.</summary>
internal static partial class LimitNames
{
    /// <summary>Gets a value that says whether the text is a limit name of the catalog (an identifier that starts with a capital letter).</summary>
    public static bool IsName(string text)
    {
        return Name().IsMatch(text);
    }

    /// <summary>Gets a value that says whether the text is a limit name, possibly qualified (<c>Text.MaxMatches</c>).</summary>
    public static bool IsQualifiedName(string text)
    {
        return QualifiedName().IsMatch(text);
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*(?:\.[A-Z][A-Za-z0-9]*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex QualifiedName();
}
