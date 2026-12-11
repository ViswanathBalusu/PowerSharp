using System.Text.Json;

namespace PowerSharp.SpecTool;

/// <summary>Result of matching the coverage matrices against the inventory.</summary>
/// <param name="InventoriedCount">Number of distinct inventoried types.</param>
/// <param name="CoveredCount">Number of inventoried types named by at least one coverage row.</param>
/// <param name="Missing">Inventoried types no coverage row names, ordinal order.</param>
/// <param name="RowCount">Number of coverage rows read.</param>
/// <param name="PowerSharpOnlyCount">Number of rows marked PowerSharp-only.</param>
/// <param name="Diagnostics">Rows naming types that are not in the inventory.</param>
internal sealed record CoverageResult(
    int InventoriedCount,
    int CoveredCount,
    IReadOnlyList<string> Missing,
    int RowCount,
    int PowerSharpOnlyCount,
    DiagnosticBag Diagnostics);

/// <summary>Checks that every inventoried Aspose.Slides type is named in a chapter coverage matrix (<c>spec coverage</c>).</summary>
internal static class Coverage
{
    /// <summary>Reads the type names from <c>api-surface.json</c> (<c>types[].name</c>), relative to the <c>Aspose.Slides</c> namespace.</summary>
    /// <param name="path">Inventory path.</param>
    /// <returns>Distinct type names in ordinal order.</returns>
    /// <exception cref="InvalidDataException">The file does not have a <c>types</c> array of objects with a <c>name</c>.</exception>
    public static IReadOnlyList<string> LoadInventory(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("types", out JsonElement types)
            || types.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("the inventory has no 'types' array");
        }

        SortedSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonElement type in types.EnumerateArray())
        {
            if (type.ValueKind != JsonValueKind.Object
                || !type.TryGetProperty("name", out JsonElement name)
                || name.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("an inventory type has no string 'name'");
            }

            names.Add(SpecParser.NormalizeTypeName(name.GetString()!));
        }

        return [.. names];
    }

    /// <summary>Matches coverage rows against the inventory.</summary>
    /// <param name="spec">Parsed spec.</param>
    /// <param name="inventory">Inventoried type names.</param>
    /// <returns>The coverage result.</returns>
    public static CoverageResult Analyze(SpecDocument spec, IReadOnlyList<string> inventory)
    {
        HashSet<string> known = new(inventory, StringComparer.Ordinal);
        HashSet<string> covered = new(StringComparer.Ordinal);
        DiagnosticBag diagnostics = new();
        int powerSharpOnly = 0;
        foreach (CoverageRow row in spec.CoverageRows)
        {
            if (row.PowerSharpOnly)
            {
                powerSharpOnly++;
                continue;
            }

            foreach (string name in row.Names)
            {
                if (name.Length == 0)
                {
                    diagnostics.Error("COV002", row.Chapter.RelativePath, row.Line, "coverage row has an empty type name");
                }
                else if (known.Contains(name))
                {
                    covered.Add(name);
                }
                else
                {
                    diagnostics.Error("COV001", row.Chapter.RelativePath, row.Line, FormattableString.Invariant(
                        $"coverage row names '{name}', which is not in the inventory (use '—' in the first column for PowerSharp-only rows)"));
                }
            }
        }

        List<string> missing = [.. inventory.Where(n => !covered.Contains(n))];
        return new CoverageResult(inventory.Count, covered.Count, missing, spec.CoverageRows.Count, powerSharpOnly, diagnostics);
    }
}
