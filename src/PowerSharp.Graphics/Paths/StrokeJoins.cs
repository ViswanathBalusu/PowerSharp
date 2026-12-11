// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The joins of the stroker (FR-DLS-026): what one side of the outline does at a vertex of the flattened centerline, and the
/// polygons that approximate circular arcs.
/// </summary>
/// <remarks>
/// <para>
/// A side is the left of the walking direction, n = (−dy, dx). Where the path turns away from that side (cross(d0, d1) &lt; 0,
/// or a reversal) the side is the outer one and gets the join: a wedge from the end of the incoming offset to the start of the
/// outgoing one, which winds the same way as the segment rectangles. Where it turns towards the side, the side is the inner
/// one: the outline goes through the intersection of the two offset lines when the overshoot past it fits inside both
/// segments, so that the small region it cuts off lies inside both segment rectangles, and through the vertex itself (a pivot)
/// otherwise. Either way the winding number stays non-zero exactly on the stroke.
/// </para>
/// <para>
/// With unit directions d0, d1, c = d0·d1 is the cosine of the turn angle, so the angle θ between the segments satisfies
/// sin(θ/2) = √((1 + c)/2). The miter join is kept while 1/sin(θ/2) ≤ limit, that is (1 + c)·limit² ≥ 2, and falls back to
/// a bevel otherwise. The miter tip is the vertex plus (n0 + n1)·(w/2)/(1 + c).
/// </para>
/// </remarks>
internal static class StrokeJoins
{
    // An arc of at most 90° is split into at most 2^MaxArcDepth chords.
    private const int MaxArcDepth = 12;

    /// <summary>Adds what one side of the outline does at a vertex: the end of the incoming offset, the join, and the start of the outgoing offset.</summary>
    /// <param name="sink">Receives the points.</param>
    /// <param name="vertex">The vertex.</param>
    /// <param name="d0x">The x component of the unit direction of the incoming segment.</param>
    /// <param name="d0y">The y component of the unit direction of the incoming segment.</param>
    /// <param name="length0">The length of the incoming segment.</param>
    /// <param name="d1x">The x component of the unit direction of the outgoing segment.</param>
    /// <param name="d1y">The y component of the unit direction of the outgoing segment.</param>
    /// <param name="length1">The length of the outgoing segment.</param>
    /// <param name="corner"><see langword="true"/> to use the style's join; <see langword="false"/> for a smooth vertex, which gets a round join.</param>
    /// <param name="geometry">The stroke parameters.</param>
    internal static void Vertex(
        OutlineSink sink,
        Vector2 vertex,
        double d0x,
        double d0y,
        double length0,
        double d1x,
        double d1y,
        double length1,
        bool corner,
        in StrokeGeometry geometry)
    {
        double h = geometry.HalfWidth;
        double px = vertex.X;
        double py = vertex.Y;
        double n0x = -d0y;
        double n0y = d0x;
        double n1x = -d1y;
        double n1y = d1x;
        double c = (d0x * d1x) + (d0y * d1y);
        double s = (d0x * d1y) - (d0y * d1x);
        double onePlusC = 1.0 + c;

        if (s < 0.0 || (s == 0.0 && c < 0.0))
        {
            // The outer side: the join.
            sink.Add(px + (n0x * h), py + (n0y * h));
            StrokeJoin join = corner ? geometry.Join : StrokeJoin.Round;
            if (join == StrokeJoin.Miter)
            {
                if (onePlusC * geometry.MiterLimitSquared >= 2.0)
                {
                    double k = h / onePlusC;
                    sink.Add(px + ((n0x + n1x) * k), py + ((n0y + n1y) * k));
                }
            }
            else if (join == StrokeJoin.Round)
            {
                if (c >= 0.0)
                {
                    Arc(sink, px, py, h, n0x, n0y, n1x, n1y, geometry.ArcTolerance);
                }
                else
                {
                    // More than 90°: split at the outer bisector, which is d0 − d1 and stays well defined for a reversal.
                    Normalize(d0x - d1x, d0y - d1y, out double mx, out double my);
                    Arc(sink, px, py, h, n0x, n0y, mx, my, geometry.ArcTolerance);
                    Arc(sink, px, py, h, mx, my, n1x, n1y, geometry.ArcTolerance);
                }
            }

            sink.Add(px + (n1x * h), py + (n1y * h));
            return;
        }

        // The inner side (or a straight continuation).
        if (onePlusC > 0.0)
        {
            double reach = h * s;
            double overshoot = onePlusC < 1.0 ? reach / onePlusC : reach;
            if (overshoot <= length0 && overshoot <= length1)
            {
                double k = h / onePlusC;
                sink.Add(px + ((n0x + n1x) * k), py + ((n0y + n1y) * k));
                return;
            }
        }

        sink.Add(px + (n0x * h), py + (n0y * h));
        sink.Add(px, py);
        sink.Add(px + (n1x * h), py + (n1y * h));
    }

