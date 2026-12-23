// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>Editing of categories (T16.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-082")]
[Requirement("FR-CHM-083")]
[Requirement("FR-CHM-084")]
[Requirement("FR-CHM-085")]
public sealed class ChartCategoriesEditingTests
{
    [TestMethod]
    public void Set_ChangesTheCategoriesOfAllSeries_AndNoValues()
    {
        Chart chart = DataCharts.Small();

        chart.Data.Categories.Set(["x", null, "z"]);

        Assert.AreEqual("B1:A2:A4:B2:B3 C1:A2:A4:C2:C3", DataCharts.Refs(chart));
        Assert.AreEqual(("x,_,z", "x,_,z"), (DataCharts.Labels(chart), DataCharts.Labels(chart, 1)));
        Assert.AreEqual("Column1 North South / x 1 3 / _ 2 4 / z _ _", DataCharts.Cells(chart, 4, 3));

        chart.Data.Categories.Set(["only"]);
        Assert.AreEqual("Column1 North South / only 1 3 / _ 2 4 / _ _ _", DataCharts.Cells(chart, 4, 3));
        Assert.AreEqual("only", DataCharts.Labels(chart, 1));
    }

    [TestMethod]
    public void Set_OfLevels_PutsTheOuterOnesBeforeTheLeaves()
    {
        Chart chart = DataCharts.Small();

        chart.Data.Categories.Set([["a", "b", "c"], ["G", null, "H"], ["T", null, null]]);

        Assert.AreEqual("D1:A2:C4:D2:D3 E1:A2:C4:E2:E3", DataCharts.Refs(chart));
        Assert.AreEqual("Column1 Column2 Column3 North South / T G a 1 3 / _ _ b 2 4 / _ H c _ _", DataCharts.Cells(chart, 4, 5));
        Assert.AreEqual("a<G<T,b<_<_,c<H<_", DataCharts.Labels(chart, 1));
        Assert.AreEqual(3, chart.Data.Categories.LevelCount);

        chart.Data.Categories.SetGroupLabel(1, 1, "I");
        Assert.AreEqual("a<G<T,b<I<_,c<H<_", DataCharts.Labels(chart));

        // The first category of a group leaves its labels to the next one.
        chart.Data.Categories.RemoveAt(0);
        Assert.AreEqual("b<I<T,c<H<_", DataCharts.Labels(chart));

        chart.Data.Categories.Set(["p", "q"]);
        Assert.AreEqual("B1:A2:A3:B2 C1:A2:A3:C2", DataCharts.Refs(chart));
    }

    [TestMethod]
    public void FormatsOfBranches_FollowTheirPoints()
    {
        Chart chart = DataCharts.Small();
        chart.Data.Categories.Set([["a", "b", "c"], ["G", null, "H"]]);
        ChartSeries series = chart.Series[0];
        foreach (int point in new[] { 0, 2 })
        {
            var format = new HierarchyLevelFormat(point, 1);
            format.Format.Fill = Fill.None;
            Assert.IsTrue(series.HierarchyFormats.Add(format));
        }

        // The branch G stays with its second point; the branch H goes with its only one.
        chart.Data.Categories.RemoveAt(0);
        Assert.AreEqual("0 1", string.Join(' ', series.HierarchyFormats.ToList().Select(static format => format.PointIndex)));
        chart.Data.Categories.RemoveAt(1);
        Assert.AreEqual(0, series.HierarchyFormats.ToList().Single().PointIndex);
        chart.Data.Categories.Insert(0, "new");
        Assert.AreEqual(1, series.HierarchyFormats.ToList().Single().PointIndex);
    }

    [TestMethod]
    public void Set_OfLevels_InRows_PutsTheOuterOnesAbove()
    {
        Chart chart = DataCharts.Small();
        chart.Data.SwitchRowColumn();

        chart.Data.Categories.Set([["a", "b"], ["G", null]]);

        Assert.AreEqual("A3:B1:C2:B3:C3 A4:B1:C2:B4:C4", DataCharts.Refs(chart));
        Assert.AreEqual("a<G,b<_", DataCharts.Labels(chart));
    }

    [TestMethod]
    public void SetDates_MakesADateAxis()
    {
        Chart chart = DataCharts.Small();

        chart.Data.Categories.SetDates([new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28)]);

        // 2026-01-31 is day 46053 of the 1900 system.
        Assert.AreEqual("46053,46081", DataCharts.Text(chart.Series[1].Categories));
        Assert.AreEqual("m/d/yyyy", chart.Series[0].Categories.FormatCode);
        Assert.AreEqual("m/d/yyyy", chart.Data.GetWorkbook().Worksheets[0][1, 0].NumberFormatCode);
        Assert.AreEqual(AxisKind.Date, chart.PlotArea.Axes[0].Kind);

