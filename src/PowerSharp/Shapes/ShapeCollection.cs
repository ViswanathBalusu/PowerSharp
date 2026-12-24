// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Shapes;

/// <summary>
/// The shapes of a <see cref="ShapeTree"/> or a <see cref="GroupShape"/>, in z-order: index 0 is backmost (spec 09
/// sections 3.2 and 3.4, IR-SHP-002, FR-SHP-003).
/// </summary>
/// <remarks>
/// <para>
/// Every shape of the collection is owned by the tree or group that holds it: its <see cref="ModelNode.Parent"/> is that
/// node. Inserting a shape that already has an owner throws <see cref="InvalidOperationException"/> naming the owner;
/// removing a shape detaches it and keeps its subtree and its ID. Moving a shape to another parent is a
/// <see cref="Remove"/> followed by an <see cref="Add"/> or <see cref="Insert"/>: inside one tree the shape and the shapes
/// in it keep their IDs, and in another tree they get new IDs from that tree (FR-SHP-012). A shape inserted into a group
/// that is not part of a tree gets its ID when the group is inserted into one. Because a removal frees the connectors glued to the
/// shape and retargets its comments, such a move does not keep them.
/// </para>
/// <para>
/// Every mutation records one change of the presentation. A removal that would leave the group holding this collection
/// empty removes the group too, with every enclosing group left empty, as that one change (FR-SHP-207). The z-order methods
/// are added by S09.10 and the kind-specific factories by the chapters that own each kind (IR-SHP-002). A new shape gets a creation ID, and
/// content that is added to a layout or a master is marked as drawn by the user, as in PowerPoint (FR-SHP-024, FR-SHP-026).
/// </para>
/// </remarks>
public sealed partial class ShapeCollection : ModelCollection<Shape>
{
    /// <summary>Initializes the root collection of <paramref name="owner"/>.</summary>
    /// <param name="owner">The tree that holds the collection.</param>
    internal ShapeCollection(ShapeTree owner)
        : base(owner)
    {
    }

    /// <summary>Initializes the child collection of <paramref name="owner"/>.</summary>
    /// <param name="owner">The group that holds the collection.</param>
    internal ShapeCollection(GroupShape owner)
        : base(owner)
    {
    }

    /// <summary>
    /// Gets the tree the shapes of this collection belong to, or <see langword="null"/> when the collection is held by a
    /// group that is not part of a tree.
    /// </summary>
    private ShapeTree? OwningTree => Owner switch
    {
        ShapeTree tree => tree,
        GroupShape group => group.Tree,
        _ => null,
    };

    /// <summary>Appends a detached shape, so that it is in front of every other shape of this collection.</summary>
    /// <param name="shape">The shape; it must have no owner, for example because it was removed from another collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="shape"/> is in a collection (the message names its owner), or it is the group that holds this
    /// collection or contains it. Nothing changes.
    /// </exception>
    public void Add(Shape shape)
    {
        Insert(Count, shape);
    }

    /// <summary>
    /// Inserts a detached shape at <paramref name="index"/>; the shapes from that position on move one step to the front.
    /// </summary>
    /// <param name="index">The z position, from 0 (backmost) to <see cref="ModelCollection{T}.Count"/> (frontmost) inclusive.</param>
    /// <param name="shape">The shape; it must have no owner, for example because it was removed from another collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the count.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="shape"/> is in a collection (the message names its owner), or it is the group that holds this
    /// collection or contains it. Nothing changes.
    /// </exception>
    public void Insert(int index, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        AttachAt(index, shape);
    }

    /// <summary>
    /// Moves the shape at <paramref name="fromIndex"/> so that it ends at <paramref name="toIndex"/>; the shapes between
    /// shift by one. The shape keeps its parent and its ID. Moving a shape to its own position changes nothing.
    /// </summary>
    /// <param name="fromIndex">The current z position.</param>
    /// <param name="toIndex">The z position after the move.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative or not less than the count.</exception>
    public void Move(int fromIndex, int toIndex)
    {
        _ = MoveItem(fromIndex, toIndex);
    }

