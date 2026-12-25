// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Spreadsheet;

[TestClass]
public sealed class SpreadsheetLimitTests
{
    private static Worksheet Sheet(ChartWorkbookOptions options)
    {
        return new ChartWorkbook(options).AddWorksheet("S");
    }

    [TestMethod]
    public void AFormulaLongerThanTheLimit()
    {
        Worksheet sheet = Sheet(new ChartWorkbookOptions { MaxFormulaLength = 8 });
        _ = Assert.ThrowsExactly<FormulaSyntaxException>(() => sheet[0, 0].SetFormula("=1+1+1+1+1"));
    }

    [TestMethod]
    [DataRow(64, true)]
    [DataRow(65, false)]
    public void FunctionNesting(int levels, bool accepted)
    {
        Cell cell = Sheet(ChartWorkbookOptions.Default)[0, 0];
        string formula = string.Concat(Enumerable.Repeat("SUM(", levels)) + "1" + new string(')', levels);
        AssertAccepted(accepted, () => cell.SetFormula(formula));
    }

    [TestMethod]
    [DataRow(255, true)]
    [DataRow(256, false)]
    public void Arguments(int count, bool accepted)
    {
        Cell cell = Sheet(ChartWorkbookOptions.Default)[0, 0];
        AssertAccepted(accepted, () => cell.SetFormula("SUM(" + string.Join(',', Enumerable.Repeat("1", count)) + ")"));
    }

    [TestMethod]
    [DataRow(1_048_576, 16_384, true)]
    [DataRow(1_048_577, 1, false)]
    [DataRow(1, 16_385, false)]
    public void TheGrid(int row, int column, bool accepted)
    {
        Worksheet sheet = Sheet(ChartWorkbookOptions.Default);
        AssertAccepted(accepted, () => sheet[row - 1, column - 1].SetValue(1));
    }

    [TestMethod]
    public void RecalculateAndRefreshAndBindStopWhenCancelled()
    {
        Chart chart = DataCharts.Small();
        var cancelled = new CancellationToken(canceled: true);
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => chart.Data.GetWorkbook().Recalculate(ct: cancelled));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => chart.Data.Refresh(cancellationToken: cancelled));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => chart.Data.Bind(ChartDataBinding.FromCsv("k,v\na,1"), cancelled));
    }

    private static void AssertAccepted(bool accepted, Action action)
    {
        Exception? thrown = null;
        try
        {
            action();
        }
        catch (Exception exception) when (exception is FormulaSyntaxException or ArgumentException or ChartWorkbookException)
        {
            thrown = exception;
        }

        Assert.AreEqual(accepted, thrown is null, thrown?.Message);
    }
}
