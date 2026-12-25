// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Where everything of a chart is drawn, and the actual scales of its axes (spec 17 section 3.3). <see cref="ChartLayoutExtensions.GetActualLayout"/> computes it
/// with the code that also draws the chart, so that both have the same numbers. It does not change, also when the chart does later.
/// </summary>
public sealed class ChartLayout
{
    internal ChartLayout()
    {
    }

    /// <summary>Gets the <see cref="Presentation.Version"/> that the layout belongs to; 0 for a chart in no presentation.</summary>
    public long ModelVersion { get; internal init; }

    /// <summary>Gets the box of the chart.</summary>
    public ChartBox ChartArea { get; internal init; }

    /// <summary>Gets the plot area with the labels of the axes.</summary>
    public ChartBox PlotAreaOuter { get; internal init; }

    /// <summary>Gets the plot area between the axes, in which the series are drawn.</summary>
    public ChartBox PlotAreaInner { get; internal init; }

    /// <summary>Gets the title, or <see langword="null"/> when none is drawn.</summary>
    public ChartTextLayout? Title { get; internal init; }

    /// <summary>Gets the legend, or <see langword="null"/> when none is drawn.</summary>
    public LegendLayout? Legend { get; internal init; }

    /// <summary>Gets the box of the data table, or <see langword="null"/>.</summary>
    public ChartBox? DataTable { get; internal init; }

    /// <summary>Gets the axes in the order category, value, secondary category, secondary value, series; empty for a kind without axes.</summary>
    public IReadOnlyList<AxisLayout> Axes { get; internal init; } = [];

    /// <summary>Gets the series in the order of <see cref="PowerSharp.Charts.Chart.Series"/>.</summary>
    public IReadOnlyList<SeriesLayout> Series { get; internal init; } = [];

    /// <summary>Gets a value indicating whether the size of the plot area was found; <see langword="false"/> when the passes ended before (PS1701).</summary>
    public bool Converged { get; internal init; } = true;

    /// <summary>Gets what else there is to know, for example labels that have no room.</summary>
    public IReadOnlyList<ChartLayoutNote> Notes { get; internal init; } = [];

    /// <summary>Gets what the layout decided by itself, in that order; empty unless <see cref="ChartLayoutOptions.IncludeTrace"/> asks for it.</summary>
    public IReadOnlyList<ChartLayoutDecision> Trace { get; internal init; } = [];

    /// <summary>Gets what the layout was made from.</summary>
    internal ChartRun? Run { get; init; }

    /// <summary>Finds the element that is drawn on top at a point. Points and labels are found only when the layout has them.</summary>
    /// <param name="x">The distance from the left edge of the frame.</param>
    /// <param name="y">The distance from its top edge.</param>
    /// <returns>The element, or <see langword="null"/> outside of the chart. A symbol is also found a little beside it.</returns>
    public ChartHit? HitTest(Length x, Length y)
    {
        return ChartHitTester.HitTest(this, x.ToPoints(), y.ToPoints());
    }
}
