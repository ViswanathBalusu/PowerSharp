// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Connectors.Smart;

/// <summary>The orthogonal visibility graph (T09.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-307")]
public sealed class VisibilityGraphTests
{
    private static ResolvedEnd Free(double x, double y, int side)
    {
        return new ResolvedEnd(x, y, side * Math.PI / 2, new RouteBox(x, y, x, y), IsAttached: false);
    }

    [TestMethod]
    public void Coordinates_AreThoseOfObstaclesPortsAndSlideEdges()
    {
        var map = ObstacleMap.Create([new Obstacle(1_000_000, 1_000_000, 2_000_000, 2_000_000)], [], Free(100_000, 200_000, 0), Free(3_000_000, 200_000, 2));

        VisibilityGraph graph = VisibilityGraph.Build(map, 4_000_000, 3_000_000)!;

        CollectionAssert.AreEqual(new long[] { 0, 176_200, 923_800, 2_076_200, 2_923_800, 4_000_000 }, graph.X.ToArray());
        CollectionAssert.AreEqual(new long[] { 0, 200_000, 923_800, 2_076_200, 3_000_000 }, graph.Y.ToArray());
    }

    [TestMethod]
    public void PiecesThroughAnObstacle_AreBlocked_AndItsEdgesAreFree()
    {
        var map = ObstacleMap.Create([new Obstacle(1_000_000, 1_000_000, 2_000_000, 2_000_000)], [], Free(100_000, 1_500_000, 0), Free(3_000_000, 1_500_000, 2));
        VisibilityGraph graph = VisibilityGraph.Build(map, 4_000_000, 3_000_000)!;
        int left = graph.IndexOfX(923_800);

        Assert.IsFalse(graph.TryStep(left, graph.IndexOfY(1_500_000), RouteSide.Right, out _, out _));
        Assert.IsTrue(graph.TryStep(left, graph.IndexOfY(923_800), RouteSide.Right, out _, out _));
        Assert.IsTrue(graph.TryStep(left, graph.IndexOfY(1_500_000), RouteSide.Left, out _, out _));
        Assert.IsFalse(graph.TryStep(0, 0, RouteSide.Left, out _, out _));
    }

    [TestMethod]
    public void ACorridor_OpensThePieceInFrontOfAConnectedSite()
    {
        // The site is inside the padded box of its own shape, so only the corridor leads out of it.
        Obstacle[] boxes = [new Obstacle(0, 0, 1_000_000, 1_000_000)];
        var start = new ResolvedEnd(900_000, 500_000, 0, new RouteBox(0, 0, 1_000_000, 1_000_000), IsAttached: true);

        VisibilityGraph graph = VisibilityGraph.Build(ObstacleMap.Create(boxes, [0], start, Free(3_000_000, 500_000, 2)), 4_000_000, 3_000_000)!;

        int row = graph.IndexOfY(500_000);
        Assert.IsTrue(graph.TryStep(graph.IndexOfX(976_200), row, RouteSide.Right, out int next, out _));
        Assert.AreEqual(1_076_200, graph.X[next]);
        Assert.IsFalse(graph.TryStep(graph.IndexOfX(976_200), row, RouteSide.Top, out _, out _));
    }
}
