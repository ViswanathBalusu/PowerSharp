// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// A gradient along the axis from a start point to an end point (spec 03 section 4.3, FR-DLS-030, FR-DLS-032): the axial
/// shading of ISO 32000-2 section 8.7.4.5, with t = 0 at the start and t = 1 at the end.
/// </summary>
/// <remarks>
/// OOXML <c>lin</c> gradients become this paint after scene construction has resolved <c>ang</c> and <c>scaled</c> into the two
/// points. Start and end may coincide: the paint then holds no direction, and what the reference evaluator paints is defined
/// by the evaluator story (T03.04.03), not by this class.
/// </remarks>
public sealed class LinearGradientPaint : Paint
{
    /// <summary>Creates a linear gradient.</summary>
    /// <param name="start">The point where t = 0, in paint space.</param>
    /// <param name="end">The point where t = 1, in paint space.</param>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="extend">What is painted where t lies outside [0, 1].</param>
    /// <param name="space">The color space in which the stops are interpolated.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    /// <param name="transform">The transform from paint space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A point or a transform entry is NaN or infinite, or an enumeration value is not defined.</exception>
    public LinearGradientPaint(
        PointF start,
        PointF end,
        GradientStops stops,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alphaInterpolation = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        PaintChecks.RequireFinite(start, nameof(start));
        PaintChecks.RequireFinite(end, nameof(end));
        ArgumentNullException.ThrowIfNull(stops);
        PaintChecks.RequireDefined(extend, nameof(extend));
        PaintChecks.RequireDefined(space, nameof(space));
        PaintChecks.RequireDefined(alphaInterpolation, nameof(alphaInterpolation));
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        Start = start;
        End = end;
        Stops = stops;
        Extend = extend;
        Space = space;
        AlphaInterpolation = alphaInterpolation;
    }

    /// <summary>Gets the point where t = 0, in paint space.</summary>
    public PointF Start { get; }

    /// <summary>Gets the point where t = 1, in paint space.</summary>
    public PointF End { get; }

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
    public override PaintKind Kind => PaintKind.LinearGradient;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is LinearGradientPaint paint
            && (ReferenceEquals(this, paint)
                || (Start.Equals(paint.Start)
                    && End.Equals(paint.End)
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
        hash.Add(PaintKind.LinearGradient);
        hash.Add(Start);
        hash.Add(End);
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
            $"LinearGradientPaint {Start} -> {End}, {Stops.Count} stops {Stops}, {Extend}, {Space}, {AlphaInterpolation}{PaintChecks.FormatTransform(Transform)}");
    }
}
