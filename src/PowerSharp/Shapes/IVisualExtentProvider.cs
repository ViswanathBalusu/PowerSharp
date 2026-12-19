// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Reports what a shape draws outside its frame, for <see cref="BoundsKind.Visual"/> (spec 09 section 6.3, FR-SHP-056): the chapters that know it
/// register a provider with the presentation (<see cref="Presentation.RegisterVisualExtentProvider"/>), chapter 10 for lines, arrowheads and
/// effects (FR-FMT-134).
/// </summary>
/// <remarks>
/// A provider reads the model and nothing else, gives the same extents for the same model and may be called from several threads at once
/// (NFR-SHP-008).
/// </remarks>
internal interface IVisualExtentProvider
{
    /// <summary>Adds the extents of a shape to what the earlier providers reported.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="extents">The bounds so far, which start as the local box of the shape; the provider includes its own rectangles.</param>
    void AddExtents(Shape shape, VisualExtents extents);
}

/// <summary>
/// The visual bounds of one shape while the providers extend them. A provider includes rectangles in the local coordinates of the shape, where a
/// line or an arrowhead turns with the shape, or in slide coordinates, for a shadow that does not turn with it. Bounds only grow.
/// </summary>
internal sealed class VisualExtents
{
    private EvaluatedRect? _slide;

    /// <summary>Initializes the bounds to the local box of a shape.</summary>
    /// <param name="transform">The local-to-slide transform of the shape.</param>
    internal VisualExtents(in ShapeTransform transform)
    {
        Transform = transform;
        LocalBounds = new EvaluatedRect(0.0, 0.0, transform.LocalWidth, transform.LocalHeight);
    }

    /// <summary>Gets the local-to-slide transform of the shape, with the size of the local box after group scaling.</summary>
    public ShapeTransform Transform { get; }

    /// <summary>Gets the union of the local box and the rectangles included in local coordinates, in EMU.</summary>
    public EvaluatedRect LocalBounds { get; private set; }

    /// <summary>
    /// Gets the upright bounds on the slide of everything included so far, in EMU: a shadow or a reflection is measured from them, after the line
    /// and the arrowheads were included.
    /// </summary>
    public EvaluatedRect SlideBounds
    {
        get
        {
            EvaluatedRect mapped = ShapeBounds.Map(Transform, LocalBounds);
            return _slide is { } slide ? Union(mapped, slide) : mapped;
        }
    }

    /// <summary>Includes a rectangle in the local coordinates of the shape, (0, 0) being the top-left corner of the local box.</summary>
    /// <param name="bounds">The rectangle in EMU; it may have no width or height. One with an edge that is not finite, or with edges in the wrong order, is ignored.</param>
    public void IncludeLocal(EvaluatedRect bounds)
    {
        if (IsValid(bounds))
        {
            LocalBounds = Union(LocalBounds, bounds);
        }
    }

    /// <summary>Includes an upright rectangle in slide coordinates.</summary>
    /// <param name="bounds">The rectangle in EMU, under the conditions of <see cref="IncludeLocal"/>.</param>
    public void IncludeSlide(EvaluatedRect bounds)
    {
        if (IsValid(bounds))
        {
            _slide = _slide is { } slide ? Union(slide, bounds) : bounds;
        }
    }

    private static bool IsValid(EvaluatedRect bounds)
    {
        return double.IsFinite(bounds.Left) && double.IsFinite(bounds.Top) && double.IsFinite(bounds.Right) && double.IsFinite(bounds.Bottom)
            && bounds.Left <= bounds.Right && bounds.Top <= bounds.Bottom;
    }

    private static EvaluatedRect Union(EvaluatedRect a, EvaluatedRect b)
    {
        return new EvaluatedRect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }
}
