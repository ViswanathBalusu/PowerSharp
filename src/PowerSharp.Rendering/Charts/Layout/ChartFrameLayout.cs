// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a label of an axis stands for.</summary>
/// <param name="Role">The axis.</param>
/// <param name="Index">The index of the category, series, tick or group of categories.</param>
/// <param name="Value">The value of the tick, or the number of the category or series from 1.</param>
/// <param name="Level">0 beside the axis, more for the groups of categories.</param>
/// <param name="Skip">Every how many of them have a label.</param>
/// <param name="Hidden">How many of the axis have none.</param>
internal sealed record ChartTick(AxisRole Role, int Index, double Value, int Level = 0, int Skip = 1, int Hidden = 0);

/// <summary>A text and its box.</summary>
internal sealed record ChartPlacedText(ChartTextBlock Text, ChartRect Bounds, ChartElementStyle Style)
{
    /// <summary>Gets what the text stands for when it is the label of an axis.</summary>
    internal ChartTick? Tick { get; init; }
}

/// <summary>An entry of the legend at its place.</summary>
internal sealed record ChartPlacedLegendEntry(ChartLegendEntryInput Entry, ChartRect Bounds, ChartRect Key, ChartPlacedText Text);

/// <summary>The legend at its place.</summary>
internal sealed record ChartPlacedLegend(ChartRect Bounds, ChartElementStyle Style, ImmutableArray<ChartPlacedLegendEntry> Entries, int TruncatedEntryCount);

/// <summary>The data table at its place. The first row has the categories and starts behind the column of the names.</summary>
/// <param name="Input">The table.</param>
/// <param name="Bounds">The box with the names.</param>
/// <param name="CellsLeft">The left edge of the first category.</param>
/// <param name="Rows">The top of every row, and the bottom of the last one.</param>
/// <param name="Texts">The texts.</param>
/// <param name="Keys">The box of the key of each series; empty without keys.</param>
internal sealed record ChartPlacedDataTable(ChartDataTableInput Input, ChartRect Bounds, double CellsLeft, ImmutableArray<double> Rows, ImmutableArray<ChartPlacedText> Texts, ImmutableArray<ChartRect> Keys);

/// <summary>Where everything of a chart is but the content of the plot area, in points from the corner of the chart (spec 17 section 6.2).</summary>
internal sealed record ChartFrameLayout
{
    internal required ChartRect Area { get; init; }

    /// <summary>Gets the space of a 3D chart with axes, or <see langword="null"/>.</summary>
    internal ChartSpace? Space { get; init; }

    /// <summary>Gets the outline of the chart area, with its rounded corners.</summary>
    internal required Path Outline { get; init; }

    internal ChartPlacedText? Title { get; init; }

    internal ChartPlacedLegend? Legend { get; init; }

    internal ChartPlacedDataTable? DataTable { get; init; }

    internal required ChartRect PlotOuter { get; init; }

    /// <summary>Gets the area between the axes, in which series are drawn.</summary>
    internal required ChartRect PlotInner { get; init; }

    /// <summary>Gets the scaled axes, or <see langword="null"/> for a kind without axes.</summary>
    internal AxisSet? Axes { get; init; }

    /// <summary>Gets the titles of the axes and the labels of their display units.</summary>
    internal ImmutableArray<(AxisRole Role, ChartPlacedText Title)> AxisTitles { get; init; } = [];

    /// <summary>Gets the axes between which the series are, in the order category, value, secondary category, secondary value; also the deleted ones.</summary>
    internal ImmutableArray<ChartPlacedAxis> PlacedAxes { get; init; } = [];

    /// <summary>Gets the labels of a kind whose axes are no straight lines at the edges, for example radar.</summary>
    internal ImmutableArray<ChartPlacedText> AxisLabels { get; init; } = [];

    /// <summary>Gets a value indicating whether the last pass changed nothing (PS1701).</summary>
    internal bool Converged { get; init; } = true;

    internal int Passes { get; init; }

    /// <summary>Gets what was wrong with declared layouts (PS1704).</summary>
    internal IReadOnlyList<string> Normalizations { get; init; } = [];
}
