// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Tests.Charts.Data;

[TestClass]
public sealed class DateSystemSyncTests
{
    [TestMethod]
    public void TheChartFlagAndTheWorkbookFollowEachOtherAndSerialsStay()
    {
        Chart chart = DataCharts.Small();
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        workbook.Worksheets[0][1, 1].SetValue(45000.0);

        chart.Date1904 = true;
        DateSystem afterChart = chart.Data.GetWorkbook().DateSystem;
        chart.Data.GetWorkbook().DateSystem = DateSystem.Excel1900;

        Assert.AreEqual(DateSystem.Excel1904, afterChart);
        Assert.IsFalse(chart.Date1904);
        Assert.AreEqual(45000, chart.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
    }

    [TestMethod]
    public void TheFlagIsKeptAfterASave()
    {
        Chart chart = DataCharts.Small();

        chart.Date1904 = true;
        Chart reloaded = DataCharts.Reload(chart);

        Assert.IsTrue(reloaded.Date1904);
        Assert.AreEqual(DateSystem.Excel1904, reloaded.Data.GetWorkbook().DateSystem);
    }

    [TestMethod]
    public void UndoTakesTheFlagAndTheWorkbookBack()
    {
        Chart chart = DataCharts.Small();
        _ = chart.Data.GetWorkbook();

        chart.Date1904 = true;
        chart.Presentation!.History!.Undo();

        Assert.IsFalse(chart.Date1904);
        Assert.AreEqual(DateSystem.Excel1900, chart.Data.GetWorkbook().DateSystem);
    }
}
