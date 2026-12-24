// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PowerSharp;

/// <summary>
/// Receives a reversible description of every mutation of a presentation while a transaction is open on it (spec 38 section
/// 6.2, FR-AIX-140). The model calls it from its central mutators (<see cref="ModelProperty"/>, single-child slots,
/// <see cref="ModelCollection{T}"/>, <see cref="PreservedContent"/>) before or while the mutation is applied, so that the
/// journal can undo it later in reverse order. The agent layer implements it (<c>PowerSharp.AgentInterface.DeckTransaction</c>).
/// </summary>
/// <remarks>
/// A journal is attached to one presentation through <see cref="PresentationVersion.Journal"/>. A mutation that reaches
/// <see cref="PresentationVersion.Record"/> without having described itself first is reported to
/// <see cref="OnUnjournaledChange"/>: the journal cannot undo it and says so. The callbacks must not throw and must not mutate
/// the model.
/// </remarks>
internal interface IChangeJournal
{
    /// <summary>Called immediately before a field of <paramref name="owner"/> is overwritten; the field still holds the old value.</summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="owner">The node or presentation whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field.</param>
    void OnFieldChanging<T>(object owner, ref T field);

    /// <summary>
    /// Called immediately before a single-child slot of <paramref name="owner"/> is overwritten; the slot still holds the old
    /// child, which is detached right after the call.
    /// </summary>
    /// <typeparam name="TChild">The type of the slot.</typeparam>
    /// <param name="owner">The node that holds the slot.</param>
    /// <param name="slot">The slot: a field of <paramref name="owner"/>, or the element <paramref name="index"/> of <paramref name="slots"/>.</param>
    /// <param name="slots">The array that holds the slot, or <see langword="null"/> when the slot is a field of <paramref name="owner"/>.</param>
    /// <param name="index">The index of the slot in <paramref name="slots"/>; ignored without an array.</param>
    void OnSlotChanging<TChild>(ModelNode owner, ref TChild? slot, TChild?[]? slots, int index)
        where TChild : ModelNode;

    /// <summary>Hears that a page slot of the presentation itself is about to change.</summary>
    /// <typeparam name="TPage">The type of the slot.</typeparam>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slot">The field of the presentation that holds the page.</param>
    void OnPageSlotChanging<TPage>(Presentation presentation, ref TPage? slot)
        where TPage : SlideBase;

    /// <summary>Called after a structural change of a collection, before the change is recorded.</summary>
    /// <param name="edit">The change.</param>
    void OnCollectionChanged(in CollectionEdit edit);

    /// <summary>Called immediately before the list of preserved payloads of a node changes.</summary>
    /// <param name="content">The preserved content, still in its old state.</param>
    void OnPreservedChanging(PreservedContent content);

    /// <summary>Called immediately before the items of a list held by <paramref name="owner"/> are changed in place.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="owner">The node that holds the list.</param>
    /// <param name="list">The list, still in its old state.</param>
    void OnListChanging<T>(ModelNode owner, List<T> list);

    /// <summary>Called immediately before the members of a set held by <paramref name="owner"/> are changed in place.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="owner">The node that holds the set.</param>
    /// <param name="set">The set, still in its old state.</param>
    void OnSetChanging<T>(ModelNode owner, HashSet<T> set);

    /// <summary>
    /// Called after the detached root <paramref name="root"/>, which had no owner, became tracked by the journal because a node
    /// that the journal tracks was attached into its subtree; undoing clears the mark.
    /// </summary>
    /// <param name="root">The root of the detached subtree.</param>
    void OnRootTracked(ModelNode root);

    /// <summary>
    /// Called for a mutation that reached the version stamp without describing itself to the journal first; the journal cannot
    /// undo it.
    /// </summary>
    /// <param name="kind">The kind of the change.</param>
    /// <param name="scope">The node or presentation whose state or children changed.</param>
    /// <param name="node">The node that changed, or <see langword="null"/>.</param>
    void OnUnjournaledChange(ChangeKind kind, object scope, ModelNode? node);
}

/// <summary>The structural change of a collection that <see cref="CollectionEdit"/> describes.</summary>
internal enum CollectionEditKind
{
    /// <summary>One item was inserted at <see cref="CollectionEdit.Index"/>.</summary>
    Insert,

    /// <summary>Several items were inserted, in order, from <see cref="CollectionEdit.Index"/>.</summary>
    InsertRange,

