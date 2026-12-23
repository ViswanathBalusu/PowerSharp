// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.15.05, RR-CHR-170 and RR-CHR-171.</summary>
[TestClass]
public sealed class WallsAndFloorTests
{
    private static ChartSpace NewSpace(int rotation, bool isRightAngle = false, double thickness = 0)
    {
        var box = new SceneBox(4, 2, 1);
        return new ChartSpace(box, ChartProjection.Fit(ChartView.Create(15, rotation, 30, isRightAngle), new SceneCell(0, 4, 0, 2, 0, 1).GetCorners(), new ChartRect(0, 0, 400, 300)), 1)
        {
            Thickness = (thickness, thickness, thickness),
        };
    }

    // The back wall is behind the chart, and the side wall is the one that does not hide it.
    [TestMethod]
    [DataRow(20, false, 0, 1)]
    [DataRow(110, false, 0, 0)]
    [DataRow(200, false, 4, 0)]
    [DataRow(290, false, 4, 1)]
    [DataRow(200, true, 4, 1)]
    public void GetCells_Rotation_ChoosesTheWalls(int rotation, bool isRightAngle, int sideX, int backZ)
    {
        SceneCell[] cells = WallsAndFloor.GetCells(NewSpace(rotation, isRightAngle));

        Assert.AreEqual(new SceneCell(0, 4, 0, 2, backZ, backZ), cells[0]);
        Assert.AreEqual(new SceneCell(sideX, sideX, 0, 2, 0, 1), cells[1]);
        Assert.AreEqual(new SceneCell(0, 4, 0, 0, 0, 1), cells[2]);
    }

    // The slabs are outside of the box, and those behind go on behind the others.
    [TestMethod]
    public void GetCells_Thickness_GoesOutwards()
    {
        SceneCell[] cells = WallsAndFloor.GetCells(NewSpace(20, thickness: 0.5));

        Assert.AreEqual(new SceneCell(-0.5, 4, 0, 2, 1, 1.5), cells[0]);
        Assert.AreEqual(new SceneCell(-0.5, 0, 0, 2, 0, 1), cells[1]);
        Assert.AreEqual(new SceneCell(-0.5, 4, -0.5, 0, 0, 1.5), cells[2]);
    }

    // 10 percent of the shorter side of the box, which is its height here.
    [TestMethod]
    public void Fit_Thickness_IsAShareOfTheShorterSide()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck);
        chart.View3D.HeightPercent = 40;
        chart.Floor.Thickness = 10;

        ChartSpace space = deck.LayOut(chart).Space!;

        Assert.AreEqual(0.4, space.Box.Height, 1e-9);
        Assert.AreEqual(0.04, space.Thickness.Floor, 1e-9);
        Assert.AreEqual(0, space.Thickness.Side);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(20)]
    public void Draw_WallsAndGridlines_AreTheCommittedList(int thickness)
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddChart(deck);
        chart.Floor.Format.Fill = ChartTestDeck.Solid(100);
        chart.SideWall.Format.Fill = ChartTestDeck.Solid(150);
        chart.BackWall.Format.Fill = ChartTestDeck.Solid(200);
        (chart.Floor.Thickness, chart.SideWall.Thickness, chart.BackWall.Thickness) = (thickness, thickness, thickness);
        chart.PlotArea.Axes[1].IsDeleted = false;
        chart.PlotArea.Axes[1].SetGridlines(major: true, minor: true);
        chart.PlotArea.Axes[1].MajorGridlines!.Format.Line = FamilyTestChart.Line(1);
        chart.PlotArea.Axes[1].MinorGridlines!.Format.Line = FamilyTestChart.Line(2);

        FamilyTestChart.AssertSnapshot(deck, "walls" + thickness.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static Chart AddChart(ChartTestDeck deck)
    {
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
        _ = FamilyTestChart.AddSeries(group, 250, null, 4, 7);
        Chart chart = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
        chart.View3D.RightAngleAxes = false;
        chart.View3D.RotationX = 15;
        chart.View3D.RotationY = 20;
        return chart;
    }
}
