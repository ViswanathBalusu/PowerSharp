// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>The shapes drawn on a chart (the chart drawing part, <c>c:userShapes</c>), in z-order.</summary>
/// <remarks>
/// Shapes can be added, changed, moved in the z-order and removed. A top-level shape stands where its anchor says, whatever its own transform is, so move it with <see cref="SetAnchor"/>. A new shape
/// without an anchor stands where its transform says, in coordinates that start at the top-left corner of the chart, and is saved with a relative anchor. A drawing without changes is saved as it was read.
/// </remarks>
public sealed class ChartUserShapes : ChartElement
{
    private static readonly ImmutableDictionary<Shape, ChartShapeAnchor> s_noAnchors = ImmutableDictionary.Create<Shape, ChartShapeAnchor>(ReferenceEqualityComparer.Instance);

    private readonly ShapeTree _tree;
    private ImmutableDictionary<Shape, ChartShapeAnchor> _anchors = s_noAnchors;

    internal ChartUserShapes()
    {
        _tree = Adopt(new ShapeTree());
    }

    /// <summary>Gets the top-level shapes.</summary>
    public ShapeCollection Shapes => _tree.Shapes;

    internal ShapeTree Tree => _tree;

    // What the drawing was read from.
    internal Formats.Pptx.Charts.ChartDrawingSource? Source { get; set; }

    /// <summary>Gets the anchor of a top-level shape.</summary>
    /// <param name="shape">A shape of <see cref="Shapes"/>.</param>
    /// <returns>The anchor. For a new shape without one it follows from the transform of the shape and the size of the chart.</returns>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not a top-level shape of this chart.</exception>
    /// <exception cref="InvalidOperationException">The shape has no anchor yet, and the chart is not in a frame that could give one.</exception>
    public ChartShapeAnchor GetAnchor(Shape shape)
    {
        ThrowIfNotHere(shape);
        return _anchors.TryGetValue(shape, out ChartShapeAnchor? anchor) ? anchor : ChartShapeAnchor.FromFrame(shape.GetEffectiveFrame().Value, FrameSize);
    }

    /// <summary>Moves a top-level shape to an anchor.</summary>
    /// <param name="shape">A shape of <see cref="Shapes"/>.</param>
    /// <param name="anchor">The anchor: a relative one with both corners, or an absolute one with a corner and a size.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="shape"/> is not a top-level shape of this chart, or a value of <paramref name="anchor"/> is missing, does not belong to its kind, or is out of range: fractions go from 0 to 1.
    /// </exception>
    public void SetAnchor(Shape shape, ChartShapeAnchor anchor)
    {
        ThrowIfNotHere(shape);
        ArgumentNullException.ThrowIfNull(anchor);
        anchor.Validate(nameof(anchor));
        _ = ModelProperty.Set(this, ref _anchors, _anchors.SetItem(shape, anchor));
    }

    /// <summary>Gets the size of the chart frame.</summary>
    /// <exception cref="InvalidOperationException">The chart is not in a frame.</exception>
    internal Size2D FrameSize => Chart.Frame.GetEffectiveFrame().Value.Extent;

    internal void Load(Shape shape, ChartShapeAnchor anchor)
    {
        _anchors = _anchors.SetItem(shape, anchor);
    }

    // The drawing is a part of its own: the save compares it with that part and leaves the part of the chart as it is.
    internal override void MarkChanged()
    {
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return Source?.Copy(this, cloner) ?? new ChartUserShapes();
    }

    private void ThrowIfNotHere(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!ReferenceEquals(shape.Tree, _tree) || shape.ParentGroup is not null)
        {
            throw new ArgumentException("The shape is not a top-level user shape of this chart.", nameof(shape));
        }
    }
}
