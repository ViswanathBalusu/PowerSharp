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

    // Measured: the axis of the values has its marks on every spoke, a third of the ascent of 10 points to each side.
    [TestMethod]
    public void Draw_CrossMarks_AreOnEverySpoke()
    {
        using var deck = new ChartTestDeck();
        RadarChartGroup group = FamilyTestChart.Add(deck, new RadarChartGroup());
        ChartAxis values = group.Chart.PlotArea.Axes[1];
        (values.IsDeleted, values.TickLabelPosition, values.MajorTickMark, values.MinorTickMark) = (false, TickLabelPosition.None, TickMark.Cross, TickMark.None);
        values.Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
        values.MajorUnit = 5;
        values.Format.Line = FamilyTestChart.Line(9);
        _ = FamilyTestChart.AddSeries(group, null, 2, 5, 5, 5, 5);
        FamilyTestChart.HideMarkers(group);

        string item = FamilyTestChart.List(deck.Build()).First(static item => item.Contains(" 090000 ", StringComparison.Ordinal));

        // Half way up the first spoke, and half way along the second one, which points to the right.
        Assert.Contains("253.33,90", item);
        Assert.Contains("246.67,90", item);
        Assert.Contains("310,153.33", item);
        Assert.Contains("310,146.67", item);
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
