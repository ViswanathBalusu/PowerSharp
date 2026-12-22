// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>The steps in which a chart is drawn, the lowest first (spec 17 section 6.12, RR-CHR-001).</summary>
internal enum ChartDrawStep
{
    ChartArea = 0,

    /// <summary>The walls and the floor of a 3D chart.</summary>
    Walls = 1,
    PlotArea = 2,
    Gridlines = 3,

    /// <summary>The series, clipped to the inner plot area.</summary>
    Series = 4,

    /// <summary>Drop lines, high-low lines, up and down bars and series lines, clipped to the inner plot area.</summary>
    SeriesLines = 5,

    /// <summary>Error bars and trendlines, clipped to the inner plot area.</summary>
    Analysis = 6,

    /// <summary>Axis lines, tick marks, tick labels and axis titles; also the symbols of points, which the plot area does not clip.</summary>
    Axes = 7,

    /// <summary>Data labels and trendline labels.</summary>
    Labels = 8,

    /// <summary>The data table, the legend and the title.</summary>
    Annotations = 9,
}

/// <summary>The order of a chart (T17.01.03).</summary>
internal static class ChartDrawOrder
{
    // Section 6.12 item 5: areas lie under columns, columns under lines.
    private static readonly ChartGroupKind[] s_kinds =
    [
        ChartGroupKind.Area, ChartGroupKind.Area3D, ChartGroupKind.Surface, ChartGroupKind.Surface3D, ChartGroupKind.Bar, ChartGroupKind.Bar3D, ChartGroupKind.Stock,
        ChartGroupKind.Line, ChartGroupKind.Line3D, ChartGroupKind.Radar, ChartGroupKind.Scatter, ChartGroupKind.Bubble,
        ChartGroupKind.Doughnut, ChartGroupKind.Pie, ChartGroupKind.Pie3D, ChartGroupKind.OfPie, ChartGroupKind.Extended,
    ];

    /// <summary>Gets the steps.</summary>
    internal static ImmutableArray<ChartDrawStep> Steps { get; } =
    [
        ChartDrawStep.ChartArea, ChartDrawStep.Walls, ChartDrawStep.PlotArea, ChartDrawStep.Gridlines, ChartDrawStep.Series,
        ChartDrawStep.SeriesLines, ChartDrawStep.Analysis, ChartDrawStep.Axes, ChartDrawStep.Labels, ChartDrawStep.Annotations,
    ];

    /// <summary>Gets a value indicating whether the inner plot area clips a step (RR-CHR-002).</summary>
    internal static bool IsClippedToPlot(ChartDrawStep step)
    {
        return step is ChartDrawStep.Gridlines or ChartDrawStep.Series or ChartDrawStep.SeriesLines or ChartDrawStep.Analysis;
    }

    /// <summary>Gets the groups in drawing order: those on the primary axes first, then by kind; equal ones stay as they are in the file.</summary>
    internal static IEnumerable<PlottedGroup> Sort(IEnumerable<PlottedGroup> groups)
    {
        return groups.OrderBy(static group => group.IsSecondary).ThenBy(static group => System.Array.IndexOf(s_kinds, group.Kind));
    }
}
