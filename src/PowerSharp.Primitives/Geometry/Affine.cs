// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// Builders and helpers for two-dimensional affine transforms stored as <see cref="Matrix3x2"/> (FR-CORE-089 to
/// FR-CORE-092 and FR-CORE-094).
/// </summary>
/// <remarks>
/// <para>
/// The convention is the one of <see cref="Matrix3x2"/>: row vectors, <c>p' = p × M</c>, that is
/// <c>x' = x·M11 + y·M21 + M31</c> and <c>y' = x·M12 + y·M22 + M32</c>. Matrices compose left to right: in
/// <c>A × B</c> the transform <c>A</c> is applied first. Page space is y-down, so a positive rotation turns clockwise
/// on screen, like the DrawingML <c>rot</c> attribute.
/// </para>
/// <para>
/// Every entry is computed in double precision with a fixed order of operations (no fused multiply-add) and converted
/// to <see cref="float"/> once, so the results are identical on every platform. Entries that would be negative zero
/// are returned as positive zero.
/// </para>
/// </remarks>
public static partial class Affine
{
    /// <summary>The determinant magnitude below which a matrix is treated as singular by <see cref="TryInvert(Matrix3x2, out Matrix3x2)"/> (1e-12).</summary>
    public const double SingularDeterminantThreshold = 1e-12;

    /// <summary>
    /// Builds the matrix of a clockwise rotation in y-down page space about <paramref name="center"/>
    /// (FR-CORE-089). A point to the right of the center moves downward for a positive angle.
    /// </summary>
    /// <remarks>
    /// The sine and cosine come from <see cref="Angle.SinCos"/>, which is exact for every multiple of 90 degrees, so
    /// the linear part of a quarter-turn rotation contains only 0, 1 and -1. The translation is
    /// <c>c - c·R</c>, evaluated in double precision.
    /// </remarks>
    /// <param name="angle">The clockwise rotation.</param>
    /// <param name="center">The fixed point of the rotation.</param>
    /// <returns>The rotation matrix; <c>M11 = cos</c>, <c>M12 = sin</c>, <c>M21 = -sin</c>, <c>M22 = cos</c>.</returns>
    public static Matrix3x2 Rotation(Angle angle, PointF center)
    {
        (double sin, double cos) = angle.SinCos();
        double cx = center.X;
        double cy = center.Y;
        double tx = (cx - (cx * cos)) + (cy * sin);
        double ty = (cy - (cx * sin)) - (cy * cos);
        return new Matrix3x2(Entry(cos), Entry(sin), Entry(0.0 - sin), Entry(cos), Entry(tx), Entry(ty));
    }

    /// <summary>
    /// Builds the matrix that mirrors about the vertical line through <paramref name="center"/> for a horizontal flip and
    /// about the horizontal line through it for a vertical flip (FR-CORE-090).
    /// </summary>
    /// <param name="horizontal"><see langword="true"/> to mirror left and right (negate x about the center).</param>
    /// <param name="vertical"><see langword="true"/> to mirror top and bottom (negate y about the center).</param>
    /// <param name="center">A point on both mirror lines.</param>
    /// <returns>The flip matrix; the identity when neither flag is set.</returns>
    public static Matrix3x2 Flip(bool horizontal, bool vertical, PointF center)
    {
        double sx = horizontal ? -1.0 : 1.0;
        double sy = vertical ? -1.0 : 1.0;
        double tx = center.X * (1.0 - sx);
        double ty = center.Y * (1.0 - sy);
        return new Matrix3x2(Entry(sx), 0f, 0f, Entry(sy), Entry(tx), Entry(ty));
    }

    /// <summary>
    /// Builds the matrix that scales and translates <paramref name="source"/> onto <paramref name="destination"/>: the
    /// top-left corner maps to the top-left corner and the bottom-right corner to the bottom-right corner (FR-CORE-091).
    /// </summary>
    /// <remarks>
    /// The scale factors are <c>destination.Width / source.Width</c> and <c>destination.Height / source.Height</c> and
    /// may be negative or zero (a mirrored or collapsed destination). A negative extent maps its edges in the stored order.
    /// </remarks>
    /// <param name="source">The rectangle to map from; its width and height must be non-zero and finite.</param>
    /// <param name="destination">The rectangle to map onto.</param>
    /// <returns>The matrix with no rotation or skew.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> has a zero width or height, or a component that is NaN or infinite.</exception>
    public static Matrix3x2 RectToRect(RectangleF source, RectangleF destination)
    {
        if (source.Width == 0f || source.Height == 0f || !source.IsFinite)
        {
            throw new ArgumentException("The source rectangle must have a non-zero width and height and finite components.", nameof(source));
        }

        double sx = (double)destination.Width / source.Width;
        double sy = (double)destination.Height / source.Height;
        double tx = destination.X - (sx * source.X);
        double ty = destination.Y - (sy * source.Y);
        return new Matrix3x2(Entry(sx), 0f, 0f, Entry(sy), Entry(tx), Entry(ty));
    }

