// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>New charts with a workbook on a blank slide, and texts of what they refer to and hold.</summary>
internal static class DataCharts
{
    /// <summary>A chart of a type with the sample data.</summary>
    public static Chart New(ChartType type = ChartType.ClusteredColumn, IDiagnosticsSink? sink = null)
    {
        return New(type, ChartSampleData.Get(type), sink);
    }

    public static Chart New(ChartType type, NewChartData data, IDiagnosticsSink? sink = null)
    {
        Chart chart = Empty(sink, ChartTypeDeriver.IsExtended(type) ? ChartKind.Extended : ChartKind.Classic);
        ChartPresets.FillNew(chart, type, data);
        return chart;
    }

    public static Chart Empty(IDiagnosticsSink? sink = null, ChartKind kind = ChartKind.Classic)
    {
        var presentation = Presentation.Create(new CreateOptions { EnableHistory = true, Diagnostics = new DiagnosticsOptions { Sink = sink ?? DiagnosticsSinks.Null } });
        var frame = new ChartFrame(ChartFactory.GetGraphicDataUri(kind), new Chart(kind));
        presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes.Add(frame);
        frame.Chart.MarkLoaded();
        return frame.Chart;
    }

    /// <summary>A chart whose names, categories and values are in the chart itself.</summary>
    public static Chart Literal()
    {
        Chart chart = Empty();
        ChartSeries first = ChartData.AttachNew(chart, null, ChartType.ClusteredColumn);
        first.Name.SetLiteral("North");
        first.Values.SetLiterals([ChartValue.FromNumber(1), ChartValue.FromNumber(2)]);
        first.Categories.SetLiterals([ChartValue.FromText("a"), ChartValue.FromText("b")]);
        return chart;
    }

    /// <summary>Two series with two categories: a, b; North 1, 2; South 3, 4.</summary>
    public static Chart Small(ChartType type = ChartType.ClusteredColumn, IDiagnosticsSink? sink = null)
    {
        return New(type, new NewChartData([new("North", [1, 2]), new("South", [3, 4])]) { Levels = [["a", "b"]] }, sink);
    }

    /// <summary>A copy that is on no slide.</summary>
    public static ChartFrame Copy(Chart chart)
    {
        return new ChartFrame("http://schemas.openxmlformats.org/drawingml/2006/chart", new ChartCloner().Clone(chart));
    }

    public static Chart Reload(Chart chart)
    {
        return ChartDeck.FrameOf(Presentation.Load(new MemoryStream(ChartDeck.Save(chart.Presentation!)))).Chart;
    }

    /// <summary>The name, categories and values of each series, as <c>name:categories:values</c>.</summary>
    public static string Refs(Chart chart)
    {
        return string.Join(' ', chart.Series.Select(static series =>
            Strip(series.Name.Formula) + ":" + Strip(series.Categories.Formula) + ":" + Strip(MainOf(series).Formula) + (series.BubbleSizes?.Formula is { } sizes ? ":" + Strip(sizes) : "")));
    }

    /// <summary>The cached names and values of each series.</summary>
    public static string Values(Chart chart)
    {
        return string.Join(" / ", chart.Series.Select(static series => series.Name.PlainText + " " + Text(MainOf(series))));
    }

    /// <summary>The numbers that a series is drawn from: values, the sizes of a hierarchy or the color values of a map.</summary>
    public static ChartValues MainOf(ChartSeries series)
    {
        return series.Sizes ?? series.ColorValues ?? series.Values;
    }

    public static string Labels(Chart chart, int series = 0)
    {
        return Text(chart.Series[series].Categories);
    }

    public static string Text(ChartValues values)
    {
        List<string> texts = [];
        for (int index = 0; index < values.PointCount; index++)
        {
            texts.Add(string.Join('<', Enumerable.Range(0, Math.Max(values.LevelCount, 1)).Select(level => Text(values.GetValue(index, level)))));
        }

        return string.Join(',', texts);
    }

    /// <summary>The cells of a rectangle from A1 on, with <c>_</c> for an empty one.</summary>
    public static string Cells(Chart chart, int rows, int columns)
    {
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        return string.Join(" / ", Enumerable.Range(0, rows).Select(row => string.Join(' ', Enumerable.Range(0, columns).Select(column => sheet[row, column].Value is { IsEmpty: false } value ? value.Kind == CellValueKind.Text ? value.Text : value.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : "_"))));
    }

    private static string Text(ChartValue value)
    {
        return value.Kind == ChartValueKind.Blank ? "_" : value.ToString()!;
    }

    private static string? Strip(string? formula)
    {
        return formula?.Replace("$", "", StringComparison.Ordinal).Replace("Sheet1!", "", StringComparison.Ordinal);
    }
}
