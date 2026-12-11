// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The axial shading of ISO 32000-2 section 8.7.4.5 as the reference evaluator of <see cref="LinearGradientPaint"/> uses it
/// (FR-DLS-034): t is the projection of the point onto the axis from the start to the end point.
/// </summary>
/// <remarks>
/// With start s, end e and a point p in paint space, <c>t = ((p - s) · (e - s)) / |e - s|²</c>, so t = 0 on the line through s
/// perpendicular to the axis and t = 1 on the one through e. Extend modes map t outside [0, 1] (see
/// <see cref="GradientRamp.MapExtend(double, ExtendMode)"/>). When start and end coincide there is no direction: the whole
/// plane is painted with the color of the last stop in every extend mode, as SVG paints a degenerate gradient vector.
/// </remarks>
internal static class AxialShading
{
    /// <summary>Gets the color of a linear gradient at a point of its paint space.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="ramp">The ramp prepared from the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The straight-alpha color; transparent black when a coordinate is not finite.</returns>
    internal static ColorF Evaluate(LinearGradientPaint paint, GradientRamp ramp, double x, double y)
    {
        double dx = (double)paint.End.X - paint.Start.X;
        double dy = (double)paint.End.Y - paint.Start.Y;
        double length2 = (dx * dx) + (dy * dy);
        if (length2 == 0.0)
        {
            return ramp.LastStop;
        }

        double t = (((x - paint.Start.X) * dx) + ((y - paint.Start.Y) * dy)) / length2;
        return ramp.Evaluate(GradientRamp.MapExtend(t, paint.Extend));
    }
}
