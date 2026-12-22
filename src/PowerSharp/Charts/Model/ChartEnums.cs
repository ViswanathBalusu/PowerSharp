// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The kind of part that a chart is stored in.</summary>
public enum ChartKind
{
    /// <summary>A chart of ECMA-376 (<c>c:chartSpace</c>).</summary>
    Classic = 0,

    /// <summary>A chart of [MS-ODRAWXML] (<c>cx:chartSpace</c>): treemap, sunburst, histogram, Pareto, box and whisker, waterfall, funnel and map.</summary>
    Extended = 1,
}

/// <summary>How a chart draws a missing value (<c>c:dispBlanksAs</c>).</summary>
public enum BlanksDisplay
{
    /// <summary>A gap.</summary>
    Gap = 0,

    /// <summary>A line that joins the neighbours.</summary>
    Span = 1,

    /// <summary>The value zero.</summary>
    Zero = 2,
}

/// <summary>The role of an axis in the plot area (spec 16 section 6.5).</summary>
public enum AxisRole
{
    /// <summary>The category, date or X axis of the primary axis group.</summary>
    PrimaryCategory = 0,

    /// <summary>The value or Y axis of the primary axis group.</summary>
    PrimaryValue = 1,

    /// <summary>The category, date or X axis of the secondary axis group.</summary>
    SecondaryCategory = 2,

    /// <summary>The value or Y axis of the secondary axis group.</summary>
    SecondaryValue = 3,

    /// <summary>The series (depth) axis of a 3D chart.</summary>
    Series = 4,
}

/// <summary>The pair of axes that a chart group plots on.</summary>
public enum AxisGroup
{
    /// <summary>The pair of the first group with axes.</summary>
    Primary = 0,

    /// <summary>The other pair.</summary>
    Secondary = 1,
}

/// <summary>The direction of the bars (<c>c:barDir</c>).</summary>
public enum BarDirection
{
    /// <summary>Vertical columns.</summary>
    Column = 0,

    /// <summary>Horizontal bars.</summary>
    Bar = 1,
}

/// <summary>How the series of a bar group share a category (<c>c:grouping</c>).</summary>
public enum BarGrouping
{
    /// <summary>Side by side.</summary>
    Clustered = 0,

    /// <summary>On top of each other.</summary>
    Stacked = 1,

    /// <summary>On top of each other, as shares of 100 percent.</summary>
    PercentStacked = 2,

    /// <summary>Behind each other, on a series axis. For 3D groups; a 2D group draws it as <see cref="Clustered"/>.</summary>
    Standard = 3,
}

/// <summary>How the series of a line or area group share a category (<c>c:grouping</c>).</summary>
public enum LineGrouping
{
    /// <summary>Each series from zero.</summary>
    Standard = 0,

    /// <summary>On top of each other.</summary>
    Stacked = 1,

    /// <summary>On top of each other, as shares of 100 percent.</summary>
    PercentStacked = 2,
}

/// <summary>The shape of a 3D bar (<c>c:shape</c>).</summary>
public enum BarShape
{
    /// <summary>A box.</summary>
    Box = 0,

    /// <summary>A cylinder.</summary>
    Cylinder = 1,

    /// <summary>A cone that ends at the value.</summary>
    Cone = 2,

    /// <summary>A cone that would end at the largest value and is cut at its own.</summary>
    ConeToMax = 3,

    /// <summary>A pyramid that ends at the value.</summary>
    Pyramid = 4,

    /// <summary>A pyramid that would end at the largest value and is cut at its own.</summary>
    PyramidToMax = 5,
}

/// <summary>What the second plot of an of-pie chart is (<c>c:ofPieType</c>).</summary>
public enum OfPieType
{
    /// <summary>A second pie.</summary>
    Pie = 0,

    /// <summary>A stacked bar.</summary>
    Bar = 1,
}

/// <summary>What decides which points go to the second plot of an of-pie chart (<c>c:splitType</c>).</summary>
public enum OfPieSplitType
{
    /// <summary>The application decides.</summary>
    Auto = 0,

    /// <summary>The points of <see cref="OfPieChartGroup.CustomSplitPoints"/>.</summary>
    Custom = 1,

    /// <summary>The points below a percentage.</summary>
    Percent = 2,

    /// <summary>The last points, by number.</summary>
    Position = 3,

    /// <summary>The points below a value.</summary>
    Value = 4,
}

/// <summary>The style of a radar group (<c>c:radarStyle</c>).</summary>
public enum RadarStyle
{
    /// <summary>Lines.</summary>
    Standard = 0,

    /// <summary>Lines with markers.</summary>
    Marker = 1,

    /// <summary>Filled areas.</summary>
    Filled = 2,
}

/// <summary>The style of a scatter group (<c>c:scatterStyle</c>). The line, marker and smoothing of each series decide what is drawn.</summary>
public enum ScatterStyle
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Straight lines.</summary>
    Line = 1,

    /// <summary>Straight lines with markers.</summary>
    LineMarker = 2,

    /// <summary>Markers.</summary>
    Marker = 3,

    /// <summary>Smooth lines.</summary>
    Smooth = 4,

    /// <summary>Smooth lines with markers.</summary>
    SmoothMarker = 5,
}

/// <summary>What the size of a bubble stands for (<c>c:sizeRepresents</c>).</summary>
public enum BubbleSizeRepresents
{
    /// <summary>The area.</summary>
    Area = 0,

    /// <summary>The diameter.</summary>
    Width = 1,
}

/// <summary>The layout of an extended chart (<c>cx:series@layoutId</c>, spec 16 section 3.14).</summary>
public enum ExtendedChartLayout
{
    /// <summary>A treemap.</summary>
    Treemap = 0,

    /// <summary>A sunburst.</summary>
    Sunburst = 1,

    /// <summary>A histogram.</summary>
    Histogram = 2,

    /// <summary>A Pareto chart: a histogram with a cumulative line.</summary>
    Pareto = 3,

    /// <summary>A box-and-whisker chart.</summary>
    BoxWhisker = 4,

    /// <summary>A waterfall chart.</summary>
    Waterfall = 5,

    /// <summary>A funnel.</summary>
    Funnel = 6,

    /// <summary>A region map.</summary>
    RegionMap = 7,
}
