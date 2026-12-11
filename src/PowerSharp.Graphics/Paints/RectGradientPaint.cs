// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// A gradient that is a function of the max-norm distance from a focus rectangle to a bounds rectangle (spec 03 section 4.3
/// and 6.5, FR-DLS-030, FR-DLS-035): the OOXML <c>path="rect"</c> gradient. t is 0 inside the focus rectangle and 1 on and
/// beyond the bounds.
/// </summary>
/// <remarks>
/// t is always clamped to [0, 1], so the paint has no extend mode. The paint accepts any two rectangles with finite
/// coordinates and sizes that are not negative; it does not require the focus rectangle to lie within the bounds, because
/// <c>fillToRect</c> of OOXML can place it anywhere. The formula of section 6.5 and its degenerate cases belong to the
/// evaluator story (T03.04.04).
/// </remarks>
public sealed class RectGradientPaint : Paint
{
    /// <summary>Creates a rect gradient.</summary>
    /// <param name="focus">The focus rectangle, in paint space, where t = 0.</param>
    /// <param name="bounds">The bounds, in paint space, where t = 1.</param>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="space">The color space in which the stops are interpolated.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    /// <param name="transform">The transform from paint space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A rectangle has a NaN or infinite field or a negative size, a transform entry is NaN or infinite, or an enumeration value is not defined.
    /// </exception>
    public RectGradientPaint(
        RectangleF focus,
        RectangleF bounds,
        GradientStops stops,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alphaInterpolation = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        PaintChecks.RequireRectangle(focus, nameof(focus), positiveSize: false);
        PaintChecks.RequireRectangle(bounds, nameof(bounds), positiveSize: false);
        ArgumentNullException.ThrowIfNull(stops);
        PaintChecks.RequireDefined(space, nameof(space));
        PaintChecks.RequireDefined(alphaInterpolation, nameof(alphaInterpolation));
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        Focus = focus;
        Bounds = bounds;
        Stops = stops;
        Space = space;
        AlphaInterpolation = alphaInterpolation;
    }

    /// <summary>Gets the focus rectangle, in paint space, where t = 0.</summary>
    public RectangleF Focus { get; }

    /// <summary>Gets the bounds, in paint space, where t = 1.</summary>
    public RectangleF Bounds { get; }

    /// <summary>Gets the normalized stops.</summary>
    public GradientStops Stops { get; }

    /// <summary>Gets the color space in which the stops are interpolated.</summary>
    public GradientSpace Space { get; }

    /// <summary>Gets whether the colors are premultiplied before they are interpolated.</summary>
    public AlphaInterpolation AlphaInterpolation { get; }

    /// <summary>Gets the transform from paint space to the space of the command; the identity when none was given.</summary>
    public Matrix3x2 Transform { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.RectGradient;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is RectGradientPaint paint
            && (ReferenceEquals(this, paint)
                || (Focus.Equals(paint.Focus)
                    && Bounds.Equals(paint.Bounds)
                    && Stops.Equals(paint.Stops)
                    && Space == paint.Space
                    && AlphaInterpolation == paint.AlphaInterpolation
                    && Transform.Equals(paint.Transform)));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(PaintKind.RectGradient);
        hash.Add(Focus);
        hash.Add(Bounds);
        hash.Add(Stops);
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
            $"RectGradientPaint focus {PaintChecks.Format(Focus)}, bounds {PaintChecks.Format(Bounds)}, {Stops.Count} stops {Stops}, {Space}, {AlphaInterpolation}{PaintChecks.FormatTransform(Transform)}");
    }
}