    /// <summary>The item <see cref="CollectionEdit.Item"/> was removed from <see cref="CollectionEdit.Index"/>.</summary>
    Remove,

    /// <summary>The item <see cref="CollectionEdit.Item"/> at <see cref="CollectionEdit.Index"/> was replaced; it is now detached.</summary>
    Replace,

    /// <summary>The item at <see cref="CollectionEdit.PreviousIndex"/> moved to <see cref="CollectionEdit.Index"/>.</summary>
    Move,

    /// <summary>Every item was removed; <see cref="CollectionEdit.Items"/> holds them in their former order.</summary>
    Clear,
}

/// <summary>
/// A structural change of a <see cref="ModelCollection{T}"/> as reported to <see cref="IChangeJournal.OnCollectionChanged"/>, with
/// what is needed to undo it exactly.
/// </summary>
internal readonly struct CollectionEdit
{
    /// <summary>Initializes the description of a change.</summary>
    /// <param name="collection">The collection that changed.</param>
    /// <param name="kind">The kind of the change.</param>
    /// <param name="index">The position after the change; for a range, the position of its first item.</param>
    /// <param name="previousIndex">The position before a move, else -1.</param>
    /// <param name="count">The number of items inserted by a range, else 1 (0 for a clear).</param>
    /// <param name="item">The item inserted, removed, moved, or taken out by a replace.</param>
    /// <param name="items">The items a clear removed, in their former order.</param>
    /// <param name="preserved">The preserved content of the owner whose anchors the change shifted, or <see langword="null"/>.</param>
    /// <param name="anchorsBefore">The payloads of <paramref name="preserved"/> before the change, or <see langword="null"/>.</param>
    internal CollectionEdit(
        IJournaledCollection collection,
        CollectionEditKind kind,
        int index,
        int previousIndex,
        int count,
        ModelNode? item,
        ModelNode[]? items,
        PreservedContent? preserved,
        PreservedPayload[]? anchorsBefore)
    {
        Collection = collection;
        Kind = kind;
        Index = index;
        PreviousIndex = previousIndex;
        Count = count;
        Item = item;
        Items = items;
        Preserved = preserved;
        AnchorsBefore = anchorsBefore;
    }

    /// <summary>Gets the collection that changed.</summary>
    public IJournaledCollection Collection { get; }

    /// <summary>Gets the kind of the change.</summary>
    public CollectionEditKind Kind { get; }

    /// <summary>Gets the position after the change; for a range, the position of its first item.</summary>
    public int Index { get; }

    /// <summary>Gets the position before a move, else -1.</summary>
    public int PreviousIndex { get; }

    /// <summary>Gets the number of items a range inserted.</summary>
    public int Count { get; }

    /// <summary>Gets the item inserted, removed, moved, or taken out by a replace.</summary>
    public ModelNode? Item { get; }

    /// <summary>Gets the items a clear removed, in their former order.</summary>
    public ModelNode[]? Items { get; }

    /// <summary>Gets the preserved content whose anchors the change shifted, or <see langword="null"/>.</summary>
    public PreservedContent? Preserved { get; }

    /// <summary>Gets the payloads of <see cref="Preserved"/> before the change, or <see langword="null"/>.</summary>
    public PreservedPayload[]? AnchorsBefore { get; }
}

/// <summary>A collection whose structural changes a journal can undo: implemented by <see cref="ModelCollection{T}"/>.</summary>
internal interface IJournaledCollection
{
    /// <summary>Gets the owner of the items: a <see cref="ModelNode"/> or a <see cref="Presentation"/>.</summary>
    object Owner { get; }

    /// <summary>
    /// Undoes <paramref name="edit"/> through the collection's own mutators, so that ownership, indexes kept by the collection and
    /// the anchors of the owner's preserved content return to their state before the edit. Called with the journal suspended.
    /// </summary>
    /// <param name="edit">A change of this collection, undone in reverse order of the changes that followed it.</param>
    /// <exception cref="System.InvalidOperationException">The collection is not in the state the change left it in.</exception>
    void Undo(in CollectionEdit edit);
}

