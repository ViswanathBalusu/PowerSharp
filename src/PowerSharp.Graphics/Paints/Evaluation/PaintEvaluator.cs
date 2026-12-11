// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The reference evaluator of paints (spec 03 section 6.5, FR-DLS-033, FR-DLS-034, FR-DLS-032): it returns the color of a paint at
/// a point, and the managed rasterizer, the raster islands and the native core are compared against it (TR-DLS-005).
/// </summary>
/// <remarks>
/// <para>
/// This type handles <see cref="SolidPaint"/>, <see cref="LinearGradientPaint"/>, <see cref="RadialGradientPaint"/>,
/// <see cref="SweepGradientPaint"/> (<see cref="SweepShading"/>), <see cref="RectGradientPaint"/> (<see cref="RectGradient"/>) and <see cref="ShapeGradientPaint"/> (<see cref="ShapeGradient"/>).
/// A shape gradient needs the path its <see cref="ShapeGradientPaint.Boundary"/> refers to, which the paint does not
/// hold, so it is evaluated by <see cref="Evaluate(Paint, PointF, Path)"/>; the overload without the path raises
/// <see cref="NotSupportedException"/> for it. <see cref="PatternPaint"/> and <see cref="ImagePaint"/> are evaluated by
/// <see cref="PatternEvaluator"/> and <see cref="ImagePaintEvaluator"/>: they need what the paint does not hold (the content of the
/// tile, the pixels of the image and the painted area), so this type raises <see cref="NotSupportedException"/> for them.
/// </para>
/// <para>
/// The point is in the space of the command that uses the paint, which is the space the paint transform maps into: page space
/// when the command has no current transform. The evaluator maps it into paint space with the inverse of the paint transform and
/// evaluates the paint there. A paint transform that cannot be inverted (the rule of
/// <see cref="Affine.TryInvert(Matrix3x2, out Matrix3x2)"/> that the builder uses for <c>PS0304</c>) draws nothing (FR-DLS-037):
/// every point is transparent black, also for a single-stop gradient. A gradient evaluated at a point with a NaN or
/// infinite coordinate gives transparent black, too.
/// </para>
/// <para>
/// The result has straight alpha and gamma-encoded sRGB components, like <see cref="ColorF"/> everywhere in the display list.
/// Computation is in double precision in a fixed operation order and rounds to float once (see <see cref="GradientRamp"/>), so
/// the result is deterministic and is the value other implementations are measured against, within their own precision.
/// Geometry that has no direction or leaves a point uncovered is defined by <see cref="AxialShading"/> and
/// <see cref="RadialShading"/>. The evaluator keeps no state and is safe to call from any number of threads; it prepares the
/// stops on every call, so a caller that evaluates millions of points should expect that cost.
/// </para>
/// </remarks>
internal static class PaintEvaluator
{
    /// <summary>Gets the color of a paint at a point, with straight alpha.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="pagePoint">The point in the space of the command that uses the paint (see the remarks of the type).</param>
    /// <returns>The straight-alpha color; transparent black where the paint draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The paint is of a kind that this evaluator does not handle yet.</exception>
    internal static ColorF Evaluate(Paint paint, PointF pagePoint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (paint is ShapeGradientPaint)
        {
            throw new NotSupportedException("A shape gradient needs the path of its boundary; use the overload that takes it.");
        }

        return Evaluate(paint, pagePoint, null);
    }

