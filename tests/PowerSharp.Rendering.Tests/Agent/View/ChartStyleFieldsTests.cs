// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Tests.Charts.ChartEx;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary>The colors of the level Style and the statistics of the level Full (T17.24.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-171")]
[Requirement("FR-CHR-179")]
public sealed class ChartStyleFieldsTests
{
    private static JsonElement Statistics(ChartTestDeck deck)
    {
        return ChartViewDeck.Describe(deck, DetailLevel.Full).GetProperty("layout").GetProperty("statistics");
    }

    [TestMethod]
    public void Series_HaveTheirSlotAndColor()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        chart.Series[0].Format.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent2));
        chart.Series[1].Format.Fill = new SolidFill(ColorSpec.FromSrgb(0x12, 0x34, 0xAB));

        JsonElement colors = ChartViewDeck.Describe(deck, DetailLevel.Style).GetProperty("layout").GetProperty("colors");

        JsonElement[] series = [.. colors.GetProperty("series").EnumerateArray()];
        Assert.AreEqual("accent2", series[0].GetProperty("fill").GetProperty("slot").GetString());
        Assert.AreEqual("""{"slot":null,"hex":"#1234AB"}""", series[1].GetProperty("fill").GetRawText());
        Assert.IsFalse(colors.TryGetProperty("points", out _), "The points have the color of their series.");
        Assert.IsFalse(ChartViewDeck.Describe(deck, DetailLevel.Layout).GetProperty("layout").TryGetProperty("colors", out _));
    }

    [TestMethod]
    public void PointsWithColorsOfTheirOwn_AreListedUpTo50()
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = ChartTestDeck.AddGroup(deck.AddChart(), new PieChartGroup(is3D: false));
        group.VaryColors = true;
        _ = ChartTestDeck.AddSeries(group, 0, "S", [.. Enumerable.Repeat((double?)1, 60)]);

        JsonElement[] points = [.. ChartViewDeck.Describe(deck, DetailLevel.Style).GetProperty("layout").GetProperty("colors").GetProperty("points").EnumerateArray()];

        Assert.HasCount(50, points);
        StringAssert.EndsWith(points[49].GetProperty("ref").GetString(), "/chart/series:0/point:49");
        Assert.AreEqual("accent1", points[0].GetProperty("fill").GetProperty("slot").GetString());
        Assert.AreEqual("accent2", points[1].GetProperty("fill").GetProperty("slot").GetString());
    }

    [TestMethod]
    public void Waterfall_HasItsRunningTotals()
    {
        using var deck = new ChartTestDeck();
        _ = ExtendedTestChart.Add(deck, ChartType.Waterfall, [10, -4, 5], ExtendedTestChart.Level("a,b,c"));

        Assert.AreEqual(
            """[{"point":0,"start":0,"end":10},{"point":1,"start":10,"end":6},{"point":2,"start":6,"end":11}]""",
            Statistics(deck).GetProperty("waterfall").GetRawText());
    }

    [TestMethod]
    public void BoxPlot_HasItsQuartiles()
    {
        using var deck = new ChartTestDeck();
        _ = ExtendedTestChart.Add(deck, ChartType.BoxAndWhisker, [1, 2, 3, 4, 5, 6, 7, 100], ExtendedTestChart.Level("a,a,a,a,a,a,a,a"));

        JsonElement box = Statistics(deck).GetProperty("boxes")[0];

        // Exclusive quartiles are at the places (n + 1) / 4 and 3 (n + 1) / 4 of the sorted values.
        Assert.AreEqual("a", box.GetProperty("category").GetString());
        Assert.AreEqual(2.25, box.GetProperty("lowerQuartile").GetDouble());
        Assert.AreEqual(4.5, box.GetProperty("median").GetDouble());
        Assert.AreEqual(6.75, box.GetProperty("upperQuartile").GetDouble());
        Assert.AreEqual(16, box.GetProperty("mean").GetDouble());
        Assert.AreEqual(7, box.GetProperty("upperWhisker").GetDouble());
        Assert.AreEqual(1, box.GetProperty("outliers").GetInt32());
    }

    [TestMethod]
    public void Histogram_HasItsBins()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Histogram, [0, 1, 2, 3, 4, 10]);
        ((HistogramBinning)chart.Series[0].Extended!).BinWidth = 5;

        JsonElement histogram = Statistics(deck).GetProperty("histogram");

        Assert.AreEqual(5, histogram.GetProperty("binWidth").GetDouble());
        Assert.AreEqual("""[{"start":0,"end":5,"count":5},{"start":5,"end":10,"count":1}]""", histogram.GetProperty("bins").GetRawText());
    }

    [TestMethod]
    public void OtherCharts_HaveNoStatistics()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();

        Assert.IsFalse(ChartViewDeck.Describe(deck, DetailLevel.Full).GetProperty("layout").TryGetProperty("statistics", out _));
    }
}
