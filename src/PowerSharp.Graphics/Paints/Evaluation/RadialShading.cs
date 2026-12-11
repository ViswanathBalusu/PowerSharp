// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The radial (two-circle) shading of ISO 32000-2 section 8.7.4.5 as the reference evaluator of
/// <see cref="RadialGradientPaint"/> uses it (FR-DLS-034).
/// </summary>
/// <remarks>
/// <para>
/// The circle at parameter s has center <c>c(s) = c0 + s (c1 - c0)</c> and radius <c>r(s) = r0 + s (r1 - r0)</c>, where
/// (c0, r0) is the focal circle (t = 0) and (c1, r1) the end circle (t = 1). A point p takes the largest real s for which
/// <c>r(s) >= 0</c> and <c>|p - c(s)| = r(s)</c>; the extend mode then maps s to [0, 1] (ISO 32000-2 extends the circles
/// beyond both ends; <see cref="ExtendMode.Pad"/>, <see cref="ExtendMode.Repeat"/> and <see cref="ExtendMode.Reflect"/> all
/// do). A point for which no such s exists is not painted: the result is transparent black. This covers a focal circle that
/// lies on or outside the end circle, where only the cone between the circles is painted, and it covers a focal radius larger
/// than the end radius.
/// </para>
/// <para>
/// With <c>d = c1 - c0</c>, <c>dr = r1 - r0</c> and <c>q = p - c0</c> the condition is the quadratic
/// <c>a s² - 2 b s + c = 0</c> with <c>a = d·d - dr²</c>, <c>b = q·d + r0 dr</c> and <c>c = q·q - r0²</c>. When
/// <c>a = 0</c> there is the single root <c>c / (2 b)</c> (none when <c>b = 0</c>). Otherwise the roots are computed without
/// cancellation as <c>s1 = k / a</c> and <c>s2 = c / k</c> with <c>k = b + sign(b) sqrt(b² - a c)</c>, and the larger root
/// with <c>r(s) >= 0</c> is taken; no real root means no paint. Everything is evaluated in double precision in this order.
/// </para>
/// <para>
/// Identical circles (<c>d = 0</c> and <c>dr = 0</c>) carry no direction. With end radius 0 the whole plane is painted with the
/// color of the last stop, as SVG paints a gradient with a zero radius; with a positive radius nothing is painted, as the HTML
/// canvas does.
/// </para>
/// </remarks>
internal static class RadialShading
{
    /// <summary>Gets the color of a radial gradient at a point of its paint space.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="ramp">The ramp prepared from the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The straight-alpha color; transparent black where no circle of the family passes through the point.</returns>
    internal static ColorF Evaluate(RadialGradientPaint paint, GradientRamp ramp, double x, double y)
    {
        double r0 = paint.FocalRadius;
        double dx = (double)paint.Center.X - paint.FocalCenter.X;
        double dy = (double)paint.Center.Y - paint.FocalCenter.Y;
        double dr = (double)paint.Radius - paint.FocalRadius;

        if (dx == 0.0 && dy == 0.0 && dr == 0.0)
        {
            return paint.Radius == 0f ? ramp.LastStop : default;
        }

        if (!TrySolve(r0, dx, dy, dr, x - paint.FocalCenter.X, y - paint.FocalCenter.Y, out double s))
        {
            return default;
        }

        return ramp.Evaluate(GradientRamp.MapExtend(s, paint.Extend));
    }

    /// <summary>Finds the largest s with <c>r(s) &gt;= 0</c> whose circle passes through a point.</summary>
    /// <param name="r0">The focal radius.</param>
    /// <param name="dx">The x component of the vector from the focal center to the center of the end circle.</param>
    /// <param name="dy">The y component of the same vector.</param>
    /// <param name="dr">The end radius minus the focal radius.</param>
    /// <param name="qx">The x component of the vector from the focal center to the point.</param>
    /// <param name="qy">The y component of the same vector.</param>
    /// <param name="s">The parameter when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when such an s exists.</returns>
    internal static bool TrySolve(double r0, double dx, double dy, double dr, double qx, double qy, out double s)
    {
        double a = (dx * dx) + (dy * dy) - (dr * dr);
        double b = (qx * dx) + (qy * dy) + (r0 * dr);
        double c = (qx * qx) + (qy * qy) - (r0 * r0);

        if (a == 0.0)
        {
            // The quadratic degenerates to -2 b s + c = 0.
            if (b == 0.0)
            {
                s = 0.0;
                return false;
            }

            s = c / (2.0 * b);
            return IsValid(s, r0, dr);
        }

        double discriminant = (b * b) - (a * c);
        if (!(discriminant >= 0.0))
        {
            s = 0.0;
            return false;
        }

        double root = Math.Sqrt(discriminant);
        double k = b >= 0.0 ? b + root : b - root;
        if (k == 0.0)
        {
            // b = 0 and a c = 0 with a != 0: the double root s = 0.
            s = 0.0;
            return IsValid(s, r0, dr);
        }

        double first = k / a;
        double second = c / k;
        double larger = first >= second ? first : second;
        double smaller = first >= second ? second : first;
        if (IsValid(larger, r0, dr))
        {
            s = larger;
            return true;
        }

        s = smaller;
        return IsValid(smaller, r0, dr);
    }

    private static bool IsValid(double s, double r0, double dr)
    {
        return double.IsFinite(s) && r0 + (s * dr) >= 0.0;
    }
}
