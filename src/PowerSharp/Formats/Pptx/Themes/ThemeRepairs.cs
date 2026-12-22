// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// What the readers of theme parts take from the default theme (<see cref="BuiltInThemes.Default"/>) when a file lacks it: a whole theme for a master without one
/// (PS0801), the colors of missing slots (PS0802, FR-THM-024) and the Latin typeface of a font collection (PS0805, FR-THM-044).
/// </summary>
/// <remarks>
/// The callers report the repairs, because they know the location; under <see cref="RepairPolicy.Strict"/> the report throws <c>CorruptDocumentException</c>, so they report
/// first. Reading a built-in theme never calls these methods, because the embedded parts are complete.
/// </remarks>
internal static class ThemeRepairs
{
    /// <summary>Gives a new theme for a master whose theme is missing or cannot be read.</summary>
    /// <returns>A copy of the default theme.</returns>
    public static Theme CreateTheme()
    {
        return BuiltInThemes.Default;
    }

    /// <summary>Fills the slots of a color scheme that its part gave no usable color.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="read">For each <see cref="ThemeColorSlot"/>, whether the part gave its color; empty when the part has no color scheme at all.</param>
    public static void FillMissingColors(ColorScheme scheme, ReadOnlySpan<bool> read)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        ColorScheme source = BuiltInThemes.Shared.Colors;
        for (ThemeColorSlot slot = ThemeColorSlot.Dark1; slot <= ThemeColorSlot.FollowedHyperlink; slot++)
        {
            if ((int)slot >= read.Length || !read[(int)slot])
            {
                scheme[slot] = source[slot];
            }
        }
    }

    /// <summary>Gives the Latin typeface that stands in for a missing one.</summary>
    /// <param name="major"><see langword="true"/> for the major (heading) font, <see langword="false"/> for the minor (body) font.</param>
    /// <returns>The Latin font of the default theme.</returns>
    public static ThemeFont GetLatinFont(bool major)
    {
        FontScheme fonts = BuiltInThemes.Shared.Fonts;
        return (major ? fonts.Major : fonts.Minor).Latin;
    }
}
