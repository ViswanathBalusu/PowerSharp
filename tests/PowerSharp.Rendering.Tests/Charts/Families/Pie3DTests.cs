// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>T17.15.03 and RR-CHR-155.</summary>
[TestClass]
public sealed class Pie3DTests
{
    private static ChartSeries AddPie(ChartTestDeck deck, int elevation)
    {
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: true));
        ChartSeries series = FamilyTestChart.AddSeries(group, 100, null, 4, 6, 8);
        View3D view = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.View3D;
        (view.RotationX, view.RotationY, view.Perspective) = (elevation, 0, 30);
        return series;
    }

    [TestMethod]
    [DataRow(15)]
    [DataRow(30)]
    [DataRow(75)]
    public void Draw_ExplodedSlice_IsTheCommittedList(int elevation)
    {
        using var deck = new ChartTestDeck();
        AddPie(deck, elevation).GetOrCreatePointFormat(1).Explosion = 20;

        FamilyTestChart.AssertSnapshot(deck, $"pie3d-{elevation}");
    }

    // The thickness is 12 percent of the diameter, of which the height percent is a share.
    [TestMethod]
    [DataRow(null, 0.12)]
    [DataRow(50, 0.06)]
    public void Layout_HeightPercent_IsAShareOfTheThickness(int? percent, double expected)
    {
        using var deck = new ChartTestDeck();
        _ = AddPie(deck, 30);
        Chart chart = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
        chart.View3D.HeightPercent = percent;

        Assert.AreEqual(expected, ((PlottedSolidPie)FamilyTestChart.LayOut(deck, chart)!).Height, 1e-12);
    }
}
