// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Charts;

#pragma warning disable PSR003 // The numbers of the axes and the values of the points, no lengths.

/// <summary>A box of a chart layout. It is relative to the top-left corner of the frame of the chart, which PowerPoint never turns.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct ChartBox(Length X, Length Y, Length Width, Length Height)
{
    /// <summary>Gets the right edge.</summary>
    public Length Right => X + Width;

    /// <summary>Gets the bottom edge.</summary>
    public Length Bottom => Y + Height;
}

/// <summary>A text of a chart as it is drawn.</summary>
/// <param name="Bounds">The box around the text after its rotation, with the space that the box of the text has around it.</param>
/// <param name="Rotation">The clockwise rotation.</param>
/// <param name="Text">The text.</param>
/// <param name="LineCount">The number of lines.</param>
/// <param name="Truncated">Whether a limit cut the text.</param>
public sealed record ChartTextLayout(ChartBox Bounds, Angle Rotation, string Text, int LineCount, bool Truncated);

/// <summary>The direction in which the entries of a legend follow each other.</summary>
public enum LegendFlow
{
    /// <summary>One below the other.</summary>
    Vertical = 0,

    /// <summary>One beside the other.</summary>
    Horizontal = 1,
}

/// <summary>The legend as it is drawn.</summary>
/// <param name="Bounds">The box.</param>
/// <param name="Flow">The direction of the entries.</param>
/// <param name="Columns">The number of columns.</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="Entries">The drawn entries in drawing order.</param>
/// <param name="DeletedEntryCount">The number of entries that the chart deletes.</param>
/// <param name="TruncatedEntryCount">The number of entries for which there is no room.</param>
public sealed record LegendLayout(ChartBox Bounds, LegendFlow Flow, int Columns, int Rows, IReadOnlyList<LegendEntryLayout> Entries, int DeletedEntryCount, int TruncatedEntryCount);

/// <summary>An entry of the legend.</summary>
/// <param name="EntryIndex">The position among all entries, the deleted ones included.</param>
/// <param name="Source">What the entry stands for.</param>
/// <param name="SeriesIndex">The position of the series in <see cref="Chart.Series"/>, or <see langword="null"/>.</param>
/// <param name="PointIndex">The index of the point, or <see langword="null"/>.</param>
/// <param name="TrendlineIndex">The position of the trendline in its series, or <see langword="null"/>.</param>
/// <param name="Bounds">The box of the entry.</param>
/// <param name="KeyBounds">The box of the symbol before the text.</param>
/// <param name="Text">The text.</param>
public sealed record LegendEntryLayout(int EntryIndex, LegendItemSource Source, int? SeriesIndex, int? PointIndex, int? TrendlineIndex, ChartBox Bounds, ChartBox KeyBounds, ChartTextLayout Text);

/// <summary>An axis as it is drawn.</summary>
/// <param name="Role">The role.</param>
/// <param name="Deleted">Whether the axis is not drawn. It still scales its series.</param>
/// <param name="Scale">The scale.</param>
/// <param name="LineBounds">The box around the line of the axis, or <see langword="null"/> when no line is drawn.</param>
/// <param name="BandBounds">The box around the line and the labels, without the title.</param>
/// <param name="TickLabels">The drawn labels.</param>
/// <param name="TickLabelSkip">Every how many categories have a label; 1 for each.</param>
/// <param name="TickMarkSkip">Every how many categories have a tick mark; 1 for each.</param>
/// <param name="TickLabelRotation">The clockwise rotation of the labels.</param>
/// <param name="TickLabelLines">The most lines of a label; 0 without labels.</param>
/// <param name="HiddenTickLabelCount">The number of categories whose label is left out.</param>
/// <param name="Title">The title, or <see langword="null"/>.</param>
/// <param name="DisplayUnitsLabel">The label with the display unit, or <see langword="null"/>.</param>
public sealed record AxisLayout(
    AxisRole Role,
    bool Deleted,
    AxisScale Scale,
    ChartBox? LineBounds,
    ChartBox BandBounds,
    IReadOnlyList<TickLabelLayout> TickLabels,
    int TickLabelSkip,
    int TickMarkSkip,
    Angle TickLabelRotation,
    int TickLabelLines,
    int HiddenTickLabelCount,
    ChartTextLayout? Title,
    ChartTextLayout? DisplayUnitsLabel);

