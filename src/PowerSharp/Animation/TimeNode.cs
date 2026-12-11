// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Animation;

/// <summary>
/// The base of every node of a timing tree: the three time containers and, in the tasks that own them, the behaviors and
/// the media node (spec 20 sections 3.3 and 3.4, FR-ANI-003, IR-ANI-002). A time node is a child of <c>p:childTnLst</c> or
/// <c>p:subTnLst</c> of another node, or the root of the tree.
/// </summary>
/// <remarks>
/// <para>
/// Time nodes form a real domain hierarchy, so they use inheritance (IR-ANI-002); every concrete class is sealed and only the
/// model of this library derives from this class. A node is either a container (<see cref="ParallelTimeNode"/>,
/// <see cref="SequenceTimeNode"/>, <see cref="ExclusiveTimeNode"/>), which may have child nodes, or a leaf, which may not
/// (FR-ANI-005, invariant 2 of section 3.11).
/// </para>
/// <para>
/// A node has exactly one owner, the node whose child or sub node list holds it (<see cref="ModelNode.Parent"/>), or none while
/// it is detached or the root of a tree. The two lists are <see cref="TimeNodeList"/>: the children of <c>p:childTnLst</c> and
/// the sub nodes of <c>p:subTnLst</c>. The common time node that exposes them as <c>CommonTimeNode.Children</c> and
/// <c>CommonTimeNode.SubNodes</c> (T20.04.03), the IDs (T20.04.04) and the conditions (T20.04.05) are added by the tasks that
/// own them.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class TimeNode : ModelNode
{
    // Allocated on first use: leaves, and containers that are still empty, never need a list.
    private TimeNodeList? _children;
    private TimeNodeList? _subNodes;

    /// <summary>Initializes a detached node. Only the time node kinds of the model of this library derive from this class.</summary>
    /// <param name="isContainer"><see langword="true"/> for a time container, whose child list accepts nodes; <see langword="false"/> for a leaf.</param>
    internal TimeNode(bool isContainer)
    {
        IsContainer = isContainer;
    }

    /// <summary>
    /// Gets a value indicating whether the node is a time container, so that its child list accepts nodes; a leaf (a behavior or a
    /// media node) rejects them (FR-ANI-005). The sub node list is open to every kind of node.
    /// </summary>
    internal bool IsContainer { get; }

    /// <summary>
    /// Gets the ordered child nodes (<c>p:childTnLst</c>). The list of a leaf node is always empty and throws
    /// <see cref="System.InvalidOperationException"/> when a node is added (FR-ANI-004, FR-ANI-005).
    /// </summary>
    internal TimeNodeList Children
    {
        get
        {
            TimeNodeList? existing = Volatile.Read(ref _children);
            if (existing is not null)
            {
                return existing;
            }

            var created = new TimeNodeList(this, isSubNodeList: false);
            return Interlocked.CompareExchange(ref _children, created, null) ?? created;
        }
    }

    /// <summary>Gets the ordered sub nodes (<c>p:subTnLst</c>), for any kind of node (FR-ANI-004).</summary>
    internal TimeNodeList SubNodes
    {
        get
        {
            TimeNodeList? existing = Volatile.Read(ref _subNodes);
            if (existing is not null)
            {
                return existing;
            }

            var created = new TimeNodeList(this, isSubNodeList: true);
            return Interlocked.CompareExchange(ref _subNodes, created, null) ?? created;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The known children of a time node are counted in the order of <c>p:cTn</c>: the child nodes first, then the sub nodes. The
    /// condition lists and the iteration, which precede them in that order, take their positions when they land.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        if (ReferenceEquals(collection, Volatile.Read(ref _children)))
        {
            return 0;
        }

        if (ReferenceEquals(collection, Volatile.Read(ref _subNodes)))
        {
            return Volatile.Read(ref _children)?.Count ?? 0;
        }

        return base.PreservedChildBase(collection);
    }
}