/// <summary>Finds the open journal of a mutation and reports field changes to it (FR-AIX-140).</summary>
internal static class ModelJournal
{
    /// <summary>
    /// Returns the version stamp whose open journal covers a mutation of <paramref name="scope"/>: the stamp of the presentation the
    /// node belongs to, or, for a node of a detached subtree that a journal tracks (a subtree removed or built inside an open
    /// transaction), the stamp of that transaction's presentation.
    /// </summary>
    /// <param name="scope">A <see cref="ModelNode"/>, a <see cref="Presentation"/> or <see langword="null"/>.</param>
    /// <param name="versioned">
    /// <see langword="true"/> when the mutation will also be recorded by <see cref="PresentationVersion.Record"/>, that is, when the
    /// node belongs to the presentation itself.
    /// </param>
    /// <returns>The stamp with an open journal, or <see langword="null"/> when no journal covers the mutation.</returns>
    internal static PresentationVersion? Find(object? scope, out bool versioned)
    {
        object? root = scope is ModelNode node ? node.RootOwner : scope;
        switch (root)
        {
            case Presentation presentation when presentation.VersionStamp.Journal is not null:
                versioned = true;
                return presentation.VersionStamp;
            case PresentationVersion tracked when tracked.Journal is not null:
                versioned = false;
                return tracked;
            default:
                versioned = false;
                return null;
        }
    }

    /// <summary>
    /// Returns the stamp whose open journal covers attaching <paramref name="item"/> to <paramref name="owner"/>: the journal of the
    /// owner, or else the journal that tracks the detached <paramref name="item"/>. In the second case the detached root of the owner
    /// becomes tracked by that journal, so that later changes inside the subtree are journaled too.
    /// </summary>
    /// <param name="owner">The node or presentation that receives the item.</param>
    /// <param name="item">The detached item, or <see langword="null"/> when a slot is emptied.</param>
    /// <param name="versioned"><see langword="true"/> when the change will also be recorded by the version stamp.</param>
    /// <returns>The stamp with an open journal, or <see langword="null"/>.</returns>
    internal static PresentationVersion? FindForAttach(object owner, ModelNode? item, out bool versioned)
    {
        PresentationVersion? stamp = Find(owner, out versioned);
        if (stamp is not null || item?.TrackedBy is not { Journal: { } journal } tracked)
        {
            return stamp;
        }

        if (owner is ModelNode node && node.SubtreeRoot is { RootOwner: null } root)
        {
            root.Track(tracked);
            journal.OnRootTracked(root);
            return tracked;
        }

        return null;
    }

    /// <summary>
    /// Returns the journal of the ID allocators that covers an ID given to or inside <paramref name="scope"/>, by the same rule as
    /// <see cref="Find"/> and <see cref="FindForAttach"/>: an ID is given back exactly when a rollback also undoes the change that needed it.
    /// </summary>
    /// <param name="scope">The node or presentation whose allocator hands out the ID, or <see langword="null"/>.</param>
    /// <param name="joining">The detached node that is about to be attached to <paramref name="scope"/>, if any.</param>
    /// <returns>The journal, or <see langword="null"/> when no transaction covers the allocation.</returns>
    internal static IAllocatorJournal? FindAllocators(object? scope, ModelNode? joining = null)
    {
        object? root = scope is ModelNode node ? node.RootOwner : scope;
        return root switch
        {
            Presentation presentation => presentation.VersionStamp.AllocatorJournal,
            PresentationVersion tracked => tracked.AllocatorJournal,
            _ => joining?.TrackedBy?.AllocatorJournal,
        };
    }

    /// <summary>
    /// Reports that a field of <paramref name="owner"/> is about to be overwritten and that the change is recorded right after
    /// through <see cref="ModelNode.OnChanged"/>. Call it immediately before the assignment, after every check that can fail.
    /// </summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="owner">The node whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field, still holding the old value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void FieldChanging<T>(ModelNode owner, ref T field)
    {
        FieldChanging(owner, owner, ref field);
    }

    /// <summary>Reports the same for a field of an object in which <paramref name="node"/> keeps values that few nodes have.</summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="node">The node, whose change is recorded.</param>
    /// <param name="owner">The object whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field, still holding the old value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void FieldChanging<T>(ModelNode node, object owner, ref T field)
    {
        PresentationVersion? stamp = Find(node, out bool versioned);
        if (stamp is not null)
        {
            Report(stamp, versioned, owner, ref field);
        }
    }

    /// <summary>
    /// Reports that a field of <paramref name="owner"/> that is not versioned on its own (its change is part of another, recorded
    /// mutation, or of none) is about to be overwritten. Call it immediately before the assignment.
    /// </summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="owner">The node whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field, still holding the old value.</param>
    internal static void UnversionedFieldChanging<T>(ModelNode owner, ref T field)
    {
        UnversionedFieldChanging(owner, owner, ref field);
    }

