// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>The cells of the 54 preset patterns, measured from pictures that PowerPoint exported of a deck of the PowerSharp team (spec 10 section 6.8, FR-FMT-041, FR-FMT-043).</summary>
/// <remarks>Maps to ST_PresetPatternVal (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public static class PatternMasks
{
    /// <summary>Gets the cells of a preset.</summary>
    /// <param name="pattern">The preset.</param>
    /// <returns>The cells.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pattern"/> is <see cref="PresetPattern.Unknown"/> or no member of the enumeration.</exception>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public static PatternMask Get(PresetPattern pattern)
    {
        return Find(pattern) ?? throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "The pattern is not one of the 54 presets and has no cells.");
    }

    /// <summary>Gets the cells of a preset, or <see langword="null"/> for one that is unknown or absent.</summary>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    internal static PatternMask? Find(PresetPattern? pattern)
    {
        return pattern switch
        {
            PresetPattern.Percent5 => new(0x80000000_08000000),
            PresetPattern.Percent10 => new(0x80000800_80000800),
            PresetPattern.Percent20 => new(0x88002200_88002200),
            PresetPattern.Percent25 => new(0x88228822_88228822),
            PresetPattern.Percent30 => new(0xAA44AA11_AA44AA11),
            PresetPattern.Percent40 => new(0xAA55AA51_AA55AA15),
            PresetPattern.Percent50 => new(0xAA55AA55_AA55AA55),
            PresetPattern.Percent60 => new(0xEE55BB55_EE55BB55),
            PresetPattern.Percent70 => new(0x77DD77DD_77DD77DD),
            PresetPattern.Percent75 => new(0x77FFDDFF_77FFDDFF),
            PresetPattern.Percent80 => new(0xEFFFFEFF_EFFFFEFF),
            PresetPattern.Percent90 => new(0xFFFFFFF7_FFFFFF7F),
            PresetPattern.Horizontal => new(0xFF000000_00000000),
            PresetPattern.Vertical => new(0x80808080_80808080),
            PresetPattern.LightHorizontal => new(0xFF000000_FF000000),
            PresetPattern.LightVertical => new(0x88888888_88888888),
            PresetPattern.DarkHorizontal => new(0xFFFF0000_FFFF0000),
            PresetPattern.DarkVertical => new(0xCCCCCCCC_CCCCCCCC),
            PresetPattern.NarrowHorizontal => new(0xFF00FF00_FF00FF00),
            PresetPattern.NarrowVertical => new(0x55555555_55555555),
            PresetPattern.DashedHorizontal => new(0xF0000000_0F000000),
            PresetPattern.DashedVertical => new(0x80808080_08080808),
            PresetPattern.Cross => new(0xFF808080_80808080),
            PresetPattern.LightDownwardDiagonal => new(0x88442211_88442211),
            PresetPattern.LightUpwardDiagonal => new(0x11224488_11224488),
            PresetPattern.DarkDownwardDiagonal => new(0xCC663399_CC663399),
            PresetPattern.DarkUpwardDiagonal => new(0x3366CC99_3366CC99),
            PresetPattern.WideDownwardDiagonal => new(0xC1E07038_1C0E0783),
            PresetPattern.WideUpwardDiagonal => new(0x83070E1C_3870E0C1),
            PresetPattern.DashedDownwardDiagonal => new(0x00008844_22110000),
            PresetPattern.DashedUpwardDiagonal => new(0x00001122_44880000),
            PresetPattern.SmallCheckerBoard => new(0x99666699_99666699),
            PresetPattern.LargeCheckerBoard => new(0xF0F0F0F0_0F0F0F0F),
            PresetPattern.SmallGrid => new(0xFF888888_FF888888),
            PresetPattern.LargeGrid => new(0xFF808080_80808080),
            PresetPattern.DottedGrid => new(0xAA008000_80008000),
            PresetPattern.SmallConfetti => new(0x80084002_10012004),
            PresetPattern.LargeConfetti => new(0xB130031B_D8C00C8D),
            PresetPattern.HorizontalBrick => new(0xFF808080_FF080808),
            PresetPattern.DiagonalBrick => new(0x01020408_18244281),
            PresetPattern.SolidDiamond => new(0x10387CFE_7C381000),
            PresetPattern.OutlinedDiamond => new(0x82442810_28448201),
            PresetPattern.DottedDiamond => new(0x80002200_08002200),
            PresetPattern.Plaid => new(0xAA55AA55_F0F0F0F0),
            PresetPattern.Sphere => new(0x77898F8F_7798F8F8),
            PresetPattern.Weave => new(0x88542245_88142251),
            PresetPattern.Divot => new(0x00100810_00800180),
            PresetPattern.Shingle => new(0x03844830_0C020101),
            PresetPattern.Wave => new(0x001825C0_001825C0),
            PresetPattern.Trellis => new(0xFF66FF99_FF66FF99),
            PresetPattern.ZigZag => new(0x81422418_81422418),
            PresetPattern.DownwardDiagonal => new(0x80402010_08040201, 0x41A05028_140A0582),
            PresetPattern.UpwardDiagonal => new(0x01020408_10204080, 0x82050A14_2850A041),
            PresetPattern.DiagonalCross => new(0x81422418_18244281, 0x42A55A24_245AA542),
            _ => null,
        };
    }
}
