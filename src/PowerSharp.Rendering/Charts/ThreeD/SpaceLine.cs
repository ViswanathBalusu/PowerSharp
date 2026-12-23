// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.Rendering.Charts;

/// <summary>The lines of a 3D chart. PowerPoint draws all of them with three quarters of their width, and none thinner than one pixel of 96 per inch.</summary>
internal static class SpaceLine
{
    private const double WidthShare = 0.75;
    private const double MinWidth = 0.75;

    /// <summary>Gets a format with the width that its line has in space.</summary>
    internal static ChartElementStyle Get(ChartElementStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.Line is { } line
            ? style with { Line = line with { Width = Length.FromPoints(Math.Max(MinWidth, WidthShare * (line.Width?.ToPoints() ?? 0))) } }
            : style;
    }
}