        chart.Data.Categories.SetNumbers([1, 2]);
        Assert.AreEqual(AxisKind.Category, chart.PlotArea.Axes[0].Kind);
        Assert.IsTrue(chart.Series[0].Categories.IsNumeric);
    }

    [TestMethod]
    [DataRow("yyyy-mm-dd", "1,2", AxisKind.Date)]
    [DataRow("yyyy-mm-dd", "1,_", AxisKind.Date)]
    [DataRow("0.00", "1,2", AxisKind.Category)]
    public void AutomaticKind_FollowsTheFormats(string format, string values, AxisKind expected)
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Categories.SetLiterals([.. values.Split(',').Select(static text => text == "_" ? ChartValue.Blank : ChartValue.FromNumber(int.Parse(text)))], format);

        chart.PlotArea.Axes[0].SetCategoryKindAutomatically();

        Assert.AreEqual((expected, true), (chart.PlotArea.Axes[0].Kind, chart.PlotArea.Axes[0].AutoCategoryKind));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => chart.PlotArea.Axes[1].SetCategoryKindAutomatically());
    }

    [TestMethod]
    [DataRow(0, "new,a,b", "_,1,2")]
    [DataRow(1, "a,new,b", "1,_,2")]
    [DataRow(2, "a,b,new", "1,2,_")]
    public void Insert_ShiftsEverySeries_AndThePoints(int index, string labels, string values)
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Points[1].GetOrCreateFormat().InvertIfNegative = true;

        chart.Data.Categories.Insert(index, "new");

        Assert.AreEqual("B1:A2:A4:B2:B4 C1:A2:A4:C2:C4", DataCharts.Refs(chart));
        Assert.AreEqual((labels, values), (DataCharts.Labels(chart, 1), DataCharts.Text(chart.Series[0].Values)));
        Assert.AreEqual(index <= 1 ? 2 : 1, Assert.ContainsSingle(chart.Series[0].PointFormatList.All).Index);
        Assert.AreEqual(3, chart.Data.GetWorkbook().Worksheets[0].Tables[0].Range.End.Row);
    }

    [TestMethod]
    public void RemoveAt_ShiftsEverySeries_AndKeepsAnEmptyLastOne()
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Points[0].GetOrCreateFormat().InvertIfNegative = true;

        chart.Data.Categories.RemoveAt(0);

        Assert.AreEqual("North 2 / South 4", DataCharts.Values(chart));
        Assert.AreEqual("B1:A2:B2 C1:A2:C2", DataCharts.Refs(chart));
        Assert.IsEmpty(chart.Series[0].PointFormatList.All);

        chart.Data.Categories.RemoveAt(0);
        Assert.AreEqual("B1:A2:B2 C1:A2:C2", DataCharts.Refs(chart));
        Assert.AreEqual("North _ / South _", DataCharts.Values(chart));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => chart.Data.Categories.RemoveAt(5));
    }

    [TestMethod]
    public void XValues_OfAScatterChart_AreItsCategories()
    {
        Chart chart = DataCharts.New(ChartType.ScatterWithMarkers);

        chart.Data.Categories.SetNumbers([5, 6, 7, 8.5]);

        Assert.AreEqual(ChartDimension.XValues, chart.Series[0].Categories.Dimension);
        Assert.AreEqual("5,6,7,8.5", DataCharts.Labels(chart));
        chart.Data.Categories.RemoveAt(1);
        Assert.AreEqual("B1:A2:A4:B2:B4", DataCharts.Refs(chart));
        Assert.AreEqual("5,7,8.5", DataCharts.Labels(chart));
    }

    [TestMethod]
    [Requirement("FR-CHM-255")]
    public void Literals_StayLiterals_WithoutAWorkbook()
    {
        Chart chart = DataCharts.Literal();

        chart.Data.Categories.Set([["x", "y"], ["G", null]]);
        chart.Data.Categories.Insert(1, "new");
        Assert.AreEqual("x<G,new<_,y<_", DataCharts.Labels(chart));
        Assert.AreEqual("North 1,_,2", DataCharts.Values(chart));
        chart.Data.Categories.SetGroupLabel(1, 2, "H");
        chart.Data.Categories.RemoveAt(0);
        Assert.AreEqual("new<G,y<H", DataCharts.Labels(chart));
        Assert.AreEqual("North _,2", DataCharts.Values(chart));

        chart.Data.Categories.SetDates([new DateOnly(1900, 1, 1)], "d/m");
        Assert.AreEqual((ChartValueSource.NumberLiterals, "d/m", 1.0), (chart.Series[0].Categories.Source, chart.Series[0].Categories.FormatCode, chart.Series[0].Categories[0].Number));
        Assert.IsFalse(chart.Data.HasWorkbook);
    }

    [TestMethod]
    public void ChartWithoutSeries_HasNoCategoriesToSet()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => DataCharts.Empty().Data.Categories.Set(["a"]));
    }
}
