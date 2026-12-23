// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Connectors.Smart;

/// <summary>Obstacles and ports (T09.25.01): boxes are padded by 6 pt (76,200 EMU), ports are one padding from the site and the corridor is the stub length (228,600 EMU) long.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-189")]
public sealed class ObstacleMapTests
{
    private static ResolvedEnd End(double x, double y, int side)
    {
        return new ResolvedEnd(x, y, side * Math.PI / 2, new RouteBox(x, y, x, y), IsAttached: true);
    }

    [TestMethod]
    public void BoxesArePadded_PortsAreOutward_AndCorridorsReachTheStub()
    {
        var map = ObstacleMap.Create([new Obstacle(1_000_000, 1_000_000, 2_000_000, 2_000_000)], [], End(100_000, 200_000, 0), End(3_000_000, 200_000, 1));

        Assert.AreEqual(new Obstacle(923_800, 923_800, 2_076_200, 2_076_200), map.Obstacles.Single());
        Assert.AreEqual((176_200L, 200_000L), (map.Start.X, map.Start.Y));
        Assert.AreEqual((3_000_000L, 276_200L), (map.End.X, map.End.Y));
        CollectionAssert.AreEqual(new[] { new Corridor(100_000, 200_000, 328_600, 200_000), new Corridor(3_000_000, 200_000, 3_000_000, 428_600) }, map.Corridors.ToArray());
    }

    [TestMethod]
    public void AContainerOfBothSites_IsNoObstacle_UnlessItIsConnected()
    {
        Obstacle[] boxes = [new Obstacle(0, 0, 5_000_000, 5_000_000)];
        ResolvedEnd start = End(100_000, 200_000, 0);
        ResolvedEnd end = End(3_000_000, 200_000, 2);

        Assert.IsEmpty(ObstacleMap.Create(boxes, [], start, end).Obstacles);
        Assert.HasCount(1, ObstacleMap.Create(boxes, [0], start, end).Obstacles);
    }

    [TestMethod]
    public void TheBoundsOfATurnedShape_AreThoseOfItsTurnedFrame()
    {
        var deck = new ShapeDeck(false);
        AutoShape shape = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "A" }, transform: ShapeDeck.Full(0, 0, 2_000_000, 1_000_000, degrees: 90));

        Assert.AreEqual(new Obstacle(500_000, -500_000, 1_500_000, 1_500_000), ObstacleMap.BoundsOf(shape));
    }

    [TestMethod]
    public void HiddenShapesAndConnectors_AreNoObstacles()
    {
        var deck = new ShapeDeck(false);
        AutoShape shown = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "A" }, transform: ShapeDeck.Full(0, 0, 100_000, 100_000));
        AutoShape hidden = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "B" }, transform: ShapeDeck.Full(1_000_000, 0, 100_000, 100_000));
        hidden.IsHidden = true;
        Connector connector = deck.Slide.Shapes.Shapes.AddStraightConnector();
        _ = shown;

        var map = ObstacleMap.Create(connector, End(500_000, 500_000, 0), End(900_000, 900_000, 2));

        Assert.AreEqual(new Obstacle(-76_200, -76_200, 176_200, 176_200), map.Obstacles.Single());
    }
}
