// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Describes one subpath in the output of <see cref="Flattener.Flatten(Path, Matrix3x2, float, IBufferWriter{Vector2}, IBufferWriter{FlatSubpath})"/>:
/// a run of consecutive points of the point buffer.
/// </summary>
/// <param name="Start">The index of the subpath's first point, counted from the first point that the call wrote.</param>
/// <param name="Count">The number of points of the subpath: its start point and one point per flattened segment end. At least 1.</param>
/// <param name="IsClosed">Whether the subpath ends with <see cref="PathVerb.Close"/>; the closing segment from the last point back to the first is implied and its end is not stored again.</param>
public readonly record struct FlatSubpath(int Start, int Count, bool IsClosed);

/// <summary>
/// Approximates the quadratic and cubic segments of a <see cref="Path"/> by polylines within a tolerance, with the segment
/// count of each curve chosen by Wang's formula (spec 03 section 4.3, FR-DLS-024, NFR-DLS-003, TR-DLS-003).
/// </summary>
/// <remarks>
/// <para>
/// <b>Segment counts.</b> For a curve of degree <c>d</c> split into <c>n</c> pieces of equal parameter length, the polyline
/// through the curve points at the parameters <c>i/n</c> stays within <c>d·(d−1)/8 · M / n²</c> of the curve, where <c>M</c> is the
/// largest length of a second difference of the control points (Wang's formula). The smallest <c>n</c> that meets the
/// tolerance <c>tol</c> is therefore <c>⌈√(d·(d−1)/8 · M / tol)⌉</c>: <c>⌈√(0.75·M / tol)⌉</c> for a cubic, with
/// <c>M = max(|P0 − 2·P1 + P2|, |P1 − 2·P2 + P3|)</c>, and <c>⌈√(0.25·M / tol)⌉</c> for a quadratic, with
/// <c>M = |P0 − 2·P1 + P2|</c>. A curve with <c>M = 0</c> is a straight line traversed at constant speed and becomes one
/// segment; the count is never less than 1.
/// </para>
/// <para>
/// <b>Target space.</b> The tolerance is a distance in the space the output is expressed in (default
/// <see cref="DefaultTolerance"/>, 0.1 device pixel). The overloads with a matrix apply the transform to the control points
/// first, which is exact for an affine map, and flatten in the target space, so the tolerance is met there whatever the scale,
/// rotation or skew of the matrix. <see cref="UserSpaceTolerance(Matrix3x2, float)"/> gives the equivalent tolerance for a
/// caller that flattens in user space and transforms afterwards.
/// </para>
/// <para>
/// <b>Segment cap.</b> A single curve is split into at most <see cref="MaxSegmentsPerCurve"/> segments, so that a huge control
/// polygon or a tiny tolerance cannot exhaust memory. Past the cap the tolerance is not guaranteed; the cap is reached only
/// when <c>M</c> exceeds about 2·10⁶ times the tolerance for a cubic. Control points that are not finite (only possible after
/// a transform overflows) give a single segment.
/// </para>
/// <para>
/// <b>Determinism.</b> Every computation uses <see cref="double"/> arithmetic in a fixed order with correctly rounded
/// <c>+ − × ÷</c>, <see cref="Math.Sqrt(double)"/> and <see cref="Math.Ceiling(double)"/>, never a fused multiply-add and never a
/// transcendental function, and converts to <see cref="float"/> once per coordinate, so the points are bit-identical on every
/// platform (FR-DLS-024). The segment end points are the control points themselves, never recomputed.
/// </para>
/// <para>
/// <b>Allocation.</b> The methods write into caller-supplied <see cref="IBufferWriter{T}"/> instances, ask each for the
/// space of a whole curve at once and allocate nothing themselves (NFR-DLS-003).
/// </para>
/// </remarks>
public static class Flattener
{
    /// <summary>The default flattening tolerance: 0.1 device pixel (FR-DLS-024).</summary>
    public const float DefaultTolerance = 0.1f;

