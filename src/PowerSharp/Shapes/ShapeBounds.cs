// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Computes the bounds of a shape on the slide from its local-to-slide transform (spec 09 section 6.3, FR-SHP-056, T09.06.04). The results are pure
/// functions of the transform and, for <see cref="BoundsKind.Visual"/>, of what the registered providers report.
/// </summary>
/// <remarks>
/// All arithmetic is in double precision from the center of a box and its reach along each slide axis, so a placement by quarter turns and flips is
/// exact; each edge is rounded once, as in <see cref="ShapeFrame.RotatedBounds"/>. Nested groups of a damaged file can scale a shape beyond 64 bits of
/// EMU: such an edge is limited to ±2⁶¹ EMU, so measuring a shape never throws.
/// </remarks>
internal static class ShapeBounds
{
    // The difference of two edges within the limit fits in 64 bits.
    private const double MaxEdge = 1L << 61;

    /// <summary>Measures a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="kind">What to measure.</param>
    /// <returns>The upright rectangle in slide coordinates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of the enumeration.</exception>
    public static Rect2D Get(Shape shape, BoundsKind kind)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ModelProperty.ThrowIfUndefined(kind, nameof(kind));
        ShapeTransform transform = EffectiveFrameResolver.Default.GetLocalToSlide(shape);
        return kind switch
        {
            BoundsKind.Frame => GetFrame(transform),
            BoundsKind.RotatedFrame => GetRotatedFrame(transform),
            _ => GetVisual(shape, transform, shape.Presentation?.VisualExtentProviders ?? []),
        };
    }

    /// <summary>
    /// Returns the frame on the slide without rotation and flips: the local box, upright, about the point its center is mapped to. Without a rotated
    /// or flipped group around the shape this is the frame itself, mapped through the child spaces.
    /// </summary>
    /// <param name="transform">The local-to-slide transform of the shape.</param>
    /// <returns>The rectangle.</returns>
    public static Rect2D GetFrame(in ShapeTransform transform)
    {
        double halfWidth = transform.LocalWidth / 2.0;
        double halfHeight = transform.LocalHeight / 2.0;
        (double x, double y) = transform.TransformPoint(halfWidth, halfHeight);
        return Round(new EvaluatedRect(x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight));
    }

    /// <summary>Returns the upright bounds of the local box on the slide.</summary>
    /// <param name="transform">The local-to-slide transform of the shape.</param>
    /// <returns>The rectangle.</returns>
    public static Rect2D GetRotatedFrame(in ShapeTransform transform)
    {
        return Round(Map(transform, new EvaluatedRect(0.0, 0.0, transform.LocalWidth, transform.LocalHeight)));
    }

    /// <summary>Returns the upright bounds of the local box, extended by the providers in their order; those of <see cref="GetRotatedFrame"/> when there are none.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="transform">The local-to-slide transform of the shape.</param>
    /// <param name="providers">The providers.</param>
    /// <returns>The rectangle.</returns>
    public static Rect2D GetVisual(Shape shape, in ShapeTransform transform, IReadOnlyList<IVisualExtentProvider> providers)
    {
        if (providers.Count == 0)
        {
            return GetRotatedFrame(transform);
        }

        var extents = new VisualExtents(transform);
        for (int i = 0; i < providers.Count; i++)
        {
            providers[i].AddExtents(shape, extents);
        }

        return Round(extents.SlideBounds);
    }

    /// <summary>Returns the upright bounds, in slide coordinates, of a rectangle in local coordinates.</summary>
    /// <param name="transform">The local-to-slide transform.</param>
    /// <param name="local">The rectangle in local coordinates, in EMU.</param>
    /// <returns>The bounds in EMU, not rounded.</returns>
    public static EvaluatedRect Map(in ShapeTransform transform, EvaluatedRect local)
    {
        double halfWidth = (local.Right - local.Left) / 2.0;
        double halfHeight = (local.Bottom - local.Top) / 2.0;
        (double x, double y) = transform.TransformPoint(local.Left + halfWidth, local.Top + halfHeight);
        double reachX = Math.Abs(halfWidth * transform.M11) + Math.Abs(halfHeight * transform.M21);
        double reachY = Math.Abs(halfWidth * transform.M12) + Math.Abs(halfHeight * transform.M22);
        return new EvaluatedRect(x - reachX, y - reachY, x + reachX, y + reachY);
    }

    private static Rect2D Round(EvaluatedRect bounds)
    {
        return Rect2D.FromEdges(RoundEdge(bounds.Left), RoundEdge(bounds.Top), RoundEdge(bounds.Right), RoundEdge(bounds.Bottom));
    }

    private static Length RoundEdge(double value)
    {
        // Infinite scales can leave an edge undefined; it then lies at the origin.
        return double.IsNaN(value)
            ? Length.Zero
            : new Length((long)Math.Round(Math.Clamp(value, -MaxEdge, MaxEdge), MidpointRounding.AwayFromZero));
    }
}
