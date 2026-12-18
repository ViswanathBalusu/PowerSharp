// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The color of a number-format section: a palette number from 1 to 56 (spec 16 section 6.13.10). <c>[Black]</c> is 1, <c>[White]</c> 2,
/// <c>[Red]</c> 3, <c>[Green]</c> 4, <c>[Blue]</c> 5, <c>[Yellow]</c> 6, <c>[Magenta]</c> 7 and <c>[Cyan]</c> 8; <c>[ColorN]</c> is N.
/// </summary>
/// <param name="Number">The palette number, 1 to 56.</param>
public readonly record struct NumberFormatColor(int Number)
{
    /// <summary>The highest palette number, that of <c>[Color56]</c>.</summary>
    internal const int MaxNumber = 56;

    // The first indexed color a palette number selects is number + 7 (ECMA-376-1:2016 section 18.8.27, element indexedColors).
    private const int IndexedOffset = 7;

    // The default indexed-color table of ECMA-376-1:2016 section 18.8.27, indexes 0 to 63, as 0xRRGGBB.
    private static readonly int[] s_defaultIndexedColors =
    [
        0x000000, 0xFFFFFF, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFF00, 0xFF00FF, 0x00FFFF,
        0x000000, 0xFFFFFF, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFF00, 0xFF00FF, 0x00FFFF,
        0x800000, 0x008000, 0x000080, 0x808000, 0x800080, 0x008080, 0xC0C0C0, 0x808080,
        0x9999FF, 0x993366, 0xFFFFCC, 0xCCFFFF, 0x660066, 0xFF8080, 0x0066CC, 0xCCCCFF,
        0x000080, 0xFF00FF, 0xFFFF00, 0x00FFFF, 0x800080, 0x800000, 0x008080, 0x0000FF,
        0x00CCFF, 0xCCFFFF, 0xCCFFCC, 0xFFFF99, 0x99CCFF, 0xFF99CC, 0xCC99FF, 0xFFCC99,
        0x3366FF, 0x33CCCC, 0x99CC00, 0xFFCC00, 0xFF9900, 0xFF6600, 0x666699, 0x969696,
        0x003366, 0x339966, 0x003300, 0x333300, 0x993300, 0x993366, 0x333399, 0x333333,
    ];

    /// <summary>Gets the name of the color for the eight named colors (<c>Black</c> to <c>Cyan</c>), or <see langword="null"/> for any other number.</summary>
    public string? Name => Number switch
    {
        1 => "Black",
        2 => "White",
        3 => "Red",
        4 => "Green",
        5 => "Blue",
        6 => "Yellow",
        7 => "Magenta",
        8 => "Cyan",
        _ => null,
    };

    /// <summary>
    /// Gets the RGB value of the color: the entry <see cref="Number"/> + 7 of the indexed-color table. The table is the workbook's
    /// <c>x:colors/x:indexedColors</c> when it is given and long enough, and the default table otherwise.
    /// </summary>
    /// <param name="indexedColors">The workbook's indexed colors, starting at index 0, or <see langword="null"/> for the default table.</param>
    /// <returns>The color.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Number"/> is not from 1 to 56.</exception>
    public Rgb24 GetRgb(IReadOnlyList<Rgb24>? indexedColors = null)
    {
        if (Number < 1 || Number > MaxNumber)
        {
            throw new InvalidOperationException("A number-format color number is from 1 to 56.");
        }

        int index = Number + IndexedOffset;
        if (indexedColors is not null && index < indexedColors.Count)
        {
            return indexedColors[index];
        }

        return DefaultIndexedColor(index);
    }

    /// <summary>Gets an entry of the default indexed-color table of ECMA-376-1:2016 section 18.8.27.</summary>
    /// <param name="index">The index, 0 to 63.</param>
    /// <returns>The color.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not from 0 to 63.</exception>
    internal static Rgb24 DefaultIndexedColor(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, s_defaultIndexedColors.Length);
        int rgb = s_defaultIndexedColors[index];
        return new Rgb24((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }
}