    /// <summary>Returns the axis-aligned bounding box of the four transformed corners of a rectangle (FR-CORE-092).</summary>
    /// <remarks>
    /// The corners are the top-left, top-right, bottom-right and bottom-left corners of <paramref name="rect"/> as stored
    /// (so a negative extent gives the same box as its normalized form). The corners are transformed and compared in
    /// double precision and the box is converted to <see cref="float"/> once. NaN components propagate into the result.
    /// </remarks>
    /// <param name="rect">The rectangle to transform.</param>
    /// <param name="m">The matrix to apply.</param>
    /// <returns>The bounding box; its width and height are never negative unless a component is NaN.</returns>
    public static RectangleF TransformBounds(RectangleF rect, Matrix3x2 m)
    {
        double left = rect.X;
        double top = rect.Y;
        double right = left + rect.Width;
        double bottom = top + rect.Height;

        (double x0, double y0) = TransformPoint(left, top, m);
        (double x1, double y1) = TransformPoint(right, top, m);
        (double x2, double y2) = TransformPoint(right, bottom, m);
        (double x3, double y3) = TransformPoint(left, bottom, m);

        double minX = Math.Min(Math.Min(x0, x1), Math.Min(x2, x3));
        double maxX = Math.Max(Math.Max(x0, x1), Math.Max(x2, x3));
        double minY = Math.Min(Math.Min(y0, y1), Math.Min(y2, y3));
        double maxY = Math.Max(Math.Max(y0, y1), Math.Max(y2, y3));
        return new RectangleF((float)minX, (float)minY, (float)(maxX - minX), (float)(maxY - minY));
    }

    /// <summary>Inverts a matrix, or reports that it cannot be inverted (FR-CORE-094).</summary>
    /// <remarks>
    /// The determinant of the linear part, <c>M11·M22 - M12·M21</c>, is computed in double precision. The matrix is
    /// singular when its absolute value is below <see cref="SingularDeterminantThreshold"/> (1e-12) or is NaN; no
    /// infinity or NaN is ever produced from a finite matrix.
    /// </remarks>
    /// <param name="m">The matrix to invert.</param>
    /// <param name="inverse">The inverse when the method returns <see langword="true"/>; the all-zero matrix otherwise.</param>
    /// <returns><see langword="true"/> when <paramref name="m"/> was inverted; <see langword="false"/> when it is singular.</returns>
    public static bool TryInvert(Matrix3x2 m, out Matrix3x2 inverse)
    {
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        double e = m.M31;
        double f = m.M32;
        double det = (a * d) - (b * c);
        if (!(Math.Abs(det) >= SingularDeterminantThreshold))
        {
            inverse = default;
            return false;
        }

        double ia = d / det;
        double ib = (0.0 - b) / det;
        double ic = (0.0 - c) / det;
        double id = a / det;
        double ie = ((c * f) - (d * e)) / det;
        double iff = ((b * e) - (a * f)) / det;
        var result = new Matrix3x2(Entry(ia), Entry(ib), Entry(ic), Entry(id), Entry(ie), Entry(iff));
        if (!float.IsFinite(result.M11) || !float.IsFinite(result.M12) || !float.IsFinite(result.M21)
            || !float.IsFinite(result.M22) || !float.IsFinite(result.M31) || !float.IsFinite(result.M32))
        {
            inverse = default;
            return false;
        }

        inverse = result;
        return true;
    }

    // Converts a double entry to float once; adding +0.0 turns negative zero into positive zero.
    private static float Entry(double value)
    {
        return (float)(value + 0.0);
    }

    private static (double X, double Y) TransformPoint(double x, double y, Matrix3x2 m)
    {
        double tx = (x * m.M11) + (y * m.M21) + m.M31;
        double ty = (x * m.M12) + (y * m.M22) + m.M32;
        return (tx, ty);
    }
}
