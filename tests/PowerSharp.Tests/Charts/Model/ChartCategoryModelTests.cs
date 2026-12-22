// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the categories and the data shell (T16.01.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-080")]
[Requirement("FR-CHM-081")]
public sealed class ChartCategoryModelTests
{
    [TestMethod]
    public void Groups_SpanToTheNextLabel()
    {
        Chart chart = NewChart();
        ChartSeries series = chart.AddGroup(new BarChartGroup(is3D: false)).AddSeries(0);
        series.Categories.SetContent(ChartValueContent.OfTexts(
            "Sheet1!$A$2:$C$7",
            6,
            ["Jan", "Feb", "Mar", "Jan", "Feb", "Mar"],
            ["Q1", null, "Q2", null, "Q3"],
            ["2024", null, null, "2025"]));
        ChartCategories categories = chart.Data.Categories;

        Assert.AreEqual((6, 3, true), (categories.Count, categories.LevelCount, categories.IsReference));
        CollectionAssert.AreEqual(
            new[] { new CategoryGroup(1, 0, 2, "Q1"), new CategoryGroup(1, 2, 1, "Q2"), new CategoryGroup(1, 3, 1, null), new CategoryGroup(1, 4, 2, "Q3") },
            categories.GetGroups(1).ToArray());
        CollectionAssert.AreEqual(new[] { new CategoryGroup(2, 0, 3, "2024"), new CategoryGroup(2, 3, 3, "2025") }, categories.GetGroups(2).ToArray());
        Assert.HasCount(6, categories.GetGroups(0));
        Assert.AreEqual("Mar", categories[5].Value.Text);
        Assert.AreEqual("Q3|2025", string.Join('|', categories[5].GroupLabels));
        Assert.AreEqual("|2025", string.Join('|', categories[3].GroupLabels));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => categories.GetGroups(3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => categories[6]);
    }

    [TestMethod]
    public void Categories_AreThoseOfTheFirstSeriesOfTheAxisGroup()
    {
        Chart chart = NewChart();
        BarChartGroup bars = chart.AddGroup(new BarChartGroup(is3D: false), 1, 2);
        LineChartGroup lines = chart.AddGroup(new LineChartGroup(is3D: false), 3, 4);
        _ = bars.AddSeries(0);
        ChartSeries first = bars.AddSeries(1);
        Assert.AreEqual(0, chart.Data.Categories.Count);
        first.Categories.SetContent(ChartValueContent.OfTexts(null, 2, ["a", "b"]));
        Assert.IsNull(chart.Data.SecondaryCategories);
        lines.AddSeries(2).Categories.SetContent(ChartValueContent.OfTexts(null, 3, ["x", "y", "z"]));

        Assert.AreEqual(2, chart.Data.Categories.Count);
        Assert.AreEqual(3, chart.Data.SecondaryCategories!.Count);
        Assert.AreEqual("z", chart.Data.SecondaryCategories[2].Value.Text);

        first.SetIsFiltered(true);
        Assert.AreEqual(3, chart.Data.Categories.Count);
    }

    [TestMethod]
    public void Data_WithoutAWorkbook()
    {
        ChartData data = NewChart().Data;

        Assert.AreEqual((ChartDataSourceKind.None, false, false, PlotBy.Columns), (data.SourceKind, data.HasWorkbook, data.AutoUpdate, data.PlotBy));
        Assert.IsNull(data.WorkbookFormat);
        Assert.IsNull(data.ExternalWorkbook);
    }
}
