// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>T17.15.01, RR-CHR-151 and RR-CHR-154.</summary>
[TestClass]
public sealed class Bar3DTests
{
    private static BarChartGroup AddChart(ChartTestDeck deck, BarGrouping grouping, BarShape shape = BarShape.Box, bool isHorizontal = false)
    {
        var group = new BarChartGroup(is3D: true) { Direction = isHorizontal ? BarDirection.Bar : BarDirection.Column, Grouping = grouping, Shape = shape };
        _ = FamilyTestChart.Add(deck, group, min: -10, max: grouping == BarGrouping.PercentStacked ? 1 : 15, isHorizontal: isHorizontal);
        _ = FamilyTestChart.AddSeries(group, 100, null, 4, -7);
        _ = FamilyTestChart.AddSeries(group, 200, null, 3, 6);
        View3D view = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.View3D;
        (view.RotationX, view.RotationY, view.RightAngleAxes) = (15, 20, false);
        return group;
    }

    [TestMethod]
    [DataRow(BarGrouping.Clustered, false)]
    [DataRow(BarGrouping.Standard, false)]
    [DataRow(BarGrouping.Stacked, false)]
    [DataRow(BarGrouping.PercentStacked, false)]
    [DataRow(BarGrouping.Clustered, true)]
    [DataRow(BarGrouping.Stacked, true)]
    public void Draw_Grouping_IsTheCommittedList(BarGrouping grouping, bool isHorizontal)
    {
        using var deck = new ChartTestDeck();
        _ = AddChart(deck, grouping, isHorizontal: isHorizontal);

        FamilyTestChart.AssertSnapshot(deck, $"bar3d-{(isHorizontal ? "bar" : "column")}-{grouping}");
    }

    [TestMethod]
    [DataRow(BarShape.Cylinder)]
    [DataRow(BarShape.Cone)]
    [DataRow(BarShape.ConeToMax)]
    [DataRow(BarShape.Pyramid)]
    [DataRow(BarShape.PyramidToMax)]
    public void Draw_Shape_IsTheCommittedList(BarShape shape)
    {
        using var deck = new ChartTestDeck();
        _ = AddChart(deck, BarGrouping.Stacked, shape);

        FamilyTestChart.AssertSnapshot(deck, $"bar3d-{shape}");
    }

    // The 100 of the gap leaves half of the category to the bar, and the same of the row in depth.
    [TestMethod]
    public void Layout_Gaps_GiveTheSizeOfTheBar()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = AddChart(deck, BarGrouping.Standard);
        (group.GapWidth, group.GapDepth) = (100, 100);

        var bars = (PlottedSolidBars)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;
        SceneCell cell = bars.Bars.Single(static bar => bar.Series == 0 && bar.Point == 0).Body.Cell;

        Assert.AreEqual(0.125, cell.X1, 1e-9);
        Assert.AreEqual(0.375, cell.X2, 1e-9);
        Assert.AreEqual(0.125, cell.Z1, 1e-9);
        Assert.AreEqual(0.375, cell.Z2, 1e-9);
    }

    // The shapes "to the maximum" of a stack end at the largest total, which is 7; the others end at the total of their own.
    [TestMethod]
    [DataRow(BarShape.Cone, 7.0, 6.0)]
    [DataRow(BarShape.ConeToMax, 7.0, 7.0)]
    public void Layout_Tip_IsAtTheTotalOrTheLargestOne(BarShape shape, double first, double second)
    {
        using var deck = new ChartTestDeck();
        _ = AddChart(deck, BarGrouping.Stacked, shape);

        var bars = (PlottedSolidBars)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;
        double[] tips = [.. bars.Bars.Where(static bar => bar.Series == 1).OrderBy(static bar => bar.Point).Select(bar => (bar.Body.Apex / bars.Space.Box.Height * 25) - 10)];

        Assert.AreEqual(first, tips[0], 1e-9);
        Assert.AreEqual(second, tips[1], 1e-9);
    }
}
