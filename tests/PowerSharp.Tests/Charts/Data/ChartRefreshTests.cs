// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Tests.Charts.Data;

[TestClass]
public sealed class ChartRefreshTests
{
    [TestMethod]
    public void RefreshWritesEveryCacheFromTheCellsAsOneVersion()
    {
        Chart chart = DataCharts.Small();
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        workbook.Worksheets[0][1, 1].SetValue(10.0);
        workbook.Worksheets[0][0, 2].SetValue("West");
        Assert.IsTrue(chart.Series[0].Values.IsCacheStale);
        long version = chart.Presentation!.Version;

        ChartRefreshResult result = chart.Data.Refresh();

        Assert.AreEqual("North 10,2 / West 3,4", DataCharts.Values(chart));
        Assert.AreEqual(6, result.ReferenceCount);
        Assert.IsTrue(chart.Series.All(static series => !series.Values.IsCacheStale && !series.Categories.IsCacheStale));
        Assert.AreEqual(version + 1, chart.Presentation!.Version);
    }

    [TestMethod]
    public void RefreshRecalculatesBeforeItWrites()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetFormula("B3*5");

        ChartRefreshResult result = chart.Data.Refresh();

        Assert.IsTrue(result.Recalculated);
        Assert.AreEqual(10, chart.Series[0].Values.GetValue(0, 0).Number);
    }

    [TestMethod]
    public void UndoTakesARefreshBack()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(10.0);
        _ = chart.Data.Refresh();

        chart.Presentation!.History!.Undo();

        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    public void AChartWithLiteralValuesHasNothingToRefresh()
    {
        Chart chart = DataCharts.Literal();

        ChartRefreshResult result = chart.Data.Refresh();

        Assert.AreEqual(0, result.ReferenceCount);
        Assert.AreEqual(ChartDataSourceKind.None, chart.Data.SourceKind);
    }

    [TestMethod]
    public void HiddenCellsTakeNoPointUnlessTheChartPlotsThem()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0].SetRowHidden(1, true);

        _ = chart.Data.Refresh();
        string shown = DataCharts.Values(chart);
        chart.PlotVisibleOnly = false;
        _ = chart.Data.Refresh();

        Assert.AreEqual("North 2 / South 4", shown);
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    public void TextAndErrorsInValuesBecomeZeroAndNotAvailableKeepsItsName()
    {
        Chart chart = DataCharts.Small();
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        sheet[1, 1].SetValue("12");
        sheet[2, 1].SetValue(true);
        sheet[1, 2].SetError("#N/A");
        sheet[2, 2].SetError("#REF!");

        _ = chart.Data.Refresh();

        Assert.AreEqual("0 1", string.Join(' ', chart.Series[0].Values.GetValue(0, 0).Number, chart.Series[0].Values.GetValue(1, 0).Number));
        Assert.AreEqual(0, chart.Series[1].Values.GetValue(1, 0).Number);
        Assert.AreNotEqual(ChartValueKind.Number, chart.Series[1].Values.GetValue(0, 0).Kind);
    }
}
