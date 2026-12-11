// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Answers whether a point is inside a filled path or on a stroked path (spec 03 section 4.4, FR-DLS-029), for vision marks,
/// link regions and lint. Curves are flattened first, so both answers are exact for the polyline and within the tolerance of
/// the curve.
/// </summary>
/// <remarks>
/// <para>
/// <b>Fill.</b> <see cref="ContainsPoint(Path, Vector2, FillRule, float)"/> computes the winding number of the flattened path
/// around the point, counting every subpath as closed as a fill does. A point whose distance from the flattened outline is at
/// most the tolerance is inside whatever the winding number says, so points on edges, which rounding would decide at random,
/// always hit and the tolerance doubles as the pick radius.
/// </para>
/// <para>
/// <b>Stroke.</b> <see cref="IsOnStroke(Path, StrokeStyle, Vector2, float)"/> measures the distance from the point to the
/// flattened centerline, including the closing segment of closed subpaths, and hits when it is at most half the width plus the
/// tolerance; a hairline hits at the tolerance alone. The test treats every cap and join as round and ignores the dash pattern,
/// so a dashed line is hit along its whole length: it is a superset of the drawn stroke for round joins and caps, and misses
/// only the tips of miter joins and square caps beyond half a width. A zero-length subpath hits only with a round or square
/// cap, as the stroker draws nothing for it otherwise (FR-DLS-022).
/// </para>
/// <para>
/// <b>Space and cost.</b> The path, the point and the tolerance share one space, user space or device space as the caller
/// chooses. Arithmetic is in <see cref="double"/>. Flattening uses per-thread scratch buffers, so a call allocates nothing after
/// warm-up (NFR-DLS-003).
/// </para>
/// </remarks>
public static class HitTester
{
    /// <summary>Tells whether a point is inside a filled path.</summary>
    /// <param name="path">The path to test; open subpaths are filled as if closed.</param>
    /// <param name="point">The point, in the space of the path.</param>
    /// <param name="fillRule">The rule that decides which points are inside.</param>
    /// <param name="tolerance">The flattening tolerance and pick radius around the outline, in the space of the path; it must be positive and finite.</param>
    /// <returns><see langword="true"/> when the winding number of the flattened path around the point satisfies <paramref name="fillRule"/>, or the point is within <paramref name="tolerance"/> of the outline. A point that is not finite is never inside.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fillRule"/> is not a defined value, or <paramref name="tolerance"/> is not positive and finite.</exception>
    public static bool ContainsPoint(Path path, Vector2 point, FillRule fillRule, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)fillRule > (uint)FillRule.EvenOdd)
        {
            throw new ArgumentOutOfRangeException(nameof(fillRule), fillRule, "FillRule is not a defined value.");
        }

        ValidateTolerance(tolerance);
        if (path.IsEmpty || !float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            return false;
        }

        ArrayBufferWriter<Vector2> points = PathScratch.RentPoints();
        ArrayBufferWriter<FlatSubpath> subpaths = PathScratch.RentSubpaths();
        try
        {
            Flattener.Flatten(path, tolerance, points, subpaths);
            return ContainsPoint(points.WrittenSpan, subpaths.WrittenSpan, point, fillRule, tolerance);
        }
        finally
        {
            PathScratch.ReturnPoints(points);
            PathScratch.ReturnSubpaths(subpaths);
        }
    }

    /// <summary>Tells whether a point lies on a stroked path.</summary>
    /// <param name="path">The path whose centerline is stroked.</param>
    /// <param name="style">The stroke style; its width, hairline status and cap are used.</param>
    /// <param name="point">The point, in the space of the path.</param>
    /// <param name="tolerance">The flattening tolerance and extra pick distance, in the space of the path; it must be positive and finite. A hairline hits within this distance alone.</param>
    /// <returns><see langword="true"/> when the distance from the point to the flattened centerline is at most half the stroke width plus <paramref name="tolerance"/>. A point that is not finite is never on the stroke.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static bool IsOnStroke(Path path, StrokeStyle style, Vector2 point, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        ValidateTolerance(tolerance);
        if (path.IsEmpty || !float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            return false;
        }

        double reach = (style.Width * 0.5) + tolerance;
        ArrayBufferWriter<Vector2> points = PathScratch.RentPoints();
        ArrayBufferWriter<FlatSubpath> subpaths = PathScratch.RentSubpaths();
        try
        {
            Flattener.Flatten(path, tolerance, points, subpaths);
            return IsWithin(points.WrittenSpan, subpaths.WrittenSpan, point, reach, style.Cap != StrokeCap.Flat);
        }
        finally
        {
            PathScratch.ReturnPoints(points);
            PathScratch.ReturnSubpaths(subpaths);
        }
    }

    private static bool ContainsPoint(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> subpaths, Vector2 point, FillRule fillRule, float tolerance)
    {
        double px = point.X;
        double py = point.Y;
        double toleranceSquared = (double)tolerance * tolerance;
        int winding = 0;
        foreach (FlatSubpath subpath in subpaths)
        {
            ReadOnlySpan<Vector2> pts = points.Slice(subpath.Start, subpath.Count);
            if (pts.Length < 2 || IsPoint(pts))
            {
                // A subpath whose points coincide fills nothing.
                continue;
            }

            Vector2 previous = pts[^1];
            foreach (Vector2 current in pts)
            {
                // The edge runs from previous to current; the closing edge comes first.
                if (DistanceSquaredToSegment(px, py, previous, current) <= toleranceSquared)
                {
                    return true;
                }

                if (previous.Y <= point.Y)
                {
                    if (current.Y > point.Y && IsLeft(previous, current, px, py) > 0.0)
                    {
                        winding++;
                    }
                }
                else if (current.Y <= point.Y && IsLeft(previous, current, px, py) < 0.0)
                {
                    winding--;
                }

                previous = current;
            }
        }

        return fillRule == FillRule.NonZero ? winding != 0 : (winding & 1) != 0;
    }

    private static bool IsWithin(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> subpaths, Vector2 point, double reach, bool capsDrawZeroLength)
    {
        double px = point.X;
        double py = point.Y;
        double reachSquared = reach * reach;
        foreach (FlatSubpath subpath in subpaths)
        {
            ReadOnlySpan<Vector2> pts = points.Slice(subpath.Start, subpath.Count);
            if (IsPoint(pts))
            {
                // A zero-length subpath is a dot with a round cap and a square with a square cap, and nothing with a flat cap.
                if (capsDrawZeroLength && DistanceSquaredToSegment(px, py, pts[0], pts[0]) <= reachSquared)
                {
                    return true;
                }

                continue;
            }

            for (int i = 0; i + 1 < pts.Length; i++)
            {
                if (DistanceSquaredToSegment(px, py, pts[i], pts[i + 1]) <= reachSquared)
                {
                    return true;
                }
            }

            if (subpath.IsClosed && DistanceSquaredToSegment(px, py, pts[^1], pts[0]) <= reachSquared)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPoint(ReadOnlySpan<Vector2> pts)
    {
        for (int i = 1; i < pts.Length; i++)
        {
            if (pts[i] != pts[0])
            {
                return false;
            }
        }

        return true;
    }

    // Positive when (px, py) is left of the directed edge a -> b.
    private static double IsLeft(Vector2 a, Vector2 b, double px, double py)
    {
        return (((double)b.X - a.X) * (py - a.Y)) - ((px - a.X) * ((double)b.Y - a.Y));
    }

    private static double DistanceSquaredToSegment(double px, double py, Vector2 a, Vector2 b)
    {
        double dx = (double)b.X - a.X;
        double dy = (double)b.Y - a.Y;
        double ex = px - a.X;
        double ey = py - a.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared > 0.0 ? ((ex * dx) + (ey * dy)) / lengthSquared : 0.0;
        t = t < 0.0 ? 0.0 : (t > 1.0 ? 1.0 : t);
        double fx = ex - (dx * t);
        double fy = ey - (dy * t);
        return (fx * fx) + (fy * fy);
    }

    private static void ValidateTolerance(float tolerance)
    {
        if (!(tolerance > 0f) || !float.IsFinite(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be positive and finite (FR-DLS-029).");
        }
    }
}
