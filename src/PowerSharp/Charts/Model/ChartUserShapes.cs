// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>How a user shape of a chart is anchored.</summary>
public enum ChartShapeAnchorKind
{
    /// <summary>Two corners as fractions of the chart space; the shape scales with the chart frame.</summary>
    RelativeSize,

    /// <summary>One corner as fractions and a fixed size; the shape keeps its size.</summary>
    AbsoluteSize,
}

/// <summary>Where a user shape sits in its chart (<c>cdr:relSizeAnchor</c> or <c>cdr:absSizeAnchor</c>).</summary>
/// <param name="Kind">The kind.</param>
/// <param name="FromX">The left edge as a fraction of the width of the chart space.</param>
/// <param name="FromY">The top edge as a fraction of the height of the chart space.</param>
/// <param name="ToX">The right edge of a relative anchor.</param>
/// <param name="ToY">The bottom edge of a relative anchor.</param>
/// <param name="Width">The width of an absolute anchor.</param>
/// <param name="Height">The height of an absolute anchor.</param>
public sealed record ChartShapeAnchor(ChartShapeAnchorKind Kind, double FromX, double FromY, double? ToX, double? ToY, Length? Width, Length? Height);

/// <summary>The shapes drawn on a chart (the chart drawing part, <c>c:userShapes</c>), in z-order.</summary>
/// <remarks>A save keeps the drawing part as it was read; changes to these shapes are not written yet.</remarks>
public sealed class ChartUserShapes : ChartElement
{
    private readonly Dictionary<Shape, ChartShapeAnchor> _anchors = new(ReferenceEqualityComparer.Instance);
    private readonly ShapeTree _tree;
    private System.Func<ChartUserShapes?>? _reread;

    internal ChartUserShapes()
    {
        _tree = Adopt(new ShapeTree());
    }

    /// <summary>Gets the top-level shapes.</summary>
    public ShapeCollection Shapes => _tree.Shapes;

    internal ShapeTree Tree => _tree;

    /// <summary>Gets the anchor of a top-level shape.</summary>
    /// <param name="shape">A shape of <see cref="Shapes"/>.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="System.ArgumentException"><paramref name="shape"/> is not an anchored shape of this chart.</exception>
    public ChartShapeAnchor GetAnchor(Shape shape)
    {
        System.ArgumentNullException.ThrowIfNull(shape);
        return _anchors.TryGetValue(shape, out ChartShapeAnchor? anchor)
            ? anchor
            : throw new System.ArgumentException("The shape is not a top-level user shape of this chart.", nameof(shape));
    }

    internal void Load(Shape shape, ChartShapeAnchor anchor)
    {
        _anchors[shape] = anchor;
    }

    // A copy of the chart reads the drawing part again, which is what its save copies.
    internal void LoadSource(System.Func<ChartUserShapes?> reread)
    {
        _reread = reread;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return _reread?.Invoke() ?? new ChartUserShapes();
    }
}