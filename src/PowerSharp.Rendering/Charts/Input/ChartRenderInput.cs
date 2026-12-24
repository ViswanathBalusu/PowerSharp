// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The title of a chart or an axis.</summary>
internal sealed record ChartTitleInput(ChartTextInput Text, bool IsOverlay, ManualLayout? Layout, ChartElementStyle Style)
{
    /// <summary>Gets the text, which is marked as that of a title.</summary>
    internal ChartTextInput Text { get; init; } = AsTitle(Text);

    /// <summary>Gets the place along the edge, which only extended charts have.</summary>
    internal ChartSideAlignment Alignment { get; init; } = ChartSideAlignment.Center;

    private static ChartTextInput AsTitle(ChartTextInput text)
    {
        text.IsTitle = true;
        return text;
    }
}

/// <summary>What stands before the text of a legend entry (spec 17 section 6.4.3).</summary>
internal enum ChartLegendKeyKind
{
    Square = 0,
    Line = 1,
    Circle = 2,

    /// <summary>The symbol of a series without a line; nothing when it has none either.</summary>
    Marker = 3,

    /// <summary>A bar from the color of the smallest value to that of the largest one.</summary>
    Gradient = 4,
}

/// <summary>An entry of the legend that is drawn.</summary>
/// <param name="Item">The item of the model.</param>
/// <param name="Text">The text.</param>
/// <param name="Key">The kind of the key.</param>
/// <param name="Style">The formatting of the series, point or trendline.</param>
/// <param name="Marker">The symbol of the key, or <see langword="null"/>.</param>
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
    /// <summary>Gets the place along the edge, which only extended charts have.</summary>
    internal ChartSideAlignment Alignment { get; init; } = ChartSideAlignment.Center;

    /// <summary>Gets a value indicating whether the entries stand one below the other.</summary>
    internal bool IsVertical => Position is LegendPosition.Left or LegendPosition.Right or LegendPosition.TopRight;
}

/// <summary>A row of the data table.</summary>
internal sealed record ChartDataRowInput(ChartTextInput Name, ImmutableArray<ChartTextInput> Cells, ChartLegendKeyKind Key, ChartElementStyle Style, PlottedMarker? Marker = null);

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

    /// <summary>Gets the theme with the overrides of the chart, or <see langword="null"/> when it has none and the theme of the page applies.</summary>
    internal EffectiveTheme? Theme { get; init; }

    internal ChartTitleInput? Title { get; init; }

    /// <summary>Gets the label with the display unit, or <see langword="null"/> when it is not shown.</summary>
    internal ChartTitleInput? UnitLabel { get; init; }

    internal TickMark MajorMark { get; init; } = TickMark.None;

    internal TickMark MinorMark { get; init; } = TickMark.None;

    /// <summary>Gets the formatting of the major gridlines, or <see langword="null"/> without them.</summary>
    internal ChartElementStyle? MajorGrid { get; init; }

    /// <summary>Gets the formatting of the minor gridlines, or <see langword="null"/> without them.</summary>
    internal ChartElementStyle? MinorGrid { get; init; }

    /// <summary>Gets every how many categories have a label, or <see langword="null"/> when the space decides.</summary>
    internal int? LabelSkip { get; init; }

    /// <summary>Gets every how many categories have a tick mark and a gridline, or <see langword="null"/> for each.</summary>
    internal int? MarkSkip { get; init; }

    internal LabelAlignment LabelAlignment { get; init; }

    /// <summary>Gets the distance of the category labels in percent of the usual one.</summary>
    internal int LabelOffset { get; init; } = 100;

    /// <summary>Gets a value indicating whether all levels of the categories are in one label.</summary>
    internal bool JoinsLevels { get; init; }

    /// <summary>Gets a value indicating whether the axis runs from left to right.</summary>
    internal bool IsHorizontal => Position is AxisPosition.Bottom or AxisPosition.Top;
}

/// <summary>
/// Everything that is needed to lay out and draw a chart (FR-CHR-002, FR-CHR-003): the values after the blanks are resolved and the effective formatting.
/// It is taken once from the model by <see cref="ChartRenderInputBuilder"/>; no later stage reads the model, and nothing here changes.
/// </summary>
internal sealed record ChartRenderInput
{
    /// <summary>Gets a value indicating whether the chart is of an extended kind.</summary>
    internal bool IsExtended { get; init; }

