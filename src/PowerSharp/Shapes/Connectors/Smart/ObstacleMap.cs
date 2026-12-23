// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>A rectangle of the slide that a smart route may not cross, in EMU.</summary>
internal readonly record struct Obstacle(long Left, long Top, long Right, long Bottom)
{
    public bool ContainsStrictly(long x, long y)
    {
        return x > Left && x < Right && y > Top && y < Bottom;
    }
}

/// <summary>The straight piece in front of a connected site that is free although an obstacle covers it.</summary>
internal readonly record struct Corridor(long FromX, long FromY, long ToX, long ToY);

/// <summary>One end of a smart route: the site, the port one padding out from it and the outward direction.</summary>
internal readonly record struct RoutePort(long SiteX, long SiteY, long X, long Y, RouteSide Side);

/// <summary>What a smart route goes around (spec 09 section 6.10, steps 1 and 2).</summary>
internal sealed class ObstacleMap
{
    /// <summary>The padding around an obstacle and between a site and its port: 6 pt.</summary>
    public const long Padding = 76_200;

    private ObstacleMap(IReadOnlyList<Obstacle> obstacles, IReadOnlyList<Corridor> corridors, RoutePort start, RoutePort end)
    {
        Obstacles = obstacles;
        Corridors = corridors;
        Start = start;
        End = end;
    }

    public IReadOnlyList<Obstacle> Obstacles { get; }

    public IReadOnlyList<Corridor> Corridors { get; }

    public RoutePort Start { get; }

    public RoutePort End { get; }

    /// <summary>
    /// Builds the map from the boxes of the shapes. A box that holds both sites and is not one of <paramref name="connected"/> is a container of the diagram and is left out.
    /// </summary>
    public static ObstacleMap Create(IReadOnlyList<Obstacle> shapes, ICollection<int> connected, in ResolvedEnd start, in ResolvedEnd end)
    {
        RoutePort first = Port(start);
        RoutePort last = Port(end);
        var obstacles = new List<Obstacle>(shapes.Count);
        for (int i = 0; i < shapes.Count; i++)
        {
            Obstacle box = shapes[i];
            if (!connected.Contains(i) && box.ContainsStrictly(first.SiteX, first.SiteY) && box.ContainsStrictly(last.SiteX, last.SiteY))
            {
                continue;
            }

            obstacles.Add(new Obstacle(box.Left - Padding, box.Top - Padding, box.Right + Padding, box.Bottom + Padding));
        }

        var corridors = new List<Corridor>(2);
        if (start.IsAttached)
        {
            corridors.Add(CorridorOf(first));
        }

        if (end.IsAttached)
        {
            corridors.Add(CorridorOf(last));
        }

        return new ObstacleMap(obstacles, corridors, first, last);
    }

    /// <summary>Builds the map of a connector: the visible shapes of its tree at every depth, without connectors and groups.</summary>
    public static ObstacleMap Create(Connector connector, in ResolvedEnd start, in ResolvedEnd end)
    {
        var boxes = new List<Obstacle>();
        var connected = new HashSet<int>();
        Shape? first = connector.Start is { } from ? ConnectionResolver.FindTarget(connector, from) : null;
        Shape? last = connector.End is { } to ? ConnectionResolver.FindTarget(connector, to) : null;
        foreach (Shape shape in ShapeCollection.ListSubtrees(connector.Tree!.Shapes))
        {
            if (shape is Connector or GroupShape || IsHidden(shape))
            {
                continue;
            }

            if (ReferenceEquals(shape, first) || ReferenceEquals(shape, last))
            {
                _ = connected.Add(boxes.Count);
            }

            boxes.Add(BoundsOf(shape));
        }

        return Create(boxes, connected, start, end);
    }

    /// <summary>The bounds of the turned frame of a shape on the slide.</summary>
    public static Obstacle BoundsOf(Shape shape)
    {
        ShapeTransform transform = ConnectionResolver.GetTransform(shape);
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            (double x, double y) = transform.TransformPoint((corner & 1) * transform.LocalWidth, (corner >> 1) * transform.LocalHeight);
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }

        return new Obstacle(Round(left), Round(top), Round(right), Round(bottom));
    }

    private static bool IsHidden(Shape shape)
    {
        for (Shape? current = shape; current is not null; current = current.ParentGroup)
        {
            if (current.IsHidden)
            {
                return true;
            }
        }

        return false;
    }

    private static long Round(double value)
    {
        return (long)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static (int X, int Y) Direction(RouteSide side)
    {
        return side switch
        {
            RouteSide.Right => (1, 0),
            RouteSide.Bottom => (0, 1),
            RouteSide.Left => (-1, 0),
            _ => (0, -1),
        };
    }

    private static RoutePort Port(in ResolvedEnd end)
    {
        long x = Round(end.X);
        long y = Round(end.Y);
        (int dx, int dy) = Direction(end.Side);
        return new RoutePort(x, y, x + (dx * Padding), y + (dy * Padding), end.Side);
    }

    private static Corridor CorridorOf(in RoutePort port)
    {
        (int dx, int dy) = Direction(port.Side);
        long length = (long)ElbowTopology.Stub;
        return new Corridor(port.SiteX, port.SiteY, port.SiteX + (dx * length), port.SiteY + (dy * length));
    }
}
