using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>One table of the report.</summary>
/// <param name="Title">The section title.</param>
/// <param name="Header">The column names.</param>
/// <param name="Rows">The rows; each has one cell per column.</param>
/// <param name="CodeColumns">The indexes of the columns whose cells are identifiers (tags, ids), set in code style in Markdown.</param>
internal sealed record ReportSection(string Title, IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlySet<int> CodeColumns);

/// <summary>The numbers of a corpus report (FR-TST-051).</summary>
internal sealed class CorpusReport
{
    /// <summary>The features that appear in fewer files than this are listed as thin (FR-TST-051).</summary>
    public const int ThinFeatureLimit = 3;

    private static readonly string[] s_featurePrefixes = ["el:", "feature:"];

    private CorpusReport(IReadOnlyList<ReportSection> sections)
    {
        Sections = sections;
    }

    /// <summary>Gets the sections in the order they are printed.</summary>
    public IReadOnlyList<ReportSection> Sections { get; }

    /// <summary>Builds the report of a corpus.</summary>
    /// <param name="model">The manifests.</param>
    /// <param name="subsets">The subsets (<see cref="CorpusSubsets.Read"/>).</param>
    /// <returns>The report.</returns>
    /// <remarks>
    /// Counts are over active entries; retired entries are only counted in the summary and per group. A tag counts a
    /// file once, whether the scanner or a maintainer set it. Features are the <c>el:</c> element tags the scanner
    /// computes (FR-TST-044) and the <c>feature:</c> tags maintainers add; a feature with fewer than
    /// <see cref="ThinFeatureLimit"/> files is listed with its ids.
    /// </remarks>
    public static CorpusReport Build(CorpusModel model, IReadOnlyList<(string Name, string File, IReadOnlyList<string> Ids)> subsets)
    {
        Dictionary<string, int> formats = new(StringComparer.Ordinal);
        SortedDictionary<string, (int Active, int Retired)> groups = new(StringComparer.Ordinal);
        Dictionary<string, SortedSet<string>> tagFiles = new(StringComparer.Ordinal);
        HashSet<string> activeIds = new(StringComparer.Ordinal);
        int active = 0;
        int retired = 0;
        int pending = 0;
        foreach ((ManifestDocument manifest, JsonObject entry) in model.Entries)
        {
            string id = CorpusModel.IdOf(entry) ?? string.Empty;
            (int groupActive, int groupRetired) = groups.GetValueOrDefault(manifest.Group);
            if (CorpusModel.IsRetired(entry))
            {
                retired++;
                groups[manifest.Group] = (groupActive, groupRetired + 1);
                continue;
            }

            active++;
            groups[manifest.Group] = (groupActive + 1, groupRetired);
            activeIds.Add(id);
            string format = CorpusModel.StringOf(entry, "format") ?? "unknown";
            formats[format] = formats.GetValueOrDefault(format) + 1;
            if (entry["privacyReview"] is JsonObject review && review["reviewer"] is null)
            {
                pending++;
            }

            foreach (string tag in CorpusModel.StringsOf(entry, "tags").Concat(CorpusModel.StringsOf(entry, "manualTags")))
            {
                if (!tagFiles.TryGetValue(tag, out SortedSet<string>? ids))
                {
                    ids = new SortedSet<string>(StringComparer.Ordinal);
                    tagFiles[tag] = ids;
                }

                ids.Add(id);
            }
        }

        List<ReportSection> sections =
        [
            Summary(active, retired, pending, groups.Count, formats.Count, tagFiles.Count, subsets.Count),
            Table("Formats", ["Format", "Files"], [.. formats.OrderByDescending(static p => p.Value).ThenBy(static p => p.Key, StringComparer.Ordinal).Select(static p => (IReadOnlyList<string>)[p.Key, Number(p.Value)])], [0]),
            Table("Source groups", ["Group", "Active", "Retired"], [.. groups.Select(static p => (IReadOnlyList<string>)[p.Key, Number(p.Value.Active), Number(p.Value.Retired)])], [0]),
            Table("Tags", ["Tag", "Files"], [.. tagFiles.OrderByDescending(static p => p.Value.Count).ThenBy(static p => p.Key, StringComparer.Ordinal).Select(static p => (IReadOnlyList<string>)[p.Key, Number(p.Value.Count)])], [0]),
            Table(
                "Subsets",
                ["Subset", "Members", "Active", "Not active"],
                [.. subsets.Select(s => (IReadOnlyList<string>)[s.Name, Number(s.Ids.Count), Number(s.Ids.Count(activeIds.Contains)), Number(s.Ids.Count(i => !activeIds.Contains(i)))])],
                [0]),
            Table(
                FormattableString.Invariant($"Features with fewer than {ThinFeatureLimit} files"),
                ["Feature", "Files", "Ids"],
                [.. tagFiles
                    .Where(static p => s_featurePrefixes.Any(prefix => p.Key.StartsWith(prefix, StringComparison.Ordinal)) && p.Value.Count < ThinFeatureLimit)
                    .OrderBy(static p => p.Key, StringComparer.Ordinal)
                    .Select(static p => (IReadOnlyList<string>)[p.Key, Number(p.Value.Count), string.Join(", ", p.Value)])],
                [0, 2]),
        ];
        return new CorpusReport(sections);
    }

