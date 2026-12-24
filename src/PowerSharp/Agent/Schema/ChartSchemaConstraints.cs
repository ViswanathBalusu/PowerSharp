// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Charts;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The bounds, descriptions and examples that the schemas of the chart operations have beyond what their types say.</summary>
internal static class ChartSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            Example(typeof(SetChartDataOperation), """{ "op": "setChartData", "target": "slide:256/shape:4/chart", "categories": [ "Q1", "Q2" ], "series": [ { "name": "Sales", "values": [ 12, 15 ] } ] }"""),
            Example(typeof(SetPointValueOperation), """{ "op": "setPointValue", "target": "slide:256/shape:4/chart/series:0/point:1", "value": 18, "expectValue": 15 }"""),
            Example(typeof(AddSeriesOperation), """{ "op": "addSeries", "target": "slide:256/shape:4/chart", "name": "Cost", "values": [ 7, null ] }"""),
            Example(typeof(DeleteSeriesOperation), """{ "op": "deleteSeries", "target": "slide:256/shape:4/chart/series:1", "expectText": "Cost" }"""),
            Example(typeof(MoveSeriesOperation), """{ "op": "moveSeries", "target": "slide:256/shape:4/chart/series:1", "position": 0 }"""),
            Example(typeof(SetChartTypeOperation), """{ "op": "setChartType", "target": "slide:256/shape:4/chart", "type": "clusteredBar" }"""),
            Example(typeof(SetSeriesTypeOperation), """{ "op": "setSeriesType", "target": "slide:256/shape:4/chart/series:1", "type": "line", "axisGroup": "secondary" }"""),
            Example(typeof(SetChartTitleOperation), """{ "op": "setChartTitle", "target": "slide:256/shape:4/chart", "text": "Sales by quarter", "bold": true }"""),
            Example(typeof(SetLegendOperation), """{ "op": "setLegend", "target": "slide:256/shape:4/chart", "visible": true, "position": "bottom" }"""),
            Example(typeof(SetAxisOperation), """{ "op": "setAxis", "target": "slide:256/shape:4/chart/axis:value", "min": 0, "max": "auto", "majorGridlines": true, "numberFormat": { "code": "#,##0" } }"""),
            Example(typeof(SetDataLabelsOperation), """{ "op": "setDataLabels", "target": "slide:256/shape:4/chart/series:0", "show": { "value": true }, "position": "outsideEnd" }"""),
            Example(typeof(SetWorkbookCellsOperation), """{ "op": "setWorkbookCells", "target": "slide:256/shape:4/chart", "anchor": "Sheet1!B2", "values": [ [ 14, { "formula": "B2*2" } ] ] }"""),
            Example(typeof(SwitchRowColumnOperation), """{ "op": "switchRowColumn", "target": "slide:256/shape:4/chart" }"""),
            Example(typeof(LinkExternalWorkbookOperation), """{ "op": "linkExternalWorkbook", "target": "slide:256/shape:4/chart", "uri": "data/sales.xlsx" }"""),
            Example(typeof(EmbedWorkbookOperation), """{ "op": "embedWorkbook", "target": "slide:256/shape:4/chart" }"""),
            Example(typeof(RefreshChartDataOperation), """{ "op": "refreshChartData", "target": "deck" }"""),
            Example(typeof(AddChartOperation), """{ "op": "addChart", "slide": "slide:256", "bounds": { "x": "1in", "y": "1in", "width": "6in", "height": "4in" }, "type": "clusteredColumn", "data": { "categories": ["Q1", "Q2"], "series": [ { "name": "North", "values": [1, 2] } ] } }"""),
            Example(typeof(ApplyChartSummaryOperation), """{ "op": "applyChartSummary", "target": "slide:256/shape:4/chart", "includeTitle": true }"""),
            Example(typeof(SetChartStyleOperation), """{ "op": "setChartStyle", "target": "slide:256/shape:4/chart", "palette": "Accessible1" }"""),
            Example(typeof(SetChartExOptionsOperation), """{ "op": "setChartExOptions", "target": "slide:256/shape:4/chart", "binning": { "binCount": 8 } }"""),
            Example(typeof(SetSeriesFormatOperation), """{ "op": "setSeriesFormat", "target": "slide:256/shape:4/chart/series:0", "fill": "accent2", "line": { "width": "1pt", "color": "tx1" } }"""),
            Example(typeof(SetPointFormatOperation), """{ "op": "setPointFormat", "target": "slide:256/shape:4/chart/series:0/point:1", "fill": "#C00000" }"""),
            Example(typeof(AddTrendlineOperation), """{ "op": "addTrendline", "target": "slide:256/shape:4/chart/series:0", "type": "linear", "displayEquation": true }"""),
            Example(typeof(SetTrendlineOperation), """{ "op": "setTrendline", "target": "slide:256/shape:4/chart/series:0/trendline:0", "forward": 2 }"""),
            Example(typeof(RemoveTrendlineOperation), """{ "op": "removeTrendline", "target": "slide:256/shape:4/chart/series:0/trendline:0" }"""),
            Example(typeof(SetErrorBarsOperation), """{ "op": "setErrorBars", "target": "slide:256/shape:4/chart/series:0", "direction": "y", "valueType": "percentage", "value": 5 }"""),
            Example(typeof(SetChartLinesOperation), """{ "op": "setChartLines", "target": "slide:256/shape:4/chart", "dropLines": true }"""),
            Example(typeof(SetDataTableOperation), """{ "op": "setDataTable", "target": "slide:256/shape:4/chart", "visible": true, "legendKeys": true }"""),
            Example(typeof(SetView3DOperation), """{ "op": "setView3D", "target": "slide:256/shape:4/chart", "rotX": 15, "rotY": 20 }"""),
            Example(typeof(SetChartLayoutOperation), """{ "op": "setChartLayout", "target": "slide:256/shape:4/chart/plotArea", "layout": { "x": 0.1, "y": 0.2, "width": 0.8, "height": 0.6 } }"""),
            Example(typeof(SetChartTextOperation), """{ "op": "setChartText", "target": "slide:256/shape:4/chart", "fontFamily": "Calibri", "fontSize": 14 }"""),
            Example(typeof(SetChartOptionsOperation), """{ "op": "setChartOptions", "target": "slide:256/shape:4/chart", "gapWidth": 60, "overlap": -10 }"""),
            Example(typeof(AddChartShapeOperation), """{ "op": "addChartShape", "target": "slide:256/shape:4/chart", "kind": "textBox", "from": { "x": 0.6, "y": 0.1 }, "to": { "x": 0.9, "y": 0.2 }, "text": "Launch" }"""),
            new(typeof(ChartPointJson), "x", """{ "minimum": 0, "maximum": 1 }"""),
            new(typeof(ChartPointJson), "y", """{ "minimum": 0, "maximum": 1 }"""),
            new(typeof(AddChartShapeOperation), "name", """{ "minLength": 1, "maxLength": 255 }"""),
            new(typeof(AddChartShapeOperation), "altText", """{ "maxLength": 4000 }"""),
            new(typeof(SetChartTitleOperation), "fontSize", """{ "minimum": 1, "maximum": 400 }"""),
            new(typeof(SetLegendOperation), "fontSize", """{ "minimum": 1, "maximum": 400 }"""),
            new(typeof(SetAxisOperation), "fontSize", """{ "minimum": 1, "maximum": 400 }"""),
            new(typeof(SetAxisOperation), "labelRotation", """{ "minimum": -90, "maximum": 90 }"""),
            new(typeof(SetDataLabelsOperation), "fontSize", """{ "minimum": 1, "maximum": 400 }"""),
            new(typeof(SetSeriesFormatOperation), "explosion", """{ "minimum": 0, "maximum": 400 }"""),
            new(typeof(SetPointFormatOperation), "explosion", """{ "minimum": 0, "maximum": 400 }"""),
            new(typeof(ChartMarkerJson), "size", """{ "minimum": 2, "maximum": 72 }"""),
            new(typeof(SetView3DOperation), "rotX", """{ "minimum": -90, "maximum": 90 }"""),
            new(typeof(SetView3DOperation), "rotY", """{ "minimum": 0, "maximum": 360 }"""),
            new(typeof(SetView3DOperation), "perspective", """{ "minimum": 0, "maximum": 240 }"""),
            new(typeof(SetView3DOperation), "depthPercent", """{ "minimum": 20, "maximum": 2000 }"""),
            new(typeof(SetDataTableOperation), "fontSize", """{ "minimum": 1, "maximum": 400 }"""),
            new(typeof(SetChartTextOperation), "fontSize", """{ "minimum": 1, "maximum": 400 }"""),
            new(typeof(SetChartOptionsOperation), "gapWidth", """{ "minimum": 0, "maximum": 500 }"""),
            new(typeof(SetChartOptionsOperation), "overlap", """{ "minimum": -100, "maximum": 100 }"""),
            new(typeof(SetChartOptionsOperation), "gapDepth", """{ "minimum": 0, "maximum": 500 }"""),
            new(typeof(SetChartOptionsOperation), "holeSize", """{ "minimum": 1, "maximum": 90 }"""),
            new(typeof(SetChartOptionsOperation), "firstSliceAngle", """{ "minimum": 0, "maximum": 360 }"""),
            new(typeof(SetChartOptionsOperation), "bubbleScale", """{ "minimum": 0, "maximum": 300 }"""),
            new(typeof(ChartOfPieJson), "secondPieSize", """{ "minimum": 5, "maximum": 200 }"""),
            new(typeof(ChartUpDownBarsJson), "gapWidth", """{ "minimum": 0, "maximum": 500 }"""),
            new(typeof(ChartTrendlineOperation), "order", """{ "minimum": 2, "maximum": 6 }"""),
            new(typeof(ChartTrendlineOperation), "period", """{ "minimum": 2, "maximum": 255 }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(System.Type type, string example)
    {
        return new(type, null, "{ \"examples\": [ " + example + " ] }");
    }
}