    /// <summary>The largest number of segments a single curve is split into.</summary>
    public const int MaxSegmentsPerCurve = 4096;

    /// <summary>Gets the number of segments Wang's formula asks for to flatten a quadratic Bézier curve within a tolerance.</summary>
    /// <param name="p0">The start point.</param>
    /// <param name="p1">The control point.</param>
    /// <param name="p2">The end point.</param>
    /// <param name="tolerance">The largest accepted distance between the curve and the polyline, in the space of the points; it must be positive and finite.</param>
    /// <returns><c>⌈√(0.25·M / tolerance)⌉</c> clamped to [1, <see cref="MaxSegmentsPerCurve"/>], with <c>M = |P0 − 2·P1 + P2|</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static int QuadraticSegmentCount(Vector2 p0, Vector2 p1, Vector2 p2, float tolerance)
    {
        ValidateTolerance(tolerance);
        return QuadraticCount(p0, p1, p2, tolerance);
    }

    /// <summary>Gets the number of segments Wang's formula asks for to flatten a cubic Bézier curve within a tolerance.</summary>
    /// <param name="p0">The start point.</param>
    /// <param name="p1">The first control point.</param>
    /// <param name="p2">The second control point.</param>
    /// <param name="p3">The end point.</param>
    /// <param name="tolerance">The largest accepted distance between the curve and the polyline, in the space of the points; it must be positive and finite.</param>
    /// <returns><c>⌈√(0.75·M / tolerance)⌉</c> clamped to [1, <see cref="MaxSegmentsPerCurve"/>], with <c>M</c> the larger of <c>|P0 − 2·P1 + P2|</c> and <c>|P1 − 2·P2 + P3|</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static int CubicSegmentCount(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float tolerance)
    {
        ValidateTolerance(tolerance);
        return CubicCount(p0, p1, p2, p3, tolerance);
    }

    /// <summary>Gets the tolerance to use in user space so that a polyline flattened there stays within a tolerance after the transform.</summary>
    /// <param name="transform">The transform from user space to target space.</param>
    /// <param name="targetTolerance">The tolerance wanted in target space; it must be positive and finite.</param>
    /// <returns>
    /// <paramref name="targetTolerance"/> divided by the largest singular value of the matrix's linear part, which is the most the
    /// matrix stretches any distance, so a user-space deviation of the result is at most <paramref name="targetTolerance"/> after
    /// the transform. A singular or non-finite matrix returns <paramref name="targetTolerance"/> unchanged.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetTolerance"/> is not positive and finite.</exception>
    public static float UserSpaceTolerance(Matrix3x2 transform, float targetTolerance)
    {
        ValidateTolerance(targetTolerance);

        // The largest eigenvalue of L·Lᵀ, whose square root is the largest singular value of the linear part L.
        double a = ((double)transform.M11 * transform.M11) + ((double)transform.M12 * transform.M12);
        double d = ((double)transform.M21 * transform.M21) + ((double)transform.M22 * transform.M22);
        double b = ((double)transform.M11 * transform.M21) + ((double)transform.M12 * transform.M22);
        double half = a - d;
        double largest = (a + d + Math.Sqrt((half * half) + (4.0 * b * b))) / 2.0;
        double scale = Math.Sqrt(largest);
        if (!(scale > 0.0) || double.IsInfinity(scale))
        {
            return targetTolerance;
        }

        float result = (float)(targetTolerance / scale);
        return result > 0f && float.IsFinite(result) ? result : targetTolerance;
    }

