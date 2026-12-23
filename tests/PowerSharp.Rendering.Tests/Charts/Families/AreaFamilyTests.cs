// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class AreaFamilyTests
{
    [TestMethod]
    [DataRow(LineGrouping.Standard, "M50,126 L450,102 L450,150 L50,150 Z", "M50,114 L450,162 L450,150 L50,150 Z")]
    [DataRow(LineGrouping.Stacked, "M50,126 L450,102 L450,150 L50,150 Z", "M50,90 L450,114 L450,102 L50,126 Z")]
    public void Draw_Groupings_AreClosedShapes(LineGrouping grouping, string first, string second)
    {
        using var deck = new ChartTestDeck();
        AreaChartGroup group = Add(deck, grouping);
        _ = FamilyTestChart.AddSeries(group, 1, 11, 2, 4);
        _ = FamilyTestChart.AddSeries(group, 2, null, 3, -1);

        FamilyTestChart.AssertDrawn(deck, "fill 010000 " + first, "line 1 0b0000 " + first, "fill 020000 " + second);
    }

    [TestMethod]
    [DataRow(LineGrouping.Standard)]
    [DataRow(LineGrouping.Stacked)]
    [DataRow(LineGrouping.PercentStacked)]
    public void Draw_NegativeValues_IsTheCommittedList(LineGrouping grouping)
    {
        using var deck = new ChartTestDeck();
        AreaChartGroup group = Add(deck, grouping);
        if (grouping == LineGrouping.PercentStacked)
        {
            deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea.Axes[1].Scaling = new AxisScaling(Minimum: -1, Maximum: 1);
        }

        _ = group.ShowDropLines();
        _ = FamilyTestChart.AddSeries(group, 1, 11, 2, -4, 5, null);
        _ = FamilyTestChart.AddSeries(group, 2, 12, 3, -1, -2, 6);
        _ = FamilyTestChart.AddSeries(group, 3, 13, -1, 3, 1, 1);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "negative" + grouping);
    }

    // A blank is a gap between two shapes, or a zero. A point between two blanks has no area.
    [TestMethod]
    [DataRow(BlanksDisplay.Gap, "R 50 126 100 24")]
    [DataRow(BlanksDisplay.Zero, "M50,126 L150,126 L250,150 L350,126 L450,150 L450,150 L350,150 L250,150 L150,150 L50,150 Z")]
    [DataRow(BlanksDisplay.Span, "M50,126 L150,126 L250,150 L350,126 L450,150 L450,150 L350,150 L250,150 L150,150 L50,150 Z")]
    public void Draw_Blanks_FollowTheSetting(BlanksDisplay blanks, string shape)
    {
        using var deck = new ChartTestDeck();
        AreaChartGroup group = Add(deck, LineGrouping.Standard);
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.DisplayBlanksAs = blanks;
        _ = FamilyTestChart.AddSeries(group, 1, null, 2, 2, null, 2, null);

        FamilyTestChart.AssertDrawn(deck, "fill 010000 " + shape);
    }

    // The lowest area of a stack ends where the axis is; the others end at the one below.
    [TestMethod]
    public void Draw_StackOnAnotherCrossing_StandsOnTheAxis()
    {
        using var deck = new ChartTestDeck();
        AreaChartGroup group = Add(deck, LineGrouping.Stacked);
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea.Axes[0].CrossesAt = 1;
        _ = FamilyTestChart.AddSeries(group, 1, null, 2, 4);
        _ = FamilyTestChart.AddSeries(group, 2, null, 3, 1);

        FamilyTestChart.AssertDrawn(deck, "fill 010000 M50,126 L450,102 L450,138 L50,138 Z", "fill 020000 M50,90 L450,90 L450,102 L50,126 Z");
    }

    private static AreaChartGroup Add(ChartTestDeck deck, LineGrouping grouping)
    {
        AreaChartGroup group = FamilyTestChart.Add(deck, new AreaChartGroup(is3D: false), -10, 10, between: CrossBetween.MidpointOfCategory);
        group.Grouping = grouping;
        return group;
    }
}
