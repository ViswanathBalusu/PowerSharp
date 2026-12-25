// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>
/// The 48 patterns that the binary format can hold as a bitmap, by their cells (SR-PPT-051). The cells are those of <see cref="PatternMasks"/>:
/// every bitmap that PowerPoint writes into a .ppt file is the mask of the preset it stands for. The six presets that PowerPoint 2007 added have
/// no bitmap.
/// </summary>
internal static class PatternMaskTable
{
    private static readonly PresetPattern[] s_patterns =
    [
        PresetPattern.Percent5,
        PresetPattern.Percent10,
        PresetPattern.Percent20,
        PresetPattern.Percent25,
        PresetPattern.Percent30,
        PresetPattern.Percent40,
        PresetPattern.Percent50,
        PresetPattern.Percent60,
        PresetPattern.Percent70,
        PresetPattern.Percent75,
        PresetPattern.Percent80,
        PresetPattern.Percent90,
        PresetPattern.DarkHorizontal,
        PresetPattern.DarkVertical,
        PresetPattern.DarkDownwardDiagonal,
        PresetPattern.DarkUpwardDiagonal,
        PresetPattern.SmallCheckerBoard,
        PresetPattern.Trellis,
        PresetPattern.LightHorizontal,
        PresetPattern.LightVertical,
        PresetPattern.LightDownwardDiagonal,
        PresetPattern.LightUpwardDiagonal,
        PresetPattern.SmallGrid,
        PresetPattern.DottedDiamond,
        PresetPattern.WideDownwardDiagonal,
        PresetPattern.WideUpwardDiagonal,
        PresetPattern.DashedUpwardDiagonal,
        PresetPattern.DashedDownwardDiagonal,
        PresetPattern.NarrowVertical,
        PresetPattern.NarrowHorizontal,
        PresetPattern.DashedVertical,
        PresetPattern.DashedHorizontal,
        PresetPattern.LargeConfetti,
        PresetPattern.LargeGrid,
        PresetPattern.HorizontalBrick,
        PresetPattern.LargeCheckerBoard,
        PresetPattern.SmallConfetti,
        PresetPattern.ZigZag,
        PresetPattern.SolidDiamond,
        PresetPattern.DiagonalBrick,
        PresetPattern.OutlinedDiamond,
        PresetPattern.Plaid,
        PresetPattern.Sphere,
        PresetPattern.Weave,
        PresetPattern.DottedGrid,
        PresetPattern.Divot,
        PresetPattern.Shingle,
        PresetPattern.Wave,
    ];

    // Presets of PowerPoint 2007, which PowerPoint has no bitmap for. The writer uses their cells, so they are read again too; the sixth one, Cross, has the cells of LargeGrid.
    private static readonly PresetPattern[] s_added =
        [PresetPattern.Horizontal, PresetPattern.Vertical, PresetPattern.DownwardDiagonal, PresetPattern.UpwardDiagonal, PresetPattern.DiagonalCross];

    private static readonly Dictionary<ulong, PresetPattern> s_byMask = CreateMap();

    /// <summary>The patterns, in the order of the pattern list of PowerPoint.</summary>
    internal static IReadOnlyList<PresetPattern> Patterns => s_patterns;

    /// <summary>Finds the preset of a bitmap.</summary>
    /// <param name="mask">The cells as <see cref="PatternMask.Foreground"/> holds them.</param>
    /// <param name="pattern">The preset.</param>
    /// <returns><see langword="false"/> when no preset has these cells.</returns>
    internal static bool TryGetPattern(ulong mask, out PresetPattern pattern)
    {
        return s_byMask.TryGetValue(mask, out pattern);
    }

    private static Dictionary<ulong, PresetPattern> CreateMap()
    {
        var map = new Dictionary<ulong, PresetPattern>(s_patterns.Length);
        foreach (PresetPattern pattern in s_patterns)
        {
            map.Add(PatternMasks.Get(pattern).Foreground, pattern);
        }

        foreach (PresetPattern pattern in s_added)
        {
            map.Add(PatternMasks.Get(pattern).Foreground, pattern);
        }

        return map;
    }
}
