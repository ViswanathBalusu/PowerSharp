// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

// The declared transform of a group with its child space (spec 09 sections 3.4 and 5.4, SR-SHP-041, T09.06.03).
public sealed partial class GroupShape
{
    private DeclaredGroupTransform? _groupTransform;

    /// <summary>
    /// Gets or sets the transform that the group declares (<c>a:xfrm</c> of <c>p:grpSpPr</c>, ECMA-376 Part 1 §20.1.7.5): its frame and the space of its
    /// children, <c>a:chOff</c> and <c>a:chExt</c>, which is mapped onto the frame. <see langword="null"/> means that it declares none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Moving and resizing.</b> A new offset or extent moves and scales the children with the group, because the child space stays as it is
    /// (FR-SHP-059): nothing is written to the children. A group that does not declare the extent of its child space, or declares 0, does not scale its
    /// children; when the extent of such a group with children changes, the group declares the child space that it had, so that they scale with it. Set
    /// <see cref="DeclaredGroupTransform.ChildExtent"/> together with the extent to choose another scale.
    /// </para>
    /// <para>
    /// <b>Partial values.</b> As for <see cref="Shape.Transform"/>, a component that the value leaves <see langword="null"/> keeps what the group
    /// declares. Setting <see langword="null"/> removes the whole transform.
    /// </para>
    /// <para>The same property reached through a variable of type <see cref="Shape"/> has the frame alone, and setting it there resizes the group in the same way.</para>
    /// </remarks>
    public new DeclaredGroupTransform? Transform
    {
        get => _groupTransform;
        set => DeclaredGroupTransform = value is null ? null : Complete(value);
    }

    /// <summary>
    /// Gets or sets the transform that the group declares (<c>a:xfrm</c> of <c>p:grpSpPr</c>), or <see langword="null"/> when it declares none, as it is
    /// given. It is the one place where the transform of a group is kept, as <see cref="Shape.DeclaredTransform"/> is for every other kind. Setting another
    /// value is one mutation of the presentation.
    /// </summary>
    internal DeclaredGroupTransform? DeclaredGroupTransform
    {
        get => _groupTransform;
        set
        {
            if (Equals(_groupTransform, value))
            {
                return;
            }

            // The connectors glued to the shapes inside follow in the same change (FR-SHP-184).
            using ChangeBatch follow = ConnectorUpdater.Begin(this);
            ModelProperty.Set(this, ref _groupTransform, value);
        }
    }

    /// <summary>Gets or sets the frame part of the declared transform, which is <see cref="Shape.Transform"/> of a group.</summary>
    internal DeclaredTransform? FrameTransform
    {
        get => FrameOf(_groupTransform);
        set => Transform = value is null
            ? null
            : new DeclaredGroupTransform(value.Offset, value.Extent, null, null, value.Rotation, value.FlipHorizontal, value.FlipVertical);
    }

    private static DeclaredTransform? FrameOf(DeclaredGroupTransform? transform)
    {
        return transform is null
            ? null
            : new DeclaredTransform(transform.Offset, transform.Extent, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical);
    }

    // The transform to store for a value that a caller sets: no component is lost, and the children follow the frame.
    private DeclaredGroupTransform Complete(DeclaredGroupTransform value)
    {
        DeclaredGroupTransform? declared = _groupTransform;
        DeclaredTransform frame = CompleteFrame(FrameOf(value)!, FrameOf(declared));
        var completed = new DeclaredGroupTransform(
            frame.Offset,
            frame.Extent,
            value.ChildOffset ?? declared?.ChildOffset,
            value.ChildExtent ?? declared?.ChildExtent,
            frame.Rotation,
            frame.FlipHorizontal,
            frame.FlipVertical);
        bool setsChildExtent = value.ChildExtent is not null && value.ChildExtent != declared?.ChildExtent;
        return setsChildExtent ? completed : KeepChildrenInStep(completed);
    }
}
