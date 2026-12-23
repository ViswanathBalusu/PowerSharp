// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Connectors.Smart;

/// <summary>A* routing (T09.25.03): length plus a bend penalty of 24 pt, deterministic, cancellable and limited to 50,000 nodes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-190")]
[Requirement("FR-SHP-307")]
public sealed class RouteSearchTests
{
    private static ResolvedEnd Free(double x, double y, int side)
    {
        return new ResolvedEnd(x, y, side * Math.PI / 2, new RouteBox(x, y, x, y), IsAttached: false);
    }

    private static List<(long X, long Y)>? Route(Obstacle[] boxes, ResolvedEnd start, ResolvedEnd end, CancellationToken token = default)
    {
        var map = ObstacleMap.Create(boxes, [], start, end);
        VisibilityGraph graph = VisibilityGraph.Build(map, 4_000_000, 3_000_000)!;
        return RouteSearch.Find(graph, map.Start, map.End, token);
    }

    private static long Length(List<(long X, long Y)> points)
    {
        return points.Zip(points.Skip(1)).Sum(static pair => Math.Abs(pair.Second.X - pair.First.X) + Math.Abs(pair.Second.Y - pair.First.Y));
    }

    [TestMethod]
    public void WithoutObstacles_TheRouteHasTwoBends_AndTheManhattanLength()
    {
        List<(long X, long Y)> points = Route([], Free(0, 0, 0), Free(1_000_000, 500_000, 2))!;

        Assert.HasCount(4, points);
        Assert.AreEqual(1_500_000, Length(points));
        Assert.AreEqual(0, points[1].Y);
        Assert.AreEqual(500_000, points[2].Y);
        Assert.AreEqual(points[1].X, points[2].X);
    }

    [TestMethod]
    public void AWall_IsPassedOnItsShorterSide_AlwaysTheSameWay()
    {
        Obstacle[] wall = [new Obstacle(900_000, 0, 1_100_000, 900_000)];

        List<(long X, long Y)> points = Route(wall, Free(0, 500_000, 0), Free(2_000_000, 500_000, 2))!;

        // The wall with its padding reaches from y = -76,200 to 976,200, so the way below is 476,200 down and up again.
        Assert.HasCount(6, points);
        Assert.AreEqual(2_000_000 + (2 * 476_200), Length(points));
        Assert.AreEqual(976_200, points[2].Y);
        for (int i = 0; i < 10; i++)
        {
            CollectionAssert.AreEqual(points, Route(wall, Free(0, 500_000, 0), Free(2_000_000, 500_000, 2)));
        }
    }

    [TestMethod]
    public void AnEnclosedEnd_HasNoRoute()
    {
        Obstacle[] box =
        [
            new Obstacle(1_800_000, 200_000, 2_400_000, 300_000), new Obstacle(1_800_000, 700_000, 2_400_000, 800_000),
            new Obstacle(1_800_000, 200_000, 1_850_000, 800_000), new Obstacle(2_350_000, 200_000, 2_400_000, 800_000),
        ];

        Assert.IsNull(Route(box, Free(0, 500_000, 0), Free(2_100_000, 500_000, 2)));
    }

    [TestMethod]
    public void TheNodeLimit_AndCancellation_EndTheSearch()
    {
        // 300 small squares give about 600 coordinates in each direction: far more than 50,000 crossings to try before the enclosed end is given up.
        var boxes = new List<Obstacle>
        {
            new(1_800_000, 200_000, 2_400_000, 300_000), new(1_800_000, 700_000, 2_400_000, 800_000),
            new(1_800_000, 200_000, 1_850_000, 800_000), new(2_350_000, 200_000, 2_400_000, 800_000),
        };
        for (int i = 0; i < 300; i++)
        {
            boxes.Add(new Obstacle(10_000 * i, 2_000_000 + (3_000 * i), (10_000 * i) + 1_000, 2_001_000 + (3_000 * i)));
        }

        Assert.IsNull(Route([.. boxes], Free(0, 500_000, 0), Free(2_100_000, 500_000, 2)));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.IsNull(Route([], Free(0, 0, 0), Free(1_000_000, 500_000, 2), cancelled.Token));
    }

    [TestMethod]
    public void CollinearPoints_AreRemoved()
    {
        List<(long X, long Y)> points = RouteSearch.Simplify([(0, 0), (5, 0), (5, 0), (9, 0), (9, 4), (9, 9)]);

        CollectionAssert.AreEqual(new (long X, long Y)[] { (0, 0), (9, 0), (9, 9) }, points);
    }
}
