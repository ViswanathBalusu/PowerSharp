// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of titles, legends and layouts (T16.01.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-120")]
[Requirement("FR-CHM-121")]
[Requirement("FR-CHM-122")]
[Requirement("FR-CHM-123")]
[Requirement("FR-CHM-124")]
[Requirement("FR-CHM-125")]
[Requirement("FR-CHM-126")]
[Requirement("FR-CHM-127")]
public sealed class ChartTitleLegendTests
{
    [TestMethod]
    public void AutomaticTitle_IsTheNameOfTheOnlySeries()
    {
        Chart chart = NewChart();
        BarChartGroup group = chart.AddGroup(new BarChartGroup(is3D: false));
        Assert.IsNull(chart.GetEffectiveTitle());
        _ = group.AddSeries(0, name: "North");
        Assert.AreEqual("North", chart.GetEffectiveTitle());
        ChartTitle title = chart.ShowAutomaticTitle();
        Assert.IsNull(title.Text);
        Assert.AreEqual("North", title.GetEffectiveText());

        _ = group.AddSeries(1);
        Assert.AreEqual("Chart Title", chart.GetEffectiveTitle());
        chart.RemoveTitle();

        Assert.IsTrue(chart.AutoTitleDeleted);
        Assert.IsNull(chart.GetEffectiveTitle());
        Assert.AreEqual("Sales\n2025", chart.SetTitle("Sales\n2025").GetEffectiveText().ReplaceLineEndings("\n"));
        Assert.IsFalse(chart.AutoTitleDeleted);
    }

    [TestMethod]
    public void RemoveTitle_ProtectsASingleSeries()
    {
        Chart chart = NewChart();
        _ = chart.AddGroup(new BarChartGroup(is3D: false)).AddSeries(0, name: "North");

        chart.RemoveTitle();

        Assert.IsNull(chart.GetEffectiveTitle());
    }

    [TestMethod]
    public void RichText_NeedsABodyWithoutAnOwner()
    {
        ChartTitle title = NewChart().SetTitle("Sales");
        TextBody body = title.Text!.Rich!;
        ChartTitle other = NewChart().ShowAutomaticTitle();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => other.SetText(body));
        Assert.IsNull(other.Text);
        other.SetText(body.Clone());

        Assert.AreEqual(ChartTextKind.Rich, other.Text!.Kind);
        Assert.AreEqual("Sales", other.Text.PlainText);
    }

    [TestMethod]
    public void Layout_InnerIsForThePlotArea()
    {
        Chart chart = NewChart();
        var inner = new ManualLayout(LayoutTarget.Inner, X: 0.1);
        chart.PlotArea.Layout = inner;
        ChartTitle title = chart.SetTitle("Sales");

        _ = Assert.ThrowsExactly<ArgumentException>(() => title.Layout = inner);
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.ShowLegend().Layout = inner);
        _ = Assert.ThrowsExactly<ArgumentException>(() => title.Layout = new ManualLayout(X: double.NaN));
        title.Layout = new ManualLayout(XMode: LayoutMode.Edge, X: 0.2);
        title.Layout = null;

        Assert.IsNull(title.Layout);
        Assert.AreSame(inner, chart.PlotArea.Layout);
    }

    [TestMethod]
    public void Legend_ListsThePointsOfAPie()
    {
        Chart chart = NewChart();
        _ = chart.AddGroup(new PieChartGroup(is3D: false)).AddSeries(0, points: 3);
        Legend legend = chart.ShowLegend();
        Assert.AreEqual(LegendPosition.Right, legend.Position);
        legend.HideEntry(1);

        IReadOnlyList<LegendItem> entries = legend.GetEntries();

        Assert.HasCount(3, entries);
        Assert.AreEqual(new LegendItem(1, LegendItemSource.Point, 0, 1, null, "C2", true), entries[1]);
        Assert.IsFalse(entries[2].IsDeleted);
        legend.ShowEntry(1);
        Assert.IsEmpty(legend.Overrides);
        Assert.IsFalse(legend.GetEntries()[1].IsDeleted);
    }

    [TestMethod]
    public void Legend_ListsPointsOfASeriesWithVariedColors()
    {
        Chart chart = NewChart();
        BarChartGroup group = chart.AddGroup(new BarChartGroup(is3D: false));
        _ = group.AddSeries(0, points: 2);
        Assert.IsTrue(chart.ShowLegend().GetEntries().All(static entry => entry.Source == LegendItemSource.Point));

        group.VaryColors = false;

        Assert.AreEqual(LegendItemSource.Series, Assert.ContainsSingle(chart.Legend!.GetEntries()).Source);
    }

    [TestMethod]
    public void Legend_ListsTrendlinesBehindTheSeries()
    {
        Chart chart = NewChart();
        BarChartGroup group = chart.AddGroup(new BarChartGroup(is3D: false));
        ChartSeries south = group.AddSeries(1, order: 1, name: "South");
        ChartSeries north = group.AddSeries(0, order: 0, name: "North");
        _ = south.AddTrendline(TrendlineType.Exponential);
        _ = north.AddTrendline(TrendlineType.Linear);
        north.AddTrendline(TrendlineType.MovingAverage).Period = 3;

        CollectionAssert.AreEqual(
            new[]
            {
                new LegendItem(0, LegendItemSource.Series, 0, null, null, "North", false),
                new LegendItem(1, LegendItemSource.Series, 1, null, null, "South", false),
                new LegendItem(2, LegendItemSource.Trendline, 0, null, 0, "Linear (North)", false),
                new LegendItem(3, LegendItemSource.Trendline, 0, null, 1, "3 per. Mov. Avg. (North)", false),
                new LegendItem(4, LegendItemSource.Trendline, 1, null, 0, "Expon. (South)", false),
            },
            chart.ShowLegend().GetEntries().ToArray());
    }

    [TestMethod]
    public void Legend_OfExtendedCharts()
    {
        Chart waterfall = NewChart(ChartKind.Extended);
        _ = waterfall.AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Waterfall)).AddSeries(0, points: 2);
        Assert.AreEqual("Increase Decrease Total", string.Join(' ', waterfall.ShowLegend().GetEntries().Select(static entry => entry.Text)));

        Chart treemap = NewChart(ChartKind.Extended);
        treemap.AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Treemap)).AddSeries(0).Categories.SetContent(
            ChartValueContent.OfTexts("A1:B4", 4, ["a", "b", "c", "d"], ["X", null, "Y"]));
        CollectionAssert.AreEqual(
            new[] { new LegendItem(0, LegendItemSource.Branch, 0, 0, null, "X", false), new LegendItem(1, LegendItemSource.Branch, 0, 2, null, "Y", false) },
            treemap.ShowLegend().GetEntries().ToArray());
    }
}
