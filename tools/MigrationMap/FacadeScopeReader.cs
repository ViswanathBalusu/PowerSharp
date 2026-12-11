using System.Text.RegularExpressions;

namespace PowerSharp.MigrationMap;

/// <summary>
/// Reads the tier 2 facade scope that the owner records in <c>docs/migration/facade-scope.md</c> (FR-CMP-050, spec 37
/// section 6.1 step 4). The spec defines no file format, so every backticked token that names a catalog type counts
/// as in scope. A missing file means an empty scope.
/// </summary>
internal static partial class FacadeScopeReader
{
    /// <summary>Reads the scope.</summary>
    /// <param name="path">Absolute path of <c>facade-scope.md</c>.</param>
    /// <param name="catalog">Catalog types; tokens that name no catalog type are ignored.</param>
    /// <returns>The in-scope type names, relative to the <c>Aspose.Slides</c> namespace.</returns>
    public static IReadOnlySet<string> Read(string path, IReadOnlyList<CatalogType> catalog)
    {
        HashSet<string> scope = new(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return scope;
        }

        HashSet<string> known = new(catalog.Select(t => t.Name), StringComparer.Ordinal);
        string text = File.ReadAllText(path);
        foreach (Match match in CodeSpan().Matches(text))
        {
            string name = CatalogReader.NormalizeTypeName(match.Groups["code"].Value);
            if (known.Contains(name))
            {
                scope.Add(name);
            }
        }

        return scope;
    }

    [GeneratedRegex("`(?<code>[^`\\r\\n]+)`")]
    private static partial Regex CodeSpan();
}
