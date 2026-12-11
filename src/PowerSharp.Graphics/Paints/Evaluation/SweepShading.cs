// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The sweep shading of the <c>PaintSweepGradient</c> of OpenType 1.9.1 (<c>COLR</c> table) as the reference evaluator of
/// <see cref="SweepGradientPaint"/> uses it (FR-DLS-038, FR-RAS-141): the parameter t of a point depends only on its angle about the
/// center.
/// </summary>
/// <remarks>
/// <para>
/// With the center c and a point p in paint space, the angle of p is <c>θ = atan2(p.y - c.y, p.x - c.x)</c> (radians from the positive
/// x axis toward the positive y axis, so the conversion from the counter-clockwise, y-up angles of a font happens in scene
/// construction), brought into [0, 2π) by adding 2π to a negative angle. OpenType draws one ray for each angle of [0°, 360°) and
/// no ray outside it, so the start and end angles are compared with that θ and not with its turns: with start angle s and end
/// angle e, <c>t = (θ - s) / (e - s)</c>. t is 0 at the start angle and 1 at the end angle, whichever is larger (a start angle above the end angle
/// runs the color line the other way), and the extend mode maps t outside [0, 1] (see
/// <see cref="GradientRamp.MapExtend(double, ExtendMode)"/>), which spirals the ramp around the center for angles outside the
/// range. There is a sharp transition at the seam on the positive x axis (θ = 0) unless the color line is continuous there.
/// </para>
/// <para>
/// The center itself has no angle and takes θ = 0 (FR-RAS-141). Equal start and end angles: OpenType paints nothing for repeat and
/// reflect; for pad it does not say, and this evaluator paints the first stop color where θ is below the angle and the last stop
/// color where θ is at or above it (the limit of a vanishing range, with the later stop winning at exactly the angle as at a hard
/// stop).
/// </para>
/// </remarks>
internal static class SweepShading
{
    private const double TwoPi = 2.0 * Math.PI;

    /// <summary>Gets the color of a sweep gradient at a point of its paint space.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="ramp">The ramp prepared from the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The straight-alpha color; transparent black when a coordinate is not finite or where nothing is painted.</returns>
    internal static ColorF Evaluate(SweepGradientPaint paint, GradientRamp ramp, double x, double y)
    {
        double dx = x - paint.Center.X;
        double dy = y - paint.Center.Y;
        if (!double.IsFinite(dx) || !double.IsFinite(dy))
        {
            return default;
        }

        double theta = Angle(dx, dy);
        double start = paint.StartAngle;
        double range = paint.EndAngle - start;
        if (range == 0.0)
        {
            if (paint.Extend != ExtendMode.Pad)
            {
                return default;
            }

            return theta < start ? ramp.Evaluate(double.NegativeInfinity) : ramp.LastStop;
        }

        return ramp.Evaluate(GradientRamp.MapExtend((theta - start) / range, paint.Extend));
    }

    // The angle of the offset (dx, dy) from the positive x axis toward the positive y axis, in [0, 2 pi); 0 for the center.
    private static double Angle(double dx, double dy)
    {
        if (dx == 0.0 && dy == 0.0)
        {
            return 0.0;
        }

        double theta = DeterministicMath.Atan2(dy, dx);
        if (theta < 0.0)
        {
            theta += TwoPi;

            // A tiny negative angle rounds to 2 pi exactly; the interval is half open, so it stays just below.
            if (theta >= TwoPi)
            {
                theta = Math.BitDecrement(TwoPi);
            }
        }

        return theta;
    }
}
