// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes;

// The declared transform of a shape and what is computed from it: the effective frame, the local-to-slide transform and the bounds on the
// slide (spec 09 sections 3.4 and 6.1 to 6.3, T09.06.01, T09.06.04). The public property that declares a transform is T09.06.03.
public abstract partial class Shape
{
    private DeclaredTransform? _transform;

    /// <summary>
    /// Gets or sets the transform that the shape declares (<c>a:xfrm</c> of <c>p:spPr</c>, <c>p:xfrm</c> of a graphic frame), or
    /// <see langword="null"/> when it declares none: a placeholder then inherits its frame and any other shape has none. It is the one place
    /// where the transform is kept; the table of the readers and writers (<c>ShapeTransformTable</c>) stores and takes it here. A group
    /// declares <see cref="GroupShape.DeclaredGroupTransform"/> instead.
    /// </summary>
    /// <remarks>
    /// The value is stored as given: completing a partial transform of a placeholder (FR-SHP-058) is left to the caller. Setting another
    /// value is one mutation of the presentation, which makes every cached effective value stale (FR-ARC-031).
    /// </remarks>
    /// <exception cref="InvalidOperationException">The shape is a group and the value is not <see langword="null"/>.</exception>
    internal DeclaredTransform? DeclaredTransform
    {
        get => _transform;
        set
        {
            if (value is not null && this is GroupShape)
            {
                throw new InvalidOperationException(DiagnosticName + " is a group: set its DeclaredGroupTransform, which has a child space.");
            }

            ModelProperty.Set(this, ref _transform, value);
        }
    }

    /// <summary>
    /// Stores the declared transform as a part of a larger mutation of the shape: it is journaled, so that undo covers it, and the caller records the
    /// change with <see cref="ModelNode.OnChanged"/> right after.
    /// </summary>
    /// <param name="value">The transform.</param>
    private protected void ReplaceTransform(DeclaredTransform? value)
    {
        ModelProperty.WillSet(this, ref _transform);
        _transform = value;
    }

    /// <summary>
    /// Returns the effective frame of the shape: the offset, extent, rotation and flips in the coordinate space of its parent, after
    /// placeholder inheritance (FR-SHP-051, IR-SHP-009). Each component is resolved on its own: the value that the shape declares
    /// (<c>a:xfrm</c>, ECMA-376 Part 1 §20.1.7.6); else, for a placeholder, the value of its layout placeholder, then of its master placeholder
    /// (<see cref="GetPlaceholderChain"/>); else zero, or <see langword="false"/> for a flip.
    /// </summary>
    /// <returns>
    /// The frame, with the rotation normalized to [0, 360) degrees, and where it comes from. The components may come from several levels; the
    /// <see cref="EffectiveValue{T}.Source"/> is then the strongest of them, and <see cref="EffectiveValue{T}.SourceNode"/> is the shape of that
    /// level. <see cref="SourceLevel.BuiltInDefault"/> means that no level declares any component: the frame has no size and lies at the origin.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The result is cached per presentation version (FR-ARC-031): until the model changes a call returns the same value without allocating,
    /// from any number of threads, and any change, on the shape, its layout placeholder or its master placeholder, makes the next call resolve
    /// it again. A shape that is not part of a presentation is resolved on every call.
    /// </para>
    /// <para>
    /// The frame of a shape in a group is in the child space of the group; <see cref="GetSlideBounds"/> and
    /// <see cref="GetLocalToSlideTransform"/> give positions on the slide. Placeholders of slides inherit once slides are bound to a layout
    /// (T07.09.01); until then their chain is empty, as <see cref="ExplainPlaceholderBinding"/> tells.
    /// </para>
    /// </remarks>
    public EffectiveValue<ShapeFrame> GetEffectiveFrame()
    {
        return EffectiveFrameResolver.Default.Get(this);
    }

    /// <summary>
    /// Returns the transform from the local box of the shape to slide coordinates, composed from the effective frames of the shape and of every
    /// group around it (FR-SHP-053, spec 09 section 6.2). The scale that a group applies through its child space (<c>a:chOff</c>, <c>a:chExt</c>,
    /// ECMA-376 Part 1 §20.1.7.5) goes into the size of the local box, so the matrix only rotates, mirrors and moves.
    /// </summary>
    /// <returns>The rigid transform with the size of the local box.</returns>
    /// <remarks>
    /// Cached like <see cref="GetEffectiveFrame"/>; moving the shape to another group, or changing a group around it, makes the next call
    /// compose it again. A group whose child extent is zero or not declared uses the scale 1 on that axis and reports PS0904 to the editing
    /// diagnostics of the presentation (FR-SHP-055). A detached shape is placed by its own frame and those of the groups it is still in.
    /// </remarks>
    public ShapeTransform GetLocalToSlideTransform()
    {
        return EffectiveFrameResolver.Default.GetLocalToSlide(this);
    }

    /// <summary>Returns an upright rectangle on the slide that measures the shape (FR-SHP-056, spec 09 section 6.3).</summary>
    /// <param name="kind">What to measure; by default the frame after every rotation and flip.</param>
    /// <returns>
    /// The rectangle in slide coordinates. Each edge is rounded to the nearest EMU, ties away from zero; width and height are never negative
    /// and are 0 for a shape without size, for example a horizontal line, whose position is still given.
    /// </returns>
    /// <remarks>
    /// The effective frame (<c>a:xfrm</c>, ECMA-376 Part 1 §20.1.7.6) and the groups around the shape decide the rectangle. The bounds of a
    /// group are those of its own frame, whether or not its children reach beyond it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="BoundsKind"/>.</exception>
    public Rect2D GetSlideBounds(BoundsKind kind = BoundsKind.RotatedFrame)
    {
        return ShapeBounds.Get(this, kind);
    }
}
