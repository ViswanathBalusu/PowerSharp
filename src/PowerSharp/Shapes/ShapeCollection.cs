// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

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
/// that is not part of a tree gets its ID when the group is inserted into one.
/// </para>
/// <para>
/// Every mutation records one change of the presentation. A removal that would leave the group holding this collection
/// empty removes the group too, with every enclosing group left empty, as that one change (FR-SHP-207). The z-order methods
/// are added by S09.10 and the kind-specific factories by the chapters that own each kind (IR-SHP-002).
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
    /// Removes <paramref name="shape"/> from this collection and detaches it, with its subtree and its ID. When it is the last
    /// child of a group, the group is removed too (FR-SHP-207).
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool Remove(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        int index = IndexOf(shape);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Removes the shape at <paramref name="index"/> and detaches it, with its subtree and its ID. When it is the last child of
    /// a group, the group is removed too (FR-SHP-207).
    /// </summary>
    /// <param name="index">The z position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the count.</exception>
    public void RemoveAt(int index)
    {
        if (index == 0 && Count == 1 && Owner is GroupShape group && group.RemoveWithAllChildren())
        {
            return;
        }

        _ = DetachAt(index);
    }

    /// <summary>
    /// Removes and detaches every shape of this collection; the collection of a group removes the group too (FR-SHP-207).
    /// Clearing an empty collection changes nothing.
    /// </summary>
    public void Clear()
    {
        if (Owner is GroupShape group && group.RemoveWithAllChildren())
        {
            return;
        }

        DetachAll();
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
    /// <remarks>Gives the shape and every shape inside it an ID of the tree this collection belongs to (FR-SHP-012).</remarks>
    private protected override void OnAttaching(Shape item)
    {
        ShapeTree? tree = OwningTree;
        HyperlinkTargetTracker.ThrowIfForeignTarget(item, tree?.Presentation ?? (tree?.Parent as SlideBase)?.HomePresentation);
        tree?.AssignIds(item);
    }

    /// <inheritdoc/>
    /// <remarks>Retargets the comments anchored to the shape or to a shape inside it to their slide (FR-DOM-168).</remarks>
    private protected override void OnDetached(Shape item)
    {
        CommentAnchorTracker.OnShapeRemoved(OwningTree, item);
    }
}
