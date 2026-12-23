// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class BarGeometryTests
{
    [TestMethod]
    [DataRow(1, 150, 0, 40.0, 40.0, -20.0, -20.0)]
    [DataRow(3, 50, 0, 28.571, 85.714, -42.857, 14.286)]
    [DataRow(3, 100, 50, 33.333, 66.667, -33.333, 0.0)]
    [DataRow(2, 0, -100, 33.333, 100.0, -50.0, 16.667)]
    [DataRow(3, 500, 100, 16.667, 16.667, -8.333, -8.333)]
    [DataRow(1, 0, 100, 100.0, 100.0, -50.0, -50.0)]
    public void StartOf_GapAndOverlap_AreThoseOfTheFormula(int series, int gapWidth, int overlap, double width, double cluster, double first, double last)
    {
        var geometry = new BarGeometry(100, series, gapWidth, overlap);

        Assert.AreEqual(width, geometry.Width, 0.001);
        Assert.AreEqual(cluster, geometry.ClusterWidth, 0.001);
        Assert.AreEqual(first, geometry.StartOf(0), 0.001);
        Assert.AreEqual(last, geometry.StartOf(series - 1), 0.001);
    }

    // Values outside of the schema must not turn the bars around.
    [TestMethod]
    public void New_DamagedValues_AreLimited()
    {
        Assert.AreEqual(new BarGeometry(100, 2, 500, 100), new BarGeometry(100, 2, 100_000, 100_000));
        Assert.AreEqual(new BarGeometry(100, 2, 0, -100), new BarGeometry(100, 2, -5, int.MinValue));
    }

    [TestMethod]
    public void Draw_ClusteredColumns_AreTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        group.Overlap = 25;
        _ = FamilyTestChart.AddSeries(group, 1, 11, 4, -5, 8);
        _ = FamilyTestChart.AddSeries(group, 2, 12, 6, 2, null);
        _ = FamilyTestChart.AddSeries(group, 3, 13, 20, 0, -3);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "clustered");
    }

    // Bars of a series are one shape, a later series is above, and bars start where the axis of the categories is.
    [TestMethod]
    public void Draw_AxisThatCrossesAtAValue_IsWhereBarsStart()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        group.GapWidth = 0;
        group.Overlap = 50;
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea.Axes[0].CrossesAt = 5;
        _ = FamilyTestChart.AddSeries(group, 1, null, 8, 5);
        _ = FamilyTestChart.AddSeries(group, 2, null, 3, 7);

        // 24 points for each unit. A bar of no height is not drawn.
        FamilyTestChart.AssertDrawn(
            deck,
            "fill 010000 R 50 78 133.33 72",
            "fill 020000 R 116.67 150 133.33 48 R 316.67 102 133.33 48");
    }

    [TestMethod]
    public void Draw_LogarithmicAxis_HasNoBarsForZero()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        group.GapWidth = 0;
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea.Axes[1].Scaling = new AxisScaling(Minimum: 1, Maximum: 1000, LogBase: 10);
        _ = FamilyTestChart.AddSeries(group, 1, null, 10, 0, -4, 100);

        ChartTestDeck.AssertItems("fill 010000 R 50 190 100 80 R 350 110 100 160", FamilyTestChart.List(deck.Build()));
        deck.Sink.AssertCodes("PS1702");
    }
}
