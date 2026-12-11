// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// Angle conversions and point evaluation for an axis-aligned ellipse centered on the origin (FR-CORE-095).
/// </summary>
/// <remarks>
/// <para>
/// An ellipse with semi-axes <c>rx</c> (along x) and <c>ry</c> (along y) has two common angle parameterizations. The
/// <em>parametric</em> angle <c>t</c> places the point <c>(rx·cos t, ry·sin t)</c>. The <em>polar</em> (geometric) angle
/// <c>θ</c> is the direction of that point as seen from the center, <c>atan2(ry·sin t, rx·cos t)</c>; DrawingML
/// <c>arcTo</c> angles are polar angles (spec 09 section 6.7). The two coincide at multiples of 90 degrees and for a circle, and
/// always lie in the same quadrant: <c>tan t = (rx / ry)·tan θ</c>.
/// </para>
/// <para>
/// Angles are in radians, measured clockwise in y-down page space (a positive angle at the right of the center points
/// downward), as everywhere in PowerSharp. The conversions keep the turn count of their input: the result differs from the
/// input by less than a quarter turn, so an angle of 3π converts to a value near 3π and an angle of -π/4 to a value near
/// -π/4, not to a value in <c>(-π, π]</c>. All math uses <see cref="DeterministicMath"/>, so results are identical on every platform.
/// </para>
/// </remarks>
[SuppressMessage(
    "PowerSharp.Api",
    "PSR003",
    Justification = "The semi-axes are page-space floats (spec 04 section 3.3, FR-CORE-087) and the angles are double radians because the geometry engine of spec 09 evaluates arcs in double precision; the Angle overload covers the exact quarter-turn case.")]
public static class EllipseMath
{
    private const double TwoPi = 2.0 * Math.PI;

    /// <summary>
    /// Returns the point of the ellipse at a parametric angle, relative to the center: <c>(radiusX·cos t, radiusY·sin t)</c>.
    /// </summary>
    /// <param name="radiusX">The semi-axis along x, in points.</param>
    /// <param name="radiusY">The semi-axis along y, in points.</param>
    /// <param name="parametricAngle">The parametric angle in radians, clockwise from the positive x axis in y-down space.</param>
    /// <returns>The point, converted to <see cref="float"/> once; a NaN angle gives NaN components. Negative zero is returned as positive zero.</returns>
    public static PointF PointAt(float radiusX, float radiusY, double parametricAngle)
    {
        (double sin, double cos) = DeterministicMath.SinCos(parametricAngle);
        return Evaluate(radiusX, radiusY, sin, cos);
    }

    /// <summary>
    /// Returns the point of the ellipse at a parametric angle given as an <see cref="Angle"/>; the points at multiples of
    /// 90 degrees are exact (<c>(radiusX, 0)</c>, <c>(0, radiusY)</c>, and so on).
    /// </summary>
    /// <param name="radiusX">The semi-axis along x, in points.</param>
    /// <param name="radiusY">The semi-axis along y, in points.</param>
    /// <param name="parametricAngle">The parametric angle, clockwise from the positive x axis in y-down space.</param>
    /// <returns>The point relative to the center.</returns>
    public static PointF PointAt(float radiusX, float radiusY, Angle parametricAngle)
    {
        (double sin, double cos) = parametricAngle.SinCos();
        return Evaluate(radiusX, radiusY, sin, cos);
    }

    /// <summary>Converts a polar (geometric) angle of the ellipse to the parametric angle of the same point: <c>atan2(radiusX·sin θ, radiusY·cos θ)</c>, with the turn of the input kept.</summary>
    /// <remarks>
    /// The sign of a radius is ignored. For a circle (equal radii) and for two zero radii the angle is returned unchanged. If
    /// one radius is zero the ellipse is a line segment and the result is the nearest multiple of 180 degrees (radius x zero) or
    /// the nearest odd multiple of 90 degrees (radius y zero) on the side of the input. A NaN or infinite radius or angle gives NaN.
    /// </remarks>
    /// <param name="radiusX">The semi-axis along x.</param>
    /// <param name="radiusY">The semi-axis along y.</param>
    /// <param name="polarAngle">The polar angle in radians.</param>
    /// <returns>The parametric angle in radians, in the same quadrant and turn as <paramref name="polarAngle"/>.</returns>
    public static double ParametricFromPolar(double radiusX, double radiusY, double polarAngle)
    {
        return Convert(Math.Abs(radiusX), Math.Abs(radiusY), polarAngle);
    }

    /// <summary>Converts a parametric angle of the ellipse to the polar (geometric) angle of the same point: <c>atan2(radiusY·sin t, radiusX·cos t)</c>, with the turn of the input kept.</summary>
    /// <remarks>See <see cref="ParametricFromPolar(double, double, double)"/> for the handling of equal, zero and non-finite radii; the two methods are inverse to each other.</remarks>
    /// <param name="radiusX">The semi-axis along x.</param>
    /// <param name="radiusY">The semi-axis along y.</param>
    /// <param name="parametricAngle">The parametric angle in radians.</param>
    /// <returns>The polar angle in radians, in the same quadrant and turn as <paramref name="parametricAngle"/>.</returns>
    public static double PolarFromParametric(double radiusX, double radiusY, double parametricAngle)
    {
        return Convert(Math.Abs(radiusY), Math.Abs(radiusX), parametricAngle);
    }

    // Both directions are atan2(first·sin a, second·cos a); only the roles of the radii differ.
    private static double Convert(double first, double second, double angle)
    {
        if (!double.IsFinite(first) || !double.IsFinite(second) || !double.IsFinite(angle))
        {
            return double.NaN;
        }

        if (first == second)
        {
            // A circle, or two zero radii: the two angles are the same.
            return angle;
        }

        (double sin, double cos) = DeterministicMath.SinCos(angle);
        double principal = DeterministicMath.Atan2(first * sin, second * cos);

        // atan2 returns the angle in (-pi, pi]; shift it by whole turns to the turn of the input. The input and the
        // principal value are less than a quarter turn apart modulo 2*pi, so the rounding below has no ties.
        double turns = Math.Round((angle - principal) / TwoPi);
        return (principal + (turns * TwoPi)) + 0.0;
    }

    private static PointF Evaluate(float radiusX, float radiusY, double sin, double cos)
    {
        double x = radiusX * cos;
        double y = radiusY * sin;
        return new PointF((float)(x + 0.0), (float)(y + 0.0));
    }
}
