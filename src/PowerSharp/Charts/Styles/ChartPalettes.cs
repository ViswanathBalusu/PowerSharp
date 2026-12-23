// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>
/// The color palettes of <see cref="Chart.ApplyStyle"/> (FR-CHM-204, FR-CHM-205). <c>Colorful</c>, <c>Monochrome1</c> to <c>Monochrome6</c> and <c>Grayscale</c> follow spec 16 section 6.2.
/// <c>Accessible1</c> and <c>Accessible2</c> are team-authored: neighboring colors stay apart for the common forms of color-vision deficiency.
/// </summary>
public static class ChartPalettes
{
    private static readonly ImmutableArray<uint> s_accessible1 = [0x0B4F8A, 0x8ECBF0, 0x8C2D04, 0xF4E04D, 0x00806A, 0xF2A900, 0x4B1D6B, 0xE8A6C8];
    private static readonly ImmutableArray<uint> s_accessible2 = [0x1F3A5F, 0x009E73, 0x000000, 0xE69F00, 0x56B4E9, 0xF0E442, 0x7A3B00, 0xCC79A7];

    /// <summary>Gets the names of the palettes.</summary>
    public static IReadOnlyList<string> Names { get; } = ["Colorful", "Monochrome1", "Monochrome2", "Monochrome3", "Monochrome4", "Monochrome5", "Monochrome6", "Grayscale", "Accessible1", "Accessible2"];

    /// <summary>Gets the color of a series or point.</summary>
    /// <param name="palette">The name, or <see langword="null"/> for the palette of the style.</param>
    /// <param name="style">The style.</param>
    /// <param name="index">The color index, from 0.</param>
    /// <param name="count">The number of color indices in use.</param>
    internal static ColorSpec Color(string? palette, ChartStyle style, int index, int count)
    {
        if (palette is null)
        {
            return AutomaticChartFormatting.DataColor(style, index, count);
        }

        int name = IndexOf(palette);
        if (name >= 8)
        {
            ImmutableArray<uint> colors = name == 8 ? s_accessible1 : s_accessible2;
            uint color = colors[index % colors.Length];
            return ColorSpec.FromSrgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);
        }

        // The column of a style is its palette: 2 colorful, 3 to 8 monochrome, 1 grayscale (section 6.2).
        int column = name == 7 ? 1 : name + 2;
        return AutomaticChartFormatting.DataColor(new ChartStyle((((style.Number - 1) / 8) * 8) + column), index, count);
    }

    internal static int IndexOf(string palette)
    {
        for (int index = 0; index < Names.Count; index++)
        {
            if (string.Equals(Names[index], palette, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        throw new ArgumentException("There is no palette named '" + palette + "'. The names are " + string.Join(", ", Names) + ".", nameof(palette));
    }
}
