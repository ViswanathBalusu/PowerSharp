// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

// The move between parents (spec 09 FR-SHP-012, FR-SHP-259, T09.08.08).
public abstract partial class Shape
{
    /// <summary>
    /// Moves this shape, with everything inside it, to a place in another group, in the tree of its page or in that of another page, without moving it on the slide: the frame is rewritten in the coordinates
    /// of the new parent, so that position, size, rotation and flips look the same (FR-SHP-259).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Inside its page the shape keeps its ID and everything that refers to it: connectors, comments, hyperlinks and animations. On another page it gets a new ID (FR-SHP-012), and what referred to it on the
    /// old page is cleaned up as by <see cref="ShapeCollection.Remove"/>. A group that is empty afterwards is removed (FR-SHP-207).
    /// </para>
    /// <para>The frame is rounded to whole EMU of the new parent. The move is one change of the presentation and one undo step.</para>
    /// </remarks>
    /// <param name="target">The shapes of the new parent; the collection that holds this shape only changes the z position.</param>
    /// <param name="index">The z position in <paramref name="target"/>, counted without this shape: from 0 (backmost) to the number of the other shapes (frontmost).</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range, or the frame would be outside the coordinates of the format.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is inside this shape, in no tree or in another presentation, or it is the collection of a group and this shape is a placeholder.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// This shape is in no tree, or it keeps content that refers to parts of its page and cannot be carried to another page.
    /// </exception>
    public void MoveTo(ShapeCollection target, int index)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (ParentCollection is not { } source || Tree is not { } tree || Presentation is not { } presentation)
        {
            throw new InvalidOperationException("Cannot move " + DiagnosticName + ": it is in no shape tree of a presentation. Add it to a page instead.");
        }

        bool sameParent = ReferenceEquals(source, target);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, sameParent ? target.Count - 1 : target.Count);
        if (sameParent)
        {
            source.Move(source.IndexOf(this), index);
            return;
        }

        var owner = (ModelNode)target.Owner;
        ShapeTree? targetTree = owner as ShapeTree ?? (owner as GroupShape)?.Tree;
        if (targetTree is null || !ReferenceEquals(targetTree.Presentation, presentation))
        {
            throw new ArgumentException("The target of " + DiagnosticName + " is not in a shape tree of the same presentation.", nameof(target));
        }

        if (IsSelfOrAncestorOf(owner))
        {
            throw new ArgumentException(DiagnosticName + " cannot be moved into itself.", nameof(target));
        }

        if (Placeholder is not null && owner is GroupShape)
        {
            throw new ArgumentException(DiagnosticName + " is a placeholder, and a group cannot hold placeholders.", nameof(target));
        }

        // Everything that can fail comes before the first change.
        bool sameTree = ReferenceEquals(tree, targetTree);
        if (!sameTree)
        {
            ShapeCloner.ThrowIfBoundToPage(presentation, this, targetTree);
        }

        ShapeFrame before = GetEffectiveFrame().Value;
        ShapeFrame after = ShapePose.Of(this).ToFrameIn(owner as GroupShape);
        var stamp = PresentationVersion.Find(this);
        using var mutation = MutationScope.Begin(stamp);
        stamp?.BeginBatch();
        try
        {
            if (sameTree)
            {
                source.MoveOut(this, target, index);
            }
            else
            {
                source.MoveToOtherTree(this, target, index);
                if (Placeholder is not null && targetTree.Parent is SlideLayout or SlideMaster)
                {
                    // Shapes that come to a layout or a master are no placeholders (FR-SHP-257).
                    Placeholder = null;
                    IsUserDrawn = true;
                }

                // The change that is recorded has the presentation as its scope, so the parts of the two pages are marked here.
                MarkSourceDirty(presentation, tree);
                MarkSourceDirty(presentation, targetTree);
            }

            if (after != before || !sameTree)
            {
                DeclareFrame(after);
            }

            source.RemoveGroupIfEmpty();
        }
        finally
        {
            stamp?.EndBatch(sameTree ? tree : presentation, changed: false);
        }
    }

    // A page that was read from a file is written from the model on the next save, and not copied.
    private static void MarkSourceDirty(Presentation presentation, ShapeTree tree)
    {
        if (tree.Parent is SlideBase page && presentation.SourcePackage is { } source && source.Pages.TryGetValue(page, out Formats.Pptx.SourcePage? kept))
        {
            source.Content.Tracker?.MarkDirty(kept.Part.Name);
        }
    }

    /// <summary>Declares every component of the frame. A group keeps its child space, so its children follow the frame.</summary>
    /// <param name="frame">The frame in the coordinates of the parent.</param>
    internal void DeclareFrame(ShapeFrame frame)
    {
        if (this is GroupShape group)
        {
            DeclaredGroupTransform? declared = group.DeclaredGroupTransform;
            group.DeclaredGroupTransform = new DeclaredGroupTransform(
                frame.Offset,
                frame.Extent,
                declared?.ChildOffset,
                declared?.ChildExtent,
                OrAbsent(frame.Rotation, declared?.Rotation),
                OrAbsent(frame.FlipHorizontal, declared?.FlipHorizontal),
                OrAbsent(frame.FlipVertical, declared?.FlipVertical));
            return;
        }

        DeclaredTransform? transform = DeclaredTransform;
        bool inherits = Placeholder is not null;
        DeclaredTransform = new DeclaredTransform(
            frame.Offset,
            frame.Extent,
            inherits ? frame.Rotation : OrAbsent(frame.Rotation, transform?.Rotation),
            inherits ? frame.FlipHorizontal : OrAbsent(frame.FlipHorizontal, transform?.FlipHorizontal),
            inherits ? frame.FlipVertical : OrAbsent(frame.FlipVertical, transform?.FlipVertical));

        // A default that was not declared stays undeclared.
        static T? OrAbsent<T>(T value, T? declared)
            where T : struct, IEquatable<T>
        {
            return declared is null && value.Equals(default) ? null : value;
        }
    }
}
