// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PowerSharp.AgentInterface;

/// <summary>The kind of a <see cref="ChangeRecord"/>.</summary>
internal enum ChangeRecordKind
{
    /// <summary>A property value (a field) of a node or of the presentation changed; preserved payloads and blob references held in fields included.</summary>
    Property,

    /// <summary>The node held in a single-child slot was put in, taken out or replaced.</summary>
    Slot,

    /// <summary>A node was inserted into a collection.</summary>
    Insert,

    /// <summary>Several nodes were inserted into a collection as one mutation.</summary>
    InsertRange,

    /// <summary>A node was removed from a collection.</summary>
    Remove,

    /// <summary>The node at one position of a collection was replaced by another.</summary>
    Replace,

    /// <summary>A node moved inside its collection.</summary>
    Move,

    /// <summary>Every node of a collection was removed.</summary>
    Clear,

    /// <summary>The preserved payloads of a node changed.</summary>
    Preserved,

    /// <summary>A list or set of values held by a node changed in place.</summary>
    Values,

    /// <summary>A detached subtree started being tracked by the transaction; bookkeeping, not a change of the deck.</summary>
    Tracking,

    /// <summary>A mutation that did not describe itself to the transaction; it cannot be undone.</summary>
    Irreversible,
}

/// <summary>
/// One reversible change recorded by a <see cref="DeckTransaction"/> (spec 38 section 6.2, FR-AIX-140): what changed, and how to
/// put it back. Records are undone in reverse order, each against the state that the records after it left once they were undone,
/// which is exactly the state just after the change it describes.
/// </summary>
internal abstract class ChangeRecord
{
    private protected ChangeRecord(ChangeRecordKind kind, object scope, ModelNode? node)
    {
        Kind = kind;
        Scope = scope;
        Node = node;
    }

    /// <summary>Gets the kind of the change.</summary>
    public ChangeRecordKind Kind { get; }

    /// <summary>
    /// Gets the node or presentation whose state or children changed: the owner of the collection or slot for structural changes,
    /// the node itself for property changes.
    /// </summary>
    public object Scope { get; }

    /// <summary>Gets the node that was changed, inserted, removed, moved, replaced or put into a slot, or <see langword="null"/>.</summary>
    public ModelNode? Node { get; }

    /// <summary>Gets a value indicating whether the change can be undone.</summary>
    public bool IsReversible => Kind != ChangeRecordKind.Irreversible;

    /// <summary>
    /// Gets the memory that holding this record keeps, in bytes, estimated for the history budget (spec 38 FR-AIX-152): the record object, what
    /// it copies to undo the change, and <see cref="RetainedNodeBytes"/> for each detached node it keeps alive. The estimate is a pure
    /// function of the record, so that it is the same on every run.
    /// </summary>
    internal virtual long EstimatedBytes => RecordBytes;

    /// <summary>The size of a record object with the four members every record has: 64 bytes.</summary>
    internal const long RecordBytes = 64;

    /// <summary>The size counted for a detached node that a record keeps alive: 256 bytes; its descendants and blobs are not counted.</summary>
    internal const long RetainedNodeBytes = 256;

    /// <summary>The size of an object reference: 8 bytes.</summary>
    internal const long ReferenceBytes = 8;

    /// <summary>The size of the header of an array: 24 bytes.</summary>
    internal const long ArrayHeaderBytes = 24;

    /// <summary>Returns the size of <paramref name="text"/> on the heap: 22 bytes of header and terminator and 2 bytes for each UTF-16 code unit.</summary>
    /// <param name="text">The string.</param>
    /// <returns>The size in bytes.</returns>
    private protected static long StringBytes(string text)
    {
        return 22 + (2L * text.Length);
    }

    /// <summary>Returns the size of an array of <paramref name="count"/> elements of <paramref name="elementBytes"/> bytes each.</summary>
    /// <param name="count">The number of elements.</param>
    /// <param name="elementBytes">The size of one element.</param>
    /// <returns>The size in bytes.</returns>
    private protected static long ArrayBytes(int count, long elementBytes)
    {
        return ArrayHeaderBytes + (count * elementBytes);
    }

    /// <summary>Undoes the change. Called by the transaction, in reverse order, with its journal suspended.</summary>
    internal abstract void Undo();

    /// <summary>
    /// Undoes the change like <see cref="Undo"/> and adds to <paramref name="inverses"/> the records that describe the undo itself, in the
    /// order its mutations happen, so that undoing those records in reverse order puts the change back (history redo, spec 38 FR-AIX-040).
    /// Called with the journal suspended, against the state just after the change.
    /// </summary>
    /// <param name="inverses">The list that receives the records of the undo.</param>
    /// <exception cref="InvalidOperationException">The change cannot be undone, or the model is not in the state the change left it in.</exception>
    internal abstract void Revert(List<ChangeRecord> inverses);

