using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.MigrationMap;

/// <summary>A generated file: a path relative to the output directory and its bytes.</summary>
/// <param name="Path">Path relative to the output directory, with forward slashes.</param>
/// <param name="Content">UTF-8 bytes without a byte order mark, LF line endings.</param>
internal sealed record GeneratedFile(string Path, byte[] Content);

/// <summary>Renders one Markdown page per namespace and an index page (T37.05.04, FR-CMP-023, FR-CMP-027).</summary>
internal static partial class PageWriter
{
    private const string RootNamespace = "Aspose.Slides";
    private const string GeneratedLine = Notice.GeneratedMarker + " from docs/migration/aspose-slides/api-map.json. Do not edit by hand. -->";
    private const string SpecLinkPrefix = "../../spec/";

    /// <summary>Gets the page file name of a namespace.</summary>
    /// <param name="ns">Full CLR namespace.</param>
    /// <returns><c>Core.md</c> for <c>Aspose.Slides</c>, otherwise the part after <c>Aspose.Slides.</c> plus <c>.md</c>.</returns>
    public static string PageName(string ns)
    {
        return ns == RootNamespace ? "Core.md" : ns[(RootNamespace.Length + 1)..] + ".md";
    }

    /// <summary>Renders the index page and one page per namespace.</summary>
    /// <param name="result">The joined map, sorted by namespace and type.</param>
    /// <returns>The files in the order index first, then namespaces in ordinal order.</returns>
    public static IReadOnlyList<GeneratedFile> Render(MapResult result)
    {
        List<IGrouping<string, MapEntry>> groups = [.. result.Entries.GroupBy(e => e.Namespace, StringComparer.Ordinal)];
        List<GeneratedFile> files = [new GeneratedFile("README.md", MapWriter.Utf8(RenderIndex(groups, result.Entries.Count)))];
        foreach (IGrouping<string, MapEntry> group in groups)
        {
            files.Add(new GeneratedFile(PageName(group.Key), MapWriter.Utf8(RenderPage(group.Key, [.. group], result.ChapterFiles))));
        }

        return files;
    }

