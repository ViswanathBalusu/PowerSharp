// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;

#pragma warning disable CA1861

namespace PowerSharp.Tests.Charts;

[TestClass]
public sealed class ChartSummaryTests
{
    [TestMethod]
    [DataRow(ChartType.ClusteredColumn, "clustered column chart")]
    [DataRow(ChartType.PercentStackedBar, "percent stacked bar chart")]
    [DataRow(ChartType.LineWithMarkers, "line chart with markers")]
    [DataRow(ChartType.Pie, "pie chart")]
    [DataRow(ChartType.Doughnut, "doughnut chart")]
    [DataRow(ChartType.Area3D, "3-D area chart")]
    [DataRow(ChartType.ScatterWithStraightLines, "scatter chart with straight lines")]
    [DataRow(ChartType.FilledRadar, "filled radar chart")]
    public void FiguresOfTwoSeries(ChartType type, string phrase)
    {
        Chart chart = DataCharts.Small(type);
        ChartSummary summary = chart.CreateSummary();
        Assert.AreEqual(phrase, summary.TypePhrase);
        Assert.HasCount(2, summary.Series);
        SeriesSummary south = summary.Series[1];
        Assert.AreEqual(("South", 2, 3.0, 4.0, 7.0), (south.Name, south.Count, south.Minimum, south.Maximum, south.Sum));
        Assert.AreEqual(TrendDirection.Increasing, south.Trend);
        Assert.AreEqual((3.0, 4.0), (south.FirstValue, south.LastValue));
        if (type != ChartType.ScatterWithStraightLines)
        {
            Assert.AreEqual(("a", "b"), (south.MinimumCategory, south.MaximumCategory));
            CollectionAssert.AreEqual(new[] { "", "a", "b" }, summary.Table.Header.ToArray());
        }

        CollectionAssert.AreEqual(new[] { "North", "1", "2" }, summary.Table.Rows[0].ToArray());
        Assert.IsFalse(summary.Truncated);
    }

    [TestMethod]
    [DataRow(new double[] { 1, 2, 3, 4, 3, 5 }, TrendDirection.Increasing)]
    [DataRow(new double[] { 1, 0, 2, 1, 3 }, TrendDirection.Mixed)]
    [DataRow(new double[] { 5, 4, 5, 2, 1, 0 }, TrendDirection.Decreasing)]
    [DataRow(new double[] { 2, 2, 2 }, TrendDirection.Flat)]
    [DataRow(new double[] { 2 }, TrendDirection.None)]
    public void TrendFollowsTheSixtyPercentRule(double[] values, TrendDirection trend)
    {
        Chart chart = DataCharts.Small();
        _ = chart.Data.Bind(ChartDataBinding.FromRows(["q", "v"], values.Select(static (value, i) => (System.Collections.Generic.IReadOnlyList<object?>)[i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "q", value]), new RowBindingOptions { RemoveExtraSeries = true }));
        Assert.AreEqual(trend, chart.CreateSummary().Series[0].Trend);
    }

    [TestMethod]
    public void LimitsMarkTruncation()
    {
        Chart chart = DataCharts.Small();
        ChartSummary summary = chart.CreateSummary(new ChartSummaryOptions { MaxSeries = 1, MaxCategories = 1 });
        Assert.IsTrue(summary.Truncated);
        Assert.HasCount(1, summary.Series);
        CollectionAssert.AreEqual(new[] { "North", "1" }, summary.Table.Rows.Single().ToArray());
        Assert.AreEqual(3.0, summary.Series[0].Sum);
    }

    [TestMethod]
    public void TitlesAxesAndFormatsAreTheChartsOwn()
    {
        Chart chart = DataCharts.Small();
        _ = chart.SetTitle("Sales");
        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
        axis.Scaling = axis.Scaling with { Maximum = 10 };
        new ChartSpec { NumberFormat = "0.0" }.Apply(chart);
        ChartSummary summary = chart.CreateSummary();
        Assert.AreEqual("Sales", summary.Title);
        Assert.AreEqual(10, summary.Axes.Single(static item => item.Role == AxisRole.PrimaryValue).Maximum);
        CollectionAssert.AreEqual(new[] { "North", "1.0", "2.0" }, summary.Table.Rows[0].ToArray());
    }

    [TestMethod]
    public void TheSameChartGivesTheSameSummaryAsJson()
    {
        string first = JsonSerializer.Serialize(DataCharts.Small().CreateSummary(), ChartSerialization.Summary);
        Assert.AreEqual(first, JsonSerializer.Serialize(DataCharts.Small().CreateSummary(), ChartSerialization.Summary));
    }
}
