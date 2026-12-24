// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The base of the model's owned collections: a read-only, ordered list of <see cref="ModelNode"/> items whose owner
/// is a node or the presentation (spec 01 section 6.1 and rule API4 of section 12, IR-ARC-010).
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>
/// <para>
/// Each concrete collection is a sealed subclass that adds the typed mutation methods of its chapter
/// (<c>Add…</c>, <c>Insert…</c>, <c>Remove…</c>, <c>Move…</c>). Every item is owned by the collection's owner: an item's
/// <see cref="ModelNode.Parent"/> is the node that holds the collection, or <see langword="null"/> when the presentation
/// holds it directly. Inserting an item that already has an owner throws <see cref="InvalidOperationException"/>
/// naming that owner; removing an item detaches it.
/// </para>
/// <para>
/// Enumerating a collection while it is changed throws <see cref="InvalidOperationException"/>.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class ModelCollection<T> : IReadOnlyList<T>, IJournaledCollection
    where T : ModelNode
{
    private readonly List<T> _items = [];

    // A ModelNode or a Presentation; items are attached to it.
    private readonly object _owner;

    // How many undo calls of a journal are running on this collection; see IsUndoing.
    private int _undoDepth;

    /// <summary>Initializes an empty collection owned by <paramref name="owner"/>.</summary>
    /// <param name="owner">The node that holds the collection; it becomes the parent of every item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    private protected ModelCollection(ModelNode owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <summary>Initializes an empty collection of top-level nodes owned directly by <paramref name="owner"/>.</summary>
    /// <param name="owner">The presentation that holds the collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    private protected ModelCollection(Presentation owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <summary>Sets the number of items to make room for, in a collection whose size is known.</summary>
    /// <param name="capacity">The number of items, not below <see cref="Count"/>.</param>
    private protected void SetCapacity(int capacity)
    {
        _items.Capacity = capacity;
    }

    /// <summary>Gets the number of items.</summary>
    public int Count => _items.Count;

    /// <summary>Gets the owner of the items: a <see cref="ModelNode"/> or a <see cref="Presentation"/>.</summary>
    internal object Owner => _owner;

    /// <summary>Gets the item at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public T this[int index] => _items[index];

    /// <summary>Returns the zero-based position of <paramref name="item"/> in this collection.</summary>
    /// <param name="item">The item to find, compared by reference.</param>
    /// <returns>The position, or -1 when the item is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    public int IndexOf(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!ReferenceEquals(item.Owner, _owner))
        {
            return -1;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (ReferenceEquals(_items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Returns whether <paramref name="item"/> is in this collection.</summary>
    /// <param name="item">The item to find, compared by reference.</param>
    /// <returns><see langword="true"/> when the item is in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    public bool Contains(T item)
    {
        return IndexOf(item) >= 0;
    }

    /// <summary>Returns an enumerator over the items in order.</summary>
    /// <returns>The enumerator.</returns>
#pragma warning disable RS0041 // False positive: PublicApiAnalyzers reads the T of the containing generic type of a nested enumerator as oblivious.
    public Enumerator GetEnumerator()
#pragma warning restore RS0041
    {
        return new Enumerator(_items);
    }

    IEnumerator<T> IEnumerable<T>.GetEnumerator()
    {
        return GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Attaches a detached item to the owner and appends it.</summary>
    /// <param name="item">The item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The item is owned elsewhere (the message names the owner) or would form a cycle.</exception>
    internal void AttachLast(T item)
    {
        AttachAt(_items.Count, item);
    }

    /// <summary>
    /// Attaches a detached item to the owner and appends it as a reader of a file does while it builds the model: the item is
    /// checked and owned like any other (<see cref="AttachAt"/>), but the change is not recorded or journaled and the preserved
    /// payloads of the owner keep their anchors. A reader records the payloads that follow an item after it attached the item, so
    /// their anchors already count it; shifting them, as an insertion by a caller does, would move them behind later children.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The item is owned elsewhere (the message names the owner) or would form a cycle.</exception>
    internal void AttachLastForRead(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.ThrowIfCannotAttachTo(_owner);
        OnAttaching(item);
        AttachItem(item);
        _items.Add(item);
        OnAttached(item);
        OnInserted(_items.Count - 1, item);
    }
    /// <summary>Attaches a detached item to the owner and inserts it at <paramref name="index"/>.</summary>
    /// <param name="index">The position, from 0 to <see cref="Count"/> inclusive.</param>
    /// <param name="item">The item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    /// <exception cref="InvalidOperationException">The item is owned elsewhere (the message names the owner) or would form a cycle.</exception>
    internal void AttachAt(int index, T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _items.Count);
        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        item.ThrowIfCannotAttachTo(_owner);
        OnAttaching(item);
        PresentationVersion? journaled = ModelJournal.FindForAttach(_owner, item, out bool versioned);
        PreservedContent? preserved = PreservedOfOwner(out int childBase);
        PreservedPayload[]? anchors = journaled is null ? null : preserved?.SnapshotPayloads();
        AttachItem(item);
        _items.Insert(index, item);
        OnAttached(item);
        OnInserted(index, item);
        preserved?.OnChildInserted(childBase + index);
        Journal(journaled, versioned, CollectionEditKind.Insert, index, -1, 1, item, null, preserved, anchors);
        stamp?.Record(ChangeKind.Insert, _owner, item, index);
    }

    /// <summary>
    /// Attaches detached items to the owner and inserts them, in order, at <paramref name="index"/> as one mutation: the version
    /// increases once and observers see one <see cref="ChangeKind.Property"/> change of the owner (a change of its content, not one
    /// insertion per item). Nothing changes when an item is refused.
    /// </summary>
    /// <param name="index">The position of the first item, from 0 to <see cref="Count"/> inclusive.</param>
    /// <param name="items">The detached, distinct items; none may be <see langword="null"/>. An empty list changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    /// <exception cref="InvalidOperationException">An item is owned elsewhere (the message names the owner) or would form a cycle.</exception>
    internal void AttachRangeAt(int index, IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _items.Count);
        if (items.Count == 0)
        {
            return;
        }

        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        for (int i = 0; i < items.Count; i++)
        {
            T item = items[i] ?? throw new ArgumentNullException(nameof(items), "The list holds a null item at position " + i + ".");
            item.ThrowIfCannotAttachTo(_owner);
            OnAttaching(item);
        }

        PresentationVersion? journaled = ModelJournal.FindForAttach(_owner, items[0], out bool versioned);
        PreservedContent? preserved = PreservedOfOwner(out int childBase);
        PreservedPayload[]? anchors = journaled is null ? null : preserved?.SnapshotPayloads();
        for (int i = 0; i < items.Count; i++)
        {
            T item = items[i];
            AttachItem(item);
            _items.Insert(index + i, item);
            OnAttached(item);
            OnInserted(index + i, item);
            preserved?.OnChildInserted(childBase + index + i);
        }

        Journal(journaled, versioned, CollectionEditKind.InsertRange, index, -1, items.Count, null, null, preserved, anchors);
        stamp?.Record(ChangeKind.Property, _owner, _owner as ModelNode);
    }

    /// <summary>Removes <paramref name="item"/> and detaches it.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> when the item was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    internal bool DetachItem(T item)
    {
        int index = IndexOf(item);
        if (index < 0)
        {
            return false;
        }

        DetachAt(index);
        return true;
    }

    /// <summary>Removes the item at <paramref name="index"/> and detaches it.</summary>
    /// <param name="index">The position.</param>
    /// <returns>The removed item, now detached.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    internal T DetachAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        PresentationVersion? journaled = ModelJournal.Find(_owner, out bool versioned);
        PreservedContent? preserved = PreservedOfOwner(out int childBase);
        PreservedPayload[]? anchors = journaled is null ? null : preserved?.SnapshotPayloads();
        T item = _items[index];
        OnRemoving(index, item);
        _items.RemoveAt(index);
        item.Detach(journaled);
        OnDetached(item);
        preserved?.OnChildrenRemoved(childBase + index, 1);
        Journal(journaled, versioned, CollectionEditKind.Remove, index, -1, 1, item, null, preserved, anchors);
        stamp?.Record(ChangeKind.Remove, _owner, item, index);
        return item;
    }

    /// <summary>
    /// Puts the detached <paramref name="item"/> at <paramref name="index"/> in place of the item there, which is detached
    /// and keeps its subtree. The swap is one mutation: it records a single <see cref="ChangeKind.Replace"/>. The count does
    /// not change, so the anchors of the owner's preserved content stay where they are.
    /// </summary>
    /// <param name="index">The position of the item to replace.</param>
    /// <param name="item">The new item.</param>
    /// <returns>The replaced item, now detached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    /// <exception cref="InvalidOperationException">The item is owned elsewhere (the message names the owner) or would form a cycle.</exception>
    internal T ReplaceAt(int index, T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        item.ThrowIfCannotAttachTo(_owner);
        OnAttaching(item);
        PresentationVersion? journaled = ModelJournal.FindForAttach(_owner, item, out bool versioned);
        T old = _items[index];
        AttachItem(item);
        old.Detach(journaled);
        _items[index] = item;
        OnDetached(old);
        OnAttached(item);
        Journal(journaled, versioned, CollectionEditKind.Replace, index, -1, 1, old, null, null, null);
        stamp?.Record(ChangeKind.Replace, _owner, item, index, previous: old);
        return old;
    }

    /// <summary>Removes and detaches every item. Clearing an empty collection changes nothing.</summary>
    internal void DetachAll()
    {
        if (_items.Count == 0)
        {
            return;
        }

        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        PresentationVersion? journaled = ModelJournal.Find(_owner, out bool versioned);
        PreservedContent? preserved = PreservedOfOwner(out int childBase);
        PreservedPayload[]? anchors = journaled is null ? null : preserved?.SnapshotPayloads();
        T[] items = [.. _items];
        for (int i = items.Length - 1; i >= 0; i--)
        {
            OnRemoving(i, items[i]);
        }

        for (int i = 0; i < items.Length; i++)
        {
            items[i].Detach(journaled);
        }

        int count = _items.Count;
        _items.Clear();
        for (int i = 0; i < items.Length; i++)
        {
            OnDetached(items[i]);
        }

        ModelNode[]? removed = stamp is { HasObservers: true } ? items : null;
        preserved?.OnChildrenRemoved(childBase, count);
        Journal(journaled, versioned, CollectionEditKind.Clear, 0, -1, 0, null, items, preserved, anchors);
        stamp?.Record(ChangeKind.Clear, _owner, null, removed: removed);
    }

    /// <summary>
    /// Moves the item at <paramref name="fromIndex"/> so that it ends at <paramref name="toIndex"/>; the items between
    /// shift by one. The item keeps its owner.
    /// </summary>
    /// <param name="fromIndex">The current position.</param>
    /// <param name="toIndex">The position after the move.</param>
    /// <returns><see langword="true"/> when the order changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative or not less than <see cref="Count"/>.</exception>
    internal bool MoveItem(int fromIndex, int toIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fromIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fromIndex, _items.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(toIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(toIndex, _items.Count);
        if (fromIndex == toIndex)
        {
            return false;
        }

        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        PresentationVersion? journaled = ModelJournal.Find(_owner, out bool versioned);
        PreservedContent? preserved = PreservedOfOwner(out int childBase);
        PreservedPayload[]? anchors = journaled is null ? null : preserved?.SnapshotPayloads();
        T item = _items[fromIndex];
        _items.RemoveAt(fromIndex);
        _items.Insert(toIndex, item);
        OnMoved(fromIndex, toIndex, item);
        preserved?.OnChildMoved(childBase + fromIndex, childBase + toIndex);
        Journal(journaled, versioned, CollectionEditKind.Move, toIndex, fromIndex, 1, item, null, preserved, anchors);
        stamp?.Record(ChangeKind.Move, _owner, item, toIndex, fromIndex);
        return true;
    }

    /// <inheritdoc/>
    void IJournaledCollection.Undo(in CollectionEdit edit)
    {
        _undoDepth++;
        try
        {
            UndoCore(in edit);
        }
        finally
        {
            _undoDepth--;
        }
    }

    private void UndoCore(in CollectionEdit edit)
    {
        switch (edit.Kind)
        {
            case CollectionEditKind.Insert:
                RequireItemAt(edit.Index, edit.Item);
                _ = DetachAt(edit.Index);
                break;
            case CollectionEditKind.InsertRange:
                for (int i = 0; i < edit.Count; i++)
                {
                    _ = DetachAt(edit.Index);
                }

                break;
            case CollectionEditKind.Remove:
                AttachAt(edit.Index, (T)edit.Item!);
                break;
            case CollectionEditKind.Replace:
                _ = ReplaceAt(edit.Index, (T)edit.Item!);
                break;
            case CollectionEditKind.Move:
                RequireItemAt(edit.Index, edit.Item);
                _ = MoveItem(edit.Index, edit.PreviousIndex);
                break;
            case CollectionEditKind.Clear:
                var items = new T[edit.Items!.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = (T)edit.Items[i];
                }

                AttachRangeAt(0, items);
                break;
            default:
                throw new InvalidOperationException("Unknown collection edit " + edit.Kind.ToString() + ".");
        }

        if (edit.AnchorsBefore is { } anchors)
        {
            edit.Preserved!.RestorePayloads(anchors);
        }
    }

    /// <inheritdoc/>
    object IJournaledCollection.Owner => _owner;

    // Reports a structural change to the open journal; the change is recorded right after when the owner is versioned.
    private void Journal(
        PresentationVersion? journaled,
        bool versioned,
        CollectionEditKind kind,
        int index,
        int previousIndex,
        int count,
        ModelNode? item,
        ModelNode[]? items,
        PreservedContent? preserved,
        PreservedPayload[]? anchors)
    {
        if (journaled is null)
        {
            return;
        }

        journaled.Journal!.OnCollectionChanged(new CollectionEdit(this, kind, index, previousIndex, count, item, items, anchors is null ? null : preserved, anchors));
        if (versioned)
        {
            journaled.MarkJournaled();
        }
    }

    private void RequireItemAt(int index, ModelNode? item)
    {
        if ((uint)index >= (uint)_items.Count || !ReferenceEquals(_items[index], item))
        {
            throw new InvalidOperationException(
                "The journal of a transaction is out of step with the collection of " + DescribeOwner() + ": the item it changed is no longer at position "
                + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        }
    }

    private string DescribeOwner()
    {
        return _owner is ModelNode node ? node.DiagnosticName : "the presentation";
    }

    /// <summary>
    /// Checks, before anything changes, that <paramref name="item"/> may join this collection. Called by every attach after
    /// the ownership check and inside the mutation scope; a collection that keeps an index or checks identity overrides it
    /// and throws to refuse the item. The default accepts every item.
    /// </summary>
    /// <param name="item">The detached item about to be attached.</param>
    private protected virtual void OnAttaching(T item)
    {
    }

    /// <summary>
    /// Called after <paramref name="item"/> was attached and inserted, before the change is recorded, so that observers see
    /// the state the override maintains (for example an ID index). It must not throw: <see cref="OnAttaching"/> validates.
    /// </summary>
    /// <param name="item">The item, now attached.</param>
    private protected virtual void OnAttached(T item)
    {
    }

    /// <summary>
    /// Called after <paramref name="item"/> was removed and detached, before the change is recorded; it must not throw.
    /// </summary>
    /// <param name="item">The item, now detached.</param>
    private protected virtual void OnDetached(T item)
    {
    }

    /// <summary>
    /// Gets a value indicating whether a journal is undoing a change of this collection. The hooks that keep derived state in step
    /// with the items (<see cref="OnInserted"/>, <see cref="OnRemoving"/>, <see cref="OnMoved"/>) must do nothing then: the fields
    /// they changed were journaled on their own and the journal writes them back.
    /// </summary>
    private protected bool IsUndoing => _undoDepth > 0;

    /// <summary>
    /// Called after <paramref name="item"/> was inserted at <paramref name="index"/> (an attach, an inserted range, a read), once per
    /// item, after <see cref="OnAttached"/> and before the change is recorded. It must not throw. The default does nothing.
    /// </summary>
    /// <param name="index">The position of the item after the insertion.</param>
    /// <param name="item">The item, now attached.</param>
    private protected virtual void OnInserted(int index, T item)
    {
    }

    /// <summary>
    /// Called just before the item at <paramref name="index"/> leaves the collection (a detach, or a clear, which calls it for the
    /// last item first), while it is still in place. It must not throw. The default does nothing.
    /// </summary>
    /// <param name="index">The position of the item.</param>
    /// <param name="item">The item, still attached.</param>
    private protected virtual void OnRemoving(int index, T item)
    {
    }

    /// <summary>
    /// Called after <paramref name="item"/> moved from <paramref name="fromIndex"/> to <paramref name="toIndex"/>, before the change is
    /// recorded. It must not throw. The default does nothing.
    /// </summary>
    /// <param name="fromIndex">The position before the move.</param>
    /// <param name="toIndex">The position after the move.</param>
    /// <param name="item">The item that moved.</param>
    private protected virtual void OnMoved(int fromIndex, int toIndex, T item)
    {
    }

    // The preserved content of the owner when the anchors have to follow this collection, else null. Reads the node's field
    // only: a node without preserved content costs one null check and is never given one by a structural change.
    private PreservedContent? PreservedOfOwner(out int childBase)
    {
        childBase = 0;
        if (_owner is not ModelNode node || node.PreservedOrNull is not { } preserved)
        {
            return null;
        }

        childBase = node.PreservedChildBase(this);
        return childBase < 0 ? null : preserved;
    }

    private void AttachItem(T item)
    {
        if (_owner is ModelNode node)
        {
            item.AttachTo(node);
        }
        else
        {
            item.AttachTo((Presentation)_owner);
        }
    }

    /// <summary>Enumerates the items of a <see cref="ModelCollection{T}"/> in order without allocating.</summary>
    public struct Enumerator : IEnumerator<T>
    {
        private readonly List<T> _items;
        private List<T>.Enumerator _inner;

        internal Enumerator(List<T> items)
        {
            _items = items;
            _inner = items.GetEnumerator();
        }

        /// <summary>Gets the item at the current position.</summary>
        public readonly T Current => _inner.Current;

        readonly object IEnumerator.Current => _inner.Current;

        /// <summary>Advances to the next item.</summary>
        /// <returns><see langword="true"/> when there is a current item; <see langword="false"/> at the end.</returns>
        /// <exception cref="InvalidOperationException">The collection was changed after the enumerator was created.</exception>
        public bool MoveNext()
        {
            return _inner.MoveNext();
        }

        /// <summary>Releases nothing; present for <see cref="IDisposable"/>.</summary>
        public readonly void Dispose()
        {
        }

        void IEnumerator.Reset()
        {
            _inner = _items.GetEnumerator();
        }
    }
}
