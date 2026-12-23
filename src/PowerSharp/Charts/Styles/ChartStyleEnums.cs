// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>An element that a chart style part formats (spec 16 table 5.10.1).</summary>
public enum ChartStyleElement
{
    /// <summary>The axis title entry.</summary>
    AxisTitle,
    /// <summary>The category axis entry.</summary>
    CategoryAxis,
    /// <summary>The chart area entry.</summary>
    ChartArea,
    /// <summary>The data label entry.</summary>
    DataLabel,
    /// <summary>The data label callout entry.</summary>
    DataLabelCallout,
    /// <summary>The data point entry.</summary>
    DataPoint,
    /// <summary>The data point 3D entry.</summary>
    DataPoint3D,
    /// <summary>The data point line entry.</summary>
    DataPointLine,
    /// <summary>The data point marker entry.</summary>
    DataPointMarker,
    /// <summary>The data point marker layout entry.</summary>
    DataPointMarkerLayout,
    /// <summary>The data point wireframe entry.</summary>
    DataPointWireframe,
    /// <summary>The data table entry.</summary>
    DataTable,
    /// <summary>The down bar entry.</summary>
    DownBar,
    /// <summary>The drop line entry.</summary>
    DropLine,
    /// <summary>The error bar entry.</summary>
    ErrorBar,
    /// <summary>The floor entry.</summary>
    Floor,
    /// <summary>The gridline major entry.</summary>
    GridlineMajor,
    /// <summary>The gridline minor entry.</summary>
    GridlineMinor,
    /// <summary>The high low line entry.</summary>
    HighLowLine,
    /// <summary>The leader line entry.</summary>
    LeaderLine,
    /// <summary>The legend entry.</summary>
    Legend,
    /// <summary>The plot area entry.</summary>
    PlotArea,
    /// <summary>The plot area 3D entry.</summary>
    PlotArea3D,
    /// <summary>The series axis entry.</summary>
    SeriesAxis,
    /// <summary>The series line entry.</summary>
    SeriesLine,
    /// <summary>The title entry.</summary>
    Title,
    /// <summary>The trendline label entry.</summary>
    TrendlineLabel,
    /// <summary>The trendline entry.</summary>
    Trendline,
    /// <summary>The up bar entry.</summary>
    UpBar,
    /// <summary>The value axis entry.</summary>
    ValueAxis,
    /// <summary>The wall entry.</summary>
    Wall,
}

/// <summary>What a style entry lets explicit formatting override (<c>@mods</c>).</summary>
[Flags]
public enum ChartStyleEntryModifiers
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A shape without fill overrides the style.</summary>
    AllowNoFillOverride = 1,

    /// <summary>A shape without line overrides the style.</summary>
    AllowNoLineOverride = 2,
}

/// <summary>How a color style makes colors (<c>cs:colorStyle@meth</c>).</summary>
public enum ColorStyleMethod
{
    /// <summary>The method <c>cycle</c>.</summary>
    Cycle,
    /// <summary>The method <c>withinLinear</c>.</summary>
    WithinLinear,
    /// <summary>The method <c>acrossLinear</c>.</summary>
    AcrossLinear,
    /// <summary>The method <c>withinLinearReversed</c>.</summary>
    WithinLinearReversed,
    /// <summary>The method <c>acrossLinearReversed</c>.</summary>
    AcrossLinearReversed,

    /// <summary>A method that this version does not know; the file keeps its token.</summary>
    Unknown,
}
