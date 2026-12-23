// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts;

/// <summary>The places of the bars of one category (T17.10.01, spec 17 section 6.9.1). Distances count from the middle of the category in points.</summary>
internal readonly record struct BarGeometry
{
    private readonly double _start;
    private readonly double _step;

    /// <summary>Initializes the places.</summary>
    /// <param name="slot">The length that belongs to a category.</param>
    /// <param name="series">The number of series; also that of a stacked group, whose bars PowerPoint overlaps by <c>c:overlap</c> as any others.</param>
    /// <param name="gapWidth">The space between two categories in percent of a bar.</param>
    /// <param name="overlap">How far two bars overlap in percent of a bar; negative values leave space.</param>
    internal BarGeometry(double slot, int series, int gapWidth, int overlap)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(series, 1);
        double gap = Math.Clamp(gapWidth, 0, 500) / 100.0;
        double step = 1 - (Math.Clamp(overlap, -100, 100) / 100.0);
        double cluster = 1 + ((series - 1) * step);
        Width = slot / (cluster + gap);
        ClusterWidth = Width * cluster;
        _step = Width * step;
        _start = -ClusterWidth / 2;
    }

    /// <summary>Gets the width of a bar.</summary>
    internal double Width { get; }

    /// <summary>Gets the width of all bars of a category.</summary>
    internal double ClusterWidth { get; }

    /// <summary>Gets where the bar of a series starts.</summary>
    internal double StartOf(int series)
    {
        return _start + (series * _step);
    }
}