    /// <summary>
    /// Adds the points of a polygon inscribed in a circular arc of at most 90°, after its start point and up to and including
    /// its end point, with chords whose sagitta is at most the tolerance.
    /// </summary>
    /// <param name="sink">Receives the points.</param>
    /// <param name="cx">The x coordinate of the center.</param>
    /// <param name="cy">The y coordinate of the center.</param>
    /// <param name="radius">The radius.</param>
    /// <param name="u0x">The x component of the unit vector from the center to the start point.</param>
    /// <param name="u0y">The y component of the unit vector from the center to the start point.</param>
    /// <param name="u1x">The x component of the unit vector from the center to the end point.</param>
    /// <param name="u1y">The y component of the unit vector from the center to the end point.</param>
    /// <param name="tolerance">The largest sagitta of a chord.</param>
    /// <remarks>
    /// The arc is bisected k times, giving 2^k chords, with the smallest k whose chord sagitta r·(1 − cos(β/2)) is within the
    /// tolerance; the cosines of the halved angles come from cos(β/2) = √((1 + cos β)/2), and the points from normalized sums
    /// of unit vectors, so no transcendental function is needed. The end point is computed exactly as the caller computes
    /// it, so the polygon meets the next offset without a gap.
    /// </remarks>
    internal static void Arc(OutlineSink sink, double cx, double cy, double radius, double u0x, double u0y, double u1x, double u1y, double tolerance)
    {
        double cosine = (u0x * u1x) + (u0y * u1y);
        if (cosine > 1.0)
        {
            cosine = 1.0;
        }

        int depth = 0;
        while (depth < MaxArcDepth && radius * (1.0 - Math.Sqrt((1.0 + cosine) * 0.5)) > tolerance)
        {
            cosine = Math.Sqrt((1.0 + cosine) * 0.5);
            depth++;
        }

        Subdivide(sink, cx, cy, radius, u0x, u0y, u1x, u1y, depth);
    }

    private static void Subdivide(OutlineSink sink, double cx, double cy, double radius, double u0x, double u0y, double u1x, double u1y, int depth)
    {
        if (depth == 0)
        {
            sink.Add(cx + (u1x * radius), cy + (u1y * radius));
            return;
        }

        Normalize(u0x + u1x, u0y + u1y, out double mx, out double my);
        Subdivide(sink, cx, cy, radius, u0x, u0y, mx, my, depth - 1);
        Subdivide(sink, cx, cy, radius, mx, my, u1x, u1y, depth - 1);
    }

    private static void Normalize(double x, double y, out double nx, out double ny)
    {
        double length = Math.Sqrt((x * x) + (y * y));
        nx = x / length;
        ny = y / length;
    }
}