    /// <summary>Gets the color of a paint at a point, with straight alpha, for a paint that may need the path of its shape.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="pagePoint">The point in the space of the command that uses the paint (see the remarks of the type).</param>
    /// <param name="shapeBoundary">
    /// The path that <see cref="ShapeGradientPaint.Boundary"/> of <paramref name="paint"/> refers to, in paint space. It is
    /// required for a shape gradient and ignored for every other kind. It is flattened and indexed on every call, so a caller that
    /// evaluates many points should prepare a <see cref="ShapeGradient"/> instead.
    /// </param>
    /// <returns>The straight-alpha color; transparent black where the paint draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>, or <paramref name="paint"/> is a shape gradient and <paramref name="shapeBoundary"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The paint is of a kind that this evaluator does not handle yet.</exception>
    internal static ColorF Evaluate(Paint paint, PointF pagePoint, Path? shapeBoundary)
    {
        ArgumentNullException.ThrowIfNull(paint);
        switch (paint)
        {
            case SolidPaint solid:
                return solid.Color;
            case LinearGradientPaint linear:
                if (!TryToPaintSpace(linear.Transform, pagePoint, out double lx, out double ly))
                {
                    return default;
                }

                return AxialShading.Evaluate(linear, new GradientRamp(linear.Stops, linear.Space, linear.AlphaInterpolation), lx, ly);
            case RadialGradientPaint radial:
                if (!TryToPaintSpace(radial.Transform, pagePoint, out double rx, out double ry))
                {
                    return default;
                }

                return RadialShading.Evaluate(radial, new GradientRamp(radial.Stops, radial.Space, radial.AlphaInterpolation), rx, ry);
            case SweepGradientPaint sweep:
                if (!TryToPaintSpace(sweep.Transform, pagePoint, out double wx, out double wy))
                {
                    return default;
                }

                return SweepShading.Evaluate(sweep, new GradientRamp(sweep.Stops, sweep.Space, sweep.AlphaInterpolation), wx, wy);
            case RectGradientPaint rect:
                if (!TryToPaintSpace(rect.Transform, pagePoint, out double ax, out double ay))
                {
                    return default;
                }

                return RectGradient.Evaluate(rect, new GradientRamp(rect.Stops, rect.Space, rect.AlphaInterpolation), ax, ay);
            case ShapeGradientPaint shape:
                ArgumentNullException.ThrowIfNull(shapeBoundary);
                if (!TryToPaintSpace(shape.Transform, pagePoint, out double sx, out double sy))
                {
                    return default;
                }

                return new ShapeGradient(shapeBoundary, shape.Focus).Evaluate(new GradientRamp(shape.Stops, shape.Space, shape.AlphaInterpolation), sx, sy);
            default:
                throw new NotSupportedException($"{paint.Kind} paints need the tile content or the image pixels; use PatternEvaluator or ImagePaintEvaluator.");
        }
    }

    /// <summary>Gets the premultiplied color of a paint at a point.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="pagePoint">The point, as for <see cref="Evaluate(Paint, PointF)"/>.</param>
    /// <returns>The color of <see cref="Evaluate(Paint, PointF)"/> with its components multiplied by its alpha.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The paint is of a kind that this evaluator does not handle yet.</exception>
    internal static PremultipliedColorF EvaluatePremultiplied(Paint paint, PointF pagePoint)
    {
        return Evaluate(paint, pagePoint).Premultiply();
    }

    // Maps a point through the inverse of the paint transform in double precision. The matrix uses the row-vector convention
    // of spec 03 section 3, p' = p x M, so p = (p' - translation) x M^-1 with the 2 x 2 inverse written out. The evaluators of
    // pattern and image paints (PatternEvaluator, ImagePaintEvaluator) map their points the same way.
    internal static bool TryToPaintSpace(Matrix3x2 transform, PointF point, out double x, out double y)
    {
        x = point.X;
        y = point.Y;
        if (!point.IsFinite)
        {
            return false;
        }

        if (transform.IsIdentity)
        {
            return true;
        }

        if (!Affine.TryInvert(transform, out _))
        {
            return false;
        }

        double a = transform.M11;
        double b = transform.M12;
        double c = transform.M21;
        double d = transform.M22;
        double determinant = (a * d) - (b * c);
        double u = x - transform.M31;
        double v = y - transform.M32;
        x = ((u * d) - (v * c)) / determinant;
        y = ((a * v) - (b * u)) / determinant;
        return true;
    }
}