    /// <summary>Reports the same for a field of an object in which <paramref name="node"/> keeps values that few nodes have.</summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="owner">The object whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field, still holding the old value.</param>
    internal static void UnversionedFieldChanging<T>(ModelNode node, object owner, ref T field)
    {
        PresentationVersion? stamp = Find(node, out _);
        stamp?.Journal!.OnFieldChanging(owner, ref field);
    }

    /// <summary>Reports that a list held by <paramref name="owner"/> is about to change in place.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="owner">The node that holds the list.</param>
    /// <param name="list">The list, still in its old state.</param>
    /// <param name="recorded">
    /// <see langword="true"/> when the change is recorded right after through <see cref="ModelNode.OnChanged"/>; <see langword="false"/>
    /// for bookkeeping that changes as part of another, recorded mutation.
    /// </param>
    internal static void ListChanging<T>(ModelNode owner, List<T> list, bool recorded = true)
    {
        PresentationVersion? stamp = Find(owner, out bool versioned);
        if (stamp is not null)
        {
            stamp.Journal!.OnListChanging(owner, list);
            if (versioned && recorded)
            {
                stamp.MarkJournaled();
            }
        }
    }

    /// <summary>Reports that a set held by <paramref name="owner"/> is about to change in place; the change is recorded right after.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="owner">The node that holds the set.</param>
    /// <param name="set">The set, still in its old state.</param>
    internal static void SetChanging<T>(ModelNode owner, HashSet<T> set)
    {
        PresentationVersion? stamp = Find(owner, out bool versioned);
        if (stamp is not null)
        {
            stamp.Journal!.OnSetChanging(owner, set);
            if (versioned)
            {
                stamp.MarkJournaled();
            }
        }
    }

    private static void Report<T>(PresentationVersion stamp, bool versioned, object owner, ref T field)
    {
        stamp.Journal!.OnFieldChanging(owner, ref field);
        if (versioned)
        {
            stamp.MarkJournaled();
        }
    }
}

/// <summary>
/// Addresses an instance field of an object by its byte offset, so that a journal can write the old value of a field back
/// without reflection (NativeAOT and trimming safe, FR-ARC-080). The offset of a field is fixed for the life of the object; the
/// garbage collector moves objects as a whole.
/// </summary>
/// <remarks>
/// The model only reports fields that are instance fields of the reported owner (<c>ref _field</c> of <c>this</c>), which keeps every
/// offset inside the owner. <see cref="TryGetOffset"/> refuses an offset outside the range a model object can have, so that a field
/// of another object is never written back; the change is then reported as one the journal cannot undo.
/// </remarks>
internal static class FieldAddress
{
    /// <summary>The largest offset accepted: far beyond the size of any model object.</summary>
    internal const int MaxOffset = 16 * 1024;

    /// <summary>Returns the offset of <paramref name="field"/> from the start of the fields of <paramref name="owner"/>.</summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="owner">The object that contains the field.</param>
    /// <param name="field">The field.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns><see langword="true"/> when the offset lies inside the range of a model object.</returns>
    internal static bool TryGetOffset<T>(object owner, ref T field, out nint offset)
    {
        offset = Unsafe.ByteOffset(ref Unsafe.As<RawObject>(owner).FirstByte, ref Unsafe.As<T, byte>(ref field));
        return offset >= 0 && offset <= MaxOffset - Unsafe.SizeOf<T>();
    }

    /// <summary>Returns the field of <paramref name="owner"/> at <paramref name="offset"/>.</summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="owner">The object that contains the field.</param>
    /// <param name="offset">An offset that <see cref="TryGetOffset"/> returned for a field of type <typeparamref name="T"/> of this object.</param>
    /// <returns>The field.</returns>
    internal static ref T At<T>(object owner, nint offset)
    {
        return ref Unsafe.As<byte, T>(ref Unsafe.AddByteOffset(ref Unsafe.As<RawObject>(owner).FirstByte, offset));
    }

    // The layout every class shares: the fields start right after the object header, at the first field of this class.
    private sealed class RawObject
    {
#pragma warning disable CS0649 // Never assigned: the field only names the start of the fields of another object.
        public byte FirstByte;
#pragma warning restore CS0649
    }
}
