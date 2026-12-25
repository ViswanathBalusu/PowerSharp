// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Masters;

/// <summary>
/// Makes the theme of a master that has no round-trip theme (spec 22 FR-PPT-065): eight colors from its scheme, four derived ones, the typefaces of the first
/// level of its title and body styles, and the neutral format scheme of a new <see cref="Theme"/>.
/// </summary>
/// <remarks>
/// The rule for accents 3 to 6 was measured on two schemes that PowerPoint 16.0 converted from files without round-trip records; it gives all eight
/// measured colors exactly. In linear light, accent 3 is the background and accent 5 is accent 1, each moved 40 % towards white; accent 4 is the text
/// color at 70 % and accent 6 is accent 2 at 80 %.
/// </remarks>
internal static class ThemeSynthesis
{
    /// <summary>The name of a theme whose master has none.</summary>
    internal const string DefaultName = "Office Theme";

    /// <summary>Fills a theme.</summary>
    /// <param name="theme">The theme of the master.</param>
    /// <param name="scheme">The color scheme.</param>
    /// <param name="name">The name of the master, or <see langword="null"/>.</param>
    /// <param name="majorTypeface">The typeface of the first level of the title style, or <see langword="null"/> when the file has none.</param>
    /// <param name="minorTypeface">The typeface of the first level of the body style, or <see langword="null"/> when the file has none.</param>
    internal static void Apply(Theme theme, PptColorScheme scheme, string? name, string? majorTypeface, string? minorTypeface)
    {
        string themeName = string.IsNullOrEmpty(name) ? DefaultName : name;
        theme.Name = themeName;
        theme.Colors.Name = themeName;
        theme.Fonts.Name = themeName;
        ApplyColors(theme.Colors, scheme);
        if (!string.IsNullOrEmpty(majorTypeface))
        {
            theme.Fonts.Major.Latin = theme.Fonts.Major.Latin with { Typeface = majorTypeface };
        }

        if (!string.IsNullOrEmpty(minorTypeface))
        {
            theme.Fonts.Minor.Latin = theme.Fonts.Minor.Latin with { Typeface = minorTypeface };
        }
    }

    /// <summary>Makes the override of a page that has other colors than its master.</summary>
    /// <param name="master">The master.</param>
    /// <param name="scheme">The colors of the page.</param>
    /// <returns>The override.</returns>
    internal static ThemeOverride CreateOverride(SlideMaster master, PptColorScheme scheme)
    {
        ArgumentNullException.ThrowIfNull(master);
        ColorScheme colors = master.Theme.Colors.Clone();
        ApplyColors(colors, scheme);
        return new ThemeOverride { Colors = colors };
    }

    /// <summary>Sets the twelve colors of a theme from a scheme.</summary>
    /// <param name="colors">The colors of the theme.</param>
    /// <param name="scheme">The scheme.</param>
    internal static void ApplyColors(ColorScheme colors, PptColorScheme scheme)
    {
        for (int i = 0; i < ColorSchemeMap.Count; i++)
        {
            if (ColorSchemeMap.TryGetSlot(i, out ThemeColorSlot slot))
            {
                colors[slot] = ColorSpec.FromSrgb(scheme[i]);
            }
        }

        colors.Accent3 = ColorSpec.FromSrgb(TowardsWhite(scheme[0]));
        colors.Accent4 = ColorSpec.FromSrgb(TowardsBlack(scheme[1], 0.7));
        colors.Accent5 = ColorSpec.FromSrgb(TowardsWhite(scheme[4]));
        colors.Accent6 = ColorSpec.FromSrgb(TowardsBlack(scheme[5], 0.8));
    }

    private static Rgb24 TowardsWhite(Rgb24 color)
    {
        return Map(color, static linear => 1.0 - (0.6 * (1.0 - linear)));
    }

    private static Rgb24 TowardsBlack(Rgb24 color, double share)
    {
        return Map(color, linear => share * linear);
    }

    private static Rgb24 Map(Rgb24 color, Func<double, double> change)
    {
        return new Rgb24(Channel(color.R), Channel(color.G), Channel(color.B));

        byte Channel(byte value)
        {
            // The transfer functions of IEC 61966-2-1.
            double encoded = value / 255.0;
            double linear = change(encoded <= 0.04045 ? encoded / 12.92 : DeterministicMath.Pow((encoded + 0.055) / 1.055, 2.4));
            double result = linear <= 0.0031308 ? 12.92 * linear : (1.055 * DeterministicMath.Pow(linear, 1.0 / 2.4)) - 0.055;
            return (byte)Math.Clamp(Math.Round(255.0 * result, MidpointRounding.AwayFromZero), 0.0, 255.0);
        }
    }
}
