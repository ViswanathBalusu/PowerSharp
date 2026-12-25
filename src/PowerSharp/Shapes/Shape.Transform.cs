// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes;

// The declared transform of a shape and what is computed from it: the effective frame, the local-to-slide transform and the bounds on the
// slide (spec 09 sections 3.4 and 6.1 to 6.3, T09.06.01, T09.06.03, T09.06.04).
public abstract partial class Shape
{
    private DeclaredTransform? _transform;

    /// <summary>
    /// Gets or sets a value indicating whether the rotation or the flips of the shape are from the PPTX file from which a deck of another format was made. A frame of a kind that is not shown
    /// rotated is written with them then, as after a load of that file (SR-SHP-080).
    /// </summary>
    internal bool HasReadRotation { get; set; }

    /// <summary>
    /// Gets or sets the transform that the shape declares (<c>a:xfrm</c> of <c>p:spPr</c>, <c>p:xfrm</c> of a graphic frame, ECMA-376 Part 1 §20.1.7.6), or
    /// <see langword="null"/> when it declares none: a placeholder then inherits its frame, and any other shape has none.
    /// <see cref="GetEffectiveFrame"/> gives the frame that applies.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Partial values.</b> A component that the value leaves <see langword="null"/> is not removed. It keeps what the shape declares; for a placeholder that
    /// does not declare it, it is taken from the effective frame, so the first change of any part declares the whole transform, and position and size
    /// stop inheriting together (FR-SHP-058). <c>shape.Transform = new DeclaredTransform(offset, null, null, null, null)</c> therefore moves any shape
    /// and leaves its size, rotation and flips as they are. A placeholder that has no placeholder to inherit from is completed like any other shape.
    /// </para>
    /// <para>
    /// <b>Removing.</b> Setting <see langword="null"/> removes the whole transform, and a placeholder inherits again. To remove one component set
    /// <see langword="null"/> first and then the components to keep.
    /// </para>
    /// <para>
    /// Any set is one change that undo takes back as a whole; one that leaves the transform as it is records nothing. For a group the property is the frame
    /// of <see cref="GroupShape.Transform"/>, and setting it keeps the child space, so the children move and scale with the group (FR-SHP-059).
    /// </para>
    /// </remarks>
    public DeclaredTransform? Transform
    {
        get => this is GroupShape group ? group.FrameTransform : _transform;
        set
        {
            if (this is GroupShape group)
            {
                group.FrameTransform = value;
                return;
            }

            DeclaredTransform = value is null ? null : CompleteFrame(value, _transform);
        }
    }

    /// <summary>
    /// Gets or sets the transform that the shape declares (<c>a:xfrm</c> of <c>p:spPr</c>, <c>p:xfrm</c> of a graphic frame), or
    /// <see langword="null"/> when it declares none: a placeholder then inherits its frame and any other shape has none. It is the one place
    /// where the transform is kept; the table of the readers and writers (<c>ShapeTransformTable</c>) stores and takes it here. A group
    /// declares <see cref="GroupShape.DeclaredGroupTransform"/> instead.
    /// </summary>
    /// <remarks>
    /// The value is stored as given, as the readers need it; <see cref="Transform"/> completes a partial one (FR-SHP-058). Setting another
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

            if (Equals(_transform, value))
            {
                return;
            }

            // The connectors glued to the shape follow in the same change (FR-SHP-184).
            using ChangeBatch follow = ConnectorUpdater.Begin(this);
            bool resized = _transform is { Extent: { } old } && value?.Extent != old;
            ModelProperty.Set(this, ref _transform, value);
            if (resized)
            {
                OnResized();
            }
        }
    }

    /// <summary>
    /// Stores the declared transform as a part of a larger mutation of the shape: it is journaled, so that undo covers it, and the caller records the
    /// change with <see cref="ModelNode.OnChanged"/> right after.
    /// </summary>
    /// <param name="value">The transform.</param>
    private protected void ReplaceTransform(DeclaredTransform? value)
    {
        bool resized = _transform is { Extent: { } old } && value?.Extent != old;
        ModelProperty.WillSet(this, ref _transform);
        _transform = value;
        if (resized)
        {
            OnResized();
        }
    }

    // Called in the change that gives the shape another size than the one it declared. An override may only change what follows from the size.
    private protected virtual void OnResized()
    {
    }

    /// <summary>
    /// Completes the frame that a caller sets (FR-SHP-058): a component that it leaves out keeps the declared value, and for a placeholder that inherits from
    /// another one the rest comes from the effective frame as it is before the change.
    /// </summary>
    /// <param name="value">The frame that is set. An empty one sets no part, so a placeholder goes on inheriting.</param>
    /// <param name="declared">The frame that the shape declares, or <see langword="null"/>.</param>
    /// <returns>The frame to declare.</returns>
    private protected DeclaredTransform CompleteFrame(DeclaredTransform value, DeclaredTransform? declared)
    {
        var completed = new DeclaredTransform(
            value.Offset ?? declared?.Offset,
            value.Extent ?? declared?.Extent,
            value.Rotation ?? declared?.Rotation,
            value.FlipHorizontal ?? declared?.FlipHorizontal,
            value.FlipVertical ?? declared?.FlipVertical);
        if (value.IsEmpty || GetPlaceholderParent() is null)
        {
            return completed;
        }

        ShapeFrame frame = GetEffectiveFrame().Value;
        return new DeclaredTransform(
            completed.Offset ?? frame.Offset,
            completed.Extent ?? frame.Extent,
            completed.Rotation ?? frame.Rotation,
            completed.FlipHorizontal ?? frame.FlipHorizontal,
            completed.FlipVertical ?? frame.FlipVertical);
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
    /// diagnostics of the presentation (FR-SHP-055). A detached shape is placed by its own frame and those of the groups it is still in. Tables, charts,
    /// SmartArt, legacy diagrams and unknown graphic frames are placed without their own rotation and flips, which they keep but which are not rendered
    /// (FR-SHP-060, spec 09 section 6.17); a rotated group around them still turns them.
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
    /// group are those of its own frame, whether or not its children reach beyond it. The own rotation and flips count only for the kinds that are
    /// rendered with them, as for <see cref="GetLocalToSlideTransform"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="BoundsKind"/>.</exception>
    public Rect2D GetSlideBounds(BoundsKind kind = BoundsKind.RotatedFrame)
    {
        return ShapeBounds.Get(this, kind);
    }

    /// <summary>
    /// Tells whether a point of the slide is on the shape (FR-SHP-057): in the area that its fill has or, when it has a visible line, on that line, which counts as
    /// at least 3 points wide. A group is hit where one of its shapes is; tables, charts and other frames are hit in their box.
    /// </summary>
    /// <param name="slidePoint">The point in slide coordinates.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns><see langword="true"/> when the point is on the shape.</returns>
    /// <remarks>
    /// The geometry (<c>a:prstGeom</c> or <c>a:custGeom</c>, ECMA-376 Part 1 §20.1.9) is tested in the local space of the shape, so rotation, flips and groups
    /// count. Joins and ends of a line count as round and dashes as solid; arrowheads, effects, hidden shapes and shapes in front do not matter.
    /// </remarks>
    public bool HitTest(Point2D slidePoint, HitTestOptions? options = null)
    {
        return ShapeHitTester.HitTest(this, slidePoint, options ?? HitTestOptions.Default);
    }
}
