// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Animation;

/// <summary>
/// The animation timing of a slide, a layout or a master (<c>p:timing</c>, spec 20 section 3.4). This part of the class holds the
/// time node IDs and the lookup by ID (T20.04.04, FR-ANI-006, FR-ANI-008); the root and the creation are in <c>SlideTiming.cs</c>.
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

    // Immutable once published: rebuilt from the tree on demand, so that readers on several threads share it safely.
    private Dictionary<uint, TimeNode>? _index;

    /// <summary>Gets the allocator of the node IDs of this timing; a reader uses it to find IDs that are used already.</summary>
    internal TimeNodeIdAllocator NodeIds => _nodeIds;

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

    /// <summary>
    /// Brings the nodes of a subtree that was just attached into the ID space of this timing and drops the index. IDs the nodes
    /// carry are reserved, then the nodes without one get a new ID.
    /// </summary>
    /// <param name="subtree">The attached subtree.</param>
    internal void OnSubtreeAttached(TimeNode subtree)
    {
        AssignIds(subtree, ModelJournal.FindAllocators(this));
        InvalidateIndex();
    }

    /// <summary>Drops the index, so that the next <see cref="FindNode"/> builds it again from the tree.</summary>
    internal void InvalidateIndex()
    {
        Volatile.Write(ref _index, null);
    }

    // Reserves the IDs of the subtree first, so that a new ID, which lies above every reserved one, can never collide with an ID a later
    // node of the subtree carries. An ID that is used already (a duplicate of the file, or an ID from another timing) is replaced, and the
    // conditions of the subtree that referred to the old ID follow the node that had it.
    private void AssignIds(TimeNode subtree, IAllocatorJournal? journal)
    {
        List<TimeNode> nodes = [];
        CollectSubtree(subtree, nodes);
        _nodeIds.EnsureCapacity(nodes.Count);
        uint?[] original = new uint?[nodes.Count];
        bool renumbered = false;
        for (int i = 0; i < nodes.Count; i++)
        {
            CommonTimeNode timing = nodes[i].Timing;
            if (!timing.HasId)
            {
                continue;
            }

            original[i] = timing.Id;
            if (ReferenceEquals(timing.IdScope, _nodeIds))
            {
                continue;
            }

            if (_nodeIds.TryReserve(timing.Id, journal))
            {
                timing.SetIssuedId(timing.Id, _nodeIds, journal);
            }
            else
            {
                timing.ClearId(journal);
                renumbered = true;
            }
        }

        foreach (TimeNode node in nodes)
        {
            CommonTimeNode timing = node.Timing;
            if (!timing.HasId)
            {
                timing.SetIssuedId(_nodeIds.Allocate(journal), _nodeIds, journal);
            }
        }

        if (renumbered)
        {
            RebindConditions(nodes, original);
        }
    }

    // Points the time node references of the conditions in the subtree at the nodes that now have the IDs they were written against.
    // A reference to an ID that more than one node of the subtree carried (duplicates of a file) goes to the latest of those nodes that
    // precedes the condition in document order, or to the first of them when none does; a reference to an ID that no node of the
    // subtree carried is left alone, and is reported with PS2011 when it is resolved and has no node.
    private static void RebindConditions(List<TimeNode> nodes, uint?[] original)
    {
        var carriers = new Dictionary<uint, List<int>>();
        for (int i = 0; i < nodes.Count; i++)
        {
            if (original[i] is { } id)
            {
                if (!carriers.TryGetValue(id, out List<int>? positions))
                {
                    positions = [];
                    carriers.Add(id, positions);
                }

                positions.Add(i);
            }
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            TimeNode node = nodes[i];
            RebindList(node.Timing.StartConditionsOrNull, i, nodes, carriers);
            RebindList(node.Timing.EndConditionsOrNull, i, nodes, carriers);
            if (node.Timing.EndSync is { } endSync && Rebind(endSync, i, nodes, carriers) is { } rebound)
            {
                node.Timing.RewriteEndSync(rebound);
            }

            if (node is SequenceTimeNode sequence)
            {
                RebindList(sequence.PreviousConditionsOrNull, i, nodes, carriers);
                RebindList(sequence.NextConditionsOrNull, i, nodes, carriers);
            }
        }
    }

    private static void RebindList(ConditionList? list, int position, List<TimeNode> nodes, Dictionary<uint, List<int>> carriers)
    {
        if (list is null)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (Rebind(list[i], position, nodes, carriers) is { } rebound)
            {
                list.RewriteAt(i, rebound);
            }
        }
    }

    // Returns the condition with its reference rebound, or null when it needs no change.
    private static TimeCondition? Rebind(TimeCondition condition, int position, List<TimeNode> nodes, Dictionary<uint, List<int>> carriers)
    {
        if (condition.Target is not TimeNodeReference reference || !carriers.TryGetValue(reference.TimeNodeId, out List<int>? positions))
        {
            return null;
        }

        int chosen = positions[0];
        foreach (int candidate in positions)
        {
            if (candidate > position)
            {
                break;
            }

            chosen = candidate;
        }

        uint id = nodes[chosen].Timing.Id;
        return id == reference.TimeNodeId ? null : condition with { Target = new TimeNodeReference(id) };
    }

    // Lists the nodes of the subtree in document order: a node, its children, then its sub nodes.
    internal static void CollectSubtree(TimeNode start, List<TimeNode> nodes)
    {
        foreach (TimeNode node in Subtree(start))
        {
            nodes.Add(node);
        }
    }

    /// <summary>Goes through a node and everything below it in the order of the document, without a list of the nodes.</summary>
    /// <param name="start">The node. The nodes may not change meanwhile.</param>
    /// <returns>The nodes.</returns>
    internal static IEnumerable<TimeNode> Subtree(TimeNode start)
    {
        Stack<TimeNode> pending = new();
        pending.Push(start);
        while (pending.Count > 0)
        {
            TimeNode node = pending.Pop();
            Push(pending, node.SubNodesOrNull);
            Push(pending, node.ChildrenOrNull);
            yield return node;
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
