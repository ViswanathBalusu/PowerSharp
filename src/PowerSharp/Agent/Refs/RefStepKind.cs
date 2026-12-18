// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface;

/// <summary>The kind of a step of an element ref (spec 38 section 4.1, production <c>step</c>).</summary>
/// <remarks>
/// <para>
/// Each kind has one name in the ref text (shown in the summary of each member) and one argument form: none, a file id, a zero-based
/// index, a cell address, a SmartArt or time node key, an axis name or an error-bar direction. The meaning of some steps depends on their
/// parent (spec 38 section 4.2): <see cref="Node"/> under a SmartArt frame is a diagram node and under <see cref="Timing"/> a time node;
/// <see cref="Cell"/> under a table is a table cell and under <see cref="Sheet"/> a worksheet cell. The parser does not interpret that
/// context; the resolver of each area does.
/// </para>
/// <para>The values are stable: new kinds are only ever appended.</para>
/// </remarks>
public enum RefStepKind
{
    /// <summary>A shape by its <c>cNvPr@id</c>: <c>shape:4</c>. The default value.</summary>
    Shape = 0,

    /// <summary>The text body of a shape, cell or node: <c>text</c>.</summary>
    Text = 1,

    /// <summary>A paragraph by its zero-based index: <c>para:1</c>.</summary>
    Paragraph = 2,

    /// <summary>A text run by its zero-based index: <c>run:0</c>.</summary>
    Run = 3,

    /// <summary>A math item of a paragraph by its zero-based index: <c>math:0</c>.</summary>
    Math = 4,

    /// <summary>A table or worksheet cell by zero-based row and column: <c>cell:r0c2</c>.</summary>
    Cell = 5,

    /// <summary>The chart of a graphic frame: <c>chart</c>.</summary>
    Chart = 6,

    /// <summary>A chart series by its zero-based index: <c>series:1</c>.</summary>
    Series = 7,

    /// <summary>A data point of a series by its zero-based index: <c>point:4</c>.</summary>
    Point = 8,

    /// <summary>
    /// A chart axis by name: <c>axis:category</c>, <c>axis:value</c>, <c>axis:secondaryValue</c>, <c>axis:secondaryCategory</c> or
    /// <c>axis:series</c>.
    /// </summary>
    Axis = 9,

    /// <summary>The title of a chart or axis: <c>title</c>.</summary>
    Title = 10,

    /// <summary>The chart legend: <c>legend</c>.</summary>
    Legend = 11,

    /// <summary>A legend entry by its zero-based index: <c>legendEntry:0</c>.</summary>
    LegendEntry = 12,

    /// <summary>The data labels of a series or point: <c>dataLabels</c>.</summary>
    DataLabels = 13,

    /// <summary>A trendline of a series by its zero-based index: <c>trendline:0</c>.</summary>
    Trendline = 14,

    /// <summary>The error bars of a series by direction: <c>errorBars:x</c> or <c>errorBars:y</c>.</summary>
    ErrorBars = 15,

    /// <summary>The plot area of a chart: <c>plotArea</c>.</summary>
    PlotArea = 16,

    /// <summary>The data table of a chart: <c>dataTable</c>.</summary>
    DataTable = 17,

    /// <summary>The floor of a 3-D chart: <c>floor</c>.</summary>
    Floor = 18,

    /// <summary>The back wall of a 3-D chart: <c>backWall</c>.</summary>
    BackWall = 19,

    /// <summary>The side wall of a 3-D chart: <c>sideWall</c>.</summary>
    SideWall = 20,

    /// <summary>The up bars of a chart: <c>upBars</c>.</summary>
    UpBars = 21,

    /// <summary>The down bars of a chart: <c>downBars</c>.</summary>
    DownBars = 22,

    /// <summary>The embedded workbook of a chart: <c>workbook</c>.</summary>
    Workbook = 23,

    /// <summary>A worksheet of a chart workbook by its zero-based index: <c>sheet:0</c>.</summary>
    Sheet = 24,

    /// <summary>
    /// A SmartArt node by its data-model key, or a time node by its <c>p:cTn@id</c> under <see cref="Timing"/>: <c>node:4</c>,
    /// <c>node:{5A2E...}</c>.
    /// </summary>
    Node = 25,

    /// <summary>The transition of a slide, layout or master: <c>transition</c>.</summary>
    Transition = 26,

    /// <summary>The timing tree of a slide: <c>timing</c>.</summary>
    Timing = 27,

    /// <summary>The main animation sequence: <c>main</c>.</summary>
    MainSequence = 28,

    /// <summary>An interactive animation sequence by its zero-based index: <c>interactive:0</c>.</summary>
    InteractiveSequence = 29,

    /// <summary>An animation effect of a sequence by its zero-based index: <c>effect:2</c>.</summary>
    Effect = 30,

    /// <summary>An ActiveX control by its id: <c>control:5</c>.</summary>
    Control = 31,

    /// <summary>A caption track of a media shape by its zero-based index: <c>caption:0</c>.</summary>
    Caption = 32,

    /// <summary>A media bookmark by its zero-based index: <c>bookmark:0</c>.</summary>
    Bookmark = 33,

    /// <summary>An ink trace by its zero-based index: <c>trace:0</c>.</summary>
    Trace = 34,

    /// <summary>A zoom item by its zero-based index: <c>zoomItem:0</c>.</summary>
    ZoomItem = 35,

    /// <summary>A comment by its id: <c>comment:3</c>.</summary>
    Comment = 36,
}