    /// <inheritdoc/>
    /// <remarks>Gives the shape and every shape inside it an ID of the tree this collection belongs to, and the rest of its identity (FR-SHP-012, FR-SHP-024, FR-SHP-026).</remarks>
    private protected override void OnAttaching(Shape item)
    {
        ShapeTree? tree = OwningTree;
        HyperlinkTargetTracker.ThrowIfForeignTarget(item, FindPresentation());
        if (tree is { IsIdAssignmentDeferred: false, Parent: ChartUserShapes { ChartOrNull: { } chart } } && !IsUndoing)
        {
            ChartLimits.CheckUserShapes(chart, tree.Descendants().Count() + ListSubtrees([item]).Count);
        }

        GiveIdentity(item);
    }

    /// <inheritdoc/>
    /// <remarks>Registers the references to custom XML parts of the shape and of every shape inside it (FR-DOM-206).</remarks>
    private protected override void OnAttached(Shape item)
    {
        if (!IsUndoing && OwningTree is { IsIdAssignmentDeferred: false, Parent: SlideBase page })
        {
            if (item is not GroupShape)
            {
                item.ExistingCustomData?.Join(page.HomePresentation);
                return;
            }

            foreach (Shape shape in ListSubtrees([item]))
            {
                shape.ExistingCustomData?.Join(page.HomePresentation);
            }
        }
    }

    // Gives a detached shape about to join this collection, and every shape inside it, what the tree decides: the ID (FR-SHP-012); the creation ID of a shape that gets its first ID, which is one that PowerSharp
    // made (FR-SHP-024); and the user-drawn flag of content that is added to a layout or a master (FR-SHP-026), except a placeholder, which PowerPoint does not flag. A shape that a reader attaches keeps what the
    // file says, and so does a shape that comes back to its tree.
    private void GiveIdentity(Shape item)
    {
        if (OwningTree is not { IsIdAssignmentDeferred: false } tree)
        {
            return;
        }

        if (item is not GroupShape)
        {
            bool isNew = IsNewIn(tree, item);
            tree.AssignIds(item);
            if (isNew && FindPresentation() is { } home)
            {
                item.IssueCreationId(home.Ids.Seed, tree.Parent as SlideBase, ModelJournal.FindAllocators(tree, item));
            }

            return;
        }

        List<Shape>? created = null;
        foreach (Shape shape in ListSubtrees([item]))
        {
            if (IsNewIn(tree, shape))
            {
                (created ??= []).Add(shape);
            }
        }

        tree.AssignIds(item);
        if (created is null || FindPresentation() is not { } presentation)
        {
            return;
        }

        IAllocatorJournal? journal = ModelJournal.FindAllocators(tree, item);
        foreach (Shape shape in created)
        {
            shape.IssueCreationId(presentation.Ids.Seed, tree.Parent as SlideBase, journal);
        }
    }

    // Marks one shape that joins a tree as drawn by the user where the tree is a template, and tells whether the shape has no ID yet.
    private static bool IsNewIn(ShapeTree tree, Shape shape)
    {
        if (ReferenceEquals(shape.IdTree, tree))
        {
            return false;
        }

        bool isNew = !shape.HasId;
        if (tree.Parent is SlideLayout or SlideMaster && shape.Placeholder is null && !(shape.IsFromFile && shape.IdTree is null))
        {
            shape.IsUserDrawn = true;
        }

        return isNew;
    }

    /// <inheritdoc/>
    /// <remarks>Retargets the comments anchored to the shape or to a shape inside it to their slide (FR-DOM-168), and releases the references of these shapes to custom XML parts (FR-DOM-206).</remarks>
    private protected override void OnDetached(Shape item)
    {
        // A move keeps the anchors, and an undo restores them itself: they are fields that the journal holds.
        if (!_isMovingOut && !IsUndoing)
        {
            CommentAnchorTracker.OnShapeRemoved(OwningTree, item);
            foreach (Shape shape in ListSubtrees([item]))
            {
                shape.ExistingCustomData?.Leave();
            }
        }
    }
}
