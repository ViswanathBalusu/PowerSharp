// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>The family of a chart type.</summary>
public enum ChartFamily
{
    /// <summary>Columns, also as cylinders, cones and pyramids.</summary>
    Column = 0,

    /// <summary>Horizontal bars.</summary>
    Bar = 1,

    /// <summary>Lines.</summary>
    Line = 2,

    /// <summary>Pies, also with a second plot.</summary>
    Pie = 3,

    /// <summary>Doughnuts.</summary>
    Doughnut = 4,

    /// <summary>Areas.</summary>
    Area = 5,

    /// <summary>X and Y values.</summary>
    Scatter = 6,

    /// <summary>Stock prices.</summary>
    Stock = 7,

    /// <summary>Surfaces and contours.</summary>
    Surface = 8,

    /// <summary>Bubbles.</summary>
    Bubble = 9,

    /// <summary>Radar charts.</summary>
    Radar = 10,

    /// <summary>Series of several types, and configurations without a type.</summary>
    Combination = 11,

    /// <summary>Treemaps.</summary>
    Treemap = 12,

    /// <summary>Sunbursts.</summary>
    Sunburst = 13,

    /// <summary>Histograms.</summary>
    Histogram = 14,

    /// <summary>Pareto charts.</summary>
    Pareto = 15,

    /// <summary>Box-and-whisker charts.</summary>
    BoxWhisker = 16,

    /// <summary>Waterfall charts.</summary>
    Waterfall = 17,

    /// <summary>Funnels.</summary>
    Funnel = 18,

    /// <summary>Maps.</summary>
    RegionMap = 19,
}

/// <summary>What a chart type has and allows (spec 16 section 3.18).</summary>
/// <param name="Type">The type.</param>
/// <param name="Family">The family.</param>
/// <param name="GroupKind">The kind of its group; of the group of prices for a stock chart with volume. It says nothing for <see cref="ChartType.Combination"/> and <see cref="ChartType.Unknown"/>.</param>
/// <param name="Is3D">Whether it is drawn in three dimensions.</param>
/// <param name="IsStacked">Whether the series are on top of each other, also as percentages.</param>
/// <param name="IsPercentStacked">Whether the series are shares of 100 percent.</param>
/// <param name="IsHorizontal">Whether the values run horizontally.</param>
/// <param name="HasAxes">Whether it has axes.</param>
/// <param name="UsesCategories">Whether a series has categories.</param>
/// <param name="UsesXValues">Whether a series has X values.</param>
/// <param name="UsesYValues">Whether a series has Y values.</param>
/// <param name="UsesBubbleSizes">Whether a series has sizes of bubbles.</param>
/// <param name="UsesSizes">Whether a series has sizes of a hierarchy.</param>
/// <param name="SupportsTrendlines">Whether a series can have trendlines.</param>
/// <param name="SupportsErrorBarsX">Whether a series can have horizontal error bars of its X values.</param>
/// <param name="SupportsErrorBarsY">Whether a series can have error bars of its values.</param>
/// <param name="SupportsMarkers">Whether a series can have markers.</param>
/// <param name="SupportsDataTable">Whether the chart can have a data table.</param>
/// <param name="SupportsSecondaryAxis">Whether a series can be on the secondary axes.</param>
/// <param name="SupportsDataLabelPositions">Whether data labels can have a position.</param>
/// <param name="IsExtended">Whether it is a chart of [MS-ODRAWXML].</param>
/// <param name="MinSeries">The smallest number of series.</param>
/// <param name="MaxSeries">The largest number of series that is shown, or <see cref="int.MaxValue"/> when the type sets none. A pie can hold more, but shows the first one.</param>
/// <param name="AllowedLabelPositions">The positions that data labels can have.</param>
public sealed record ChartTypeTraits(
    ChartType Type,
    ChartFamily Family,
    ChartGroupKind GroupKind,
    bool Is3D,
    bool IsStacked,
    bool IsPercentStacked,
    bool IsHorizontal,
    bool HasAxes,
    bool UsesCategories,
    bool UsesXValues,
    bool UsesYValues,
    bool UsesBubbleSizes,
    bool UsesSizes,
    bool SupportsTrendlines,
    bool SupportsErrorBarsX,
    bool SupportsErrorBarsY,
    bool SupportsMarkers,
    bool SupportsDataTable,
    bool SupportsSecondaryAxis,
    bool SupportsDataLabelPositions,
    bool IsExtended,
    int MinSeries,
    int MaxSeries,
    IReadOnlyList<DataLabelPosition> AllowedLabelPositions);
