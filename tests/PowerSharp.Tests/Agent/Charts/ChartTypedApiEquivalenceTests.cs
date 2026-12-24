// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>Each chart operation saves the same file as the typed calls, and dry run, undo and redo hold (spec 16 section 12.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-428")]
public sealed class ChartTypedApiEquivalenceTests
{
    private const string S = "@/series:0";

    private sealed record Case(string Operations, Action<Chart> Typed, ChartType Type = ChartType.ClusteredColumn, Action<Chart>? Prepare = null);

    private static readonly Dictionary<string, Case> s_cases = new(StringComparer.Ordinal)
    {
        ["setPointValue"] = new($$"""{ "op": "setPointValue", "target": "{{S}}/point:1", "value": 9 }""", static chart => chart.Series[0].SetValues([1, 9])),
        ["addSeries"] = new("""{ "op": "addSeries", "target": "@", "name": "East", "values": [ 5, 6 ] }""", static chart => _ = chart.Data.AddSeries("East", [5, 6])),
        ["deleteSeries"] = new($$"""{ "op": "deleteSeries", "target": "{{S}}" }""", static chart => chart.Data.RemoveSeries(chart.Series[0], clearCells: false)),
        ["moveSeries"] = new($$"""{ "op": "moveSeries", "target": "{{S}}", "position": 1 }""", static chart => chart.Data.MoveSeries(chart.Series[0], 1)),
        ["setChartType"] = new("""{ "op": "setChartType", "target": "@", "type": "clusteredBar" }""", static chart => _ = chart.SetType(ChartType.ClusteredBar, new ChartTypeChangeOptions { KeepFormatting = true })),
        ["setSeriesType"] = new($$"""{ "op": "setSeriesType", "target": "{{S}}", "type": "line", "axisGroup": "secondary" }""", static chart => chart.Series[0].SetType(ChartType.Line, AxisGroup.Secondary)),
        ["setChartTitle"] = new("""{ "op": "setChartTitle", "target": "@", "text": "Sales", "overlay": true }""", static chart => chart.SetTitle("Sales").Overlay = true),
        ["setLegend"] = new("""{ "op": "setLegend", "target": "@", "visible": true, "position": "top" }""", static chart => chart.ShowLegend(LegendPosition.Top).Position = LegendPosition.Top),
        ["setAxis"] = new("""{ "op": "setAxis", "target": "@/axis:value", "min": 0, "max": 20, "reversed": true, "majorUnit": 5 }""", static chart =>
        {
            ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
            axis.Scaling = axis.Scaling with { Minimum = 0, Maximum = 20, Orientation = AxisOrientation.MaxMin };
            axis.MajorUnit = 5;
        }),
        ["switchRowColumn"] = new("""{ "op": "switchRowColumn", "target": "@" }""", static chart => chart.Data.SwitchRowColumn()),
        ["linkExternalWorkbook"] = new("""{ "op": "linkExternalWorkbook", "target": "@", "uri": "data.xlsx", "autoUpdate": true }""", static chart => chart.Data.LinkExternalWorkbook(new Uri("data.xlsx", UriKind.Relative), new ExternalWorkbookLinkOptions { AutoUpdate = true })),
        ["embedWorkbook"] = new("""{ "op": "embedWorkbook", "target": "@" }""", static chart => chart.Data.EmbedWorkbook(), Prepare: ChartOps.Link),
        ["refreshChartData"] = new("""{ "op": "refreshChartData", "target": "@" }""", static chart => _ = chart.Data.Refresh(), Prepare: ChartOps.MakeStale),
        ["setSeriesFormat"] = new($$"""{ "op": "setSeriesFormat", "target": "{{S}}", "fill": "accent3" }""", static chart => chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent3))),
        ["setPointFormat"] = new($$"""{ "op": "setPointFormat", "target": "{{S}}/point:1", "fill": "accent4" }""", static chart => chart.Series[0].GetOrCreatePointFormat(1).Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent4))),
        ["addTrendline"] = new($$"""{ "op": "addTrendline", "target": "{{S}}", "type": "linear", "forward": 1 }""", static chart => chart.Series[0].AddTrendline(TrendlineType.Linear).Forward = 1),
        ["setTrendline"] = new($$"""{ "op": "setTrendline", "target": "{{S}}/trendline:0", "displayEquation": true }""", static chart => chart.Series[0].Trendlines[0].DisplayEquation = true, Prepare: static chart => _ = chart.Series[0].AddTrendline(TrendlineType.Linear)),
        ["removeTrendline"] = new($$"""{ "op": "removeTrendline", "target": "{{S}}/trendline:0" }""", static chart => chart.Series[0].RemoveTrendline(chart.Series[0].Trendlines[0]), Prepare: static chart => _ = chart.Series[0].AddTrendline(TrendlineType.Linear)),
        ["setErrorBars"] = new($$"""{ "op": "setErrorBars", "target": "{{S}}", "valueType": "percentage", "value": 5 }""", static chart => _ = chart.Series[0].SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Percentage, 5)),
        ["setChartLines"] = new("""{ "op": "setChartLines", "target": "@", "dropLines": true }""", static chart => _ = ((LineChartGroup)chart.PlotArea.Groups[0]).ShowDropLines(), ChartType.Line),
        ["setDataTable"] = new("""{ "op": "setDataTable", "target": "@", "legendKeys": true }""", static chart => chart.PlotArea.ShowDataTable().ShowLegendKeys = true),
        ["setView3D"] = new("""{ "op": "setView3D", "target": "@", "rotX": 30, "rotY": 40 }""", static chart =>
        {
            chart.View3D.RotationX = 30;
            chart.View3D.RotationY = 40;
        }, ChartType.ClusteredColumn3D),
        ["setChartLayout"] = new("""{ "op": "setChartLayout", "target": "@/plotArea", "layout": { "x": 0.1, "y": 0.2, "width": 0.8, "height": 0.6 } }""", static chart =>
            chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, X: 0.1, Y: 0.2, Width: 0.8, Height: 0.6)),
        ["setChartOptions"] = new("""{ "op": "setChartOptions", "target": "@", "gapWidth": 60, "overlap": -10, "displayBlanksAs": "span" }""", static chart =>
        {
            chart.DisplayBlanksAs = BlanksDisplay.Span;
            var bars = (BarChartGroup)chart.PlotArea.Groups[0];
            bars.GapWidth = 60;
            bars.Overlap = -10;
        }),
        ["addChartShape"] = new("""{ "op": "addChartShape", "target": "@", "kind": "autoShape", "preset": "ellipse", "from": { "x": 0.25, "y": 0.125 }, "to": { "x": 0.5, "y": 0.375 }, "name": "Peak" }""", static chart =>
        {
            var anchor = new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, 0.25, 0.125, 0.5, 0.375, null, null);
            ChartUserShapes drawing = chart.GetOrCreateUserShapes();
            Shape shape = drawing.Shapes.AddAutoShape(PresetShape.Ellipse, anchor.GetBounds(chart.Frame.GetEffectiveFrame().Value.Extent));
            drawing.SetAnchor(shape, anchor);
            shape.Name = "Peak";
        }),
    };

    public static IEnumerable<object[]> Names => s_cases.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Operation_SavesTheSameFileAsTheTypedCalls(string name)
    {
        Case at = s_cases[name];

        ChartOps.Same(at.Operations, at.Typed, at.Type, at.Prepare);
    }

    [TestMethod]
    public void TheSameBatch_SavesTheSameBytesTwice()
    {
        byte[] package = ChartOps.Package();
        string batch = string.Join(", ", s_cases["setAxis"].Operations, s_cases["addSeries"].Operations, s_cases["setSeriesFormat"].Operations);
        using Presentation first = ChartOps.Load(package);
        using Presentation second = ChartOps.Load(package);

        _ = ChartOps.Apply(first, batch);
        _ = ChartOps.Apply(second, batch);

        CollectionAssert.AreEqual(ChartDeck.Save(first), ChartDeck.Save(second));
    }
}