/// <summary>The actual scale of an axis. An axis of categories or series counts them from 1.</summary>
/// <param name="Minimum">The smallest value; the serial number of the first date of a date axis.</param>
/// <param name="Maximum">The largest value.</param>
/// <param name="MajorUnit">The distance of the major ticks; on a logarithmic axis the factor between them.</param>
/// <param name="MinorUnit">The distance of the minor ticks.</param>
/// <param name="LogBase">The base of a logarithmic axis, or <see langword="null"/>.</param>
/// <param name="Reversed">Whether the axis runs from its maximum to its minimum.</param>
/// <param name="CrossingValue">The value at which the other axis of the pair crosses.</param>
/// <param name="BaseTimeUnit">The base unit of a date axis, or <see langword="null"/>.</param>
/// <param name="MajorTimeUnit">The unit of <paramref name="MajorUnit"/> on a date axis, or <see langword="null"/>.</param>
/// <param name="MinorTimeUnit">The unit of <paramref name="MinorUnit"/> on a date axis, or <see langword="null"/>.</param>
/// <param name="DisplayUnitDivisor">What the values are divided by in the labels.</param>
/// <param name="MinimumIsAuto">Whether the minimum was chosen for the data.</param>
/// <param name="MaximumIsAuto">Whether the maximum was chosen for the data.</param>
/// <param name="MajorUnitIsAuto">Whether the major unit was chosen for the data and the space.</param>
/// <param name="MinorUnitIsAuto">Whether the minor unit was chosen for the data and the space.</param>
public sealed record AxisScale(
    double Minimum,
    double Maximum,
    double MajorUnit,
    double MinorUnit,
    double? LogBase,
    bool Reversed,
    double CrossingValue,
    TimeUnit? BaseTimeUnit,
    TimeUnit? MajorTimeUnit,
    TimeUnit? MinorTimeUnit,
    double DisplayUnitDivisor,
    bool MinimumIsAuto,
    bool MaximumIsAuto,
    bool MajorUnitIsAuto,
    bool MinorUnitIsAuto);

/// <summary>A label of an axis.</summary>
/// <param name="Index">The index of the category, series or tick from 0; negative for a category that a trendline adds before the first one. Of a group of categories, the index of the group.</param>
/// <param name="Level">0 for the labels beside the axis, 1 and more for the groups of categories.</param>
/// <param name="Value">The value of the tick, or the number of the category or series from 1.</param>
/// <param name="Text">The text.</param>
/// <param name="Bounds">The box around the text after its rotation.</param>
/// <param name="Rotation">The clockwise rotation.</param>
public sealed record TickLabelLayout(int Index, int Level, double Value, string Text, ChartBox Bounds, Angle Rotation);

/// <summary>A series as it is drawn.</summary>
/// <param name="SeriesIndex">The position in <see cref="Chart.Series"/>, which the ref step <c>series:N</c> has.</param>
/// <param name="GroupKind">The kind of its group.</param>
/// <param name="OnSecondaryAxis">Whether it is drawn on the secondary axes.</param>
/// <param name="Points">The points; empty when they were not asked for.</param>
/// <param name="Trendlines">The trendlines.</param>
/// <param name="XErrorBars">The error bars along the X axis, or <see langword="null"/>.</param>
/// <param name="YErrorBars">The error bars along the value axis, or <see langword="null"/>.</param>
public sealed record SeriesLayout(
    int SeriesIndex,
    ChartGroupKind GroupKind,
    bool OnSecondaryAxis,
    IReadOnlyList<DataPointLayout> Points,
    IReadOnlyList<TrendlineLayout> Trendlines,
    ErrorBarLayout? XErrorBars,
    ErrorBarLayout? YErrorBars)
{
    /// <summary>Gets the place of the series in the drawing order.</summary>
    internal int DrawOrder { get; init; }

    /// <summary>Gets a value indicating whether a line joins the points.</summary>
    internal bool HasLine { get; init; }
}

/// <summary>What a point is drawn as.</summary>
public enum PointGeometryKind
{
    /// <summary>A bar or column, also a solid one.</summary>
    Bar = 0,

    /// <summary>A slice of a pie.</summary>
    Slice = 1,

    /// <summary>A part of a ring.</summary>
    RingSegment = 2,

    /// <summary>A symbol. Without one, the box is the point itself and has no size.</summary>
    Marker = 3,

    /// <summary>A bubble.</summary>
    Bubble = 4,

    /// <summary>A corner of an area. The box is the line from the area below it, or from the axis, up to the point.</summary>
    AreaVertex = 5,

    /// <summary>A box with whiskers.</summary>
    Box = 6,

    /// <summary>A tile of a treemap.</summary>
    Tile = 7,

    /// <summary>A region of a map.</summary>
    Region = 8,

    /// <summary>A bar of a funnel.</summary>
    Funnel = 9,

    /// <summary>Nothing of its own, for example a point of a surface.</summary>
    None = 10,
}

/// <summary>A point as it is drawn.</summary>
/// <param name="PointIndex">The index of the point. The slice of a pie that stands for a second plot has the index after the last point. In a histogram, a Pareto chart and a box plot it is the index of the bin, the sorted column or the category.</param>
/// <param name="Kind">What is drawn.</param>
/// <param name="Bounds">The box around it, cut at the plot area as the drawing is; the default when nothing is drawn.</param>
/// <param name="Label">The label, or <see langword="null"/>.</param>
/// <param name="Clipped">Whether the point is beyond an end of an axis, so that a part of it or all of it is not seen.</param>
/// <param name="NotPlotted">Whether nothing is drawn: the point has no value, or the chart cannot show it.</param>
public sealed record DataPointLayout(int PointIndex, PointGeometryKind Kind, ChartBox Bounds, DataLabelLayout? Label, bool Clipped, bool NotPlotted)
{
    /// <summary>Gets the outline when it is no box, in points of the chart.</summary>
    internal Vector2[]? Outline { get; init; }

