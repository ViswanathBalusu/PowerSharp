// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Arrangement;

/// <summary>
/// Measures shapes for alignment and distribution (spec 09 sections 6.13, FR-SHP-232): the kind that the caller asks for, and without a request
/// the rotated frame, so that a turned shape is aligned by the upright rectangle that it covers and not by its unrotated frame.
/// </summary>
/// <remarks>
/// The rectangles are in slide coordinates, as <see cref="Shape.GetSlideBounds"/> gives them; the code that moves shapes maps the translation
/// it finds into the parent space of the shapes. Shapes without width or height are measured too: a horizontal line has a top and a bottom at
/// the same position, which an alignment can use.
/// </remarks>
internal static class ArrangementBounds
{
    /// <summary>The kind that is measured when the caller does not ask for one (FR-SHP-232).</summary>
    public const BoundsKind Default = BoundsKind.RotatedFrame;

    /// <summary>Returns the kind to measure.</summary>
    /// <param name="requested">The kind that the caller asked for, or <see langword="null"/> for the default.</param>
    /// <returns><paramref name="requested"/>, or <see cref="Default"/> when it is <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requested"/> is not a member of <see cref="BoundsKind"/>.</exception>
    public static BoundsKind Resolve(BoundsKind? requested)
    {
        if (requested is not { } kind)
        {
            return Default;
        }

        ModelProperty.ThrowIfUndefined(kind, nameof(requested));
        return kind;
    }

    /// <summary>Measures one shape on the slide.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="kind">The kind to measure; <see langword="null"/> for <see cref="Default"/>.</param>
    /// <returns>The upright rectangle on the slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="BoundsKind"/>.</exception>
    public static Rect2D Measure(Shape shape, BoundsKind? kind = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.GetSlideBounds(Resolve(kind));
    }

    /// <summary>
    /// Measures several shapes and returns the smallest rectangle that contains all of them, empty ones included: a line without height widens
    /// the union like any other shape, which <see cref="Rect2D.Union"/> does not do.
    /// </summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="kind">The kind to measure; <see langword="null"/> for <see cref="Default"/>.</param>
    /// <returns>The union, or <see langword="null"/> when there is no shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="BoundsKind"/>.</exception>
    public static Rect2D? MeasureUnion(IReadOnlyList<Shape> shapes, BoundsKind? kind = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        BoundsKind resolved = Resolve(kind);
        Length left = default;
        Length top = default;
        Length right = default;
        Length bottom = default;
        for (int i = 0; i < shapes.Count; i++)
        {
            Shape shape = shapes[i] ?? throw new ArgumentNullException(nameof(shapes), "The list holds a null shape at position " + i + ".");
            Rect2D bounds = shape.GetSlideBounds(resolved);
            if (i == 0)
            {
                left = bounds.Left;
                top = bounds.Top;
                right = bounds.Right;
                bottom = bounds.Bottom;
                continue;
            }

            left = Length.Min(left, bounds.Left);
            top = Length.Min(top, bounds.Top);
            right = Length.Max(right, bounds.Right);
            bottom = Length.Max(bottom, bounds.Bottom);
        }

        return shapes.Count == 0 ? null : Rect2D.FromEdges(left, top, right, bottom);
    }
}
