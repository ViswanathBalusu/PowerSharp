// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>
/// A chart type: one of the 81 presets of spec 16 section 6.4, <see cref="Combination"/> and <see cref="Unknown"/> (spec 16 section 3.18). A preset is a
/// convenience name for a combination of group kind, grouping, direction, shape, markers, lines and smoothing.
/// </summary>
/// <remarks>
/// The members are named as the presets of spec 16 section 6.4 name them; the stacking prefix is <c>PercentStacked</c>. The traits of each value
/// follow with the chart-types task (T16.18.01).
/// </remarks>
public enum ChartType
{
    /// <summary>The preset: <c>c:barChart</c>, column direction, clustered.</summary>
    ClusteredColumn = 0,

    /// <summary>The preset: <c>c:barChart</c>, column direction, stacked.</summary>
    StackedColumn = 1,

    /// <summary>The preset: <c>c:barChart</c>, column direction, percent stacked.</summary>
    PercentStackedColumn = 2,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, clustered, box shape.</summary>
    ClusteredColumn3D = 3,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, stacked, box shape.</summary>
    StackedColumn3D = 4,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, percent stacked, box shape.</summary>
    PercentStackedColumn3D = 5,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, standard grouping with a series axis, box shape.</summary>
    Column3D = 6,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, clustered, cylinder shape.</summary>
    ClusteredCylinder = 7,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, stacked, cylinder shape.</summary>
    StackedCylinder = 8,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, percent stacked, cylinder shape.</summary>
    PercentStackedCylinder = 9,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, standard grouping with a series axis, cylinder shape.</summary>
    Cylinder3D = 10,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, clustered, cone shape.</summary>
    ClusteredCone = 11,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, stacked, cone shape.</summary>
    StackedCone = 12,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, percent stacked, cone shape.</summary>
    PercentStackedCone = 13,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, standard grouping with a series axis, cone shape.</summary>
    Cone3D = 14,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, clustered, pyramid shape.</summary>
    ClusteredPyramid = 15,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, stacked, pyramid shape.</summary>
    StackedPyramid = 16,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, percent stacked, pyramid shape.</summary>
    PercentStackedPyramid = 17,

    /// <summary>The preset: <c>c:bar3DChart</c>, column direction, standard grouping with a series axis, pyramid shape.</summary>
    Pyramid3D = 18,

    /// <summary>The preset: <c>c:lineChart</c>, standard grouping, no markers.</summary>
    Line = 19,

    /// <summary>The preset: <c>c:lineChart</c>, stacked, no markers.</summary>
    StackedLine = 20,

    /// <summary>The preset: <c>c:lineChart</c>, percent stacked, no markers.</summary>
    PercentStackedLine = 21,

    /// <summary>The preset: <c>c:lineChart</c>, standard grouping, with markers.</summary>
    LineWithMarkers = 22,

    /// <summary>The preset: <c>c:lineChart</c>, stacked, with markers.</summary>
    StackedLineWithMarkers = 23,

    /// <summary>The preset: <c>c:lineChart</c>, percent stacked, with markers.</summary>
    PercentStackedLineWithMarkers = 24,

    /// <summary>The preset: <c>c:line3DChart</c>, standard grouping with a series axis.</summary>
    Line3D = 25,

    /// <summary>The preset: <c>c:pieChart</c>.</summary>
    Pie = 26,

    /// <summary>The preset: <c>c:pie3DChart</c>.</summary>
    Pie3D = 27,

    /// <summary>The preset: <c>c:ofPieChart</c> with a pie as the second plot.</summary>
    PieOfPie = 28,

    /// <summary>The preset: <c>c:ofPieChart</c> with a bar as the second plot.</summary>
    BarOfPie = 29,

    /// <summary>The preset: <c>c:pieChart</c> whose series are exploded.</summary>
    ExplodedPie = 30,

    /// <summary>The preset: <c>c:pie3DChart</c> whose series are exploded.</summary>
    ExplodedPie3D = 31,

    /// <summary>The preset: <c>c:barChart</c>, bar direction, clustered.</summary>
    ClusteredBar = 32,

    /// <summary>The preset: <c>c:barChart</c>, bar direction, stacked.</summary>
    StackedBar = 33,

    /// <summary>The preset: <c>c:barChart</c>, bar direction, percent stacked.</summary>
    PercentStackedBar = 34,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, clustered, box shape.</summary>
    ClusteredBar3D = 35,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, stacked, box shape.</summary>
    StackedBar3D = 36,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, percent stacked, box shape.</summary>
    PercentStackedBar3D = 37,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, clustered, cylinder shape.</summary>
    ClusteredHorizontalCylinder = 38,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, stacked, cylinder shape.</summary>
    StackedHorizontalCylinder = 39,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, percent stacked, cylinder shape.</summary>
    PercentStackedHorizontalCylinder = 40,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, clustered, cone shape.</summary>
    ClusteredHorizontalCone = 41,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, stacked, cone shape.</summary>
    StackedHorizontalCone = 42,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, percent stacked, cone shape.</summary>
    PercentStackedHorizontalCone = 43,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, clustered, pyramid shape.</summary>
    ClusteredHorizontalPyramid = 44,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, stacked, pyramid shape.</summary>
    StackedHorizontalPyramid = 45,

