// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Sizes, radii, bounds and lengths of a motion path are fractions of the slide, not Length values.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// The smallest rectangle, in fractions of the slide width and height, that holds every point that a path visits (<see cref="MotionPath.Bounds"/>,
/// spec 20 FR-ANI-234). The top is the smaller y: y grows downward on a slide.
/// </summary>
/// <param name="Left">The smallest x.</param>
/// <param name="Top">The smallest y.</param>
/// <param name="Right">The largest x.</param>
/// <param name="Bottom">The largest y.</param>
public readonly record struct MotionPathBounds(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Gets the horizontal extent, <see cref="Right"/> minus <see cref="Left"/>.</summary>
    public double Width => Right - Left;

    /// <summary>Gets the vertical extent, <see cref="Bottom"/> minus <see cref="Top"/>.</summary>
    public double Height => Bottom - Top;
}

/// <summary>An affine map of the plane in the row-vector convention of <see cref="Matrix3x2"/>, in double precision.</summary>
/// <param name="M11">The factor from x to x.</param>
/// <param name="M12">The factor from x to y.</param>
/// <param name="M21">The factor from y to x.</param>
/// <param name="M22">The factor from y to y.</param>
/// <param name="Dx">The translation in x.</param>
/// <param name="Dy">The translation in y.</param>
internal readonly record struct PathAffine(double M11, double M12, double M21, double M22, double Dx, double Dy)
{
    internal bool HasTranslation => Dx != 0.0 || Dy != 0.0;

    internal bool IsFinite =>
        double.IsFinite(M11) && double.IsFinite(M12) && double.IsFinite(M21) && double.IsFinite(M22) && double.IsFinite(Dx) && double.IsFinite(Dy);

    /// <summary>Maps a position. Adding zero turns a negative zero into a positive one, so that no path text has <c>-0</c>.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The mapped point.</returns>
    internal SlidePoint Map(SlidePoint point)
    {
        return new SlidePoint((point.X * M11) + (point.Y * M21) + Dx + 0.0, (point.X * M12) + (point.Y * M22) + Dy + 0.0);
    }

    /// <summary>Maps an offset, which a translation does not move.</summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The mapped offset.</returns>
    internal SlidePoint MapOffset(SlidePoint offset)
    {
        return new SlidePoint((offset.X * M11) + (offset.Y * M21) + 0.0, (offset.X * M12) + (offset.Y * M22) + 0.0);
    }
}

public sealed partial class MotionPath
{
    /// <summary>
    /// Gets the smallest rectangle that holds every point the path visits: the end of every move and line, and the whole of every curve,
    /// including the places where a curve reaches beyond its end points but not the control points themselves. A path without points has
    /// the bounds of the single point (0, 0). The bounds are computed from the path on every call and are limited like every geometry of
    /// the path to ±1e9.
    /// </summary>
    public MotionPathBounds Bounds
    {
        get
        {
            ResolvedSegment[] segments = MotionPathResolver.Resolve(this, out _);
            var tracker = new BoundsTracker();
            for (int i = 0; i < segments.Length; i++)
            {
                ResolvedSegment segment = segments[i];
                switch (segment.Kind)
                {
                    case ResolvedKind.Move:
                        tracker.Add(segment.End);
                        break;
                    case ResolvedKind.Curve:
                        tracker.Add(segment.Start);
                        tracker.Add(segment.End);
                        tracker.AddCurveExtrema(segment);
                        break;
                    default:
                        // The start of a line is the current point, which the segment before it visited; for the first segment it is the origin.
                        tracker.Add(segment.Start);
                        tracker.Add(segment.End);
                        break;
                }
            }

            return tracker.Result;
        }
    }

