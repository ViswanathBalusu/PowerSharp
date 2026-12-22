// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.Connectors.ConnectorPictures;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>
/// Tests of <see cref="ElbowTopology"/> (T09.11.03, FR-SHP-183). The first shape is 140 by 70 points around the origin and the route leaves its right side; the second one is 100 by 90. The expected corners are those that PowerPoint 16.0
/// build 20625 gave these places (the set <c>sides</c> of <c>corpus/shapes/connectors</c>), and the same picture is checked in all four rotations.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-183")]
public sealed class ElbowTopologyTests
{
    [TestMethod]
    [DataRow(250, -180, 1, new double[] { 250, 0 }, DisplayName = "perpendicular, corner reachable")]
    [DataRow(250, 50, 2, new double[] { 135, 0, 135, 50 }, DisplayName = "opposite, ahead")]
    [DataRow(250, 50, 0, new double[] { 318, 0, 318, 50 }, DisplayName = "same direction")]
    [DataRow(-60, 180, 0, new double[] { 88, 0, 88, 180 }, DisplayName = "same direction, the first shape is farther")]
    [DataRow(250, 50, 1, new double[] { 135, 0, 135, 113, 250, 113 }, DisplayName = "perpendicular, corner not reachable")]
    [DataRow(-60, -180, 1, new double[] { 88, 0, 88, -85, -60, -85 }, DisplayName = "perpendicular, between the shapes")]
    [DataRow(60, 0, 3, new double[] { 128, 0, 128, -63, 60, -63 }, DisplayName = "perpendicular, around both")]
    [DataRow(-250, 180, 2, new double[] { 88, 0, 88, 85, -318, 85, -318, 180 }, DisplayName = "opposite, behind, between the shapes")]
    [DataRow(-250, 50, 2, new double[] { 88, 0, 88, 113, -318, 113, -318, 50 }, DisplayName = "opposite, behind, below both")]
    [DataRow(-250, -50, 2, new double[] { 88, 0, 88, -113, -318, -113, -318, -50 }, DisplayName = "opposite, behind, above both")]
    [DataRow(250, 0, 0, new double[] { 135, 0, 135, 63, 318, 63, 318, 0 }, DisplayName = "same direction, the second shape is in the way")]
    [DataRow(-250, 0, 0, new double[] { 88, 0, 88, -53, -135, -53, -135, 0 }, DisplayName = "same direction, the first shape is in the way")]
    public void EachCase_InAllFourRotations(int x, int y, int endSide, double[] corners)
    {
        (double X, double Y) site = endSide switch { 0 => (x + 50, y), 1 => (x, y + 45), 2 => (x - 50, y), _ => (x, y - 45) };
        var expected = new List<(double X, double Y)> { (70, 0) };
        for (int i = 0; i < corners.Length; i += 2)
        {
            expected.Add((corners[i], corners[i + 1]));
        }

        expected.Add(site);
        for (int turns = 0; turns < 4; turns++)
        {
            ResolvedEnd start = TurnedEnd((70, 0), 0, (-70, -35), (70, 35), turns);
            ResolvedEnd end = TurnedEnd(site, endSide, (x - 50, y - 45), (x + 50, y + 45), turns);

            ElbowRoute route = ElbowTopology.Route(start, end);

            int count = turns;
            Assert.AreEqual((RouteSide)turns, route.StartSide);
            AssertSame([.. expected.Select(p => Turn(p, count))], route.Points, 0.01, turns + " quarter turns");
            for (int i = 1; i < route.Points.Length; i++)
            {
                (double X, double Y) a = route.Points[i - 1];
                (double X, double Y) b = route.Points[i];
                bool isHorizontal = (i + turns) % 2 == 1;
                Assert.AreEqual(isHorizontal ? a.Y : a.X, isHorizontal ? b.Y : b.X, 1e-6, "Segment " + i + " lies on its axis.");
            }
        }
    }

    private static ResolvedEnd TurnedEnd((double X, double Y) point, int side, (double X, double Y) a, (double X, double Y) b, int turns)
    {
        (double x, double y) = Turn(point, turns);
        (double ax, double ay) = Turn(a, turns);
        (double bx, double by) = Turn(b, turns);
        return End(x, y, (RouteSide)((side + turns) % 4), Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by));
    }

    // Points to EMU, turned clockwise about the origin.
    private static (double X, double Y) Turn((double X, double Y) p, int turns)
    {
        (double x, double y) = (p.X * Point, p.Y * Point);
        for (int i = 0; i < turns; i++)
        {
            (x, y) = (-y, x);
        }

        return (x, y);
    }
}
