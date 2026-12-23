// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-134")]
[Requirement("FR-CHR-135")]
[Requirement("FR-CHR-136")]
public sealed class WaterfallTests
{
    // 10, then -30 to -20, the total -20, then 5 to -15, and the total -15. The scale from -20 to 10 has 8 points for 1.
    private static Chart Add(ChartTestDeck deck)
    {
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Waterfall, [10, -30, -20, 5, -15], ExtendedTestChart.Level("a,b,c,d,e"));
        var settings = (WaterfallSettings)chart.Series[0].Extended!;
        settings.SetSubtotal(2, true);
        settings.SetSubtotal(4, true);
        chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scaling = new AxisScaling(Minimum: -20, Maximum: 10);
        chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryCategory).CategoryGapWidth = 100;
        return chart;
    }

    [TestMethod]
    public void Layout_TotalsBelowZero_StartAtTheAxis()
    {
        using var deck = new ChartTestDeck();

        PlottedWaterfall waterfall = ExtendedTestChart.LayOut<PlottedWaterfall>(deck, Add(deck));

        PlottedBars bars = ((System.Collections.Immutable.ImmutableArray<PlottedBars>)waterfall.Bars)[0];
        ChartTestDeck.AssertItems("70 30 40 80|150 30 40 240|230 110 40 160|310 230 40 40|390 110 40 120", bars.Bars.OrderBy(static bar => bar.Point).Select(static bar => ExtendedTestChart.Text(bar.Bounds)));
    }

    // Each line goes from the end of a bar to the next bar, at the running total.
    [TestMethod]
    public void Layout_Connectors_AreAtTheRunningTotals()
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck);

        PlottedWaterfall waterfall = ExtendedTestChart.LayOut<PlottedWaterfall>(deck, chart);

        ChartTestDeck.AssertItems(
            "110,30|150,30|190,270|230,270|270,270|310,270|350,230|390,230",
            waterfall.Connectors!.Points.ToArray().Select(static point => FormattableString.Invariant($"{Math.Round(point.X, 2)},{Math.Round(point.Y, 2)}")));
        ((WaterfallSettings)chart.Series[0].Extended!).ShowConnectorLines = false;
        Assert.IsNull(ExtendedTestChart.LayOut<PlottedWaterfall>(deck, chart).Connectors);
    }

    [TestMethod]
    public void Adapt_Bars_HaveTheColorsOfTheirKinds()
    {
        using var deck = new ChartTestDeck();

        PlottedSeries series = ChartRenderInputBuilder.Build(Add(deck)).Groups[0].Series[0];

        // Increase, decrease and total.
        ChartTestDeck.AssertItems("0|1|2|0|2", series.PaletteIndexes);
        Assert.HasCount(3, series.Palette);
    }

    [TestMethod]
    public void Adapt_Legend_HasTheThreeKinds()
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck);
        _ = chart.ShowLegend(LegendPosition.Top);

        ChartTestDeck.AssertItems("Increase|Decrease|Total", ChartRenderInputBuilder.Build(chart).Legend!.Entries.Select(static entry => entry.Text.Text));
    }

    // A blank changes nothing, and the line goes on to the next bar.
    [TestMethod]
    public void Layout_Blank_IsSkipped()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Waterfall, [10, null, -5], ExtendedTestChart.Level("a,b,c"));

        PlottedWaterfall waterfall = ExtendedTestChart.LayOut<PlottedWaterfall>(deck, chart);

        Assert.HasCount(2, waterfall.Connectors!.Points.ToArray());
    }
}