    /// <summary>The preset: <c>c:bar3DChart</c>, bar direction, percent stacked, pyramid shape.</summary>
    PercentStackedHorizontalPyramid = 46,

    /// <summary>The preset: <c>c:areaChart</c>, standard grouping.</summary>
    Area = 47,

    /// <summary>The preset: <c>c:areaChart</c>, stacked.</summary>
    StackedArea = 48,

    /// <summary>The preset: <c>c:areaChart</c>, percent stacked.</summary>
    PercentStackedArea = 49,

    /// <summary>The preset: <c>c:area3DChart</c>, standard grouping with a series axis.</summary>
    Area3D = 50,

    /// <summary>The preset: <c>c:area3DChart</c>, stacked.</summary>
    StackedArea3D = 51,

    /// <summary>The preset: <c>c:area3DChart</c>, percent stacked.</summary>
    PercentStackedArea3D = 52,

    /// <summary>The preset: <c>c:scatterChart</c> with markers and no lines.</summary>
    ScatterWithMarkers = 53,

    /// <summary>The preset: <c>c:scatterChart</c> with straight lines and markers.</summary>
    ScatterWithStraightLinesAndMarkers = 54,

    /// <summary>The preset: <c>c:scatterChart</c> with straight lines and no markers.</summary>
    ScatterWithStraightLines = 55,

    /// <summary>The preset: <c>c:scatterChart</c> with smooth lines and markers.</summary>
    ScatterWithSmoothLinesAndMarkers = 56,

    /// <summary>The preset: <c>c:scatterChart</c> with smooth lines and no markers.</summary>
    ScatterWithSmoothLines = 57,

    /// <summary>The preset: <c>c:stockChart</c> with three series.</summary>
    HighLowClose = 58,

    /// <summary>The preset: <c>c:stockChart</c> with four series.</summary>
    OpenHighLowClose = 59,

    /// <summary>The preset: a volume bar group with a <c>c:stockChart</c> of three series on the secondary axes.</summary>
    VolumeHighLowClose = 60,

    /// <summary>The preset: a volume bar group with a <c>c:stockChart</c> of four series on the secondary axes.</summary>
    VolumeOpenHighLowClose = 61,

    /// <summary>The preset: <c>c:surface3DChart</c> with a surface.</summary>
    Surface3D = 62,

    /// <summary>The preset: <c>c:surface3DChart</c> with a wireframe.</summary>
    WireframeSurface3D = 63,

    /// <summary>The preset: <c>c:surfaceChart</c> seen from above.</summary>
    Contour = 64,

    /// <summary>The preset: <c>c:surfaceChart</c> seen from above with a wireframe.</summary>
    WireframeContour = 65,

    /// <summary>The preset: <c>c:doughnutChart</c>.</summary>
    Doughnut = 66,

    /// <summary>The preset: <c>c:doughnutChart</c> whose series are exploded.</summary>
    ExplodedDoughnut = 67,

    /// <summary>The preset: <c>c:bubbleChart</c> with flat bubbles.</summary>
    Bubble = 68,

    /// <summary>The preset: <c>c:bubbleChart</c> with 3D bubbles.</summary>
    BubbleWith3D = 69,

    /// <summary>The preset: <c>c:radarChart</c>, lines without markers.</summary>
    Radar = 70,

    /// <summary>The preset: <c>c:radarChart</c>, lines with markers.</summary>
    RadarWithMarkers = 71,

    /// <summary>The preset: <c>c:radarChart</c>, filled.</summary>
    FilledRadar = 72,

    /// <summary>The preset: an extended chart of the treemap layout.</summary>
    Treemap = 73,

    /// <summary>The preset: an extended chart of the sunburst layout.</summary>
    Sunburst = 74,

    /// <summary>The preset: an extended clustered-column chart with binning.</summary>
    Histogram = 75,

    /// <summary>The preset: an extended clustered-column chart with binning and a Pareto line.</summary>
    Pareto = 76,

    /// <summary>The preset: an extended chart of the box-and-whisker layout.</summary>
    BoxAndWhisker = 77,

    /// <summary>The preset: an extended chart of the waterfall layout.</summary>
    Waterfall = 78,

    /// <summary>The preset: an extended chart of the funnel layout.</summary>
    Funnel = 79,

    /// <summary>The preset: an extended chart of the region-map layout.</summary>
    RegionMap = 80,

    /// <summary>A chart whose plotted series are of more than one distinct type.</summary>
    Combination = 81,

    /// <summary>A group configuration that matches no preset, for example a 3D bar group that mixes series shapes.</summary>
    Unknown = 82,
}
