// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>Which cells hold what (T16.17.02, spec 16 section 6.8).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-250")]
[Requirement("FR-CHM-256")]
public sealed class ChartDataLayoutTests
{
    [TestMethod]
    [DataRow(ChartType.ClusteredColumn, "Sheet1!$A$1:$C$4", PlotBy.Columns, 1, 1, "B1:A2:A4:B2:B4 C1:A2:A4:C2:C4")]
    [DataRow(ChartType.ClusteredColumn, "Sheet1!$A$1:$C$4", PlotBy.Rows, 1, 1, "A2:B1:C1:B2:C2 A3:B1:C1:B3:C3 A4:B1:C1:B4:C4")]
    [DataRow(ChartType.StackedBar, "Sheet1!$A$1:$C$4", PlotBy.Columns, 1, 2, "C1:A2:B4:C2:C4")]
    [DataRow(ChartType.StackedBar, "Sheet1!$A$1:$C$4", PlotBy.Rows, 1, 2, "A3:B1:C2:B3:C3 A4:B1:C2:B4:C4")]
    [DataRow(ChartType.ScatterWithMarkers, "Sheet1!$A$1:$C$4", PlotBy.Columns, 1, 1, "B1:A2:A4:B2:B4 C1:A2:A4:C2:C4")]
    [DataRow(ChartType.ScatterWithMarkers, "Sheet1!$A$1:$C$4", PlotBy.Rows, 1, 1, "A2:B1:C1:B2:C2 A3:B1:C1:B3:C3 A4:B1:C1:B4:C4")]
    [DataRow(ChartType.Bubble, "Sheet1!$A$1:$E$4", PlotBy.Columns, 1, 1, "B1:A2:A4:B2:B4:C2:C4 D1:A2:A4:D2:D4:E2:E4")]
    [DataRow(ChartType.Bubble, "Sheet1!$A$1:$C$5", PlotBy.Rows, 1, 1, "A2:B1:C1:B2:C2:B3:C3 A4:B1:C1:B4:C4:B5:C5")]
    [DataRow(ChartType.OpenHighLowClose, "Sheet1!$A$1:$E$3", PlotBy.Columns, 1, 1, "B1:A2:A3:B2:B3 C1:A2:A3:C2:C3 D1:A2:A3:D2:D3 E1:A2:A3:E2:E3")]
    [DataRow(ChartType.Treemap, "Sheet1!$A$1:$D$4", PlotBy.Columns, 1, 3, "D1:A2:C4:D2:D4")]
    [DataRow(ChartType.Sunburst, "Sheet1!$A$1:$C$4", PlotBy.Rows, 1, 3, "A4:B1:C3:B4:C4")]
    [DataRow(ChartType.Histogram, "Sheet1!$A$1:$B$4", PlotBy.Columns, 1, 0, "A1::A2:A4 B1::B2:B4")]
    [DataRow(ChartType.Pareto, "Sheet1!$A$1:$C$1", PlotBy.Rows, 1, 0, "A1::B1:C1")]
    [DataRow(ChartType.BoxAndWhisker, "Sheet1!$A$1:$C$4", PlotBy.Columns, 1, 1, "B1:A2:A4:B2:B4 C1:A2:A4:C2:C4")]
    [DataRow(ChartType.Waterfall, "Sheet1!$A$1:$B$4", PlotBy.Columns, 1, 1, "B1:A2:A4:B2:B4")]
    [DataRow(ChartType.Funnel, "Sheet1!$A$1:$C$2", PlotBy.Rows, 1, 1, "A2:B1:C1:B2:C2")]
    [DataRow(ChartType.RegionMap, "Sheet1!$A$1:$C$4", PlotBy.Columns, 1, 2, "C1:A2:B4:C2:C4")]
    public void EveryShape_HasItsCells(ChartType type, string range, PlotBy by, int headers, int levels, string expected)
    {
        ChartLayoutShape shape = ChartDataLayout.GetShape(ChartPresets.Find(type)!.CreateGroup());

        Assert.IsTrue(ChartReferenceBuilder.TryBuild(new ChartDataRectangle(DataBlock.Parse(range)!.Value, by, headers, levels), shape, out IReadOnlyList<ChartSeriesReferences>? series));

        Assert.AreEqual(expected, string.Join(' ', series.Select(static item => string.Join(':', new[] { Text(item.Name), Text(item.Categories), Text(item.Main) }.Concat(item.Sizes is null ? [] : [Text(item.Sizes)])))));
    }

    [TestMethod]
    [DataRow("Sheet1!$B$2:$B$5", "Sheet1!$B$2:$B$5")]
    [DataRow("'Q1 data'!A2:A9", "'Q1 data'!$A$2:$A$9")]
    [DataRow("Sheet1!C3", "Sheet1!$C$3")]
    [DataRow("(Sheet1!$A$1,Sheet1!$A$3)", null)]
    [DataRow("Sheet1!$A:$A", null)]
    [DataRow("Sales", null)]
    public void References_AreAbsolute_AndQuotedWhenNeeded(string text, string? expected)
    {
        Assert.AreEqual(expected, DataBlock.Parse(text)?.Format());
    }

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn, "Sheet1!$A$1:$D$5")]
    [DataRow(ChartType.ScatterWithMarkers, "Sheet1!$A$1:$B$5")]
    [DataRow(ChartType.Bubble, "Sheet1!$A$1:$C$4")]
    [DataRow(ChartType.VolumeOpenHighLowClose, "Sheet1!$A$1:$F$6")]
    [DataRow(ChartType.Pie, "Sheet1!$A$1:$B$5")]
    public void DataRange_OfASample(ChartType type, string expected)
    {
        Assert.AreEqual(expected, DataCharts.New(type).Data.GetDataRange());
    }

    [TestMethod]
    [DataRow("Sheet1!$B$2:$B$3", "Sheet1!$C$2:$C$3", "Sheet1!$A$1:$C$3")]
    [DataRow("Sheet1!$C$2:$C$3", "Sheet1!$B$2:$B$3", null)]
    [DataRow("Sheet1!$B$2:$B$3", "Sheet1!$C$2:$C$4", null)]
    [DataRow("Sheet1!$B$2:$B$3", "Sheet1!$D$2:$D$3", null)]
    [DataRow("Sheet1!$B$2:$B$3", "Sheet2!$C$2:$C$3", null)]
    [DataRow("Sheet1!$B$2:$B$3", "Sales", null)]
    public void DataRange_NeedsTheExactLayout(string first, string second, string? expected)
    {
        Chart chart = DataCharts.Small();
        ChartReferences.SetFormula(chart.Series[0].Values, first);
        ChartReferences.SetFormula(chart.Series[1].Values, second);

        Assert.AreEqual(expected, chart.Data.GetDataRange());
    }

    [TestMethod]
    public void DataRange_IsTheSameAfterAMove()
    {
        Chart chart = DataCharts.Small();
        chart.Data.MoveSeries(chart.Series[1], 0);
        Assert.AreEqual("Sheet1!$A$1:$C$3", chart.Data.GetDataRange());
        Assert.IsNull(DataCharts.Literal().Data.GetDataRange());
    }

    private static string? Text(DataBlock? block)
    {
        return block?.Format().Replace("Sheet1!", "", System.StringComparison.Ordinal).Replace("$", "", System.StringComparison.Ordinal);
    }
}
