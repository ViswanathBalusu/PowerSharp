// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The built-in table of substitutes for missing families (chapter 12 section 6.6, FR-LYT-065). It is used only when the requested
/// family is missing and the options switch it on. The first rows are metric-compatible: the substitute has the advance widths of the
/// family it stands for, so that PowerPoint's line breaks stay. The others only keep the text readable.
/// </summary>
/// <remarks>
/// Families are compared ignoring case and leading and trailing spaces. The symbol fonts have no family substitute: their characters are
/// remapped (FR-LYT-072, the fallback of T12.02.08), so <see cref="GetSubstitutes"/> gives none for them and
/// <see cref="RemapsCharacters"/> is <see langword="true"/>.
/// </remarks>
internal static class BuiltInSubstitutions
{
    private static readonly FrozenDictionary<string, string[]> s_substitutes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Calibri"] = ["Carlito"],
        ["Calibri Light"] = ["Carlito"],
        ["Cambria"] = ["Caladea"],
        ["Arial"] = ["Liberation Sans", "Arimo", "Helvetica"],
        ["Arial Narrow"] = ["Liberation Sans Narrow"],
        ["Helvetica"] = ["Liberation Sans", "Arimo", "Arial"],
        ["Times New Roman"] = ["Liberation Serif", "Tinos", "Times"],
        ["Times"] = ["Liberation Serif", "Tinos", "Times New Roman"],
        ["Courier New"] = ["Liberation Mono", "Cousine", "Courier"],
        ["Courier"] = ["Liberation Mono", "Cousine", "Courier New"],
        ["Georgia"] = ["Gelasio"],
        ["Segoe UI"] = ["Selawik"],
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> s_remapped = new[] { "Symbol", "Wingdings", "Wingdings 2", "Wingdings 3", "Webdings" }
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the families that stand for a missing family, in the order in which they are tried.</summary>
    /// <param name="family">The requested family.</param>
    /// <returns>The substitutes; empty when the table has no row for the family or the row is a character remapping.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<string> GetSubstitutes(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        return s_substitutes.TryGetValue(family.Trim(), out string[]? substitutes) ? substitutes : [];
    }

    /// <summary>Tells whether a substitute has the advance widths of the family it stands for, so that lines break in the same places.</summary>
    /// <param name="family">The requested family.</param>
    /// <param name="substitute">The family that is used.</param>
    internal static bool IsMetricCompatible(string family, string substitute)
    {
        // Carlito has the widths of Calibri, not those of its light face.
        return !string.Equals(family.Trim(), "Calibri Light", StringComparison.OrdinalIgnoreCase)
            && Contains(GetSubstitutes(family), substitute);

        static bool Contains(IReadOnlyList<string> names, string name)
        {
            foreach (string candidate in names)
            {
                if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Tells whether the table replaces the characters of a family instead of the family (Symbol, Wingdings, Wingdings 2 and 3, Webdings).</summary>
    /// <param name="family">The requested family.</param>
    /// <returns><see langword="true"/> for the five symbol fonts of chapter 12 section 6.6.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    internal static bool RemapsCharacters(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        return s_remapped.Contains(family.Trim());
    }
}
