// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

#pragma warning disable PSR003 // Angles are float radians of the display list, like its float points.

/// <summary>
/// A gradient that sweeps around a center, the color at a point depending on the angle of the point about the center (spec 03
/// section 4.3, FR-DLS-038): the <c>PaintSweepGradient</c> of the <c>COLR</c> table of OpenType 1.9.1.
/// </summary>
/// <remarks>
/// <para>
/// The angles are radians measured from the positive x axis toward the positive y axis of the paint space, which is clockwise on
/// the y-down page; scene construction converts the counter-clockwise, y-up angles of a <c>COLR</c> table. The color line (the
/// stops) starts at <see cref="StartAngle"/> (offset 0) and ends at <see cref="EndAngle"/> (offset 1), whichever is larger; when
/// the start angle is larger the color line runs in the opposite direction. The angles may lie outside [0, 2π) and may differ by
/// more than a full turn.
/// </para>
/// <para>
/// How the reference evaluator turns the angle of a point into the gradient parameter, the wrap-around at the seam on the positive
/// x axis and the case of equal angles is defined by <c>SweepShading</c> (T03.14.01): this class stores any finite angles.
/// </para>
/// </remarks>
public sealed class SweepGradientPaint : Paint
{
    /// <summary>Creates a sweep gradient.</summary>
    /// <param name="center">The center of the sweep, in paint space.</param>
    /// <param name="startAngle">The angle in radians at which the offset of the color line is 0.</param>
    /// <param name="endAngle">The angle in radians at which the offset of the color line is 1.</param>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="extend">What is painted at angles outside the range from <paramref name="startAngle"/> to <paramref name="endAngle"/>.</param>
    /// <param name="space">The color space in which the stops are interpolated.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    /// <param name="transform">The transform from paint space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The center, an angle or a transform entry is NaN or infinite, or an enumeration value is not defined.
    /// </exception>
    public SweepGradientPaint(
        PointF center,
        float startAngle,
        float endAngle,
        GradientStops stops,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alphaInterpolation = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        PaintChecks.RequireFinite(center, nameof(center));
        PaintChecks.RequireFinite(startAngle, nameof(startAngle));
        PaintChecks.RequireFinite(endAngle, nameof(endAngle));
        ArgumentNullException.ThrowIfNull(stops);
        PaintChecks.RequireDefined(extend, nameof(extend));
        PaintChecks.RequireDefined(space, nameof(space));
        PaintChecks.RequireDefined(alphaInterpolation, nameof(alphaInterpolation));
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        Center = center;
        StartAngle = startAngle;
        EndAngle = endAngle;
        Stops = stops;
        Extend = extend;
        Space = space;
        AlphaInterpolation = alphaInterpolation;
    }

    /// <summary>Gets the center of the sweep, in paint space.</summary>
    public PointF Center { get; }

    /// <summary>Gets the angle in radians, from the positive x axis toward the positive y axis, at which the offset of the color line is 0.</summary>
    public float StartAngle { get; }

    /// <summary>Gets the angle in radians, from the positive x axis toward the positive y axis, at which the offset of the color line is 1.</summary>
    public float EndAngle { get; }

    /// <summary>Gets the normalized stops.</summary>
    public GradientStops Stops { get; }

    /// <summary>Gets what is painted at angles outside the range from <see cref="StartAngle"/> to <see cref="EndAngle"/>.</summary>
    public ExtendMode Extend { get; }

    /// <summary>Gets the color space in which the stops are interpolated.</summary>
    public GradientSpace Space { get; }

    /// <summary>Gets whether the colors are premultiplied before they are interpolated.</summary>
    public AlphaInterpolation AlphaInterpolation { get; }

    /// <summary>Gets the transform from paint space to the space of the command; the identity when none was given.</summary>
    public Matrix3x2 Transform { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.SweepGradient;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is SweepGradientPaint paint
            && (ReferenceEquals(this, paint)
                || (Center.Equals(paint.Center)
                    && StartAngle.Equals(paint.StartAngle)
                    && EndAngle.Equals(paint.EndAngle)
                    && Stops.Equals(paint.Stops)
                    && Extend == paint.Extend
                    && Space == paint.Space
                    && AlphaInterpolation == paint.AlphaInterpolation
                    && Transform.Equals(paint.Transform)));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(PaintKind.SweepGradient);
        hash.Add(Center);
        hash.Add(StartAngle);
        hash.Add(EndAngle);
        hash.Add(Stops);
        hash.Add(Extend);
        hash.Add(Space);
        hash.Add(AlphaInterpolation);
        hash.Add(Transform);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"SweepGradientPaint center {Center}, angles {StartAngle} to {EndAngle}, {Stops.Count} stops {Stops}, {Extend}, {Space}, {AlphaInterpolation}{PaintChecks.FormatTransform(Transform)}");
    }
}

#pragma warning restore PSR003
