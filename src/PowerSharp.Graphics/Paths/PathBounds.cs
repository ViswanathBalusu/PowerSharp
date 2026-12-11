// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Computes the tight bounds of a <see cref="Path"/> from its end points and the extrema of its curves, not from the control
/// points (FR-DLS-021, FR-DLS-025).
/// </summary>
/// <remarks>
/// <para>
/// Each quadratic and cubic segment contributes the roots of its derivative that lie strictly inside the segment, solved per
/// axis in <see cref="double"/> with a numerically stable quadratic formula, so the bounds of a curve touch the curve. Every
/// end point, including the start point of a zero-length subpath, takes part; <see cref="PathVerb.Close"/> adds nothing
/// because its segment returns to a point already included. The bounds are the geometry only: stroke width, caps and joins
/// are not included.
/// </para>
/// <para>
/// The result is rounded outward to <see cref="float"/>: <see cref="RectangleF.Left"/> and <see cref="RectangleF.Top"/> are not
/// above the true minimum, <see cref="RectangleF.Right"/> and <see cref="RectangleF.Bottom"/> not below the true maximum, so a
/// point on the path is always inside the rectangle. Values that are exact in <see cref="float"/> (as for rectangles) are not
/// widened. Only <see cref="Math.Sqrt(double)"/> and arithmetic are used, in a fixed order, so results are identical on every
/// platform. A path without verbs has the default (empty) rectangle.
/// </para>
/// </remarks>
public static class PathBounds
{
    /// <summary>Computes the tight bounds of a path; <see cref="Path.Bounds"/> returns the same value from a per-path cache.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The smallest axis-aligned rectangle (in <see cref="float"/> precision, rounded outward) that contains the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static RectangleF Compute(Path path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Compute(path.Verbs, path.Points, Matrix3x2.Identity);
    }

    /// <summary>
    /// Computes the tight bounds of a path after a transform, from the transformed geometry (FR-DLS-025): the result equals
    /// the bounds of <see cref="PathTransform.Transform(Path, Matrix3x2)"/> of the same arguments, without building that path.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="matrix">The transform, in the row-vector convention of <see cref="Matrix3x2"/> (<c>p' = p × M</c>).</param>
    /// <returns>The smallest axis-aligned rectangle that contains the transformed path, rounded outward.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="matrix"/> has a NaN or infinite entry, or maps a point to a non-finite one.</exception>
    public static RectangleF Compute(Path path, Matrix3x2 matrix)
    {
        ArgumentNullException.ThrowIfNull(path);
        PathTransform.ThrowIfNotFinite(matrix, nameof(matrix));
        return Compute(path.Verbs, path.Points, matrix);
    }

    private static RectangleF Compute(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, Matrix3x2 matrix)
    {
        if (verbs.IsEmpty)
        {
            return default;
        }

        bool identity = matrix == Matrix3x2.Identity;
        var box = new Box(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        Span<double> roots = stackalloc double[2];
        Vector2 current = default;
        int next = 0;
        foreach (PathVerb verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                case PathVerb.LineTo:
                    current = Fetch(points, next++, identity, matrix);
                    box.Include(current);
                    break;
                case PathVerb.QuadTo:
                    {
                        Vector2 control = Fetch(points, next++, identity, matrix);
                        Vector2 end = Fetch(points, next++, identity, matrix);
                        box.Include(end);
                        AddQuadExtrema(ref box, current, control, end);
                        current = end;
                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        Vector2 control1 = Fetch(points, next++, identity, matrix);
                        Vector2 control2 = Fetch(points, next++, identity, matrix);
                        Vector2 end = Fetch(points, next++, identity, matrix);
                        box.Include(end);
                        AddCubicExtrema(ref box, roots, current, control1, control2, end);
                        current = end;
                        break;
                    }

                default:
                    break;
            }
        }

        return box.ToRectangle();
    }

    private static Vector2 Fetch(ReadOnlySpan<Vector2> points, int index, bool identity, Matrix3x2 matrix)
    {
        Vector2 point = points[index];
        return identity ? point : PathTransform.TransformPoint(point, matrix);
    }

    // The derivative of a quadratic is linear: B'(t) = 2 ((p1 - p0) + t (p0 - 2 p1 + p2)), zero at t = (p0 - p1) / (p0 - 2 p1 + p2).
    private static void AddQuadExtrema(ref Box box, Vector2 p0, Vector2 p1, Vector2 p2)
    {
        double tx = QuadRoot(p0.X, p1.X, p2.X);
        if (tx > 0.0 && tx < 1.0)
        {
            box.IncludeX(QuadAt(p0.X, p1.X, p2.X, tx));
        }

        double ty = QuadRoot(p0.Y, p1.Y, p2.Y);
        if (ty > 0.0 && ty < 1.0)
        {
            box.IncludeY(QuadAt(p0.Y, p1.Y, p2.Y, ty));
        }
    }

    private static double QuadRoot(double p0, double p1, double p2)
    {
        double denominator = p0 - (2.0 * p1) + p2;
        return denominator == 0.0 ? double.NaN : (p0 - p1) / denominator;
    }

    private static double QuadAt(double p0, double p1, double p2, double t)
    {
        double u = 1.0 - t;
        return (u * u * p0) + (2.0 * u * t * p1) + (t * t * p2);
    }

    private static void AddCubicExtrema(ref Box box, Span<double> roots, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        int count = CubicRoots(p0.X, p1.X, p2.X, p3.X, roots);
        for (int i = 0; i < count; i++)
        {
            if (roots[i] > 0.0 && roots[i] < 1.0)
            {
                box.IncludeX(CubicAt(p0.X, p1.X, p2.X, p3.X, roots[i]));
            }
        }

        count = CubicRoots(p0.Y, p1.Y, p2.Y, p3.Y, roots);
        for (int i = 0; i < count; i++)
        {
            if (roots[i] > 0.0 && roots[i] < 1.0)
            {
                box.IncludeY(CubicAt(p0.Y, p1.Y, p2.Y, p3.Y, roots[i]));
            }
        }
    }

    // Roots of the derivative of a cubic, a t^2 + b t + c with a = 3 (-p0 + 3 p1 - 3 p2 + p3), b = 6 (p0 - 2 p1 + p2),
    // c = 3 (p1 - p0). The stable form q = -(b + sign(b) sqrt(disc)) / 2, t = q / a and c / q avoids cancellation when a or c is small.
    private static int CubicRoots(double p0, double p1, double p2, double p3, Span<double> roots)
    {
        double a = 3.0 * (-p0 + (3.0 * p1) - (3.0 * p2) + p3);
        double b = 6.0 * (p0 - (2.0 * p1) + p2);
        double c = 3.0 * (p1 - p0);
        if (a == 0.0)
        {
            if (b == 0.0)
            {
                return 0;
            }

            roots[0] = -c / b;
            return 1;
        }

        double discriminant = (b * b) - (4.0 * a * c);
        if (discriminant < 0.0)
        {
            return 0;
        }

        double root = Math.Sqrt(discriminant);
        double q = -0.5 * (b >= 0.0 ? b + root : b - root);
        roots[0] = q / a;
        if (q == 0.0)
        {
            return 1;
        }

        roots[1] = c / q;
        return 2;
    }

    private static double CubicAt(double p0, double p1, double p2, double p3, double t)
    {
        double u = 1.0 - t;
        return (u * u * u * p0) + (3.0 * u * u * t * p1) + (3.0 * u * t * t * p2) + (t * t * t * p3);
    }

    private static float RoundDown(double value)
    {
        float rounded = (float)value;
        return rounded > value ? MathF.BitDecrement(rounded) : rounded;
    }

    private static float RoundUp(double value)
    {
        float rounded = (float)value;
        return rounded < value ? MathF.BitIncrement(rounded) : rounded;
    }

    // The extent along one axis: the float width must reach the upper edge when added to the lower one.
    private static float Extent(float low, float high)
    {
        float extent = (float)((double)high - low);
        while (low + extent < high)
        {
            extent = MathF.BitIncrement(extent);
        }

        return extent;
    }

    private struct Box
    {
        private double _minX;
        private double _minY;
        private double _maxX;
        private double _maxY;

        public Box(double minX, double minY, double maxX, double maxY)
        {
            _minX = minX;
            _minY = minY;
            _maxX = maxX;
            _maxY = maxY;
        }

        public void Include(Vector2 point)
        {
            IncludeX(point.X);
            IncludeY(point.Y);
        }

        public void IncludeX(double x)
        {
            _minX = Math.Min(_minX, x);
            _maxX = Math.Max(_maxX, x);
        }

        public void IncludeY(double y)
        {
            _minY = Math.Min(_minY, y);
            _maxY = Math.Max(_maxY, y);
        }

        public readonly RectangleF ToRectangle()
        {
            float left = RoundDown(_minX);
            float top = RoundDown(_minY);
            float right = RoundUp(_maxX);
            float bottom = RoundUp(_maxY);
            return new RectangleF(left, top, Extent(left, right), Extent(top, bottom));
        }
    }
}
