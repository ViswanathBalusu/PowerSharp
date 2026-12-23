// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>T17.13.01. The web is around (250, 150) with a radius of 120; the first category is above. Measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class RadarTests
{
    // The axis starts at -10, so that 0 is half way to the edge.
    [TestMethod]
    [DataRow(RadarStyle.Standard)]
    [DataRow(RadarStyle.Marker)]
    [DataRow(RadarStyle.Filled)]
    public void Draw_NegativeMinimum_IsTheCommittedList(RadarStyle style)
    {
        using var deck = new ChartTestDeck();
        RadarChartGroup group = FamilyTestChart.Add(deck, new RadarChartGroup(), -10, 10);
        group.Style = style;
        group.Chart.PlotArea.Axes[1].SetGridlines(major: true, minor: false);
        group.Chart.PlotArea.Axes[1].MajorGridlines!.Format.Line = FamilyTestChart.Line(7);
        _ = FamilyTestChart.AddSeries(group, style == RadarStyle.Filled ? (byte)1 : null, 2, 0, 10, -5, 5, 0);
        _ = FamilyTestChart.AddSeries(group, style == RadarStyle.Filled ? (byte)3 : null, 4, 5, 5, null, 5, 5);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "negative" + style);
        deck.Sink.AssertNone();
    }

    // The line starts at the last category.
    [TestMethod]
    public void Draw_Standard_IsAClosedLine()
    {
        using var deck = new ChartTestDeck();
        RadarChartGroup group = FamilyTestChart.Add(deck, new RadarChartGroup());
        _ = FamilyTestChart.AddSeries(group, null, 1, 10, 5, 5, 5);
        FamilyTestChart.HideMarkers(group);

        string item = FamilyTestChart.List(deck.Build()).Single();

        Assert.Contains("250,30", item);
        Assert.Contains("310,150", item);
        Assert.Contains("250,210", item);
        Assert.Contains("190,150", item);
    }

    [TestMethod]
    public void Draw_Blank_OpensTheLine()
    {
        using var deck = new ChartTestDeck();
        RadarChartGroup group = FamilyTestChart.Add(deck, new RadarChartGroup());
        _ = FamilyTestChart.AddSeries(group, null, 1, 10, 5, null, 5);
        FamilyTestChart.HideMarkers(group);

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 M190,150 L250,30 L310,150");
    }
}
