// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>T17.13.02.</summary>
[TestClass]
public sealed class MarchingTrianglesTests
{
    private static double ValueAt(int row, int column)
    {
        return Math.Round(5 + (4 * Math.Sin(row * 0.7) * Math.Cos(column * 0.6)), 3);
    }

    private static List<SurfacePiece> Cut(int size, params double[] bounds)
    {
        var cutter = new MarchingTriangles(bounds);
        var pieces = new List<SurfacePiece>();
        for (int row = 0; row + 1 < size; row++)
        {
            for (int column = 0; column + 1 < size; column++)
            {
                (SurfacePoint[] first, SurfacePoint[] second) = MarchingTriangles.Split(At(row, column), At(row, column + 1), At(row + 1, column + 1), At(row + 1, column));
                cutter.Cut(first, 2, pieces);
                cutter.Cut(second, 0, pieces);
            }
        }

        return pieces;

        static SurfacePoint At(int row, int column)
        {
            return new SurfacePoint(column * 1.1, row * 0.7, ValueAt(row, column));
        }
    }

    [TestMethod]
    public void Cut_AllBands_CoverTheGridOnce()
    {
        List<SurfacePiece> pieces = Cut(10, 2, 4, 6, 8);

        Assert.AreEqual(9 * 1.1 * 9 * 0.7, pieces.Sum(static piece => piece.GetArea()), 1e-9);
        Assert.IsTrue(pieces.All(static piece => piece.GetArea() >= 0));
        ChartTestDeck.AssertItems("0|1|2|3|4", pieces.Select(static piece => piece.Band).Distinct().Order());
    }

    // Every edge inside of the grid belongs to two pieces, which run along it in opposite directions with the same digits.
    [TestMethod]
    public void Cut_CommonEdges_AreEqual()
    {
        var edges = new Dictionary<(SurfacePoint, SurfacePoint), int>();
        foreach (SurfacePiece piece in Cut(10, 2, 4, 6, 8))
        {
            for (int i = 0; i < piece.Points.Length; i++)
            {
                (SurfacePoint, SurfacePoint) edge = (piece.Points[i], piece.Points[(i + 1) % piece.Points.Length]);
                edges[edge] = edges.GetValueOrDefault(edge) + 1;
            }
        }

        foreach (((SurfacePoint from, SurfacePoint to), int count) in edges)
        {
            bool isAtTheEdge = (from.X == to.X && (from.X == 0 || from.X == 9 * 1.1)) || (from.Y == to.Y && (from.Y == 0 || from.Y == 9 * 0.7));
            Assert.AreEqual(1, count);
            Assert.AreEqual(!isAtTheEdge, edges.ContainsKey((to, from)), $"{from} to {to}");
        }
    }

    [TestMethod]
    public void Cut_LevelTriangleAtABound_BelongsToTheUpperBand()
    {
        var pieces = new List<SurfacePiece>();

        new MarchingTriangles([2, 4]).Cut([new(0, 0, 2), new(1, 0, 2), new(0, 1, 2)], 2, pieces);

        Assert.AreEqual(1, pieces.Single().Band);
    }

    // Measured: the two corners with the larger sum are joined.
    [TestMethod]
    [DataRow(9.0, 1.0, 9.0, 1.0, 0.0, 0.0)]
    [DataRow(1.0, 9.0, 1.0, 9.0, 1.0, 0.0)]
    public void Split_Saddle_JoinsTheHighCorners(double a, double b, double c, double d, double x, double y)
    {
        (SurfacePoint[] first, SurfacePoint[] second) = MarchingTriangles.Split(new(0, 0, a), new(1, 0, b), new(1, 1, c), new(0, 1, d));

        SurfacePoint[] common = [.. first.Intersect(second)];
        Assert.HasCount(2, common);
        Assert.IsTrue(common.Any(point => point.X == x && point.Y == y));
        Assert.IsTrue(common.All(static point => point.Value == 9));
    }

    // The red of pixels of the PNG export of PowerPoint 16.0 build 20625, beside that of the color of the band.
    [TestMethod]
    [DataRow(1.127, 0.587, 165, 58)]
    [DataRow(1.005, 0.185, 255, 90)]
    [DataRow(0.283, 0.63, 237, 96)]
    [DataRow(0.344, -1.181, 237, 191)]
    [DataRow(-0.858, 0.28, 165, 131)]
    [DataRow(-0.781, 0.933, 165, 96)]
    public void GetShade_Slope_IsThatOfPowerPoint(double slopeX, double slopeY, int band, int expected)
    {
        SurfaceShade shade = ContourFamilyRenderer.GetShade(slopeX, slopeY);

        double share = shade.Alpha / 255.0;
        Assert.AreEqual(expected, (band * (1 - share)) + (shade.Gray * share), 4.5);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Draw_TenByTen_IsTheCommittedList(bool isWireframe)
    {
        using var deck = new ChartTestDeck();
        SurfaceChartGroup group = FamilyTestChart.Add(deck, new SurfaceChartGroup(is3D: false), between: CrossBetween.MidpointOfCategory);
        group.Wireframe = isWireframe;
        for (int row = 0; row < 10; row++)
        {
            _ = FamilyTestChart.AddSeries(group, null, null, [.. Enumerable.Range(0, 10).Select(column => (double?)ValueAt(row, column))]);
        }

        TestSceneEnvironment.AssertSnapshot(deck.Build(), isWireframe ? "wireframe" : "contour");
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Draw_OneSeries_IsNothing()
    {
        using var deck = new ChartTestDeck();
        SurfaceChartGroup group = FamilyTestChart.Add(deck, new SurfaceChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, null, null, 1, 5, 9);

        FamilyTestChart.AssertDrawn(deck);
    }
}
