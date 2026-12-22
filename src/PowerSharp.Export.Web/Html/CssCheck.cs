// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Export.Web.Html;

/// <summary>
/// Checks CSS that a caller gives (T30.08.03, FR-WEB-034, spec 30 section 6.5). Text that could load something, end its element or hide either behind an escape is
/// refused as a whole and never repaired.
/// </summary>
internal static class CssCheck
{
    private static readonly string[] s_refused =
        ["@import", "url", "src(", "image(", "image-set", "expression", "behavior", "-moz-binding", "</", "<!--", "-->", "\\", "@namespace"];

    /// <summary>Tells whether CSS may be written as it is.</summary>
    /// <param name="css">A style sheet or the value of a <c>style</c> attribute.</param>
    /// <returns><see langword="true"/> when nothing in it is refused.</returns>
    public static bool IsSafe(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        return !s_refused.Any(part => css.Contains(part, StringComparison.OrdinalIgnoreCase));
    }
}
