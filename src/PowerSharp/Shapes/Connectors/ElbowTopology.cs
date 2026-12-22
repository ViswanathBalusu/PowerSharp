// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>An elbow route on the slide.</summary>
/// <param name="StartSide">The direction in which the route leaves the start; the first segment lies on its axis.</param>
/// <param name="Points">The start, the one to four corners and the end, in EMU. A segment may have no length.</param>
internal readonly record struct ElbowRoute(RouteSide StartSide, (double X, double Y)[] Points);

/// <summary>
/// Chooses the route of an elbow connector (spec 09 section 6.9, FR-SHP-183, T09.11.03): the five cases of the table, with the lines where PowerPoint puts them.
/// </summary>
/// <remarks>
/// <para>
/// The lines were derived from the routes that PowerPoint 16.0 gave more than 1,000 connectors (<c>corpus/shapes/connectors</c>). Every case is computed with the start leaving to the right; the other
/// three directions are the same picture turned by quarter turns.
/// </para>
/// <para>
/// A line between the two shapes is in the middle of the gap between their frames, and a line that passes a shape is <see cref="Stub"/> away from its frame. The frames are those without rotation: PowerPoint
/// ignores the rotation of the shapes here, though not for the sites, so the route of a strongly turned shape can cross it. Where the route has to go around one of the shapes the side does not depend on the
/// length of the way.
/// </para>
/// </remarks>
internal static class ElbowTopology
{
    /// <summary>The distance between a shape and a line that passes it: 18 points, measured in PowerPoint 16.0.</summary>
    public const double Stub = 228_600.0;

    // Two sites are in line when they are equal to the EMU.
    private const double SameLine = 0.5;

    /// <summary>Gets the route between two ends.</summary>
    public static ElbowRoute Route(in ResolvedEnd start, in ResolvedEnd end)
    {
        RouteSide side = start.Side;
        var toEnd = (RouteSide)(((int)end.Side - (int)side) & 3);
        (double X, double Y) p1 = ToLocal((start.X, start.Y), side);
        (double X, double Y) p2 = ToLocal((end.X, end.Y), side);
        RouteBox a = ToLocal(start.Box, side);
        RouteBox b = ToLocal(end.Box, side);
        (double X, double Y)[] points = toEnd switch
        {
            RouteSide.Left => RouteToOpposite(p1, a, p2, b),
            RouteSide.Right => RouteToSame(p1, a, p2, b),
            RouteSide.Bottom => RouteToSide(p1, a, p2, b, mirrored: false),
            _ => Mirror(RouteToSide((p1.X, -p1.Y), Mirror(a), (p2.X, -p2.Y), Mirror(b), mirrored: true)),
        };
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = ToSlide(points[i], side);
        }

        return new ElbowRoute(side, points);
    }

    // The end is entered from its left: one line in the middle when it is ahead, and else around both, between the shapes when there is a gap.
    private static (double X, double Y)[] RouteToOpposite((double X, double Y) p1, in RouteBox a, (double X, double Y) p2, in RouteBox b)
    {
        if (p2.X > p1.X)
        {
            return ThreeSegments(p1, (p1.X + p2.X) / 2.0, p2);
        }

        double y = b.Top > a.Bottom ? (a.Bottom + b.Top) / 2.0
            : a.Top > b.Bottom ? (a.Top + b.Bottom) / 2.0
            : p2.Y > p1.Y - SameLine ? Math.Max(a.Bottom, b.Bottom) + Stub
            : Math.Min(a.Top, b.Top) - Stub;
        return FiveSegments(p1, p1.X + Stub, y, p2.X - Stub, p2);
    }

    // The end is entered from its right: one line beyond both shapes, unless one of them is in the way of the other.
    private static (double X, double Y)[] RouteToSame((double X, double Y) p1, in RouteBox a, (double X, double Y) p2, in RouteBox b)
    {
        bool inLine = Math.Abs(p1.Y - p2.Y) < SameLine;
        if (b.Left > a.Right && p1.Y >= b.Top && p1.Y <= b.Bottom)
        {
            return FiveSegments(p1, p1.X + ((b.Left - a.Right) / 2.0), inLine ? b.Bottom + Stub : b.Top - Stub, p2.X + Stub, p2);
        }

        if (a.Left > b.Right && p2.Y >= a.Top && p2.Y <= a.Bottom)
        {
            // PowerPoint counts the width of the first shape from the site, which is not on the frame of every shape.
            double between = ((a.Left + b.Right) / 2.0) + p1.X - a.Right;
            return FiveSegments(p1, p1.X + Stub, inLine ? a.Top - Stub : a.Bottom + Stub, between, p2);
        }

        return ThreeSegments(p1, Math.Max(a.Right, b.Right) + Stub, p2);
    }

    // The end is entered from below; for one that is entered from above everything is mirrored, except that PowerPoint then passes the first shape as well.
    private static (double X, double Y)[] RouteToSide((double X, double Y) p1, in RouteBox a, (double X, double Y) p2, in RouteBox b, bool mirrored)
    {
        if (p2.X > Math.Max(p1.X, a.Right) && p1.Y > Math.Max(p2.Y, b.Bottom))
        {
            return [p1, (p2.X, p1.Y), p2];
        }

        double x;
        double y;
        if (a.Top > b.Bottom)
        {
            x = p1.X + Stub;
            y = (a.Top + b.Bottom) / 2.0;
        }
        else if (b.Left > a.Right)
        {
            x = p1.X + ((b.Left - a.Right) / 2.0);
            y = (mirrored ? Math.Max(a.Bottom, b.Bottom) : p2.Y) + Stub;
        }
        else
        {
            x = Math.Max(a.Right, b.Right) + Stub;
            y = Math.Max(a.Bottom, b.Bottom) + Stub;
        }

        return [p1, (x, p1.Y), (x, y), (p2.X, y), p2];
    }

    private static (double X, double Y)[] ThreeSegments((double X, double Y) p1, double x, (double X, double Y) p2)
    {
        return [p1, (x, p1.Y), (x, p2.Y), p2];
    }

    private static (double X, double Y)[] FiveSegments((double X, double Y) p1, double x1, double y, double x2, (double X, double Y) p2)
    {
        return [p1, (x1, p1.Y), (x1, y), (x2, y), (x2, p2.Y), p2];
    }

    private static (double X, double Y) ToLocal((double X, double Y) point, RouteSide side)
    {
        return side switch
        {
            RouteSide.Right => point,
            RouteSide.Bottom => (point.Y, -point.X),
            RouteSide.Left => (-point.X, -point.Y),
            _ => (-point.Y, point.X),
        };
    }

    private static (double X, double Y) ToSlide((double X, double Y) point, RouteSide side)
    {
        return side switch
        {
            RouteSide.Right => point,
            RouteSide.Bottom => (-point.Y, point.X),
            RouteSide.Left => (-point.X, -point.Y),
            _ => (point.Y, -point.X),
        };
    }

    private static RouteBox ToLocal(in RouteBox box, RouteSide side)
    {
        (double X, double Y) p = ToLocal((box.Left, box.Top), side);
        (double X, double Y) q = ToLocal((box.Right, box.Bottom), side);
        return new RouteBox(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y), Math.Max(p.X, q.X), Math.Max(p.Y, q.Y));
    }

    private static RouteBox Mirror(in RouteBox box)
    {
        return new RouteBox(box.Left, -box.Bottom, box.Right, -box.Top);
    }

    private static (double X, double Y)[] Mirror((double X, double Y)[] points)
    {
        return Array.ConvertAll(points, static point => (point.X, -point.Y));
    }
}
