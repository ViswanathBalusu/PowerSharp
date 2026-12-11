// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Animation;

/// <summary>
/// The animation timing of a slide, a layout or a master (<c>p:timing</c>, spec 20 section 3.4). This part of the class holds the
/// time node IDs and the lookup by ID (T20.04.04, FR-ANI-006, FR-ANI-008); the root, the builds and the accessors of the parts that
/// own a timing are added by T20.04.07.
/// </summary>
/// <remarks>
/// <para>
/// Every node of the tree has an ID that is unique in the timing (invariant 1 of section 3.11). IDs read from a file are reserved
/// and keep their value; a node that joins the tree without an ID gets one above every ID the timing ever used, so an ID is never
/// reused within the life of the timing, also not after its node was removed. The IDs are assigned in document order (a node, then
/// its children, then its sub nodes), so the same edits give the same IDs.
/// </para>
/// <para>
/// <see cref="FindNode"/> uses an index that is built on the first call and dropped by every change of the tree.
/// </para>
/// </remarks>
public sealed partial class SlideTiming : ModelNode
{
    private readonly TimeNodeIdAllocator _nodeIds = new();

    // The root slot of the tree; T20.04.07 exposes it as Root and creates the tmRoot container.
    private ParallelTimeNode? _root;

    // Immutable once published: rebuilt from the tree on demand, so that readers on several threads share it safely.
    private Dictionary<uint, TimeNode>? _index;

    /// <summary>Initializes an empty timing without a root.</summary>
    internal SlideTiming()
    {
    }

    /// <summary>Gets the allocator of the node IDs of this timing; a reader uses it to find IDs that are used already.</summary>
    internal TimeNodeIdAllocator NodeIds => _nodeIds;

    /// <summary>Gets the root of the tree, or <see langword="null"/> when the timing has none.</summary>
    internal ParallelTimeNode? RootOrNull => _root;

    /// <summary>
    /// Finds a node of the tree by the ID of its <see cref="CommonTimeNode"/>. The first call builds an index of the tree; later
    /// calls take constant time until the tree changes.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <returns>The node, or <see langword="null"/> when no node of the tree has the ID, for example because its node was removed.</returns>
    public TimeNode? FindNode(uint id)
    {
        Dictionary<uint, TimeNode> index = Volatile.Read(ref _index) ?? BuildIndex();
        return index.GetValueOrDefault(id);
    }

    /// <summary>Replaces the root of the tree. The IDs of the new tree are reserved or allocated before it is attached.</summary>
    /// <param name="root">The new root, or <see langword="null"/> to empty the slot.</param>
    /// <exception cref="InvalidOperationException"><paramref name="root"/> is owned elsewhere.</exception>
    internal void SetRoot(ParallelTimeNode? root)
    {
        if (ReferenceEquals(_root, root))
        {
            return;
        }

        root?.ThrowIfCannotAttachTo(this);
        if (root is not null)
        {
            AssignIds(root);
        }

        InvalidateIndex();
        _ = SetChild(ref _root, root);
        InvalidateIndex();
    }

    /// <summary>
    /// Brings the nodes of a subtree that was just attached into the ID space of this timing and drops the index. IDs the nodes
    /// carry are reserved, then the nodes without one get a new ID.
    /// </summary>
    /// <param name="subtree">The attached subtree.</param>
    internal void OnSubtreeAttached(TimeNode subtree)
    {
        AssignIds(subtree);
        InvalidateIndex();
    }

    /// <summary>Drops the index, so that the next <see cref="FindNode"/> builds it again from the tree.</summary>
    internal void InvalidateIndex()
    {
        Volatile.Write(ref _index, null);
    }

    // Reserves the IDs of the subtree first, so that a new ID, which lies above every reserved one, can never collide with an ID a later
    // node of the subtree carries. An ID that is used already (a duplicate of the file, or an ID from another timing) is replaced.
    private void AssignIds(TimeNode subtree)
    {
        List<TimeNode> nodes = [];
        CollectSubtree(subtree, nodes);
        foreach (TimeNode node in nodes)
        {
            CommonTimeNode timing = node.Timing;
            if (!timing.HasId || ReferenceEquals(timing.IdScope, _nodeIds))
            {
                continue;
            }

            if (_nodeIds.TryReserve(timing.Id))
            {
                timing.SetIssuedId(timing.Id, _nodeIds);
            }
            else
            {
                timing.ClearId();
            }
        }

        foreach (TimeNode node in nodes)
        {
            CommonTimeNode timing = node.Timing;
            if (!timing.HasId)
            {
                timing.SetIssuedId(_nodeIds.Allocate(), _nodeIds);
            }
        }
    }

    // Lists the nodes of the subtree in document order: a node, its children, then its sub nodes.
    private static void CollectSubtree(TimeNode start, List<TimeNode> nodes)
    {
        Stack<TimeNode> pending = new();
        pending.Push(start);
        while (pending.Count > 0)
        {
            TimeNode node = pending.Pop();
            nodes.Add(node);
            Push(pending, node.SubNodesOrNull);
            Push(pending, node.ChildrenOrNull);
        }

        static void Push(Stack<TimeNode> pending, TimeNodeList? list)
        {
            if (list is null)
            {
                return;
            }

            for (int i = list.Count - 1; i >= 0; i--)
            {
                pending.Push(list[i]);
            }
        }
    }

    private Dictionary<uint, TimeNode> BuildIndex()
    {
        Dictionary<uint, TimeNode> index = [];
        if (_root is { } root)
        {
            List<TimeNode> nodes = [];
            CollectSubtree(root, nodes);
            foreach (TimeNode node in nodes)
            {
                if (node.Timing.HasId)
                {
                    _ = index.TryAdd(node.Timing.Id, node);
                }
            }
        }

        Volatile.Write(ref _index, index);
        return index;
    }
}
