// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class HorizontalAndDateBarTests
{
    // The first category and the first series are nearest to the corner of the axes.
    [TestMethod]
    [DataRow(false, false, "R 50 210 80 40 R 50 90 160 40", "R 50 170 120 40 R 50 50 200 40")]
    [DataRow(true, false, "R 50 50 80 40 R 50 170 160 40", "R 50 90 120 40 R 50 210 200 40")]
    [DataRow(false, true, "R 370 210 80 40 R 290 90 160 40", "R 330 170 120 40 R 250 50 200 40")]
    public void Draw_HorizontalBars_RunFromTheAxis(bool reversesCategories, bool reversesValues, string first, string second)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), isHorizontal: true);
        (group.Direction, group.GapWidth) = (BarDirection.Bar, 100);
        PlotArea plot = Reverse(deck, reversesCategories);
        if (reversesValues)
        {
            plot.Axes[1].Scaling = plot.Axes[1].Scaling with { Orientation = AxisOrientation.MaxMin };
        }

        _ = FamilyTestChart.AddSeries(group, 1, null, 2, 4);
        _ = FamilyTestChart.AddSeries(group, 2, null, 3, 5);

        FamilyTestChart.AssertDrawn(deck, "fill 010000 " + first, "fill 020000 " + second);
    }

    // Four days have a slot of 100 points each; the third has no bar, and two bars share the last.
    [TestMethod]
    [DataRow(false, "R 75 246 50 24 R 175 222 50 48 R 375 198 50 72 R 375 174 50 96")]
    [DataRow(true, "R 375 246 50 24 R 275 222 50 48 R 75 198 50 72 R 75 174 50 96")]
    public void Draw_DateAxis_CentersBarsOnTheirDates(bool isReversed, string bars)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), categories: AxisKind.Date);
        group.GapWidth = 100;
        _ = Reverse(deck, isReversed);
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 1, 2, 3, 4);
        series.Categories.SetContent(ChartTestDeck.Numbers(45_000, 45_001, 45_003, 45_003));

        FamilyTestChart.AssertDrawn(deck, "fill 010000 " + bars);
    }

    private static PlotArea Reverse(ChartTestDeck deck, bool isReversed)
    {
        PlotArea plot = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea;
        if (isReversed)
        {
            plot.Axes[0].Scaling = new AxisScaling(AxisOrientation.MaxMin);
        }

        return plot;
    }
}