    /// <summary>Records the undo of a change of <paramref name="scope"/> with the version stamp, so that caches and the layout state of text follow it.</summary>
    /// <param name="scope">The node or presentation that the undo changed.</param>
    private protected static void Touch(object scope)
    {
        if (scope is ModelNode node)
        {
            node.OnChanged(ChangeKind.Property);
        }
    }
}

/// <summary>A changed field of a node or of the presentation; the undo writes the old value back.</summary>
/// <typeparam name="T">The type of the field.</typeparam>
internal sealed class FieldChangeRecord<T> : ChangeRecord
{
    private readonly nint _offset;
    private readonly T _oldValue;

    internal FieldChangeRecord(object owner, nint offset, T oldValue)
        : base(ChangeRecordKind.Property, owner, owner as ModelNode)
    {
        _offset = offset;
        _oldValue = oldValue;
    }

    /// <summary>Gets the value the field held before the change.</summary>
    public T OldValue => _oldValue;

    /// <inheritdoc/>
    internal override long EstimatedBytes => RecordBytes + sizeof(long) + Unsafe.SizeOf<T>() + (_oldValue is string text ? StringBytes(text) : 0);

    /// <inheritdoc/>
    internal override void Undo()
    {
        FieldAddress.At<T>(Scope, _offset) = _oldValue;
        Touch(Scope);
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        inverses.Add(new FieldChangeRecord<T>(Scope, _offset, FieldAddress.At<T>(Scope, _offset)));
        Undo();
    }
}

/// <summary>A changed single-child slot: the undo puts the old child back, attached, and detaches the child that replaced it.</summary>
/// <typeparam name="TChild">The type of the slot.</typeparam>
internal sealed class SlotChangeRecord<TChild> : ChangeRecord
    where TChild : ModelNode
{
    private readonly ModelNode _owner;
    private readonly nint _offset;
    private readonly TChild?[]? _slots;
    private readonly int _index;
    private readonly TChild? _oldChild;

    /// <summary>Records a slot that is a field of <paramref name="owner"/>, by its byte offset in the node.</summary>
    internal SlotChangeRecord(ModelNode owner, nint offset, TChild? oldChild)
        : base(ChangeRecordKind.Slot, owner, oldChild)
    {
        _owner = owner;
        _offset = offset;
        _oldChild = oldChild;
    }

    /// <summary>Records a slot that is an element of an array held by <paramref name="owner"/>.</summary>
    internal SlotChangeRecord(ModelNode owner, TChild?[] slots, int index, TChild? oldChild)
        : base(ChangeRecordKind.Slot, owner, oldChild)
    {
        _owner = owner;
        _slots = slots;
        _index = index;
        _oldChild = oldChild;
    }

    /// <inheritdoc/>
    internal override long EstimatedBytes => RecordBytes + (5 * ReferenceBytes) + (_oldChild is null ? 0 : RetainedNodeBytes);

    /// <inheritdoc/>
    internal override void Undo()
    {
        ref TChild? slot = ref _slots is null ? ref FieldAddress.At<TChild?>(_owner, _offset) : ref _slots[_index];
        TChild? current = slot;
        if (ReferenceEquals(current, _oldChild))
        {
            return;
        }

        current?.Detach();
        _oldChild?.AttachTo(_owner);
        slot = _oldChild;
        Touch(_owner);
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        TChild? current = _slots is null ? FieldAddress.At<TChild?>(_owner, _offset) : _slots[_index];
        inverses.Add(_slots is null
            ? new SlotChangeRecord<TChild>(_owner, _offset, current)
            : new SlotChangeRecord<TChild>(_owner, _slots, _index, current));
        Undo();
    }
}

/// <summary>A structural change of a collection; the undo runs the inverse change through the collection's own mutators.</summary>
internal sealed class PageSlotChangeRecord<TPage> : ChangeRecord
    where TPage : SlideBase
{
    private readonly Presentation _presentation;
    private readonly nint _offset;
    private readonly TPage? _oldPage;

    /// <summary>Records a page slot of the presentation itself (the notes or the handout master), by its byte offset.</summary>
    internal PageSlotChangeRecord(Presentation presentation, nint offset, TPage? oldPage)
        : base(ChangeRecordKind.Slot, presentation, oldPage)
    {
        _presentation = presentation;
        _offset = offset;
        _oldPage = oldPage;
    }

    /// <inheritdoc/>
    internal override long EstimatedBytes => RecordBytes + (3 * ReferenceBytes) + (_oldPage is null ? 0 : RetainedNodeBytes);

    /// <inheritdoc/>
    internal override void Undo()
    {
        ref TPage? slot = ref FieldAddress.At<TPage?>(_presentation, _offset);
        if (ReferenceEquals(slot, _oldPage))
        {
            return;
        }

        slot?.Detach(_presentation.VersionStamp);
        _oldPage?.AttachTo(_presentation);
        slot = _oldPage;
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        inverses.Add(new PageSlotChangeRecord<TPage>(_presentation, _offset, FieldAddress.At<TPage?>(_presentation, _offset)));
        Undo();
    }
}

