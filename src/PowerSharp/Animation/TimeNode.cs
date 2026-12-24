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
/// the sub nodes of <c>p:subTnLst</c>; the node's <see cref="Timing"/> (T20.04.03) exposes them as
/// <see cref="CommonTimeNode.Children"/> and <see cref="CommonTimeNode.SubNodes"/>. The conditions of the node are on its
/// <see cref="Timing"/> too (<see cref="CommonTimeNode.StartConditions"/> and its siblings).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class TimeNode : ModelNode
{
    // Allocated on first use: leaves, and containers that are still empty, never need a list.
    private TimeNodeList? _children;
    private TimeNodeList? _subNodes;

    /// <summary>Initializes a detached node. Only the time node kinds of the model of this library derive from this class.</summary>
    internal TimeNode()
    {
        Timing = Adopt(new CommonTimeNode());
    }

    /// <summary>
    /// Gets the common time node (<c>p:cTn</c>; for a behavior, the one inside <c>p:cBhvr</c>) that the node owns for its whole
    /// life: its ID, preset, timing, build and node type attributes, and its child and sub nodes (FR-ANI-003).
    /// </summary>
    public CommonTimeNode Timing { get; }

    /// <summary>
    /// Gets a value indicating whether the node is a time container, so that its child list accepts nodes; a leaf (a behavior or a
    /// media node) rejects them (FR-ANI-005). The sub node list is open to every kind of node.
    /// </summary>
    internal virtual bool IsContainer => false;

    /// <summary>Gets or sets the element that the node was read from, or <see langword="null"/>. It is never changed: the writer takes the text of unchanged values and the content that the model does not know from it.</summary>
    internal System.Xml.Linq.XElement? ReadFrom => ReadSource.Source;

    /// <summary>Gets or sets where the item was read from; the default value for one that was made.</summary>
    internal Formats.Pptx.Animation.TimingElement ReadSource { get; set; }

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

    /// <summary>Gets the child list if it was allocated, without allocating it.</summary>
    internal TimeNodeList? ChildrenOrNull => Volatile.Read(ref _children);

    /// <summary>Gets the sub node list if it was allocated, without allocating it.</summary>
    internal TimeNodeList? SubNodesOrNull => Volatile.Read(ref _subNodes);

    /// <inheritdoc />
    internal override void BeforeChangeRecorded()
    {
        Timing.MarkChanged();
    }

    /// <summary>Finds the timing whose tree contains this node, or <see langword="null"/> while the node is in no timing.</summary>
    /// <returns>The timing.</returns>
    internal SlideTiming? FindTiming()
    {
        return FindAncestor<SlideTiming>();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The known children of a time node are counted in the order of <c>p:cTn</c> (SR-ANI-018): the declared start and end
    /// condition lists, the end synchronization and the iteration, then the child nodes, then the sub nodes. A condition list, the
    /// end synchronization or the iteration that appears or disappears shifts the anchors itself.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        if (ReferenceEquals(collection, Volatile.Read(ref _children)))
        {
            return Timing.LeadingChildCount;
        }

        if (ReferenceEquals(collection, Volatile.Read(ref _subNodes)))
        {
            return Timing.LeadingChildCount + (Volatile.Read(ref _children)?.Count ?? 0);
        }

        return base.PreservedChildBase(collection);
    }

    /// <summary>
    /// Gets the duration of the node when its <c>dur</c> attribute is absent (spec 20 section 6.1): <see langword="null"/> for a
    /// container, whose duration is implicit from its children (section 6.5), and indefinite for a leaf. The node kinds that
    /// differ, such as <c>p:set</c> and <c>p:cmd</c> with 0, override it.
    /// </summary>
    internal virtual TimeValue? DefaultDuration => IsContainer ? null : TimeValue.Indefinite;
}
