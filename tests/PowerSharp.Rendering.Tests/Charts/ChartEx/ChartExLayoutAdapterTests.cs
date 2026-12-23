// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHR-050")]
[Requirement("SR-CHR-051")]
[Requirement("SR-CHR-054")]
public sealed class ChartExLayoutAdapterTests
{
    [TestMethod]
    [DataRow(ChartType.Treemap, "TreemapFamilyRenderer")]
    [DataRow(ChartType.Sunburst, "SunburstFamilyRenderer")]
    [DataRow(ChartType.Histogram, "HistogramFamilyRenderer")]
    [DataRow(ChartType.Pareto, "ParetoFamilyRenderer|ParetoFamilyRenderer")]
    [DataRow(ChartType.BoxAndWhisker, "BoxWhiskerFamilyRenderer")]
    [DataRow(ChartType.Waterfall, "WaterfallFamilyRenderer")]
    [DataRow(ChartType.Funnel, "FunnelFamilyRenderer")]
    [DataRow(ChartType.RegionMap, "RegionMapFamilyRenderer")]
    public void Adapt_EachLayout_HasItsRenderer(ChartType type, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, type, [3, 1, 2], ExtendedTestChart.Level("a,b,c"));

        ChartTestDeck.AssertItems(expected, ChartRenderInputBuilder.Build(chart).Groups.Select(static group => group.Renderer!.GetType().Name));
        Assert.IsNotNull(ExtendedTestChart.LayOut<object>(deck, chart));
    }

    [TestMethod]
    public void Adapt_HiddenSeries_IsLeftOut()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.BoxAndWhisker, [new NewChartSeries("One", [1, 2, 3]), new NewChartSeries("Two", [4, 5, 6])]);
        chart.Series[0].SetFiltered(true);

        ChartTestDeck.AssertItems("1", ChartRenderInputBuilder.Build(chart).Groups[0].Series.Select(static series => series.Index));
    }

    // All but box plots show one series, and that is the first one that is not hidden.
    [TestMethod]
    public void Adapt_SeveralSeriesOfAWaterfall_ShowsTheFirst()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Waterfall, [new NewChartSeries("One", [1, 2])]);
        _ = chart.Data.AddSeries("Two", [4, 5]);
        _ = chart.Data.AddSeries("Three", [6, 7]);
        chart.Series[0].SetFiltered(true);

        ChartTestDeck.AssertItems("4|5", ChartRenderInputBuilder.Build(chart).Groups[0].Series.Single().Values.ToArray());
    }

    [TestMethod]
    public void Adapt_SizesThatAreNotPositive_AreReported()
    {
        using var deck = new ChartTestDeck();
        _ = ExtendedTestChart.Add(deck, ChartType.Treemap, [3, 0, -2], ExtendedTestChart.Level("a,b,c"));

        _ = deck.Build();

        deck.Sink.AssertCodes("PS1710");
    }

    [TestMethod]
    [DataRow(ChartSideAlignment.Minimum)]
    [DataRow(ChartSideAlignment.Center)]
    [DataRow(ChartSideAlignment.Maximum)]
    public void Layout_Align_MovesTitleAndLegendAlongTheirEdge(ChartSideAlignment alignment)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Waterfall, [1, 2]);
        chart.SetTitle("Title").SideAlignment = alignment;
        chart.ShowLegend(LegendPosition.Bottom).SideAlignment = alignment;

        ChartFrameLayout layout = ExtendedTestChart.NewContext(deck, chart).Layout;
        ChartLayoutParameters parameters = ChartRenderParameters.Default.ExtendedLayout;

        foreach (ChartRect box in new[] { layout.Title!.Bounds, layout.Legend!.Bounds })
        {
            double space = 500 - box.Width;
            double inset = box == layout.Legend.Bounds ? parameters.ChartAreaPadding + parameters.LegendEndPadding : parameters.ChartAreaPadding;
            double padding = alignment == ChartSideAlignment.Center ? space / 2 : inset;
            Assert.AreEqual(alignment == ChartSideAlignment.Maximum ? space - padding : padding, box.X, 0.01);
        }
    }

}