internal sealed class CollectionChangeRecord : ChangeRecord
{
    private readonly CollectionEdit _edit;

    internal CollectionChangeRecord(in CollectionEdit edit)
        : base(KindOf(edit.Kind), edit.Collection.Owner, edit.Item)
    {
        _edit = edit;
    }

    /// <summary>Gets the position after the change; for a range, the position of its first item.</summary>
    public int Index => _edit.Index;

    /// <summary>Gets the position before a move, else -1.</summary>
    public int PreviousIndex => _edit.PreviousIndex;

    /// <summary>Gets the nodes a clear removed, in their former order, or an empty list.</summary>
    public IReadOnlyList<ModelNode> Removed => _edit.Items ?? [];

    /// <inheritdoc/>
    internal override long EstimatedBytes
    {
        get
        {
            // The description of the edit (nine members), the nodes it keeps alive, and the payloads of the anchors it shifted.
            long bytes = RecordBytes + (9 * ReferenceBytes);
            switch (_edit.Kind)
            {
                case CollectionEditKind.Insert:
                case CollectionEditKind.Move:
                    break;
                case CollectionEditKind.InsertRange:
                    bytes += ArrayBytes(_edit.Count, ReferenceBytes);
                    break;
                case CollectionEditKind.Clear:
                    bytes += ArrayBytes(_edit.Items?.Length ?? 0, ReferenceBytes + RetainedNodeBytes);
                    break;
                default:
                    bytes += _edit.Item is null ? 0 : RetainedNodeBytes;
                    break;
            }

            return _edit.AnchorsBefore is { } anchors ? bytes + ArrayBytes(anchors.Length, ReferenceBytes) : bytes;
        }
    }

    /// <inheritdoc/>
    internal override void Undo()
    {
        _edit.Collection.Undo(in _edit);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The undo of an insert is a remove and the other way round, a replace and a move have inverses of their own kind, the undo of a range
    /// removes its items one by one from the same position, and the undo of a clear inserts the items back as one range. The anchors of
    /// preserved content are taken before the undo, so that undoing the inverse puts them back exactly.
    /// </remarks>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        IJournaledCollection collection = _edit.Collection;
        var items = (IReadOnlyList<ModelNode>)collection;
        PreservedContent? preserved = _edit.Preserved;
        PreservedPayload[]? anchors = preserved?.SnapshotPayloads();
        switch (_edit.Kind)
        {
            case CollectionEditKind.Insert:
                Add(inverses, CollectionEditKind.Remove, _edit.Index, -1, 1, _edit.Item);
                break;
            case CollectionEditKind.InsertRange:
                for (int i = 0; i < _edit.Count; i++)
                {
                    // Undoing these removes in reverse order inserts the last item first; the anchors go back with the first item.
                    inverses.Add(new CollectionChangeRecord(new CollectionEdit(
                        collection,
                        CollectionEditKind.Remove,
                        _edit.Index,
                        -1,
                        1,
                        items[_edit.Index + i],
                        null,
                        i == 0 ? preserved : null,
                        i == 0 ? anchors : null)));
                }

                break;
            case CollectionEditKind.Remove:
                Add(inverses, CollectionEditKind.Insert, _edit.Index, -1, 1, _edit.Item);
                break;
            case CollectionEditKind.Replace:
                Add(inverses, CollectionEditKind.Replace, _edit.Index, -1, 1, items[_edit.Index]);
                break;
            case CollectionEditKind.Move:
                Add(inverses, CollectionEditKind.Move, _edit.PreviousIndex, _edit.Index, 1, _edit.Item);
                break;
            default:
                Add(inverses, CollectionEditKind.InsertRange, 0, -1, _edit.Items?.Length ?? 0, null);
                break;
        }

        Undo();

        void Add(List<ChangeRecord> list, CollectionEditKind kind, int index, int previousIndex, int count, ModelNode? item)
        {
            list.Add(new CollectionChangeRecord(new CollectionEdit(collection, kind, index, previousIndex, count, item, null, preserved, anchors)));
        }
    }