    internal required ImmutableArray<PlottedGroup> Groups { get; init; }

    internal required ImmutableArray<ChartAxisInput> Axes { get; init; }

    /// <summary>Gets the labels of the primary categories.</summary>
    internal required ImmutableArray<string> Categories { get; init; }

    /// <summary>Gets the numbers of categories without points that trendlines add before the first and after the last one. <see cref="Categories"/> and <see cref="CategoryLevels"/> count them.</summary>
    internal (int Before, int After) ExtraCategories { get; init; }

    /// <summary>Gets the groups of the outer levels of the categories, the level next to <see cref="Categories"/> first; empty for categories with one level.</summary>
    internal ImmutableArray<ImmutableArray<CategoryGroup>> CategoryLevels { get; init; } = [];

    /// <summary>Gets the serial numbers of the primary categories, for a date axis; NaN for another value.</summary>
    internal ReadOnlyMemory<double> CategoryNumbers { get; init; }

    internal bool Date1904 { get; init; }

    /// <summary>Gets the theme with the overrides of the chart, or <see langword="null"/> when it has none and the theme of the page applies.</summary>
    internal EffectiveTheme? Theme { get; init; }

    internal ChartTitleInput? Title { get; init; }

    internal ChartLegendInput? Legend { get; init; }

    internal ChartDataTableInput? DataTable { get; init; }

    internal required ChartElementStyle ChartArea { get; init; }

    internal required ChartElementStyle PlotArea { get; init; }

    /// <summary>Gets the space of a 3D chart, or <see langword="null"/>. A contour chart is one that is seen from above.</summary>
    internal ChartSpaceInput? Space { get; init; }

    internal ManualLayout? PlotLayout { get; init; }

    /// <summary>Gets a value indicating whether an automatic plot area is smaller for the labels around a pie or a ring (spec 17 section 6.9.4).</summary>
    internal bool LeavesRoomForLabels { get; init; }

    internal bool HasRoundedCorners { get; init; }

    /// <summary>Gets the number of points without a value.</summary>
    internal int BlankCount { get; init; }

    /// <summary>Gets the number of values that are not finite or too large to draw (PS1710).</summary>
    internal int NonFiniteCount { get; init; }

    /// <summary>Gets a value indicating whether a limit cut the chart (PS1707).</summary>
    internal bool IsLimited => !LimitHits.IsEmpty;

    /// <summary>Gets the limits that cut the chart.</summary>
    internal ImmutableArray<ChartLimitHit> LimitHits { get; init; } = [];

    /// <summary>Gets the limits of the drawing.</summary>
    internal ChartRenderLimits Limits { get; init; } = ChartRenderLimits.Default;

    /// <summary>Gets a value indicating whether a histogram got wider bins, because it had too many (PS1712).</summary>
    internal bool HasClampedBins { get; init; }

    /// <summary>Gets a value indicating whether a group has a kind that is not known (PS1705).</summary>
    internal bool HasUnknownGroup => Groups.Any(static group => group.Renderer is null);

    /// <summary>Gets a value indicating whether a group has a kind that cannot be drawn.</summary>
    internal bool HasUndrawnGroup => Groups.Any(static group => group.Renderer is not { IsAvailable: true });

    /// <summary>Gets a value indicating whether the chart is drawn, and not a picture or a note in its place.</summary>
    internal bool IsDrawn => !Groups.IsEmpty && !HasUndrawnGroup && !HasMapWithoutOutlines;

    /// <summary>Gets a value indicating whether the chart is a map whose outlines the file does not have, or not in a form that can be read (PS1706).</summary>
    internal bool HasMapWithoutOutlines => Groups.Any(static group => group.Renderer is RegionMapFamilyRenderer && group.Options is not RegionMapOptions);

    internal ChartAxisInput? FindAxis(AxisRole role)
    {
        return Axes.FirstOrDefault(axis => axis.Role == role);
    }
}