    /// <summary>Renders a table cell from Markdown text: pipes escaped, angle brackets outside code spans escaped, chapter links rebased.</summary>
    /// <param name="text">Markdown text of a coverage cell, written relative to <c>docs/spec</c>.</param>
    /// <returns>Text that is safe inside a pipe-table cell of a page under <c>docs/migration/aspose-slides</c>.</returns>
    public static string Cell(string text)
    {
        string rebased = RelativeLink().Replace(text, "](" + SpecLinkPrefix + "${target})");
        StringBuilder builder = new();
        bool inCode = false;
        foreach (char c in rebased)
        {
            switch (c)
            {
                case '`':
                    inCode = !inCode;
                    builder.Append(c);
                    break;
                case '|':
                    builder.Append("\\|");
                    break;
                case '<' when !inCode:
                    builder.Append("&lt;");
                    break;
                case '>' when !inCode:
                    builder.Append("&gt;");
                    break;
                case '\r':
                case '\n':
                    builder.Append(' ');
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    private static string RenderIndex(List<IGrouping<string, MapEntry>> groups, int total)
    {
        StringBuilder builder = new();
        builder.Append(GeneratedLine).Append('\n');
        builder.Append("# Aspose.Slides migration map\n\n");
        builder.Append("> **Notice.** ").Append(Notice.Text).Append("\n\n");
        builder.Append("Where each public type of the Aspose.Slides inventory lives in PowerSharp. ");
        builder.Append("The machine-readable form is [api-map.json](api-map.json), described by ");
        builder.Append("[api-map.schema.json](../../../schemas/compat/api-map.schema.json).\n\n");
        builder.Append("| Namespace | Page | Types | Mapped | Partial | Out of scope | Not applicable |\n");
        builder.Append("|---|---|---|---|---|---|---|\n");
        foreach (IGrouping<string, MapEntry> group in groups)
        {
            string page = PageName(group.Key);
            builder.Append("| `").Append(group.Key).Append("` | [").Append(page).Append("](").Append(page).Append(") | ");
            builder.Append(Number(group.Count())).Append(" | ");
            builder.Append(Number(group.Count(e => e.Status == MappingStatus.Mapped))).Append(" | ");
            builder.Append(Number(group.Count(e => e.Status == MappingStatus.Partial))).Append(" | ");
            builder.Append(Number(group.Count(e => e.Status == MappingStatus.OutOfScope))).Append(" | ");
            builder.Append(Number(group.Count(e => e.Status == MappingStatus.NotApplicable))).Append(" |\n");
        }

        IEnumerable<MapEntry> all = groups.SelectMany(g => g);
        builder.Append("| **Total** | | ").Append(Number(total)).Append(" | ");
        builder.Append(Number(all.Count(e => e.Status == MappingStatus.Mapped))).Append(" | ");
        builder.Append(Number(all.Count(e => e.Status == MappingStatus.Partial))).Append(" | ");
        builder.Append(Number(all.Count(e => e.Status == MappingStatus.OutOfScope))).Append(" | ");
        builder.Append(Number(all.Count(e => e.Status == MappingStatus.NotApplicable))).Append(" |\n\n");
        builder.Append("Status values: `mapped` (a PowerSharp equivalent exists), `partial` (the notes say the equivalent covers only part), ");
        builder.Append("`outOfScope` (deliberately not provided; the row gives the alternative) and `notApplicable` (no counterpart by design).\n");
        return builder.ToString();
    }

    private static string RenderPage(string ns, List<MapEntry> entries, IReadOnlyDictionary<string, string> chapterFiles)
    {
        bool anyFacade = entries.Any(e => e.Facade);
        StringBuilder builder = new();
        builder.Append(GeneratedLine).Append('\n');
        builder.Append("# ").Append(ns).Append(ns == RootNamespace ? " (core namespace)" : string.Empty).Append("\n\n");
        builder.Append("> **Notice.** ").Append(Notice.Text).Append("\n\n");
        builder.Append(Number(entries.Count)).Append(entries.Count == 1 ? " type: " : " types: ");
        builder.Append(Number(entries.Count(e => e.Status == MappingStatus.Mapped))).Append(" mapped, ");
        builder.Append(Number(entries.Count(e => e.Status == MappingStatus.Partial))).Append(" partial, ");
        builder.Append(Number(entries.Count(e => e.Status == MappingStatus.OutOfScope))).Append(" out of scope, ");
        builder.Append(Number(entries.Count(e => e.Status == MappingStatus.NotApplicable))).Append(" not applicable. ");
        builder.Append("Type names are relative to the `Aspose.Slides` namespace. Back to the [index](README.md).\n\n");
        builder.Append("| Aspose.Slides type | Kind | PowerSharp equivalent | Status | Requirements | Pri | Chapter |");
        builder.Append(anyFacade ? " Facade |" : string.Empty).Append(" Notes |\n");
        builder.Append("|---|---|---|---|---|---|---|").Append(anyFacade ? "---|" : string.Empty).Append("---|\n");
        foreach (MapEntry entry in entries)
        {
            builder.Append("| ").Append(CodeSpan(entry.Type)).Append(" | ").Append(entry.TypeKind).Append(" | ");
            builder.Append(Cell(entry.PowerSharp)).Append(" | ").Append(MapWriter.StatusName(entry.Status)).Append(" | ");
            builder.Append(string.Join(", ", entry.Requirements.Select(CodeSpan))).Append(" | ").Append(entry.Priority).Append(" | ");
            builder.Append(ChapterLink(entry.Chapter, chapterFiles)).Append(" |");
            builder.Append(anyFacade ? (entry.Facade ? " yes |" : " |") : string.Empty);
            builder.Append(' ').Append(Cell(entry.Notes)).Append(" |\n");
        }

        return builder.ToString();
    }

    private static string ChapterLink(string chapter, IReadOnlyDictionary<string, string> chapterFiles)
    {
        return chapterFiles.TryGetValue(chapter, out string? file)
            ? "[" + chapter + "](" + SpecLinkPrefix + file + ")"
            : chapter;
    }

    private static string CodeSpan(string text)
    {
        return text.Contains('`', StringComparison.Ordinal) ? "`` " + text + " ``" : "`" + text + "`";
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"\]\((?<target>(?![A-Za-z][A-Za-z0-9+.\-]*:|#|/)[^)\s]+)\)")]
    private static partial Regex RelativeLink();
}
