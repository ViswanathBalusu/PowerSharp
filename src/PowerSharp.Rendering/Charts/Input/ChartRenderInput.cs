// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The most content of one chart that is drawn (spec 17 section 8.2).</summary>
internal sealed record ChartRenderLimits
{
    internal static ChartRenderLimits Default { get; } = new();

    internal int MaxPlottedPointsPerChart { get; init; } = 1_048_576;

    internal int MaxSeriesPerChart { get; init; } = 4_096;

    internal int MaxLegendEntries { get; init; } = 10_000;

    internal int MaxDataTableColumns { get; init; } = 256;

    internal int MaxLabelTextLength { get; init; } = 2_048;
}

/// <summary>The title of a chart or an axis.</summary>
internal sealed record ChartTitleInput(ChartTextInput Text, bool IsOverlay, ManualLayout? Layout, ChartElementStyle Style);

/// <summary>What stands before the text of a legend entry (spec 17 section 6.4.3).</summary>
internal enum ChartLegendKeyKind
{
    Square = 0,
    Line = 1,
    Circle = 2,
}

/// <summary>An entry of the legend that is drawn.</summary>
/// <param name="Item">The item of the model.</param>
/// <param name="Text">The text.</param>
/// <param name="Key">The kind of the key.</param>
/// <param name="Style">The formatting of the series, point or trendline.</param>
/// <param name="Marker">The symbol on a line key, or <see langword="null"/>.</param>
internal sealed record ChartLegendEntryInput(LegendItem Item, ChartTextInput Text, ChartLegendKeyKind Key, ChartElementStyle Style, PlottedMarker? Marker);

/// <summary>The legend without its deleted entries.</summary>
internal sealed record ChartLegendInput(
    LegendPosition Position,
    bool IsOverlay,
    ManualLayout? Layout,
    ChartElementStyle Style,
    ChartTextStyle Text,
    ImmutableArray<ChartLegendEntryInput> Entries,
    int DeletedEntryCount)
{
    /// <summary>Gets a value indicating whether the entries stand one below the other.</summary>
    internal bool IsVertical => Position is LegendPosition.Left or LegendPosition.Right or LegendPosition.TopRight;
}

/// <summary>A row of the data table.</summary>
internal sealed record ChartDataRowInput(ChartTextInput Name, ImmutableArray<ChartTextInput> Cells, ChartLegendKeyKind Key, ChartElementStyle Style);

/// <summary>The data table below the plot area.</summary>
internal sealed record ChartDataTableInput(
    bool HasHorizontalLines,
    bool HasVerticalLines,
    bool HasOutline,
    bool HasKeys,
    ChartElementStyle Style,
    ChartTextStyle Text,
    ImmutableArray<ChartTextInput> Header,
    ImmutableArray<ChartDataRowInput> Rows);

/// <summary>An axis.</summary>
internal sealed record ChartAxisInput
{
    internal required AxisRole Role { get; init; }

    internal required AxisKind Kind { get; init; }

    internal required AxisPosition Position { get; init; }

    internal required bool IsDeleted { get; init; }

    internal required AxisScaleOptions Options { get; init; }

    /// <summary>Gets where this axis crosses the other one of its pair.</summary>
    internal AxisCrosses Crosses { get; init; }

    internal double? CrossesAt { get; init; }

    internal CrossBetween CrossBetween { get; init; }

    internal TickLabelPosition Labels { get; init; } = TickLabelPosition.NextTo;

    internal required ChartTextStyle Text { get; init; }

    internal required ChartElementStyle Style { get; init; }

    /// <summary>Gets the number format of the labels.</summary>
    internal string FormatCode { get; init; } = "General";

    internal ChartTitleInput? Title { get; init; }

    /// <summary>Gets a value indicating whether the axis runs from left to right.</summary>
    internal bool IsHorizontal => Position is AxisPosition.Bottom or AxisPosition.Top;
}

/// <summary>
/// Everything that is needed to lay out and draw a chart (FR-CHR-002, FR-CHR-003): the values after the blanks are resolved and the effective formatting.
/// It is taken once from the model by <see cref="ChartRenderInputBuilder"/>; no later stage reads the model, and nothing here changes.
/// </summary>
internal sealed record ChartRenderInput
{
    internal required ImmutableArray<PlottedGroup> Groups { get; init; }

    internal required ImmutableArray<ChartAxisInput> Axes { get; init; }

    /// <summary>Gets the labels of the primary categories.</summary>
    internal required ImmutableArray<string> Categories { get; init; }

    /// <summary>Gets the serial numbers of the primary categories, for a date axis; NaN for another value.</summary>
    internal ReadOnlyMemory<double> CategoryNumbers { get; init; }

    internal bool Date1904 { get; init; }

    internal ChartTitleInput? Title { get; init; }

    internal ChartLegendInput? Legend { get; init; }

    internal ChartDataTableInput? DataTable { get; init; }

    internal required ChartElementStyle ChartArea { get; init; }

    internal required ChartElementStyle PlotArea { get; init; }

    internal ManualLayout? PlotLayout { get; init; }

    internal bool HasRoundedCorners { get; init; }

    /// <summary>Gets the number of points without a value.</summary>
    internal int BlankCount { get; init; }

    /// <summary>Gets the number of values that are not finite or too large to draw (PS1710).</summary>
    internal int NonFiniteCount { get; init; }

    /// <summary>Gets a value indicating whether a limit cut the chart (PS1707).</summary>
    internal bool IsLimited { get; init; }

    /// <summary>Gets a value indicating whether a group has a kind that is not known (PS1705).</summary>
    internal bool HasUnknownGroup => Groups.Any(static group => group.Renderer is null);

    /// <summary>Gets a value indicating whether a group has a kind that cannot be drawn.</summary>
    internal bool HasUndrawnGroup => Groups.Any(static group => group.Renderer is not { IsAvailable: true });

    internal ChartAxisInput? FindAxis(AxisRole role)
    {
        return Axes.FirstOrDefault(axis => axis.Role == role);
    }
}
