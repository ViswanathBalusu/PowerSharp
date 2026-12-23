// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Legends;

[TestClass]
public sealed class LegendItemOrderingTests
{
    // Read from the legends that PowerPoint drew for these charts.
    [TestMethod]
    [DataRow(BarDirection.Column, BarGrouping.Clustered, "0|1|2", "0|1|2")]
    [DataRow(BarDirection.Column, BarGrouping.Stacked, "2|1|0", "0|1|2")]
    [DataRow(BarDirection.Column, BarGrouping.PercentStacked, "2|1|0", "0|1|2")]
    [DataRow(BarDirection.Bar, BarGrouping.Clustered, "2|1|0", "2|1|0")]
    [DataRow(BarDirection.Bar, BarGrouping.Stacked, "0|1|2", "0|1|2")]
    public void Order_Bars_ReadLikeTheChart(BarDirection direction, BarGrouping grouping, string vertical, string horizontal)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3);
        var bars = (BarChartGroup)chart.PlotArea.Groups[0];
        bars.Direction = direction;
        bars.LoadGrouping(grouping);

        ChartTestDeck.AssertItems(vertical, Order(chart, isVertical: true));
        ChartTestDeck.AssertItems(horizontal, Order(chart, isVertical: false));
    }

    [TestMethod]
    [DataRow(true, LineGrouping.Standard, "0|1")]
    [DataRow(true, LineGrouping.Stacked, "1|0")]
    [DataRow(false, LineGrouping.Standard, "0|1")]
    [DataRow(false, LineGrouping.PercentStacked, "1|0")]
    public void Order_StackedLinesAndAreas_ReadFromTheTop(bool isArea, LineGrouping grouping, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartGroup group = isArea ? new AreaChartGroup(is3D: false) { Grouping = grouping } : new LineChartGroup(is3D: false) { Grouping = grouping };
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, group), 0, "A", 1);
        _ = ChartTestDeck.AddSeries(group, 1, "B", 1);

        ChartTestDeck.AssertItems(expected, Order(chart, isVertical: true));
        ChartTestDeck.AssertItems("0|1", Order(chart, isVertical: false));
    }

    // The categories of bars go up; when they go down, so do the series, and the legend starts with the first one.
    [TestMethod]
    public void Order_BarsWithReversedCategories_StartWithTheFirst()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3);
        ((BarChartGroup)chart.PlotArea.Groups[0]).Direction = BarDirection.Bar;
        chart.PlotArea.Axes[0].Scaling = chart.PlotArea.Axes[0].Scaling with { Orientation = AxisOrientation.MaxMin };

        ChartTestDeck.AssertItems("0|1|2", Order(chart, isVertical: true));
    }

    // As in PowerPoint: the series of a group stay together, each group has its own direction, and trendlines follow all of them.
    [TestMethod]
    public void Order_Combination_IsByGroup()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartGroup lines = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false));
        var bars = new BarChartGroup(is3D: false);
        _ = ChartTestDeck.AddGroup(chart, bars);
        bars.LoadGrouping(BarGrouping.Stacked);
        foreach (int index in (ReadOnlySpan<int>)[0, 2, 4])
        {
            _ = ChartTestDeck.AddSeries(bars, index, "B" + index, 1, 2);
        }

        _ = ChartTestDeck.AddSeries(lines, 1, "L1", 1, 2);
        ChartTestDeck.AddSeries(lines, 3, "L3", 1, 2).AddTrendline(TrendlineType.Linear);

        IReadOnlyList<LegendItem> items = LegendItemOrdering.Order(chart, chart.ShowLegend().GetEntries(), isVertical: true);

        ChartTestDeck.AssertItems("L1|L3|B4|B2|B0|Linear (L3)", items.Select(static item => item.Text));
        ChartTestDeck.AssertItems("1|3|4|2|0|5", items.Select(static item => item.EntryIndex));
    }

    [TestMethod]
    public void Build_DeletedEntries_AreCounted()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3);
        ((BarChartGroup)chart.PlotArea.Groups[0]).LoadGrouping(BarGrouping.Stacked);
        chart.ShowLegend().HideEntry(1);

        ChartLegendInput legend = ChartRenderInputBuilder.Build(chart).Legend!;

        ChartTestDeck.AssertItems("2|0", legend.Entries.Select(static entry => entry.Item.EntryIndex));
        Assert.AreEqual(1, legend.DeletedEntryCount);
    }

    [TestMethod]
    public void Build_AutomaticTexts_AreTranslated()
    {
        using var deck = new ChartTestDeck();
        Chart chart = NewExtended(deck, ExtendedChartLayout.Waterfall);

        ChartLegendInput legend = ChartRenderInputBuilder.Build(chart, new ChartStrings { Increase = "mehr", Decrease = "weniger", Total = "Summe" }).Legend!;

        ChartTestDeck.AssertItems("mehr|weniger|Summe", legend.Entries.Select(static entry => entry.Text.Text));
    }

    // The slice for the second plot has no entry.
    [TestMethod]
    public void Build_PieOfPie_HasAnEntryForEachPoint()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new OfPieChartGroup()), 0, "A", 4, 3, 2, 1);
        _ = chart.ShowLegend();

        ChartTestDeck.AssertItems("C1|C2|C3|C4", ChartRenderInputBuilder.Build(chart).Legend!.Entries.Select(static entry => entry.Text.Text));
    }

    [TestMethod]
    public void Build_Treemap_HasAnEntryForEachBranch()
    {
        using var deck = new ChartTestDeck();
        Chart chart = NewExtended(deck, ExtendedChartLayout.Treemap);
        chart.Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$B$5", 3, ["a", "b", "c"], ["North", null, "South"]));

        ChartTestDeck.AssertItems("North|South", ChartRenderInputBuilder.Build(chart).Legend!.Entries.Select(static entry => entry.Text.Text));
    }

    [TestMethod]
    public void Build_RegionMap_HasTheRangeOfTheValues()
    {
        using var deck = new ChartTestDeck();

        ChartLegendEntryInput entry = ChartRenderInputBuilder.Build(NewExtended(deck, ExtendedChartLayout.RegionMap)).Legend!.Entries.Single();

        Assert.AreEqual("-1 \u2013 3", entry.Text.Text);
        Assert.AreEqual(ChartLegendKeyKind.Gradient, entry.Key);
        Assert.IsInstanceOfType<GradientFill>(entry.Style.Fill);
    }

    // As in PowerPoint, the highest band is at the top of a vertical legend and at the end of a horizontal one.
    [TestMethod]
    [DataRow(LegendPosition.Right, "4-6|2-4|0-2")]
    [DataRow(LegendPosition.Bottom, "0-2|2-4|4-6")]
    public void Build_Surface_HasAnEntryForEachBand(LegendPosition position, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new SurfaceChartGroup(is3D: true)), 0, "A", 1, 5);
        _ = chart.ShowLegend(position);

        ChartLegendInput legend = ChartRenderInputBuilder.Build(chart, bands: new SurfaceBands(0, 6, 2)).Legend!;

        ChartTestDeck.AssertItems(expected, legend.Entries.Select(static entry => entry.Text.Text));
    }

    internal static Chart NewExtended(ChartTestDeck deck, ExtendedChartLayout layout)
    {
        Chart chart = deck.AddChart(kind: ChartKind.Extended);
        var group = new ExtendedChartGroup(layout);
        chart.PlotArea.GroupList.AttachLast(group);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 3, -1, 2);
        _ = chart.ShowLegend();
        return chart;
    }

    private static IEnumerable<int> Order(Chart chart, bool isVertical)
    {
        return LegendItemOrdering.Order(chart, chart.ShowLegend().GetEntries(), isVertical).Select(static item => item.EntryIndex);
    }
}
