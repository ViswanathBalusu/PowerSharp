// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>T17.15.04 and RR-CHR-122.</summary>
[TestClass]
public sealed class Surface3DTests
{
    private static SurfaceChartGroup AddChart(ChartTestDeck deck, int rows, int columns, Func<int, int, double> valueAt)
    {
        SurfaceChartGroup group = FamilyTestChart.Add(deck, new SurfaceChartGroup(is3D: true));
        for (int row = 0; row < rows; row++)
        {
            _ = FamilyTestChart.AddSeries(group, null, null, [.. Enumerable.Range(0, columns).Select(column => (double?)valueAt(row, column))]);
        }

        View3D view = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.View3D;
        (view.RotationX, view.RotationY, view.RightAngleAxes) = (15, 20, false);
        return group;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Draw_TenByTen_IsTheCommittedList(bool isWireframe)
    {
        using var deck = new ChartTestDeck();
        AddChart(deck, 10, 10, static (row, column) => Math.Round(5 + (4 * Math.Sin(row * 0.7) * Math.Cos(column * 0.6)), 3)).Wireframe = isWireframe;

        FamilyTestChart.AssertSnapshot(deck, isWireframe ? "surface3d-wireframe" : "surface3d");
    }

    // Measured: a point beyond the end of the axis is drawn at that end.
    [TestMethod]
    public void Layout_ValuesOutsideOfTheAxis_StayInTheBox()
    {
        using var deck = new ChartTestDeck();
        _ = AddChart(deck, 3, 4, static (row, column) => (row * 9) - (column * 4));

        var surface = (PlottedSurface)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;
        double[] heights = [.. surface.Pieces.SelectMany(static piece => piece.Points).Select(static point => point.Y)];

        Assert.AreEqual(0, heights.Min(), 1e-12);
        Assert.AreEqual(surface.Space.Box.Height, heights.Max(), 1e-9);
    }

    [TestMethod]
    public void Draw_MoreCellsThanTheLimit_AreReduced()
    {
        using var deck = new ChartTestDeck();
        _ = AddChart(deck, 3, 30_000, static (row, column) => (row + column) % 10);

        var surface = (PlottedSurface)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;

        Assert.IsTrue(surface.IsReduced);
    }
}
