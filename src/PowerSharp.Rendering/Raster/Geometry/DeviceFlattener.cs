// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Raster.Geometry;

/// <summary>
/// Transforms a path to device space and flattens its curves there, producing the edges that the coverage walk consumes
/// (spec 25 section 6.2, FR-RAS-040, RR-RAS-001, T25.01.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>Transform.</b> Each control point is mapped with the row-vector convention of spec 03 section 3 exactly like
/// <see cref="Flattener.Flatten(Path, Matrix3x2, float, IBufferWriter{Vector2}, IBufferWriter{FlatSubpath})"/> does: <c>x' = (x·M11 + y·M21) + M31</c>,
/// <c>y' = (x·M12 + y·M22) + M32</c> in <see cref="double"/>, rounded to <see cref="float"/> once. The identity matrix leaves the
/// points untouched. The tolerance therefore holds in device space whatever the scale, rotation or skew of the transform.
/// </para>
/// <para>
/// <b>Flattening.</b> The segment count of a curve is Wang's formula of spec section 6.2 with τ = <see cref="Tolerance"/> (0.1 device pixel):
/// <c>⌈√(‖P0 − 2·P1 + P2‖ ÷ (4τ))⌉</c> for a quadratic and <c>⌈√(3·max(‖P0 − 2·P1 + P2‖, ‖P1 − 2·P2 + P3‖) ÷ (4τ))⌉</c> for a
/// cubic, clamped to [1, <see cref="MaxSegmentsPerCurve"/>]. The count and the points come from the S03.03 <see cref="Flattener"/>
/// (<see cref="Flattener.QuadraticSegmentCount"/>, <see cref="Flattener.FlattenQuadratic"/> and their cubic forms), which implements
/// that formula and evaluates the points at the parameters <c>i/n</c> with correctly rounded double arithmetic, so the points are
/// identical on every platform. The one difference is the clamp: the <see cref="Flattener"/> caps a curve at
/// <see cref="Flattener.MaxSegmentsPerCurve"/> (4,096) segments, spec section 6.2 caps the rasterizer at 1,024. A curve for which
/// the formula asks for more than 1,024 segments is evaluated here with n = 1,024 and the same de Casteljau steps; below that cap
/// the two paths give bit-identical points. Lines pass through unchanged.
/// </para>
/// <para>
/// <b>Closing.</b> Filling closes every subpath: after the last segment of a subpath an edge from its last point back to its start
/// point is added, unless the two are equal (an explicit <see cref="PathVerb.Close"/> and an open subpath give the same edges).
/// Edges of zero length are not stored, because they have neither a winding nor a coverage contribution; a path that consists of
/// single points has no edges.
/// </para>
/// <para>
/// <b>Allocation.</b> The flattener keeps one scratch buffer for the points of a curve and writes the edges into the caller's
/// <see cref="EdgeList"/>, so that nothing is allocated per path once both have grown to the largest path (NFR-RAS-003). An instance
/// belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class DeviceFlattener
{
    /// <summary>The flattening tolerance τ: 0.1 device pixel (spec 25 section 6.2).</summary>
    internal const float Tolerance = 0.1f;

    /// <summary>The most segments that one curve is split into (spec 25 section 6.2).</summary>
    internal const int MaxSegmentsPerCurve = 1024;

    private readonly ArrayBufferWriter<Vector2> _curve = new();

    /// <summary>
    /// Gets the number of segments that a quadratic Bézier curve in device space is split into: Wang's formula with τ = 0.1 clamped to
    /// [1, <see cref="MaxSegmentsPerCurve"/>].
    /// </summary>
    /// <param name="p0">The device-space start point.</param>
    /// <param name="p1">The device-space control point.</param>
    /// <param name="p2">The device-space end point.</param>
    /// <returns>The number of equal parameter steps.</returns>
    internal static int QuadraticSteps(Vector2 p0, Vector2 p1, Vector2 p2)
    {
        return Math.Min(Flattener.QuadraticSegmentCount(p0, p1, p2, Tolerance), MaxSegmentsPerCurve);
    }

    /// <summary>
    /// Gets the number of segments that a cubic Bézier curve in device space is split into: Wang's formula with τ = 0.1 clamped to
    /// [1, <see cref="MaxSegmentsPerCurve"/>].
    /// </summary>
    /// <param name="p0">The device-space start point.</param>
    /// <param name="p1">The device-space first control point.</param>
    /// <param name="p2">The device-space second control point.</param>
    /// <param name="p3">The device-space end point.</param>
    /// <returns>The number of equal parameter steps.</returns>
    internal static int CubicSteps(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return Math.Min(Flattener.CubicSegmentCount(p0, p1, p2, p3, Tolerance), MaxSegmentsPerCurve);
    }

    /// <summary>Transforms a path to device space, flattens it and appends its edges to a list.</summary>
    /// <param name="path">The path in the space that <paramref name="transform"/> maps from.</param>
    /// <param name="transform">The current device transform, in the row-vector convention of spec 03 section 3.</param>
    /// <param name="edges">Receives the edges; they are appended after the ones that it holds, so the caller clears it between paths.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="edges"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The edges do not fit in the memory budget.</exception>
    internal void Flatten(Path path, in Matrix3x2 transform, EdgeList edges)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(edges);

        bool identity = transform.IsIdentity;
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            ReadOnlySpan<PathVerb> verbs = subpath.Verbs;
            ReadOnlySpan<Vector2> source = subpath.Points;
            int next = 0;

            Vector2 start = Map(source[next++], transform, identity);
            Vector2 current = start;
            for (int i = 1; i < verbs.Length; i++)
            {
                switch (verbs[i])
                {
                    case PathVerb.LineTo:
                        Vector2 line = Map(source[next++], transform, identity);
                        AddEdge(edges, current, line);
                        current = line;
                        break;
                    case PathVerb.QuadTo:
                        Vector2 q1 = Map(source[next++], transform, identity);
                        Vector2 q2 = Map(source[next++], transform, identity);
                        AddQuadratic(edges, current, q1, q2);
                        current = q2;
                        break;
                    case PathVerb.CubicTo:
                        Vector2 c1 = Map(source[next++], transform, identity);
                        Vector2 c2 = Map(source[next++], transform, identity);
                        Vector2 c3 = Map(source[next++], transform, identity);
                        AddCubic(edges, current, c1, c2, c3);
                        current = c3;
                        break;
                    default:
                        // Close: the closing edge is added below for every subpath, open or closed.
                        break;
                }
            }

            AddEdge(edges, current, start);
        }
    }

    /// <summary>
    /// Transforms the closed contours of a polygon outline, such as the outline of a stroke, to device space and appends their edges to
    /// a list. Every contour is closed by an edge from its last point back to its first.
    /// </summary>
    /// <param name="points">The points of all contours, in the space that <paramref name="transform"/> maps from.</param>
    /// <param name="contours">The contours as ranges of <paramref name="points"/>; each must lie inside it.</param>
    /// <param name="transform">The transform to device space, in the row-vector convention of spec 03 section 3.</param>
    /// <param name="edges">Receives the edges; they are appended after the ones that it holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="edges"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A contour range lies outside <paramref name="points"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The edges do not fit in the memory budget.</exception>
    internal static void FlattenOutline(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> contours, in Matrix3x2 transform, EdgeList edges)
    {
        ArgumentNullException.ThrowIfNull(edges);

        bool identity = transform.IsIdentity;
        foreach (FlatSubpath contour in contours)
        {
            if (contour.Count < 1 || contour.Start < 0 || contour.Start > points.Length - contour.Count)
            {
                throw new ArgumentException("A contour lies outside the points of the outline.", nameof(contours));
            }

            ReadOnlySpan<Vector2> source = points.Slice(contour.Start, contour.Count);
            Vector2 start = Map(source[0], transform, identity);
            Vector2 current = start;
            for (int i = 1; i < source.Length; i++)
            {
                Vector2 next = Map(source[i], transform, identity);
                AddEdge(edges, current, next);
                current = next;
            }

            AddEdge(edges, current, start);
        }
    }

    private static Vector2 Map(Vector2 point, in Matrix3x2 m, bool identity)
    {
        if (identity)
        {
            return point;
        }

        // The same arithmetic as Flattener.Flatten, so that both give the same device points.
        double x = point.X;
        double y = point.Y;
        double mx = ((x * m.M11) + (y * m.M21)) + m.M31;
        double my = ((x * m.M12) + (y * m.M22)) + m.M32;
        return new Vector2((float)mx, (float)my);
    }

    private static void AddEdge(EdgeList edges, Vector2 from, Vector2 to)
    {
        // A zero-length edge has no winding; a NaN edge compares unequal and is kept for the PS2503 check.
        if (from.X == to.X && from.Y == to.Y)
        {
            return;
        }

        edges.Add(from.X, from.Y, to.X, to.Y);
    }

    private void AddQuadratic(EdgeList edges, Vector2 p0, Vector2 p1, Vector2 p2)
    {
        _curve.ResetWrittenCount();
        if (Flattener.QuadraticSegmentCount(p0, p1, p2, Tolerance) <= MaxSegmentsPerCurve)
        {
            _ = Flattener.FlattenQuadratic(p0, p1, p2, Tolerance, _curve);
        }
        else
        {
            WriteQuadraticClamped(p0, p1, p2, _curve);
        }

        AddPolyline(edges, p0);
    }

    private void AddCubic(EdgeList edges, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        _curve.ResetWrittenCount();
        if (Flattener.CubicSegmentCount(p0, p1, p2, p3, Tolerance) <= MaxSegmentsPerCurve)
        {
            _ = Flattener.FlattenCubic(p0, p1, p2, p3, Tolerance, _curve);
        }
        else
        {
            WriteCubicClamped(p0, p1, p2, p3, _curve);
        }

        AddPolyline(edges, p0);
    }

    // Turns the points that the curve scratch holds, which follow the start point, into edges.
    private void AddPolyline(EdgeList edges, Vector2 start)
    {
        ReadOnlySpan<Vector2> points = _curve.WrittenSpan;
        Vector2 previous = start;
        foreach (Vector2 point in points)
        {
            AddEdge(edges, previous, point);
            previous = point;
        }
    }

    // The evaluation of Flattener.AppendQuadratic with n = MaxSegmentsPerCurve: the same de Casteljau steps in the same order.
    private static void WriteQuadraticClamped(Vector2 p0, Vector2 p1, Vector2 p2, ArrayBufferWriter<Vector2> writer)
    {
        const int N = MaxSegmentsPerCurve;
        Span<Vector2> output = writer.GetSpan(N);
        for (int i = 1; i < N; i++)
        {
            double t = i / (double)N;
            double ax = p0.X + ((p1.X - (double)p0.X) * t);
            double ay = p0.Y + ((p1.Y - (double)p0.Y) * t);
            double bx = p1.X + ((p2.X - (double)p1.X) * t);
            double by = p1.Y + ((p2.Y - (double)p1.Y) * t);
            double x = ax + ((bx - ax) * t);
            double y = ay + ((by - ay) * t);
            output[i - 1] = new Vector2((float)x, (float)y);
        }

        output[N - 1] = p2;
        writer.Advance(N);
    }

    // The evaluation of Flattener.AppendCubic with n = MaxSegmentsPerCurve.
    private static void WriteCubicClamped(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, ArrayBufferWriter<Vector2> writer)
    {
        const int N = MaxSegmentsPerCurve;
        Span<Vector2> output = writer.GetSpan(N);
        for (int i = 1; i < N; i++)
        {
            double t = i / (double)N;
            double ax = p0.X + ((p1.X - (double)p0.X) * t);
            double ay = p0.Y + ((p1.Y - (double)p0.Y) * t);
            double bx = p1.X + ((p2.X - (double)p1.X) * t);
            double by = p1.Y + ((p2.Y - (double)p1.Y) * t);
            double cx = p2.X + ((p3.X - (double)p2.X) * t);
            double cy = p2.Y + ((p3.Y - (double)p2.Y) * t);
            double dx = ax + ((bx - ax) * t);
            double dy = ay + ((by - ay) * t);
            double ex = bx + ((cx - bx) * t);
            double ey = by + ((cy - by) * t);
            double x = dx + ((ex - dx) * t);
            double y = dy + ((ey - dy) * t);
            output[i - 1] = new Vector2((float)x, (float)y);
        }

        output[N - 1] = p3;
        writer.Advance(N);
    }
}