/// <summary>
/// Finds the corners of a path: the boundaries between segments where the tangent turns by more than the tolerance allows a
/// round join to stand in for the style's join. Everything else on a flattened centerline (vertices inside a curve, smooth
/// boundaries between curves) is smooth and gets a round join, which keeps the outline within the tolerance of the offset
/// curve whatever the stroke width.
/// </summary>
internal static class StrokeCorners
{
    /// <summary>Collects the corners of a path as sorted point keys (<see cref="CornerSet.Key(Vector2)"/>).</summary>
    /// <param name="path">The path.</param>
    /// <param name="geometry">The stroke parameters: a boundary is a corner when the miter of its tangent turn would reach farther than <see cref="StrokeGeometry.ArcTolerance"/> beyond the round join.</param>
    /// <param name="scratch">Provides the key buffer.</param>
    /// <returns>The sorted keys, in the scratch buffer.</returns>
    internal static ReadOnlySpan<long> Collect(Path path, in StrokeGeometry geometry, StrokerScratch scratch)
    {
        // Every verb adds at most one corner, except Close, which adds at most two (its closing line and the start point).
        long[] keys = scratch.Corners(path.VerbCount + path.SubpathCount);
        int count = 0;
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            ReadOnlySpan<PathVerb> verbs = subpath.Verbs;
            ReadOnlySpan<Vector2> pts = subpath.Points;
            Vector2 start = pts[0];
            Vector2 current = start;
            int next = 1;
            var tracker = new TangentTracker(geometry);
            for (int i = 1; i < verbs.Length; i++)
            {
                switch (verbs[i])
                {
                    case PathVerb.LineTo:
                        {
                            Vector2 end = pts[next++];
                            tracker.Segment(current, end, end, current, keys, ref count);
                            current = end;
                            break;
                        }

                    case PathVerb.QuadTo:
                        {
                            Vector2 control = pts[next++];
                            Vector2 end = pts[next++];
                            tracker.Segment(current, Toward(current, control, end), end, Toward(end, control, current), keys, ref count);
                            current = end;
                            break;
                        }

                    case PathVerb.CubicTo:
                        {
                            Vector2 control1 = pts[next++];
                            Vector2 control2 = pts[next++];
                            Vector2 end = pts[next++];
                            Vector2 first = Toward(current, control1, Toward(current, control2, end));
                            Vector2 last = Toward(end, control2, Toward(end, control1, current));
                            tracker.Segment(current, first, end, last, keys, ref count);
                            current = end;
                            break;
                        }

                    default:
                        // Close: the closing line, then the boundary at the start point.
                        tracker.Segment(current, start, start, current, keys, ref count);
                        tracker.CloseAt(start, keys, ref count);
                        break;
                }
            }
        }

        Span<long> sorted = keys.AsSpan(0, count);
        sorted.Sort();
        return sorted;
    }

    // The first of the candidate points that differs from the anchor, or the anchor when none does.
    private static Vector2 Toward(Vector2 anchor, Vector2 candidate, Vector2 fallback)
    {
        return candidate != anchor ? candidate : fallback;
    }

    private struct TangentTracker
    {
        private readonly double _halfWidth;
        private readonly double _tolerance;
        private bool _hasIncoming;
        private double _inX;
        private double _inY;
        private bool _hasFirst;
        private double _firstX;
        private double _firstY;

        internal TangentTracker(in StrokeGeometry geometry)
        {
            _halfWidth = geometry.HalfWidth;
            _tolerance = geometry.ArcTolerance;
            _hasIncoming = false;
            _inX = 0.0;
            _inY = 0.0;
            _hasFirst = false;
            _firstX = 0.0;
            _firstY = 0.0;
        }

        // A segment from start to end whose start tangent points from start to startToward and whose end tangent points from
        // endFrom to end. A segment that does not move is skipped.
        internal void Segment(Vector2 start, Vector2 startToward, Vector2 end, Vector2 endFrom, long[] keys, ref int count)
        {
            if (startToward == start)
            {
                return;
            }

            double sx = (double)startToward.X - start.X;
            double sy = (double)startToward.Y - start.Y;
            if (_hasIncoming)
            {
                if (IsCorner(_inX, _inY, sx, sy))
                {
                    keys[count++] = CornerSet.Key(start);
                }
            }
            else
            {
                _hasFirst = true;
                _firstX = sx;
                _firstY = sy;
            }

            _hasIncoming = true;
            _inX = (double)end.X - endFrom.X;
            _inY = (double)end.Y - endFrom.Y;
        }

        internal readonly void CloseAt(Vector2 start, long[] keys, ref int count)
        {
            if (_hasIncoming && _hasFirst && IsCorner(_inX, _inY, _firstX, _firstY))
            {
                keys[count++] = CornerSet.Key(start);
            }
        }

        // A boundary is smooth when the tangents agree in direction and a miter over their angle α would stay within the
        // tolerance of the round join: (w/2)·(1/cos(α/2) − 1) ≤ tolerance.
        private readonly bool IsCorner(double ax, double ay, double bx, double by)
        {
            double la = Math.Sqrt((ax * ax) + (ay * ay));
            double lb = Math.Sqrt((bx * bx) + (by * by));
            double c = ((ax * bx) + (ay * by)) / (la * lb);
            if (!(c > 0.0))
            {
                return true;
            }

            double cosHalf = Math.Sqrt((1.0 + (c > 1.0 ? 1.0 : c)) * 0.5);
            return _halfWidth * ((1.0 / cosHalf) - 1.0) > _tolerance;
        }
    }
}