    /// <summary>Gets a number that is larger for points that are drawn later than others of all series of the group.</summary>
    internal int DrawOrder { get; init; }
}

/// <summary>The label of a point as it is drawn.</summary>
/// <param name="Text">The text and its box.</param>
/// <param name="EffectivePosition">The position, or <see langword="null"/> for a kind whose labels have only one place.</param>
/// <param name="IsManual">Whether the chart declares a place of its own.</param>
/// <param name="HasLeaderLine">Whether a line leads to the point.</param>
/// <param name="Overlaps">Whether the label covers another one of the group.</param>
public sealed record DataLabelLayout(ChartTextLayout Text, DataLabelPosition? EffectivePosition, bool IsManual, bool HasLeaderLine, bool Overlaps);

/// <summary>A trendline.</summary>
/// <param name="TrendlineIndex">The position in the trendlines of the series.</param>
/// <param name="Fit">The numbers of the line, or <see langword="null"/> when the data does not allow one.</param>
/// <param name="Label">The label as it is drawn, or <see langword="null"/>.</param>
public sealed record TrendlineLayout(int TrendlineIndex, TrendlineFit? Fit, ChartTextLayout? Label)
{
    /// <summary>Gets the box around the line, or <see langword="null"/> when none is drawn.</summary>
    public ChartBox? Bounds { get; init; }

    /// <summary>Gets the line in points of the chart.</summary>
    internal Path? Line { get; init; }
}

/// <summary>The error bars of a series in one direction.</summary>
/// <param name="Amounts">The amounts towards smaller and larger values of the points that have a bar, in the unit of the axis; 0 for a side without one.</param>
public sealed record ErrorBarLayout(IReadOnlyList<(int PointIndex, double Minus, double Plus)> Amounts)
{
    /// <summary>Gets the box around all bars, or <see langword="null"/> when none is drawn.</summary>
    public ChartBox? Bounds { get; init; }

    /// <summary>Gets the lines in points of the chart.</summary>
    internal Path? Lines { get; init; }
}

/// <summary>What <see cref="ChartLayout.HitTest"/> finds.</summary>
/// <param name="Steps">The steps from the frame to the element, for example <c>chart/series:0/point:2</c>, which <see cref="ElementRef.Append"/> adds to the ref of the frame.</param>
/// <param name="Bounds">The box of the element.</param>
public sealed record ChartHit(IReadOnlyList<RefStep> Steps, ChartBox Bounds);

/// <summary>What a layout has to tell besides boxes.</summary>
public enum ChartLayoutNoteKind
{
    /// <summary>The size of the plot area still changed in the last pass (PS1701).</summary>
    NotConverged = 0,

    /// <summary>Values that are not positive are not on a logarithmic axis (PS1702).</summary>
    ValuesOffLogarithmicAxis = 1,

    /// <summary>A trendline cannot be computed from the data (PS1703).</summary>
    TrendlineNotComputed = 2,

    /// <summary>Something that the file says about places was changed (PS1704).</summary>
    InputNormalized = 3,

    /// <summary>A kind of chart is not known or cannot be drawn (PS1705).</summary>
    KindNotDrawn = 4,

    /// <summary>A limit cut the chart (PS1707).</summary>
    LimitReached = 5,

    /// <summary>Values that are not finite or too large are not drawn (PS1710).</summary>
    ValuesSkipped = 6,

    /// <summary>The view of a 3D chart was brought into the range of its format (PS1711).</summary>
    ViewClamped = 7,

    /// <summary>Labels of an axis are left out.</summary>
    TickLabelsHidden = 8,

    /// <summary>Entries of the legend have no room.</summary>
    LegendTruncated = 9,

    /// <summary>Data labels cover each other.</summary>
    DataLabelsOverlap = 10,

    /// <summary>A region map is not drawn, because the borders of its regions are not known (PS1706).</summary>
    MapNotDrawn = 11,

    /// <summary>A histogram has wider bins than it declares, because it would have too many (PS1712).</summary>
    BinsClamped = 12,

    /// <summary>The chart has no alternative text, and tagged output has that of its summary.</summary>
    AltTextGenerated = 13,
}

/// <summary>A fact about a layout that is no error.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Count">How often it happened.</param>
/// <param name="Code">The code of the diagnostic that a drawing reports for it, for example <c>PS1702</c>, or <see langword="null"/>.</param>
/// <param name="Message">A sentence about it in English.</param>
public sealed record ChartLayoutNote(ChartLayoutNoteKind Kind, int Count, string? Code, string Message);
