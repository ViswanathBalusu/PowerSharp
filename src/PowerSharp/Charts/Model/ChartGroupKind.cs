// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>
/// The kind of a chart group: the 16 classic group elements and the extended group (spec 16 section 3.4). The kind of a group is fixed by the element
/// that holds it.
/// </summary>
public enum ChartGroupKind
{
    /// <summary>A 2D bar or column group (<c>c:barChart</c>).</summary>
    Bar = 0,

    /// <summary>A 3D bar or column group (<c>c:bar3DChart</c>).</summary>
    Bar3D = 1,

    /// <summary>A 2D line group (<c>c:lineChart</c>).</summary>
    Line = 2,

    /// <summary>A 3D line group (<c>c:line3DChart</c>).</summary>
    Line3D = 3,

    /// <summary>A 2D area group (<c>c:areaChart</c>).</summary>
    Area = 4,

    /// <summary>A 3D area group (<c>c:area3DChart</c>).</summary>
    Area3D = 5,

    /// <summary>A 2D pie group (<c>c:pieChart</c>).</summary>
    Pie = 6,

    /// <summary>A 3D pie group (<c>c:pie3DChart</c>).</summary>
    Pie3D = 7,

    /// <summary>A doughnut group (<c>c:doughnutChart</c>).</summary>
    Doughnut = 8,

    /// <summary>A pie-of-pie or bar-of-pie group (<c>c:ofPieChart</c>).</summary>
    OfPie = 9,

    /// <summary>A radar group (<c>c:radarChart</c>).</summary>
    Radar = 10,

    /// <summary>A scatter group (<c>c:scatterChart</c>).</summary>
    Scatter = 11,

    /// <summary>A stock group (<c>c:stockChart</c>).</summary>
    Stock = 12,

    /// <summary>A 2D (contour) surface group (<c>c:surfaceChart</c>).</summary>
    Surface = 13,

    /// <summary>A 3D surface group (<c>c:surface3DChart</c>).</summary>
    Surface3D = 14,

    /// <summary>A bubble group (<c>c:bubbleChart</c>).</summary>
    Bubble = 15,

    /// <summary>An extended chart group (<c>cx:</c> series of one layout).</summary>
    Extended = 16,
}
