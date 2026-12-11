// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>
/// The ordered child nodes (<c>p:childTnLst</c>) or sub nodes (<c>p:subTnLst</c>) of a <see cref="TimeNode"/> (spec 20 section
/// 3.4, FR-ANI-004, IR-ANI-004).
/// </summary>
/// <remarks>
/// <para>
/// Every node of the list is owned by the node that holds the list: its <see cref="ModelNode.Parent"/> is that node. Adding a node
/// that already has an owner throws <see cref="InvalidOperationException"/> naming the owner (the one-parent rule, spec 01 section
/// 6.1); removing a node detaches it and keeps its subtree. Moving a node to another parent is a <see cref="Remove"/> followed by
/// an <see cref="Add"/> or <see cref="Insert"/>.
/// </para>
/// <para>
/// Only container nodes may have child nodes (FR-ANI-005): adding to the child list of a behavior or media node throws
/// <see cref="InvalidOperationException"/>. Every mutation records one change of the presentation.
/// </para>
/// </remarks>
public sealed class TimeNodeList : ModelCollection<TimeNode>
{
    private readonly TimeNode _owner;
    private readonly bool _isSubNodeList;

    /// <summary>Initializes the empty list of <paramref name="owner"/>.</summary>
    /// <param name="owner">The node that holds the list.</param>
    /// <param name="isSubNodeList"><see langword="true"/> for <c>p:subTnLst</c>, <see langword="false"/> for <c>p:childTnLst</c>.</param>
    internal TimeNodeList(TimeNode owner, bool isSubNodeList)
        : base(owner)
    {
        _owner = owner;
        _isSubNodeList = isSubNodeList;
    }

    /// <summary>Appends a detached node.</summary>
    /// <param name="node">The node; it must have no owner, for example because it was removed from another list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="node"/> has an owner (the message names it), it is the node that holds this list or contains it, or this is the
    /// child list of a leaf node. Nothing changes.
    /// </exception>
    public void Add(TimeNode node)
    {
        Insert(Count, node);
    }

    /// <summary>Inserts a detached node at <paramref name="index"/>; the nodes from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to <see cref="ModelCollection{T}.Count"/> inclusive.</param>
    /// <param name="node">The node; it must have no owner, for example because it was removed from another list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the count.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="node"/> has an owner (the message names it), it is the node that holds this list or contains it, or this is the
    /// child list of a leaf node. Nothing changes.
    /// </exception>
    public void Insert(int index, TimeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        AttachAt(index, node);
    }

    /// <summary>Removes <paramref name="node"/> from this list and detaches it, with its subtree.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the node was removed; <see langword="false"/> when it is not in this list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public bool Remove(TimeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return DetachItem(node);
    }

    /// <summary>
    /// Moves the node at <paramref name="fromIndex"/> so that it ends at <paramref name="toIndex"/>; the nodes between shift by
    /// one. The node keeps its parent. Moving a node to its own position changes nothing.
    /// </summary>
    /// <param name="fromIndex">The current position.</param>
    /// <param name="toIndex">The position after the move.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative or not less than the count.</exception>
    public void Move(int fromIndex, int toIndex)
    {
        _ = MoveItem(fromIndex, toIndex);
    }

    /// <inheritdoc/>
    /// <remarks>Refuses every node when the list is the child list of a leaf node (FR-ANI-005).</remarks>
    private protected override void OnAttaching(TimeNode item)
    {
        if (!_isSubNodeList && !_owner.IsContainer)
        {
            throw new InvalidOperationException(
                "Cannot add " + item.DiagnosticName + " as a child of " + _owner.DiagnosticName
                + ": only time containers (parallel, sequence and exclusive nodes) can have child nodes.");
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// When the list is part of a <see cref="SlideTiming"/>, the nodes of the added subtree join its ID space: IDs they carry are
    /// reserved and nodes without one get a new one (FR-ANI-006), and the node index is invalidated (FR-ANI-008).
    /// </remarks>
    private protected override void OnAttached(TimeNode item)
    {
        _owner.FindTiming()?.OnSubtreeAttached(item);
    }

    /// <inheritdoc/>
    /// <remarks>The IDs of the removed subtree stay reserved in the timing; the node index is invalidated (FR-ANI-008).</remarks>
    private protected override void OnDetached(TimeNode item)
    {
        _owner.FindTiming()?.InvalidateIndex();
    }
}