    /// <summary>Renders the report.</summary>
    /// <param name="markdown"><see langword="true"/> for Markdown tables, <see langword="false"/> for aligned plain text.</param>
    /// <returns>The text; lines end with LF and the text ends with a line end.</returns>
    public string Render(bool markdown)
    {
        StringBuilder text = new();
        text.Append(markdown ? "# Corpus report\n" : "Corpus report\n");
        foreach (ReportSection section in Sections)
        {
            text.Append('\n').Append(markdown ? "## " : string.Empty).Append(section.Title).Append('\n');
            if (markdown)
            {
                RenderMarkdown(text, section);
            }
            else
            {
                RenderText(text, section);
            }
        }

        return text.ToString();
    }

    private static ReportSection Summary(int active, int retired, int pending, int groups, int formats, int tags, int subsets)
    {
        return Table(
            "Summary",
            ["Item", "Value"],
            [
                ["Entries", Number(active + retired)],
                ["Active", Number(active)],
                ["Retired", Number(retired)],
                ["Privacy review pending", Number(pending)],
                ["Source groups", Number(groups)],
                ["Formats", Number(formats)],
                ["Distinct tags", Number(tags)],
                ["Subsets", Number(subsets)],
            ],
            []);
    }

    private static ReportSection Table(string title, string[] header, IReadOnlyList<IReadOnlyList<string>> rows, int[] codeColumns)
    {
        return new ReportSection(title, header, rows, new HashSet<int>(codeColumns));
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static void RenderMarkdown(StringBuilder text, ReportSection section)
    {
        text.Append('\n');
        if (section.Rows.Count == 0)
        {
            text.Append("None.\n");
            return;
        }

        text.Append("| ").Append(string.Join(" | ", section.Header)).Append(" |\n");
        text.Append("| ").Append(string.Join(" | ", section.Header.Select(static _ => "---"))).Append(" |\n");
        foreach (IReadOnlyList<string> row in section.Rows)
        {
            text.Append("| ");
            for (int i = 0; i < row.Count; i++)
            {
                if (i > 0)
                {
                    text.Append(" | ");
                }

                string cell = row[i].Replace("|", "\\|", StringComparison.Ordinal);
                text.Append(section.CodeColumns.Contains(i) && cell.Length > 0 && !cell.Contains('`', StringComparison.Ordinal) ? "`" + cell + "`" : cell);
            }

            text.Append(" |\n");
        }
    }

    private static void RenderText(StringBuilder text, ReportSection section)
    {
        if (section.Rows.Count == 0)
        {
            text.Append("  none\n");
            return;
        }

        int[] widths = [.. section.Header.Select(static h => h.Length)];
        foreach (IReadOnlyList<string> row in section.Rows)
        {
            for (int i = 0; i < row.Count; i++)
            {
                widths[i] = Math.Max(widths[i], row[i].Length);
            }
        }

        AppendTextRow(text, section.Header, widths);
        foreach (IReadOnlyList<string> row in section.Rows)
        {
            AppendTextRow(text, row, widths);
        }
    }

    private static void AppendTextRow(StringBuilder text, IReadOnlyList<string> cells, int[] widths)
    {
        StringBuilder line = new("  ");
        for (int i = 0; i < cells.Count; i++)
        {
            line.Append(i + 1 < cells.Count ? cells[i].PadRight(widths[i] + 2) : cells[i]);
        }

        text.Append(line.ToString().TrimEnd()).Append('\n');
    }
}

/// <summary><c>powersharp-corpus report</c> (FR-TST-041, FR-TST-051).</summary>
internal static class ReportCommand
{
    /// <summary>Prints the report.</summary>
    /// <param name="format"><c>markdown</c> (the default) or <c>text</c>.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string? format, CorpusLayout layout, TextWriter output, TextWriter error)
    {
        if (format is not (null or "markdown" or "text"))
        {
            return Cli.Fail(error, FormattableString.Invariant($"--format must be markdown or text, not '{format}'"));
        }

        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            foreach (Finding finding in findings)
            {
                output.WriteLine(finding.ToString());
            }

            output.WriteLine(FormattableString.Invariant($"corpus report: the manifests are not valid; run 'validate' and fix them first ({findings.Count} errors)."));
            return Cli.ValidationFailed;
        }

        var report = CorpusReport.Build(model, CorpusSubsets.Read(layout));
        output.Write(report.Render(format != "text"));
        return Cli.Success;
    }
}
