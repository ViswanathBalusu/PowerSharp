// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp;

/// <summary>
/// The base of every node of the document model: pages, shapes, text, tables, themes and the other owned parts of a
/// <see cref="PowerSharp.Presentation"/> (spec 01 section 6.1, IR-ARC-010).
/// </summary>
/// <remarks>
/// <para>
/// The model is a tree rooted at a presentation. A node has at most one owner at a time: another node (its
/// <see cref="Parent"/>) or, for top-level nodes such as pages, the presentation itself. A node that has no owner is
/// detached; it is either new or was removed, and it keeps its own subtree. Owners are set only by the typed
/// <c>Add…</c>, <c>Insert…</c>, <c>Remove…</c> and <c>Move…</c> methods of the model and by the format readers,
/// through <see cref="ModelCollection{T}"/> or a single-child slot of the owning node.
/// </para>
/// <para>
/// Inserting a node that already has an owner throws <see cref="InvalidOperationException"/>; moving a node between
/// owners is a remove followed by an insert, and copying it into another presentation goes through that
/// presentation's importer. Nodes have reference identity.
/// </para>
/// <para>
/// A presentation is not thread-safe for mutation (spec 01 section 8); reading <see cref="Parent"/> and
/// <see cref="Presentation"/> of an unmodified tree from several threads is safe. Debug builds detect two threads that
/// mutate one presentation at the same time and throw <see cref="InvalidOperationException"/> with the diagnostic
/// <c>PS0101</c> (see <c>MutationGuard</c>, FR-ARC-071).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class ModelNode
{
    // The owner is a ModelNode (the parent), a Presentation (a top-level node) or null (detached). One field keeps the
    // invariant "exactly one owner" structural: there is no second link that could disagree with the first. A detached root
    // that an open transaction tracks (it was removed, or received a removed node, inside the transaction) holds the version
    // stamp of that transaction's presentation instead of null: it is detached in every other respect (FR-AIX-140).
    private object? _owner;

    // Allocated on first use: most nodes carry no preserved content (spec 01 section 6.4).
    private PreservedContent? _preserved;

    // The effective values that were computed for this node, owned by EffectiveCache; null until one is asked for.
    private EffectiveCache.Entry? _effective;

    /// <summary>Initializes a detached node. Only model types of the document core derive from this class.</summary>
    private protected ModelNode()
    {
    }

    /// <summary>
    /// Gets the content of this node that the model does not understand and keeps for lossless round trips (AP2, spec 01
    /// section 6.4). The list is allocated the first time it is read; use <see cref="HasPreserved"/> to ask without
    /// allocating it. It is safe to read from several threads, also the first time.
    /// </summary>
    public PreservedContent Preserved
    {
        get
        {
            PreservedContent? existing = Volatile.Read(ref _preserved);
            if (existing is not null)
            {
                return existing;
            }

            var created = new PreservedContent(this);
            return Interlocked.CompareExchange(ref _preserved, created, null) ?? created;
        }
    }

    /// <summary>Gets a value indicating whether this node carries at least one preserved payload. Does not allocate.</summary>
    public bool HasPreserved => Volatile.Read(ref _preserved) is { Count: > 0 };

    /// <summary>
    /// Gets the node that owns this node, or <see langword="null"/> when the node is owned directly by the
    /// presentation (for example a page) or is detached.
    /// </summary>
    public ModelNode? Parent => _owner as ModelNode;

    /// <summary>
    /// Gets the presentation this node belongs to, found through its chain of owners, or <see langword="null"/> while
    /// the node, or one of its ancestors, is detached.
    /// </summary>
    public Presentation? Presentation
    {
        get
        {
            ModelNode node = this;
            while (node._owner is ModelNode parent)
            {
                node = parent;
            }

            return node._owner as Presentation;
        }
    }

    /// <summary>Gets the current owner: the parent node, the presentation, or <see langword="null"/> when detached.</summary>
    internal object? Owner => _owner is PresentationVersion ? null : _owner;

    /// <summary>Gets a value indicating whether the node has an owner.</summary>
    internal bool IsAttached => Owner is not null;

    /// <summary>Gets the topmost node of the chain of owners: this node when it has no parent.</summary>
    internal ModelNode SubtreeRoot
    {
        get
        {
            ModelNode node = this;
            while (node._owner is ModelNode parent)
            {
                node = parent;
            }

            return node;
        }
    }

    /// <summary>
    /// Gets what owns <see cref="SubtreeRoot"/>: the presentation, the version stamp of the presentation whose open transaction tracks the
    /// detached subtree, or <see langword="null"/>.
    /// </summary>
    internal object? RootOwner => SubtreeRoot._owner;

    /// <summary>Gets the stamp whose transaction tracks this detached node, or <see langword="null"/> when no transaction does.</summary>
    internal PresentationVersion? TrackedBy => _owner as PresentationVersion;

    /// <summary>Gets the preserved content if it was allocated, without allocating it.</summary>
    internal PreservedContent? PreservedOrNull => Volatile.Read(ref _preserved);

    /// <summary>Gets the slot that <see cref="EffectiveCache"/> publishes the effective values of this node into. Nothing else reads or writes it.</summary>
    internal ref EffectiveCache.Entry? EffectiveEntries => ref _effective;

    /// <summary>
    /// Gives the position, in the ordered sequence of known children that the anchors of <see cref="Preserved"/> count, of the
    /// first item of one of this node's collections. A node whose known children are all in one collection keeps the default
    /// of 0. A node with several collections or single-child slots overrides this to place each collection in its sequence, and
    /// returns -1 for a collection whose items do not take part in the anchors (the anchors then do not shift for it).
    /// </summary>
    /// <param name="collection">One of this node's <see cref="ModelCollection{T}"/>.</param>
    /// <returns>The position of the collection's first item in the sequence, or -1.</returns>
    internal virtual int PreservedChildBase(object collection)
    {
        return 0;
    }

    /// <summary>
    /// Gets a short name of the node for exception and diagnostic messages. The default is the type name; area types
    /// override it to add their identity, for example the slide ID.
    /// </summary>
    internal virtual string DiagnosticName => GetType().Name;

    /// <summary>Returns the nearest ancestor of type <typeparamref name="TAncestor"/>, not counting this node.</summary>
    /// <typeparam name="TAncestor">The ancestor type, for example the owning page.</typeparam>
    /// <returns>The ancestor, or <see langword="null"/> when no ancestor has the type.</returns>
    internal TAncestor? FindAncestor<TAncestor>()
        where TAncestor : ModelNode
    {
        for (ModelNode? node = Parent; node is not null; node = node.Parent)
        {
            if (node is TAncestor match)
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>Returns whether this node is <paramref name="node"/> or one of its ancestors.</summary>
    /// <param name="node">The node to test.</param>
    /// <returns><see langword="true"/> when <paramref name="node"/> lies in the subtree of this node.</returns>
    internal bool IsSelfOrAncestorOf(ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, this))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Makes <paramref name="parent"/> the owner of this detached node.</summary>
    /// <param name="parent">The new parent.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The node already has an owner (the message names it), or <paramref name="parent"/> is this node or lies in its
    /// subtree.
    /// </exception>
    internal void AttachTo(ModelNode parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ThrowIfCannotAttachTo(parent);
        _owner = parent;
    }

    /// <summary>Makes <paramref name="presentation"/> the direct owner of this detached top-level node.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The node already has an owner (the message names it).</exception>
    internal void AttachTo(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ThrowIfCannotAttachTo(presentation);
        _owner = presentation;
    }

    /// <summary>
    /// Checks that this node can be attached to <paramref name="owner"/> without changing anything, so that a caller
    /// can validate before it mutates its own storage.
    /// </summary>
    /// <param name="owner">The prospective owner: a <see cref="ModelNode"/> or a <see cref="PowerSharp.Presentation"/>.</param>
    /// <exception cref="InvalidOperationException">
    /// The node already has an owner (the message names it), or <paramref name="owner"/> is this node or lies in its
    /// subtree.
    /// </exception>
    internal void ThrowIfCannotAttachTo(object owner)
    {
        if (_owner is not null and not PresentationVersion)
        {
            string where = ReferenceEquals(_owner, owner) ? " already" : string.Empty;
            throw new InvalidOperationException(
                "Cannot attach " + DiagnosticName + " to " + Describe(owner) + ": it is" + where + " owned by "
                + Describe(_owner) + ". Remove it from its current owner first, or insert a copy.");
        }

        if (owner is ModelNode parent && IsSelfOrAncestorOf(parent))
        {
            throw new InvalidOperationException(
                "Cannot attach " + DiagnosticName + " to " + Describe(owner)
                + ": the target is the node itself or lies inside it, which would make the model a cycle.");
        }
    }

    /// <summary>Removes the link to the owner. The node keeps its subtree. Detaching a detached node does nothing.</summary>
    /// <param name="trackedBy">
    /// The stamp whose open transaction journaled the removal, so that it keeps tracking the detached subtree, or
    /// <see langword="null"/>.
    /// </param>
    internal void Detach(PresentationVersion? trackedBy = null)
    {
        _owner = trackedBy;
    }

    /// <summary>Makes the open transaction of <paramref name="stamp"/> track this detached root, which has no owner.</summary>
    /// <param name="stamp">The stamp of the transaction's presentation.</param>
    internal void Track(PresentationVersion stamp)
    {
        if (_owner is null)
        {
            _owner = stamp;
        }
    }

    /// <summary>Ends the tracking of this detached root by the transaction of <paramref name="stamp"/>; it is then plainly detached.</summary>
    /// <param name="stamp">The stamp of the transaction's presentation.</param>
    internal void Untrack(PresentationVersion stamp)
    {
        if (ReferenceEquals(_owner, stamp))
        {
            _owner = null;
        }
    }

    /// <summary>
    /// Replaces the node held in a single-child slot of this node (for example a text body or a notes page): the new
    /// value is attached to this node first, then the old value is detached. Assigning the node the slot already holds
    /// does nothing.
    /// </summary>
    /// <typeparam name="TChild">The type of the slot.</typeparam>
    /// <param name="slot">
    /// The field that holds the child: an instance field of this node, because a transaction restores it by its position in the
    /// node (<c>JournaledFieldTests</c>). A slot in an array uses <see cref="SetChildAt{TChild}"/>.
    /// </param>
    /// <param name="value">The new child, or <see langword="null"/> to empty the slot.</param>
    /// <returns><see langword="true"/> when the slot changed.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is owned elsewhere or would form a cycle.</exception>
    private protected bool SetChild<TChild>(ref TChild? slot, TChild? value)
        where TChild : ModelNode
    {
        return SetChildCore(ref slot, value, null, -1);
    }

    /// <summary>Replaces the node held in an element of an array of single-child slots of this node, like <see cref="SetChild{TChild}"/>.</summary>
    /// <typeparam name="TChild">The type of the slots.</typeparam>
    /// <param name="slots">The array, held by this node.</param>
    /// <param name="index">The index of the slot.</param>
    /// <param name="value">The new child, or <see langword="null"/> to empty the slot.</param>
    /// <returns><see langword="true"/> when the slot changed.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is owned elsewhere or would form a cycle.</exception>
    private protected bool SetChildAt<TChild>(TChild?[] slots, int index, TChild? value)
        where TChild : ModelNode
    {
        return SetChildCore(ref slots[index], value, slots, index);
    }

    private bool SetChildCore<TChild>(ref TChild? slot, TChild? value, TChild?[]? slots, int index)
        where TChild : ModelNode
    {
        if (ReferenceEquals(slot, value))
        {
            return false;
        }

        var stamp = PresentationVersion.Find(this);
        using var mutation = MutationScope.Begin(stamp);
        TChild? old = slot;
        value?.ThrowIfCannotAttachTo(this);
        PresentationVersion? journaled = ModelJournal.FindForAttach(this, value, out bool versioned);
        value?.AttachTo(this);
        journaled?.Journal!.OnSlotChanging(this, ref slot, slots, index);
        old?.Detach(journaled);
        slot = value;
        if (versioned)
        {
            journaled!.MarkJournaled();
        }

        if (old is null)
        {
            stamp?.Record(ChangeKind.Insert, this, value);
        }
        else if (value is null)
        {
            stamp?.Record(ChangeKind.Remove, this, old);
        }
        else
        {
            stamp?.Record(ChangeKind.Replace, this, value, previous: old);
        }

        return true;
    }

    /// <summary>
    /// Records a mutation of this node: increments <see cref="PowerSharp.Presentation.Version"/> exactly once and tells the
    /// observers of the presentation what changed (FR-ARC-031). Every mutating member of a model type calls it once per
    /// call, after the change is applied and only when the change altered something; reads never call it. A node that is
    /// not part of a presentation has no version, so its mutations are not recorded.
    /// </summary>
    /// <remarks>
    /// Collection changes and <see cref="SetChild{TChild}"/> record themselves; area types call this from property
    /// setters and from changes to values they hold directly.
    /// </remarks>
    /// <param name="kind">The kind of the change, normally <see cref="ChangeKind.Property"/>.</param>
    /// <param name="node">The node that changed; <see langword="null"/> means this node.</param>
    internal void OnChanged(ChangeKind kind, ModelNode? node = null)
    {
        BeforeChangeRecorded();
        PresentationVersion.Notify(this, kind, node ?? this);
    }

    /// <summary>
    /// Called by <see cref="OnChanged"/> on every call, before the change is recorded and whether or not the node belongs to a
    /// presentation, so that a node can update state that observers of the change read, for example the layout-dirty flag of the
    /// text body that contains a property set. The default does nothing. An override must not throw and must not mutate the model.
    /// </summary>
    internal virtual void BeforeChangeRecorded()
    {
    }

    /// <summary>
    /// Attaches a detached child that this node holds for its whole life, typically from a constructor. Attaching is not
    /// a mutation and is not versioned: a child created while the node is built, or created lazily when a getter first
    /// needs it, adds no state a reader could observe changing.
    /// </summary>
    /// <typeparam name="TChild">The type of the child.</typeparam>
    /// <param name="child">The child.</param>
    /// <returns><paramref name="child"/>, now owned by this node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="child"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="child"/> is owned elsewhere or would form a cycle.</exception>
    private protected TChild Adopt<TChild>(TChild child)
        where TChild : ModelNode
    {
        ArgumentNullException.ThrowIfNull(child);
        child.AttachTo(this);
        return child;
    }

    private static string Describe(object owner)
    {
        return owner switch
        {
            ModelNode node => node.DiagnosticName,
            PowerSharp.Presentation => "the presentation",
            _ => owner.GetType().Name,
        };
    }
}
