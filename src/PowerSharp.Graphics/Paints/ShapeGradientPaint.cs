// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// A gradient that is a function of the normalized distance from a focus rectangle to the boundary of a shape (spec 03
/// section 4.3 and 6.5, FR-DLS-030, FR-DLS-035): the OOXML <c>path="shape"</c> gradient. t is 0 inside the focus rectangle and
/// 1 on the boundary.
/// </summary>
/// <remarks>
/// <para>
/// The boundary is a path resource of the display list, addressed by <see cref="Boundary"/>; the path is in paint space. A
/// paint stores only the ID, because the resource tables are not known when the paint is created; a display list whose paint
/// refers to a missing path is invalid, which the builder and the decoders check.
/// </para>
/// <para>t is always clamped to [0, 1], so the paint has no extend mode.</para>
/// </remarks>
public sealed class ShapeGradientPaint : Paint
{
    /// <summary>Creates a shape gradient.</summary>
    /// <param name="boundary">The ID of the path resource that is the shape boundary.</param>
    /// <param name="focus">The focus rectangle, in paint space, where t = 0.</param>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="space">The color space in which the stops are interpolated.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    /// <param name="transform">The transform from paint space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="boundary"/> has a negative index, the focus rectangle has a NaN or infinite field or a negative size,
    /// a transform entry is NaN or infinite, or an enumeration value is not defined.
    /// </exception>
    public ShapeGradientPaint(
        PathId boundary,
        RectangleF focus,
        GradientStops stops,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alphaInterpolation = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        PaintChecks.RequireResourceIndex(boundary.Index, nameof(boundary));
        PaintChecks.RequireRectangle(focus, nameof(focus), positiveSize: false);
        ArgumentNullException.ThrowIfNull(stops);
        PaintChecks.RequireDefined(space, nameof(space));
        PaintChecks.RequireDefined(alphaInterpolation, nameof(alphaInterpolation));
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        Boundary = boundary;
        Focus = focus;
        Stops = stops;
        Space = space;
        AlphaInterpolation = alphaInterpolation;
    }

    /// <summary>Gets the ID of the path resource that is the shape boundary.</summary>
    public PathId Boundary { get; }

    /// <summary>Gets the focus rectangle, in paint space, where t = 0.</summary>
    public RectangleF Focus { get; }

    /// <summary>Gets the normalized stops.</summary>
    public GradientStops Stops { get; }

    /// <summary>Gets the color space in which the stops are interpolated.</summary>
    public GradientSpace Space { get; }

    /// <summary>Gets whether the colors are premultiplied before they are interpolated.</summary>
    public AlphaInterpolation AlphaInterpolation { get; }

    /// <summary>Gets the transform from paint space to the space of the command; the identity when none was given.</summary>
    public Matrix3x2 Transform { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.ShapeGradient;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is ShapeGradientPaint paint
            && (ReferenceEquals(this, paint)
                || (Boundary.Equals(paint.Boundary)
                    && Focus.Equals(paint.Focus)
                    && Stops.Equals(paint.Stops)
                    && Space == paint.Space
                    && AlphaInterpolation == paint.AlphaInterpolation
                    && Transform.Equals(paint.Transform)));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(PaintKind.ShapeGradient);
        hash.Add(Boundary);
        hash.Add(Focus);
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
            $"ShapeGradientPaint boundary path {Boundary.Index}, focus {PaintChecks.Format(Focus)}, {Stops.Count} stops {Stops}, {Space}, {AlphaInterpolation}{PaintChecks.FormatTransform(Transform)}");
    }
}
