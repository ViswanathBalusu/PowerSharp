// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

// The radii are page-space points as floats, like PointF, SizeF and RectangleF (spec 03 section 3, FR-CORE-087); Length counts
// whole EMU and cannot hold them.
#pragma warning disable PSR003 // Radii are float points of the display list, not Length values.

/// <summary>
/// A gradient between two circles, the focal circle at t = 0 and the end circle at t = 1 (spec 03 section 4.3, FR-DLS-030,
/// FR-DLS-032): the radial shading of ISO 32000-2 section 8.7.4.5.
/// </summary>
/// <remarks>
/// OOXML <c>path="circle"</c> gradients become this paint with a focal radius of 0 at the focal point. The focal circle may lie
/// anywhere, including on or outside the end circle; how the reference evaluator treats those cases is defined by T03.04.03,
/// and this class stores any finite geometry with non-negative radii. Both radii may be 0; the evaluator defines the result.
/// </remarks>
public sealed class RadialGradientPaint : Paint
{
    /// <summary>Creates a radial gradient.</summary>
    /// <param name="focalCenter">The center of the circle where t = 0, in paint space.</param>
    /// <param name="focalRadius">The radius of the circle where t = 0, in points; not negative.</param>
    /// <param name="center">The center of the circle where t = 1, in paint space.</param>
    /// <param name="radius">The radius of the circle where t = 1, in points; not negative.</param>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="extend">What is painted where t lies outside [0, 1].</param>
    /// <param name="space">The color space in which the stops are interpolated.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    /// <param name="transform">The transform from paint space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A point or a transform entry is NaN or infinite, a radius is negative, NaN or infinite, or an enumeration value is not defined.
    /// </exception>
    public RadialGradientPaint(
        PointF focalCenter,
        float focalRadius,
        PointF center,
        float radius,
        GradientStops stops,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alphaInterpolation = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        PaintChecks.RequireFinite(focalCenter, nameof(focalCenter));
        PaintChecks.RequireNonNegative(focalRadius, nameof(focalRadius));
        PaintChecks.RequireFinite(center, nameof(center));
        PaintChecks.RequireNonNegative(radius, nameof(radius));
        ArgumentNullException.ThrowIfNull(stops);
        PaintChecks.RequireDefined(extend, nameof(extend));
        PaintChecks.RequireDefined(space, nameof(space));
        PaintChecks.RequireDefined(alphaInterpolation, nameof(alphaInterpolation));
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        FocalCenter = focalCenter;
        FocalRadius = focalRadius;
        Center = center;
        Radius = radius;
        Stops = stops;
        Extend = extend;
        Space = space;
        AlphaInterpolation = alphaInterpolation;
    }

    /// <summary>Gets the center of the circle where t = 0, in paint space.</summary>
    public PointF FocalCenter { get; }

    /// <summary>Gets the radius of the circle where t = 0, in points.</summary>
    public float FocalRadius { get; }

    /// <summary>Gets the center of the circle where t = 1, in paint space.</summary>
    public PointF Center { get; }

    /// <summary>Gets the radius of the circle where t = 1, in points.</summary>
    public float Radius { get; }

    /// <summary>Gets the normalized stops.</summary>
    public GradientStops Stops { get; }

    /// <summary>Gets what is painted where t lies outside [0, 1].</summary>
    public ExtendMode Extend { get; }

    /// <summary>Gets the color space in which the stops are interpolated.</summary>
    public GradientSpace Space { get; }

    /// <summary>Gets whether the colors are premultiplied before they are interpolated.</summary>
    public AlphaInterpolation AlphaInterpolation { get; }

    /// <summary>Gets the transform from paint space to the space of the command; the identity when none was given.</summary>
    public Matrix3x2 Transform { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.RadialGradient;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is RadialGradientPaint paint
            && (ReferenceEquals(this, paint)
                || (FocalCenter.Equals(paint.FocalCenter)
                    && FocalRadius.Equals(paint.FocalRadius)
                    && Center.Equals(paint.Center)
                    && Radius.Equals(paint.Radius)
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
        hash.Add(PaintKind.RadialGradient);
        hash.Add(FocalCenter);
        hash.Add(FocalRadius);
        hash.Add(Center);
        hash.Add(Radius);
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
            $"RadialGradientPaint focal {FocalCenter} r={FocalRadius}, end {Center} r={Radius}, {Stops.Count} stops {Stops}, {Extend}, {Space}, {AlphaInterpolation}{PaintChecks.FormatTransform(Transform)}");
    }
}

#pragma warning restore PSR003
