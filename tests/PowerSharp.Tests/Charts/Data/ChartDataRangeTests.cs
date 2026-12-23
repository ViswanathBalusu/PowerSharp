// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>Data ranges and the switch of rows and columns (T16.17.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-256")]
[Requirement("FR-CHM-257")]
public sealed class ChartDataRangeTests
{
    [TestMethod]
    public void SetDataRange_GrowsAndShrinks_AndKeepsFormatsByPosition()
    {
        Chart chart = DataCharts.New();
        chart.Series[0].Format.Fill = new PowerSharp.Formatting.NoFill();

        chart.Data.SetDataRange("Sheet1!$A$1:$B$3");
        Assert.AreEqual("B1:A2:A3:B2:B3", DataCharts.Refs(chart));
        Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(chart.Series[0].Format.Fill);

        chart.Data.SetDataRange("A1:D5");
        Assert.AreEqual("B1:A2:A5:B2:B5 C1:A2:A5:C2:C5 D1:A2:A5:D2:D5", DataCharts.Refs(chart));
        Assert.AreEqual("0 1 2", string.Join(' ', chart.Series.Select(static series => series.Index)));
        Assert.IsNull(chart.Series[1].Format.Fill);
        Assert.AreEqual("Sheet1!$A$1:$D$5", chart.Data.GetDataRange());
    }

    [TestMethod]
    public void SetDataRange_InRows()
    {
        Chart chart = DataCharts.Small();
        chart.Data.SetDataRange("Sheet1!$A$1:$C$3", PlotBy.Rows);
        Assert.AreEqual("A2:B1:C1:B2:C2 A3:B1:C1:B3:C3", DataCharts.Refs(chart));
        Assert.AreEqual("a 1,3 / b 2,4", DataCharts.Values(chart));
        Assert.AreEqual(PlotBy.Rows, chart.Data.PlotBy);
    }

    [TestMethod]
    public void SetDataRange_FindsLevels()
    {
        Chart chart = DataCharts.Small();
        chart.Data.Categories.Set([["a", "b"], ["G", null]]);
        chart.Data.SetDataRange("Sheet1!$A$1:$D$3");
        Assert.AreEqual("C1:A2:B3:C2:C3 D1:A2:B3:D2:D3", DataCharts.Refs(chart));
    }

    [TestMethod]
    public void SetDataRange_RefusesOtherRanges()
    {
        Chart chart = DataCharts.New(ChartType.Bubble);
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Data.SetDataRange("Sheet1!$A$1:$D$4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Data.SetDataRange("Nowhere!$A$1:$C$4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Data.SetDataRange("(Sheet1!$A$1,Sheet1!$B$2)"));
        _ = Assert.ThrowsExactly<InvalidCellReferenceException>(() => chart.Data.SetDataRange("!!"));
        Assert.AreEqual("B1:A2:A4:B2:B4:C2:C4", DataCharts.Refs(chart));
    }

    [TestMethod]
    public void SwitchRowColumn_Twice_RestoresTheReferences()
    {
        Chart chart = DataCharts.New();
        string before = DataCharts.Refs(chart);
        string cells = DataCharts.Cells(chart, 5, 4);
        chart.Series[0].Format.Fill = new PowerSharp.Formatting.NoFill();
        chart.Series[0].Points[1].GetOrCreateFormat().InvertIfNegative = true;

        chart.Data.SwitchRowColumn();

        Assert.AreEqual("Category 1 3.8,2.2,1.7 / Category 2 2.6,4.3,2.4 / Category 3 3.4,1.9,3.2 / Category 4 4.7,3.1,5.1", DataCharts.Values(chart));
        Assert.AreEqual("Series 1,Series 2,Series 3", DataCharts.Labels(chart));
        Assert.AreEqual(cells, DataCharts.Cells(chart, 5, 4));
        Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(chart.Series[0].Format.Fill);
        Assert.IsEmpty(chart.Series[0].PointFormatList.All);

        chart.Data.SwitchRowColumn();
        Assert.AreEqual(before, DataCharts.Refs(chart));
        Assert.HasCount(3, chart.Series);
    }

    [TestMethod]
    public void SwitchRowColumn_NeedsOneRectangle()
    {
        Chart chart = DataCharts.Small();
        chart.Series[1].Values.SetReference("Sheet1!$C$2");
        Assert.Contains("do not form one rectangle", Assert.ThrowsExactly<InvalidOperationException>(() => chart.Data.SwitchRowColumn()).Message);
        Assert.AreEqual("B1:A2:A3:B2:B3 C1:A2:A3:C2", DataCharts.Refs(chart));
    }
}
