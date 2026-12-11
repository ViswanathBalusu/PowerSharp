using System.Text.RegularExpressions;

namespace PowerSharp.MigrationMap;

/// <summary>Joins catalog types with coverage rows and derives the status (T37.05.02, FR-CMP-021, FR-CMP-022, spec 37 section 6.1).</summary>
internal static partial class MapBuilder
{
    private static readonly string[] s_notApplicablePrefixes = ["Not applicable", "No counterpart", "No equivalent", "n/a"];

    /// <summary>Derives the status of a coverage row (FR-CMP-021).</summary>
    /// <param name="equivalent">The PowerSharp equivalent cell.</param>
    /// <param name="notes">The notes cell.</param>
    /// <returns>
    /// <see cref="MappingStatus.OutOfScope"/> when the equivalent starts with "Out of scope",
    /// <see cref="MappingStatus.NotApplicable"/> when it says there is no counterpart by design ("Not applicable",
    /// "No counterpart", "No equivalent", "n/a"), <see cref="MappingStatus.Partial"/> when the notes say "partial",
    /// otherwise <see cref="MappingStatus.Mapped"/>.
    /// </returns>
    public static MappingStatus DeriveStatus(string equivalent, string notes)
    {
        string text = equivalent.TrimStart('`', '*', '_', ' ');
        if (text.StartsWith("Out of scope", StringComparison.OrdinalIgnoreCase))
        {
            return MappingStatus.OutOfScope;
        }

        foreach (string prefix in s_notApplicablePrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return MappingStatus.NotApplicable;
            }
        }

        return PartialWord().IsMatch(notes) ? MappingStatus.Partial : MappingStatus.Mapped;
    }

    /// <summary>Joins the catalog with the coverage rows.</summary>
    /// <param name="catalog">Catalog types.</param>
    /// <param name="rows">Coverage rows; PowerSharp-only rows are ignored.</param>
    /// <param name="facadeTypes">Catalog type names in the tier 2 facade scope.</param>
    /// <param name="catalogPath">Repository-relative catalog path, named by findings about missing rows.</param>
    /// <param name="findings">
    /// Receives MM020 for a catalog type without a coverage row, MM021 for a coverage row that names a type absent
    /// from the catalog, and MM022 for a type named by more than one row.
    /// </param>
    /// <returns>The entries sorted by namespace and type; entries exist only for types with exactly one row.</returns>
    public static MapResult Build(
        IReadOnlyList<CatalogType> catalog,
        IReadOnlyList<CoverageRow> rows,
        IReadOnlySet<string> facadeTypes,
        string catalogPath,
        FindingBag findings)
    {
        Dictionary<string, CatalogType> byName = new(StringComparer.Ordinal);
        foreach (CatalogType type in catalog)
        {
            byName[type.Name] = type;
        }

        Dictionary<string, CoverageRow> rowByType = new(StringComparer.Ordinal);
        foreach (CoverageRow row in rows)
        {
            if (row.PowerSharpOnly)
            {
                continue;
            }

            foreach (string name in row.Types)
            {
                if (!byName.ContainsKey(name))
                {
                    findings.Add("MM021", row.File, row.Line, FormattableString.Invariant(
                        $"coverage row names '{name}', which is not in the catalog (use '—' in the first column for PowerSharp-only rows)"));
                }
                else if (rowByType.TryGetValue(name, out CoverageRow? first))
                {
                    findings.Add("MM022", row.File, row.Line, FormattableString.Invariant(
                        $"'{name}' is named by more than one coverage row (first at {first.File}({first.Line}))"));
                }
                else
                {
                    rowByType.Add(name, row);
                }
            }
        }

        List<MapEntry> entries = [];
        SortedDictionary<string, string> chapterFiles = new(StringComparer.Ordinal);
        foreach (CatalogType type in catalog)
        {
            if (!rowByType.TryGetValue(type.Name, out CoverageRow? row))
            {
                findings.Add("MM020", catalogPath, 0, FormattableString.Invariant(
                    $"catalog type '{type.Name}' has no coverage row in any chapter's section 11"));
                continue;
            }

            chapterFiles[row.ChapterNumber] = row.ChapterFile;
            entries.Add(new MapEntry(
                type.Namespace,
                type.Name,
                type.Kind,
                row.Equivalent,
                DeriveStatus(row.Equivalent, row.Notes),
                row.Requirements,
                row.ChapterNumber,
                row.Priority,
                row.Notes,
                facadeTypes.Contains(type.Name)));
        }

        entries.Sort(static (a, b) =>
        {
            int ns = string.CompareOrdinal(a.Namespace, b.Namespace);
            return ns != 0 ? ns : string.CompareOrdinal(a.Type, b.Type);
        });
        return new MapResult(entries, chapterFiles);
    }

    [GeneratedRegex(@"\bpartial", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartialWord();
}
