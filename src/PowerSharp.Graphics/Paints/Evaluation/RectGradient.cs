// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The t formula of <see cref="RectGradientPaint"/> as the reference evaluator uses it (spec 03 section 6.5, FR-DLS-035): the
/// max-norm distance from the focus rectangle, normalized between the focus rectangle and the bounds.
/// </summary>
/// <remarks>
/// <para>
/// For a point (x, y) of paint space and each axis separately: when the coordinate lies within the extent of the focus
/// rectangle on that axis the axis contributes 0. Otherwise let <c>d</c> be the distance from the coordinate to the nearer
/// edge of the focus rectangle and <c>h</c> the distance, on the same side, from that focus edge to the matching edge of the
/// bounds; the axis contributes <c>d / h</c>. The result is <c>t = max(|dx| / hx, |dy| / hy)</c>, clamped to [0, 1]: it is 0
/// anywhere inside the focus rectangle, 1 on the edges of the bounds and 1 beyond them.
/// </para>
/// <para>
/// The paint accepts a focus rectangle that is not inside the bounds, because <c>fillToRect</c> of OOXML can place it anywhere.
/// The room <c>h</c> on a side is then zero or negative, and a point outside the focus rectangle on that side has no room
/// to fade in: it gets t = 1 on that axis (the limit of <c>d / h</c> for <c>h</c> tending to 0 from above). A point inside the
/// focus extent on that axis is unaffected. The gradient has no extend mode; the ends are the clamps.
/// </para>
/// <para>Everything is double precision in this fixed order; the only operations are subtraction, division, comparison and max.</para>
/// </remarks>
internal static class RectGradient
{
    /// <summary>Gets the gradient parameter of a point.</summary>
    /// <param name="focus">The focus rectangle, where t = 0.</param>
    /// <param name="bounds">The bounds, where t = 1.</param>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>t in [0, 1]; NaN when a coordinate is NaN.</returns>
    internal static double T(RectangleF focus, RectangleF bounds, double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return double.NaN;
        }

        double focusLeft = focus.X;
        double focusTop = focus.Y;
        double focusRight = focusLeft + focus.Width;
        double focusBottom = focusTop + focus.Height;
        double boundsLeft = bounds.X;
        double boundsTop = bounds.Y;
        double boundsRight = boundsLeft + bounds.Width;
        double boundsBottom = boundsTop + bounds.Height;

        double tx = Ratio(x, focusLeft, focusRight, boundsLeft, boundsRight);
        double ty = Ratio(y, focusTop, focusBottom, boundsTop, boundsBottom);
        return Math.Max(tx, ty);
    }

    /// <summary>Gets the color of a rect gradient at a point of its paint space.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="ramp">The ramp prepared from the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The straight-alpha color; transparent black when a coordinate is NaN.</returns>
    internal static ColorF Evaluate(RectGradientPaint paint, GradientRamp ramp, double x, double y)
    {
        return ramp.Evaluate(T(paint.Focus, paint.Bounds, x, y));
    }

    // The contribution of one axis: 0 within the focus extent, else the distance past the nearer focus edge over the room
    // between that edge and the bounds, at most 1.
    private static double Ratio(double value, double focusMin, double focusMax, double boundsMin, double boundsMax)
    {
        double distance;
        double room;
        if (value < focusMin)
        {
            distance = focusMin - value;
            room = focusMin - boundsMin;
        }
        else if (value > focusMax)
        {
            distance = value - focusMax;
            room = boundsMax - focusMax;
        }
        else
        {
            return 0.0;
        }

        if (!(room > 0.0))
        {
            return 1.0;
        }

        double ratio = distance / room;
        return ratio < 1.0 ? ratio : 1.0;
    }
}