    /// <summary>
    /// Returns the path that visits the same points in the opposite direction (FR-ANI-234): the sub-paths in the opposite order, each
    /// from its end to its start, with the control points of every curve swapped. A closed sub-path starts and ends at its start and
    /// goes around the other way. The result has absolute coordinates only (a relative path is resolved first), ends with an end command
    /// when this path has one, and keeps nothing that follows an end command. The path is reversed where it is: it is not moved to start
    /// at the origin again. Point types (<c>ptsTypes</c>) are not part of the path; when all points are of one type, the text stays valid.
    /// </summary>
    /// <returns>The reversed path.</returns>
    public MotionPath Reverse()
    {
        ResolvedSegment[] resolved = MotionPathResolver.Resolve(this, out bool hasEnd);
        List<SubPath> subpaths = SplitSubPaths(resolved);
        var segments = new List<MotionPathSegment>();
        for (int s = subpaths.Count - 1; s >= 0; s--)
        {
            SubPath sub = subpaths[s];
            List<ResolvedSegment> chain = sub.Segments;
            if (sub.Closed && chain.Count > 0 && chain[^1].End != sub.Start)
            {
                // The closing line of a closed sub-path is a segment of its own when reversed.
                SlidePoint last = chain[^1].End;
                chain.Add(new ResolvedSegment(ResolvedKind.Line, last, last, sub.Start, sub.Start));
            }

            SlidePoint newStart = chain.Count == 0 ? sub.Start : chain[^1].End;
            segments.Add(MotionPathSegment.MoveTo(newStart));
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                ResolvedSegment segment = chain[i];
                segments.Add(segment.Kind == ResolvedKind.Curve
                    ? MotionPathSegment.CurveTo(segment.Control2, segment.Control1, segment.Start)
                    : MotionPathSegment.LineTo(segment.Start));
            }

            if (sub.Closed)
            {
                segments.Add(MotionPathSegment.Close());
            }
        }

        if (hasEnd || segments.Count == 0)
        {
            segments.Add(MotionPathSegment.End());
        }