    private static ChangeRecordKind KindOf(CollectionEditKind kind)
    {
        return kind switch
        {
            CollectionEditKind.Insert => ChangeRecordKind.Insert,
            CollectionEditKind.InsertRange => ChangeRecordKind.InsertRange,
            CollectionEditKind.Remove => ChangeRecordKind.Remove,
            CollectionEditKind.Replace => ChangeRecordKind.Replace,
            CollectionEditKind.Move => ChangeRecordKind.Move,
            _ => ChangeRecordKind.Clear,
        };
    }
}

/// <summary>A change of the preserved payloads of a node; the undo puts the old list back, anchors included.</summary>
internal sealed class PreservedChangeRecord : ChangeRecord
{
    private readonly PreservedContent _content;
    private readonly PreservedPayload[] _before;

    internal PreservedChangeRecord(PreservedContent content)
        : base(ChangeRecordKind.Preserved, content.Owner, content.Owner)
    {
        _content = content;
        _before = content.SnapshotPayloads();
    }

    /// <inheritdoc/>
    internal override long EstimatedBytes => RecordBytes + (2 * ReferenceBytes) + ArrayBytes(_before.Length, ReferenceBytes);

    /// <inheritdoc/>
    internal override void Undo()
    {
        _content.RestorePayloads(_before);
        Touch(_content.Owner);
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        inverses.Add(new PreservedChangeRecord(_content));
        Undo();
    }
}

/// <summary>An in-place change of a list held by a node; the undo puts the old items back.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class ListChangeRecord<T> : ChangeRecord
{
    private readonly List<T> _list;
    private readonly T[] _before;

    internal ListChangeRecord(ModelNode owner, List<T> list)
        : base(ChangeRecordKind.Values, owner, owner)
    {
        _list = list;
        _before = [.. list];
    }

    /// <inheritdoc/>
    internal override long EstimatedBytes => RecordBytes + (2 * ReferenceBytes) + ArrayBytes(_before.Length, Unsafe.SizeOf<T>());

    /// <inheritdoc/>
    internal override void Undo()
    {
        _list.Clear();
        _list.AddRange(_before);
        Touch(Scope);
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        inverses.Add(new ListChangeRecord<T>((ModelNode)Scope, _list));
        Undo();
    }
}

/// <summary>An in-place change of a set held by a node; the undo puts the old members back.</summary>
/// <typeparam name="T">The member type.</typeparam>
internal sealed class SetChangeRecord<T> : ChangeRecord
{
    private readonly HashSet<T> _set;
    private readonly T[] _before;

    internal SetChangeRecord(ModelNode owner, HashSet<T> set)
        : base(ChangeRecordKind.Values, owner, owner)
    {
        _set = set;
        _before = [.. set];
    }

    /// <inheritdoc/>
    internal override long EstimatedBytes => RecordBytes + (2 * ReferenceBytes) + ArrayBytes(_before.Length, Unsafe.SizeOf<T>());

    /// <inheritdoc/>
    internal override void Undo()
    {
        _set.Clear();
        _set.UnionWith(_before);
        Touch(Scope);
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        inverses.Add(new SetChangeRecord<T>((ModelNode)Scope, _set));
        Undo();
    }
}

/// <summary>A detached root that the transaction started tracking; the undo ends the tracking.</summary>
internal sealed class TrackingRecord : ChangeRecord
{
    private readonly PresentationVersion _stamp;

    internal TrackingRecord(ModelNode root, PresentationVersion stamp)
        : base(ChangeRecordKind.Tracking, root, root)
    {
        _stamp = stamp;
    }

    /// <inheritdoc/>
    internal override void Undo()
    {
        Node!.Untrack(_stamp);
    }

    /// <inheritdoc/>
    /// <remarks>Tracking is bookkeeping of an open transaction, not a change of the deck: the undo ends it and has no inverse.</remarks>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        Undo();
    }
}

/// <summary>A mutation that did not describe itself to the transaction: it is kept for the report, and its undo does nothing.</summary>
internal sealed class IrreversibleChangeRecord : ChangeRecord
{
    internal IrreversibleChangeRecord(ChangeKind change, object scope, ModelNode? node)
        : base(ChangeRecordKind.Irreversible, scope, node)
    {
        Change = change;
    }

    /// <summary>Gets the kind of the mutation as the version stamp saw it.</summary>
    public ChangeKind Change { get; }

    /// <inheritdoc/>
    internal override void Undo()
    {
    }

    /// <inheritdoc/>
    internal override void Revert(List<ChangeRecord> inverses)
    {
        throw new InvalidOperationException("A " + Change.ToString() + " change that did not describe itself to the journal cannot be undone.");
    }
}
