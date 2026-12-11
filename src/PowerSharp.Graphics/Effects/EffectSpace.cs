// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

#pragma warning disable PSR003 // Lengths and angles are float points and radians of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// Converts the lengths and directions of effects from the space of a shape to page space (spec 03 section 4.5, FR-DLS-046).
/// Scene construction (E24) calls these helpers so that every value of an <see cref="Effect"/> is a page-space point or a page-space
/// angle after the layer's transform.
/// </summary>
/// <remarks>
/// <para>
/// Transforms use the row-vector convention of spec 03 section 3 (<c>p' = p × M</c>) and a <see cref="Matrix3x2"/>; the translation
/// does not take part. A length is multiplied by the geometric mean of the two axis scales of the transform, <c>√(sx·sy)</c> with
/// <c>sx = √(M11² + M12²)</c> and <c>sy = √(M21² + M22²)</c>, so that a blur radius or a distance has a single value even when the
/// transform scales the axes differently. A direction is the angle of the image of the unit vector <c>(cos a, sin a)</c> under the
/// linear part of the transform, so that rotations, flips and non-uniform scales move the direction the way they move the shape.
/// </para>
/// <para>
/// Both methods are pure, evaluate in <see cref="double"/> with <see cref="DeterministicMath"/> and convert to <see cref="float"/>
/// once, so the results are the same on every platform. A transform with a NaN or infinite entry gives NaN (or infinity for a length);
/// the constructors of the effects then reject the value.
/// </para>
/// </remarks>
public static class EffectSpace
{
    /// <summary>Converts a length from shape space to page space.</summary>
    /// <remarks>
    /// The result is <paramref name="length"/> times the geometric mean of the axis scales of <paramref name="transform"/>. With a skew
    /// the axis scales are the lengths of the images of the unit vectors, as <see cref="PowerSharp.Graphics.Geometry.MatrixMath.AxisScales(Matrix3x2)"/>
    /// reports them. A transform that collapses an axis gives 0, and a negative <paramref name="length"/> stays negative (the effect
    /// constructors reject it); a reflection in the transform does not change the sign because scales are lengths.
    /// </remarks>
    /// <param name="length">The length in shape-space points.</param>
    /// <param name="transform">The transform from shape space to page space.</param>
    /// <returns>The length in page-space points.</returns>
    public static float ToPageLength(float length, Matrix3x2 transform)
    {
        double xx = transform.M11;
        double xy = transform.M12;
        double yx = transform.M21;
        double yy = transform.M22;
        double scaleX = Math.Sqrt((xx * xx) + (xy * xy));
        double scaleY = Math.Sqrt((yx * yx) + (yy * yy));
        double mean = Math.Sqrt(scaleX * scaleY);
        return (float)(length * mean);
    }

    /// <summary>Converts a direction from shape space to page space.</summary>
    /// <remarks>
    /// The direction is the angle in radians from the positive x axis toward the positive y axis. The unit vector of the angle is
    /// mapped through the linear part of <paramref name="transform"/> and the angle of the image is returned, in (-π, π]; the result
    /// is therefore wrapped even when <paramref name="angle"/> is not. A direction that the transform collapses to a point (a singular
    /// matrix) keeps its angle, because the distance it belongs to is 0 after <see cref="ToPageLength(float, Matrix3x2)"/> anyway. A
    /// non-finite angle gives NaN.
    /// </remarks>
    /// <param name="angle">The direction in radians in shape space.</param>
    /// <param name="transform">The transform from shape space to page space.</param>
    /// <returns>The direction in radians in page space; <c>+0</c> rather than <c>-0</c> for a direction along the positive x axis.</returns>
    public static float ToPageDirection(float angle, Matrix3x2 transform)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        double x = (cos * transform.M11) + (sin * transform.M21);
        double y = (cos * transform.M12) + (sin * transform.M22);
        if (x == 0.0 && y == 0.0)
        {
            return angle;
        }

        return (float)(DeterministicMath.Atan2(y, x) + 0.0);
    }
}