        return Create(segments);
    }

    /// <summary>
    /// Returns the path with every point mapped by an affine transform (FR-ANI-234). Absolute points are moved, scaled, rotated and
    /// sheared; relative offsets, which a translation cannot change, get only the linear part, so that segments stay relative. A
    /// relative first segment is measured from the origin, so it is written as an absolute one when the matrix moves the origin.
    /// </summary>
    /// <remarks>The matrix has single-precision elements, and so has the result of a rotation or a scale by a number that has no exact single-precision form; <see cref="MotionPathGeometry.Rotate(MotionPath, SlidePoint, Angle)"/> and <see cref="MotionPathGeometry.Scale(MotionPath, double, double)"/> work in double precision.</remarks>
    /// <param name="matrix">The matrix, in the row-vector convention of <see cref="Matrix3x2"/>: x' = x·M11 + y·M21 + M31.</param>
    /// <returns>The transformed path.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An element of <paramref name="matrix"/> is NaN or infinite, or a transformed coordinate is.</exception>
    public MotionPath Transform(Matrix3x2 matrix)
    {
        var affine = new PathAffine(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32);
        if (!affine.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(matrix), matrix, "A transform needs finite elements.");
        }

        return Transform(affine);
    }

    /// <summary>Maps every point of the path by an affine map; see <see cref="Transform(Matrix3x2)"/>.</summary>
    /// <param name="affine">The finite map.</param>
    /// <returns>The transformed path.</returns>
    internal MotionPath Transform(PathAffine affine)
    {
        var segments = new List<MotionPathSegment>(_segments.Length);
        for (int i = 0; i < _segments.Length; i++)
        {
            MotionPathSegment segment = _segments[i];
            if (segment.Points.Count == 0)
            {
                segments.Add(segment);
                continue;
            }

            // The first segment is measured from the origin, which the map moves; an offset from the origin is a position.
            bool relative = segment.IsRelative && !(i == 0 && affine.HasTranslation);
            var points = new SlidePoint[segment.Points.Count];
            for (int p = 0; p < points.Length; p++)
            {
                points[p] = relative ? affine.MapOffset(segment.Points[p]) : affine.Map(segment.Points[p]);
            }

            segments.Add(segment.Command switch
            {
                MotionPathCommand.MoveTo => MotionPathSegment.MoveTo(points[0], relative),
                MotionPathCommand.LineTo => MotionPathSegment.LineTo(points[0], relative),
                _ => MotionPathSegment.CurveTo(points[0], points[1], points[2], relative),
            });
        }

        return Create(segments);
    }

    private static List<SubPath> SplitSubPaths(ResolvedSegment[] resolved)
    {
        var subpaths = new List<SubPath>();
        SubPath? current = null;
        foreach (ResolvedSegment segment in resolved)
        {
            switch (segment.Kind)
            {
                case ResolvedKind.Move:
                    current = new SubPath(segment.End);
                    subpaths.Add(current);
                    break;
                case ResolvedKind.Close:
                    if (current is null)
                    {
                        current = new SubPath(segment.Start);
                        subpaths.Add(current);
                    }

                    current.Closed = true;
                    break;
                default:
                    // A drawing segment after a close starts a new sub-path at the point that the close went back to.
                    if (current is null || current.Closed)
                    {
                        current = new SubPath(segment.Start);
                        subpaths.Add(current);
                    }

                    current.Segments.Add(segment);
                    break;
            }
        }

        return subpaths;
    }

    private sealed class SubPath(SlidePoint start)
    {
        internal SlidePoint Start { get; } = start;

        internal bool Closed { get; set; }

        internal List<ResolvedSegment> Segments { get; } = [];
    }

    // The bounds of the points that are added, with the exact extrema of cubic curves.
    private struct BoundsTracker
    {
        private bool _any;
        private double _left;
        private double _top;
        private double _right;
        private double _bottom;

        internal readonly MotionPathBounds Result => _any ? new MotionPathBounds(_left, _top, _right, _bottom) : default;

        internal void Add(SlidePoint point)
        {
            if (!_any)
            {
                _any = true;
                _left = _right = point.X;
                _top = _bottom = point.Y;
                return;
            }

            _left = Math.Min(_left, point.X);
            _right = Math.Max(_right, point.X);
            _top = Math.Min(_top, point.Y);
            _bottom = Math.Max(_bottom, point.Y);
        }

        // The extrema of a coordinate of a cubic are at the roots in (0, 1) of its derivative, a quadratic in t.
        internal void AddCurveExtrema(in ResolvedSegment curve)
        {
            Span<double> roots = stackalloc double[4];
            int count = CubicExtrema(curve.Start.X, curve.Control1.X, curve.Control2.X, curve.End.X, roots[..2]);
            count += CubicExtrema(curve.Start.Y, curve.Control1.Y, curve.Control2.Y, curve.End.Y, roots.Slice(count, 2));
            for (int i = 0; i < count; i++)
            {
                Add(PointOnCurve(curve, roots[i]));
            }
        }

        private static int CubicExtrema(double p0, double p1, double p2, double p3, Span<double> roots)
        {
            // B'(t) / 3 = a t^2 + b t + c with the differences of the control points.
            double d0 = p1 - p0;
            double d1 = p2 - p1;
            double d2 = p3 - p2;
            double a = d0 - (2.0 * d1) + d2;
            double b = 2.0 * (d1 - d0);
            double c = d0;
            int count = 0;
            if (Math.Abs(a) < 1e-14 * (Math.Abs(b) + Math.Abs(c) + 1e-300))
            {
                if (b != 0.0)
                {
                    count = AddRoot(-c / b, roots, count);
                }

                return count;
            }

            double discriminant = (b * b) - (4.0 * a * c);
            if (discriminant < 0.0)
            {
                return 0;
            }

            double root = Math.Sqrt(discriminant);

            // The stable form of the quadratic formula: no cancellation between b and the root.
            double q = -0.5 * (b + (b < 0.0 ? -root : root));
            count = AddRoot(q / a, roots, count);
            if (q != 0.0)
            {
                count = AddRoot(c / q, roots, count);
            }

            return count;
        }

        private static int AddRoot(double t, Span<double> roots, int count)
        {
            if (t > 0.0 && t < 1.0 && count < roots.Length)
            {
                roots[count] = t;
                return count + 1;
            }

            return count;
        }

        private static SlidePoint PointOnCurve(in ResolvedSegment curve, double t)
        {
            double u = 1.0 - t;
            double w0 = u * u * u;
            double w1 = 3.0 * u * u * t;
            double w2 = 3.0 * u * t * t;
            double w3 = t * t * t;
            return new SlidePoint(
                (w0 * curve.Start.X) + (w1 * curve.Control1.X) + (w2 * curve.Control2.X) + (w3 * curve.End.X),
                (w0 * curve.Start.Y) + (w1 * curve.Control1.Y) + (w2 * curve.Control2.Y) + (w3 * curve.End.Y));
        }
    }
}