    /// <summary>
    /// Flattens a quadratic Bézier curve and appends the points after its start point: one point per segment end, the last being
    /// <paramref name="p2"/> itself.
    /// </summary>
    /// <param name="p0">The start point; it is not written.</param>
    /// <param name="p1">The control point.</param>
    /// <param name="p2">The end point.</param>
    /// <param name="tolerance">The largest accepted distance between the curve and the polyline, in the space of the points; it must be positive and finite.</param>
    /// <param name="points">Receives the points.</param>
    /// <returns>The number of points written, which equals <see cref="QuadraticSegmentCount(Vector2, Vector2, Vector2, float)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static int FlattenQuadratic(Vector2 p0, Vector2 p1, Vector2 p2, float tolerance, IBufferWriter<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        ValidateTolerance(tolerance);
        return AppendQuadratic(p0, p1, p2, tolerance, points);
    }

    /// <summary>
    /// Flattens a cubic Bézier curve and appends the points after its start point: one point per segment end, the last being
    /// <paramref name="p3"/> itself.
    /// </summary>
    /// <param name="p0">The start point; it is not written.</param>
    /// <param name="p1">The first control point.</param>
    /// <param name="p2">The second control point.</param>
    /// <param name="p3">The end point.</param>
    /// <param name="tolerance">The largest accepted distance between the curve and the polyline, in the space of the points; it must be positive and finite.</param>
    /// <param name="points">Receives the points.</param>
    /// <returns>The number of points written, which equals <see cref="CubicSegmentCount(Vector2, Vector2, Vector2, Vector2, float)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static int FlattenCubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float tolerance, IBufferWriter<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        ValidateTolerance(tolerance);
        return AppendCubic(p0, p1, p2, p3, tolerance, points);
    }

    /// <summary>Flattens every subpath of a path in its own space, which is also the target space.</summary>
    /// <param name="path">The path to flatten.</param>
    /// <param name="tolerance">The largest accepted distance between a curve and its polyline, in the space of the path; it must be positive and finite. <see cref="DefaultTolerance"/> is the default of spec 03.</param>
    /// <param name="points">Receives the points of all subpaths in drawing order.</param>
    /// <param name="subpaths">Receives one <see cref="FlatSubpath"/> per subpath, in drawing order.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void Flatten(Path path, float tolerance, IBufferWriter<Vector2> points, IBufferWriter<FlatSubpath> subpaths)
    {
        Flatten(path, Matrix3x2.Identity, tolerance, points, subpaths);
    }

    /// <summary>Transforms every subpath of a path into the target space and flattens it there.</summary>
    /// <param name="path">The path to flatten.</param>
    /// <param name="transform">The transform from the path's space to the target space, in the row-vector convention of spec 03 section 3.</param>
    /// <param name="tolerance">The largest accepted distance between a curve and its polyline, in target space; it must be positive and finite.</param>
    /// <param name="points">Receives the target-space points of all subpaths in drawing order.</param>
    /// <param name="subpaths">Receives one <see cref="FlatSubpath"/> per subpath, in drawing order. A zero-length subpath is kept with one point.</param>
    /// <remarks>
    /// Each point is mapped as <c>x' = (x·M11 + y·M21) + M31</c>, <c>y' = (x·M12 + y·M22) + M32</c> in <see cref="double"/>
    /// and rounded to <see cref="float"/> once. The identity matrix leaves the points untouched.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void Flatten(Path path, Matrix3x2 transform, float tolerance, IBufferWriter<Vector2> points, IBufferWriter<FlatSubpath> subpaths)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(subpaths);
        ValidateTolerance(tolerance);

        bool identity = transform.IsIdentity;
        int written = 0;
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            ReadOnlySpan<PathVerb> verbs = subpath.Verbs;
            ReadOnlySpan<Vector2> source = subpath.Points;
            int start = written;
            int next = 0;

            Vector2 current = Map(source[next++], transform, identity);
            Append(points, current);
            written++;

            for (int i = 1; i < verbs.Length; i++)
            {
                switch (verbs[i])
                {
                    case PathVerb.LineTo:
                        current = Map(source[next++], transform, identity);
                        Append(points, current);
                        written++;
                        break;
                    case PathVerb.QuadTo:
                        Vector2 q1 = Map(source[next++], transform, identity);
                        Vector2 q2 = Map(source[next++], transform, identity);
                        written += AppendQuadratic(current, q1, q2, tolerance, points);
                        current = q2;
                        break;
                    case PathVerb.CubicTo:
                        Vector2 c1 = Map(source[next++], transform, identity);
                        Vector2 c2 = Map(source[next++], transform, identity);
                        Vector2 c3 = Map(source[next++], transform, identity);
                        written += AppendCubic(current, c1, c2, c3, tolerance, points);
                        current = c3;
                        break;
                    default:
                        // Close: the closing segment is implied; nothing is stored for it.
                        break;
                }
            }

            Append(subpaths, new FlatSubpath(start, written - start, subpath.IsClosed));
        }
    }

    private static void ValidateTolerance(float tolerance)
    {
        if (!(tolerance > 0f) || !float.IsFinite(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be positive and finite (FR-DLS-024).");
        }
    }

    private static Vector2 Map(Vector2 point, in Matrix3x2 m, bool identity)
    {
        if (identity)
        {
            return point;
        }

        double x = point.X;
        double y = point.Y;
        double mx = ((x * m.M11) + (y * m.M21)) + m.M31;
        double my = ((x * m.M12) + (y * m.M22)) + m.M32;
        return new Vector2((float)mx, (float)my);
    }

    private static void Append<T>(IBufferWriter<T> writer, T value)
    {
        writer.GetSpan(1)[0] = value;
        writer.Advance(1);
    }

    // The second difference of three points as a Euclidean length, computed in double.
    private static double SecondDifferenceLength(Vector2 a, Vector2 b, Vector2 c)
    {
        double dx = ((double)a.X - (2.0 * b.X)) + c.X;
        double dy = ((double)a.Y - (2.0 * b.Y)) + c.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static int SegmentCount(double factor, double m, float tolerance)
    {
        double n = Math.Ceiling(Math.Sqrt(factor * m / tolerance));
        if (double.IsNaN(n) || double.IsInfinity(m))
        {
            return 1;
        }

        if (n >= MaxSegmentsPerCurve)
        {
            return MaxSegmentsPerCurve;
        }

        return n < 1.0 ? 1 : (int)n;
    }

    private static int QuadraticCount(Vector2 p0, Vector2 p1, Vector2 p2, float tolerance)
    {
        return SegmentCount(0.25, SecondDifferenceLength(p0, p1, p2), tolerance);
    }

    private static int CubicCount(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float tolerance)
    {
        double m = Math.Max(SecondDifferenceLength(p0, p1, p2), SecondDifferenceLength(p1, p2, p3));
        return SegmentCount(0.75, m, tolerance);
    }

    private static int AppendQuadratic(Vector2 p0, Vector2 p1, Vector2 p2, float tolerance, IBufferWriter<Vector2> writer)
    {
        int n = QuadraticCount(p0, p1, p2, tolerance);
        Span<Vector2> output = writer.GetSpan(n);
        for (int i = 1; i < n; i++)
        {
            double t = i / (double)n;
            double ax = p0.X + ((p1.X - (double)p0.X) * t);
            double ay = p0.Y + ((p1.Y - (double)p0.Y) * t);
            double bx = p1.X + ((p2.X - (double)p1.X) * t);
            double by = p1.Y + ((p2.Y - (double)p1.Y) * t);
            double x = ax + ((bx - ax) * t);
            double y = ay + ((by - ay) * t);
            output[i - 1] = new Vector2((float)x, (float)y);
        }

        output[n - 1] = p2;
        writer.Advance(n);
        return n;
    }

    private static int AppendCubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float tolerance, IBufferWriter<Vector2> writer)
    {
        int n = CubicCount(p0, p1, p2, p3, tolerance);
        Span<Vector2> output = writer.GetSpan(n);
        for (int i = 1; i < n; i++)
        {
            double t = i / (double)n;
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

        output[n - 1] = p3;
        writer.Advance(n);
        return n;
    }
}
