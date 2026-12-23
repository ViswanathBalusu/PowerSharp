// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>References, literals and the removal of data (T16.17.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-066")]
[Requirement("FR-CHM-255")]
[Requirement("FR-CHM-262")]
public sealed class ChartReferenceEditingTests
{
    [TestMethod]
    [DataRow("Sheet1!$C$2:$C$3", "Sheet1!$C$2:$C$3", "3,4")]
    [DataRow("=Sheet1!$B$3", "Sheet1!$B$3", "2")]
    [DataRow("(Sheet1!$C$2:$C$3,Sheet1!$B$2)", "(Sheet1!$C$2:$C$3,Sheet1!$B$2)", "3,4,1")]
    public void SetReference_ReadsTheCells(string formula, string stored, string values)
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Values.SetReference(formula);
        Assert.AreEqual((stored, values), (chart.Series[0].Values.Formula, DataCharts.Text(chart.Series[0].Values)));
    }

    [TestMethod]
    [DataRow("Sheet1!$B$")]
    [DataRow("SUM(Sheet1!$B$2:$B$3)")]
    [DataRow("Nowhere!$B$2")]
    [DataRow("1+")]
    public void SetReference_RefusesOtherTexts(string formula)
    {
        Chart chart = DataCharts.Small();
        FormulaSyntaxException error = Assert.ThrowsExactly<FormulaSyntaxException>(() => chart.Series[0].Values.SetReference(formula));
        Assert.IsGreaterThanOrEqualTo(0, error.Position);
        Assert.AreEqual("B1:A2:A3:B2:B3 C1:A2:A3:C2:C3", DataCharts.Refs(chart));
    }

    [TestMethod]
    public void SetReference_ToADefinedName()
    {
        Chart chart = DataCharts.Small();
        _ = chart.Data.GetWorkbook().AddDefinedName("Sales", "Sheet1!$C$2:$C$3");
        chart.Series[0].Values.SetReference("Sheet1!Sales");
        Assert.AreEqual("3,4", DataCharts.Text(chart.Series[0].Values));
    }

    [TestMethod]
    public void MixedCategories_AreTextsAsTheCellsShowThem()
    {
        Chart chart = DataCharts.Small();
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        sheet[1, 0].SetValue(0.25);
        sheet[1, 0].SetNumberFormat("0%");

        chart.Series[0].Categories.SetReference("Sheet1!$A$2:$A$3");

        Assert.AreEqual((false, "25%,b"), (chart.Series[0].Categories.IsNumeric, DataCharts.Labels(chart)));
    }

    [TestMethod]
    public void SetLiterals_RemovesTheReference_AndLeavesTheCells()
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Values.SetLiterals([ChartValue.FromNumber(7), ChartValue.Blank], "0.0");
        chart.Series[0].Categories.SetLiterals([ChartValue.FromText("x"), ChartValue.FromNumber(2)]);

        Assert.AreEqual((ChartValueSource.NumberLiterals, (string?)null, "0.0", "7,_"), (chart.Series[0].Values.Source, chart.Series[0].Values.Formula, chart.Series[0].Values.FormatCode, DataCharts.Text(chart.Series[0].Values)));
        Assert.AreEqual((ChartValueSource.StringLiterals, "x,2"), (chart.Series[0].Categories.Source, DataCharts.Labels(chart)));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4", DataCharts.Cells(chart, 3, 3));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Series[0].Values.SetLiterals([ChartValue.FromText("x")]));
    }

    [TestMethod]
    public void ClearData_KeepsSeriesNamesAndFormats()
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Format.Fill = new PowerSharp.Formatting.NoFill();

        chart.Data.ClearData();

        Assert.AreEqual("North _,_ / South _,_", DataCharts.Values(chart));
        Assert.AreEqual("Column1 North South / _ _ _ / _ _ _", DataCharts.Cells(chart, 3, 3));
        Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(chart.Series[0].Format.Fill);

        Chart literal = DataCharts.Literal();
        literal.Data.ClearData();
        Assert.AreEqual(("North ", 0), (DataCharts.Values(literal), literal.Series[0].Categories.PointCount));
        Assert.IsFalse(literal.Data.HasWorkbook);
    }
}
