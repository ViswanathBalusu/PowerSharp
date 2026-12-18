// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface;

/// <summary>The state of a <see cref="DeckTransaction"/>.</summary>
internal enum DeckTransactionState
{
    /// <summary>The transaction records every mutation of the presentation.</summary>
    Open,

    /// <summary>The transaction was committed: its changes stay and were published once.</summary>
    Committed,

    /// <summary>The transaction was rolled back: the presentation is as it was when the transaction began.</summary>
    RolledBack,

    /// <summary>Undoing a change threw; the presentation may hold part of the transaction's changes.</summary>
    Faulted,
}

/// <summary>
/// A transaction over the model of one presentation (spec 38 sections 6.2 and 6.5, FR-AIX-031, FR-AIX-140): while it is open, every
/// mutation of the presentation records a reversible <see cref="ChangeRecord"/> — property values, node inserts, removes, moves and
/// replacements, preserved payloads, and blob references held in fields. <see cref="Rollback"/> undoes the records in reverse order
/// and restores the exact prior model, node identities included; <see cref="Commit"/> keeps the changes and publishes them once, as one
/// <see cref="ChangeSet"/>. Savepoints nest inside the transaction.
/// </summary>
/// <remarks>
/// <para>
/// The transaction does not snapshot the deck: the model describes each mutation to it as the mutation happens (<see cref="IChangeJournal"/>).
/// A subtree removed inside the transaction stays tracked while it is detached, so that changes made to it before it is put back are
/// recorded too. A mutation that does not describe itself is recorded as <see cref="ChangeRecordKind.Irreversible"/>:
/// <see cref="IsReversible"/> turns false and <see cref="IrreversibleChanges"/> lists it, so that a caller that needs an exact rollback
/// (the operations engine, <c>Atomic</c>) can refuse the batch rather than leave a partial change behind.
/// </para>
/// <para>
/// One transaction can be open on a presentation at a time; nest with <see cref="CreateSavepoint"/>. The presentation version keeps
/// growing: a rollback is itself one recorded change of the presentation, so that caches keyed by the version recompute (FR-ARC-031).
/// After an exact rollback of the whole transaction, the operations engine sets the version back to <see cref="VersionBefore"/>
/// (<see cref="PresentationVersion.RestoreAfterExactRollback"/>), so that a dry run or a rejected batch leaves it unchanged (FR-AIX-032).
/// Like every mutation, a transaction is single-threaded (spec 01 section 8). Disposing an open transaction rolls it back.
/// </para>
/// </remarks>
internal sealed class DeckTransaction : IChangeJournal, IDisposable
{
    private readonly PresentationVersion _stamp;
    private readonly List<ChangeRecord> _records = [];
    private readonly List<Savepoint> _savepoints = [];
    private int _irreversibleCount;

    private DeckTransaction(Presentation presentation)
    {
        Presentation = presentation;
        _stamp = presentation.VersionStamp;
        VersionBefore = _stamp.Current;
    }

    /// <summary>Gets the presentation the transaction changes.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the state of the transaction.</summary>
    public DeckTransactionState State { get; private set; }

    /// <summary>Gets a value indicating whether the transaction is open.</summary>
    public bool IsOpen => State == DeckTransactionState.Open;

    /// <summary>Gets the presentation version when the transaction began.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the changes recorded so far, in the order they happened; a rollback to a savepoint removes the ones it undid.</summary>
    public IReadOnlyList<ChangeRecord> Changes => _records;

    /// <summary>Gets a value indicating whether every recorded change can be undone, so that a rollback restores the exact prior model.</summary>
    public bool IsReversible => _irreversibleCount == 0;

    /// <summary>Gets the recorded changes that cannot be undone, in the order they happened.</summary>
    public IReadOnlyList<ChangeRecord> IrreversibleChanges
    {
        get
        {
            var result = new List<ChangeRecord>(_irreversibleCount);
            foreach (ChangeRecord record in _records)
            {
                if (!record.IsReversible)
                {
                    result.Add(record);
                }
            }

            return result;
        }
    }

    /// <summary>Gets the savepoints that are active, outermost first.</summary>
    public IReadOnlyList<Savepoint> Savepoints => _savepoints;

    /// <summary>Opens a transaction on <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The open transaction. Commit it, roll it back, or dispose it to roll it back.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction is already open on the presentation; nest with savepoints instead.</exception>
    public static DeckTransaction Begin(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        var events = DeckTransactionEvents.Of(presentation);
        if (events.Open is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already open on the presentation. Commit or roll it back first, or nest with a savepoint of the open transaction.");
        }

        var transaction = new DeckTransaction(presentation);
        events.Open = transaction;
        presentation.VersionStamp.SetJournal(transaction);
        return transaction;
    }

    /// <summary>Returns the transaction open on <paramref name="presentation"/>, if any.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The open transaction, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static DeckTransaction? GetOpen(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return (presentation.VersionStamp.AgentState as DeckTransactionEvents)?.Open;
    }

    /// <summary>Creates a savepoint at the current state, nested inside the active savepoints.</summary>
    /// <param name="name">An optional name for diagnostics.</param>
    /// <returns>The savepoint.</returns>
    /// <exception cref="InvalidOperationException">The transaction is not open.</exception>
    public Savepoint CreateSavepoint(string? name = null)
    {
        ThrowIfNotOpen();
        var savepoint = new Savepoint(this, _records.Count, _savepoints.Count, name);
        _savepoints.Add(savepoint);
        return savepoint;
    }

    /// <summary>
    /// Undoes every change recorded after <paramref name="savepoint"/> was created and ends the savepoints nested inside it. The
    /// savepoint stays active and the transaction stays open.
    /// </summary>
    /// <param name="savepoint">An active savepoint of this transaction.</param>
    /// <exception cref="ArgumentNullException"><paramref name="savepoint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="savepoint"/> belongs to another transaction or is no longer active.</exception>
    /// <exception cref="InvalidOperationException">The transaction is not open, or undoing a change failed (the transaction is then faulted).</exception>
    public void RollbackTo(Savepoint savepoint)
    {
        int index = IndexOfActive(savepoint);
        EndSavepointsFrom(index + 1);
        UndoTo(savepoint.Position, keepOpen: true);
    }

    /// <summary>Releases <paramref name="savepoint"/> and the savepoints nested inside it; their changes stay part of the transaction.</summary>
    /// <param name="savepoint">An active savepoint of this transaction.</param>
    /// <exception cref="ArgumentNullException"><paramref name="savepoint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="savepoint"/> belongs to another transaction or is no longer active.</exception>
    /// <exception cref="InvalidOperationException">The transaction is not open.</exception>
    public void Release(Savepoint savepoint)
    {
        int index = IndexOfActive(savepoint);
        EndSavepointsFrom(index);
    }

    /// <summary>Ends the transaction and keeps its changes; the change set is published once, to the caller and to the committed handlers of the presentation.</summary>
    /// <returns>The change set: every recorded change in order, with the versions before and after.</returns>
    /// <exception cref="InvalidOperationException">The transaction is not open.</exception>
    public ChangeSet Commit()
    {
        ThrowIfNotOpen();
        Close(DeckTransactionState.Committed);
        var changes = new ChangeSet(Presentation, VersionBefore, _stamp.Current, [.. _records], IsReversible);
        DeckTransactionEvents.Of(Presentation).Publish(changes);
        return changes;
    }

    /// <summary>Undoes every recorded change, in reverse order, and ends the transaction. Changes recorded as irreversible stay.</summary>
    /// <exception cref="InvalidOperationException">The transaction is not open, or undoing a change failed (the transaction is then faulted).</exception>
    public void Rollback()
    {
        ThrowIfNotOpen();
        UndoTo(0, keepOpen: false);
        Close(DeckTransactionState.RolledBack);
    }

    /// <summary>Rolls the transaction back when it is still open; does nothing otherwise.</summary>
    public void Dispose()
    {
        if (IsOpen)
        {
            Rollback();
        }
    }

    /// <inheritdoc/>
    void IChangeJournal.OnFieldChanging<T>(object owner, ref T field)
    {
        if (FieldAddress.TryGetOffset(owner, ref field, out nint offset))
        {
            Add(new FieldChangeRecord<T>(owner, offset, field));
        }
        else
        {
            Add(new IrreversibleChangeRecord(ChangeKind.Property, owner, owner as ModelNode));
        }
    }

    /// <inheritdoc/>
    void IChangeJournal.OnSlotChanging<TChild>(ModelNode owner, ref TChild? slot, TChild?[]? slots, int index)
        where TChild : class
    {
        if (slots is not null)
        {
            Add(new SlotChangeRecord<TChild>(owner, slots, index, slot));
        }
        else if (FieldAddress.TryGetOffset(owner, ref slot, out nint offset))
        {
            Add(new SlotChangeRecord<TChild>(owner, offset, slot));
        }
        else
        {
            Add(new IrreversibleChangeRecord(ChangeKind.Replace, owner, slot));
        }
    }

    /// <inheritdoc/>
    void IChangeJournal.OnCollectionChanged(in CollectionEdit edit)
    {
        Add(new CollectionChangeRecord(edit));
    }

    /// <inheritdoc/>
    void IChangeJournal.OnPreservedChanging(PreservedContent content)
    {
        Add(new PreservedChangeRecord(content));
    }

    /// <inheritdoc/>
    void IChangeJournal.OnListChanging<T>(ModelNode owner, List<T> list)
    {
        Add(new ListChangeRecord<T>(owner, list));
    }

    /// <inheritdoc/>
    void IChangeJournal.OnSetChanging<T>(ModelNode owner, HashSet<T> set)
    {
        Add(new SetChangeRecord<T>(owner, set));
    }

    /// <inheritdoc/>
    void IChangeJournal.OnRootTracked(ModelNode root)
    {
        Add(new TrackingRecord(root, _stamp));
    }

    /// <inheritdoc/>
    void IChangeJournal.OnUnjournaledChange(ChangeKind kind, object scope, ModelNode? node)
    {
        Add(new IrreversibleChangeRecord(kind, scope, node));
    }

    private void Add(ChangeRecord record)
    {
        _records.Add(record);
        if (!record.IsReversible)
        {
            _irreversibleCount++;
        }
    }

    private void UndoTo(int position, bool keepOpen)
    {
        if (_records.Count == position)
        {
            return;
        }

        // The undo goes through the model's own mutators; with the journal suspended they record nothing, and the batch makes the
        // whole rollback one change of the presentation.
        _stamp.SetJournal(null);
        bool completed = false;
        try
        {
            using var mutation = MutationScope.Begin(_stamp);
            _stamp.BeginBatch();
            try
            {
                for (int i = _records.Count - 1; i >= position; i--)
                {
                    _records[i].Undo();
                }
            }
            finally
            {
                _stamp.EndBatch(Presentation, changed: true);
            }

            completed = true;
        }
        catch (Exception exception)
        {
            Close(DeckTransactionState.Faulted);
            throw new InvalidOperationException(
                "Rolling back the transaction failed while undoing a change; the presentation may still hold part of the transaction's changes.",
                exception);
        }
        finally
        {
            if (completed)
            {
                for (int i = _records.Count - 1; i >= position; i--)
                {
                    if (!_records[i].IsReversible)
                    {
                        _irreversibleCount--;
                    }
                }

                _records.RemoveRange(position, _records.Count - position);
                if (keepOpen)
                {
                    _stamp.SetJournal(this);
                }
            }
        }
    }

    // Ends the transaction: detaches the journal, ends the tracking of detached subtrees and ends every savepoint.
    private void Close(DeckTransactionState state)
    {
        State = state;
        _stamp.SetJournal(null);
        var events = DeckTransactionEvents.Of(Presentation);
        if (ReferenceEquals(events.Open, this))
        {
            events.Open = null;
        }

        foreach (ChangeRecord record in _records)
        {
            switch (record)
            {
                case CollectionChangeRecord { Kind: ChangeRecordKind.Clear } clear:
                    foreach (ModelNode removed in clear.Removed)
                    {
                        removed.Untrack(_stamp);
                    }

                    break;
                case { Node: { } node }:
                    node.Untrack(_stamp);
                    break;
                default:
                    break;
            }
        }

        EndSavepointsFrom(0);
    }

    private int IndexOfActive(Savepoint savepoint)
    {
        ArgumentNullException.ThrowIfNull(savepoint);
        ThrowIfNotOpen();
        if (!ReferenceEquals(savepoint.Transaction, this))
        {
            throw new ArgumentException("The savepoint belongs to another transaction.", nameof(savepoint));
        }

        int index = _savepoints.IndexOf(savepoint);
        if (index < 0)
        {
            throw new ArgumentException(
                "The savepoint is no longer active: it was released, or a savepoint that encloses it was rolled back to or released.",
                nameof(savepoint));
        }

        return index;
    }

    private void EndSavepointsFrom(int index)
    {
        for (int i = index; i < _savepoints.Count; i++)
        {
            _savepoints[i].IsEnded = true;
        }

        _savepoints.RemoveRange(index, _savepoints.Count - index);
    }

    private void ThrowIfNotOpen()
    {
        if (!IsOpen)
        {
            string state = State switch
            {
                DeckTransactionState.Committed => "committed",
                DeckTransactionState.RolledBack => "rolled back",
                _ => "faulted",
            };
            throw new InvalidOperationException("The transaction is " + state + "; it can no longer change.");
        }
    }
}

/// <summary>The changes a <see cref="DeckTransaction"/> committed, published once per commit.</summary>
internal sealed class ChangeSet
{
    internal ChangeSet(Presentation presentation, long versionBefore, long versionAfter, ChangeRecord[] records, bool isReversible)
    {
        Presentation = presentation;
        VersionBefore = versionBefore;
        VersionAfter = versionAfter;
        Records = records;
        IsReversible = isReversible;
    }

    /// <summary>Gets the presentation the changes were made to.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the presentation version when the transaction began.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the presentation version when the transaction committed.</summary>
    public long VersionAfter { get; }

    /// <summary>Gets the changes in the order they happened.</summary>
    public IReadOnlyList<ChangeRecord> Records { get; }

    /// <summary>Gets a value indicating whether every change can be undone (for history, spec 38 section 6.5).</summary>
    public bool IsReversible { get; }
}

/// <summary>
/// The transaction state the agent layer keeps for one presentation, in <see cref="PresentationVersion.AgentState"/>: the open
/// transaction and the handlers of committed change sets (history and change feeds, spec 38 section 6.5).
/// </summary>
internal sealed class DeckTransactionEvents
{
    /// <summary>Raised once per commit, after the transaction ended, with its change set. A handler must not throw.</summary>
    public event Action<ChangeSet>? Committed;

    /// <summary>Gets or sets the transaction open on the presentation.</summary>
    internal DeckTransaction? Open { get; set; }

    /// <summary>Returns the state of <paramref name="presentation"/>, creating it on first use.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal static DeckTransactionEvents Of(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        PresentationVersion stamp = presentation.VersionStamp;
        if (stamp.AgentState is DeckTransactionEvents existing)
        {
            return existing;
        }

        var created = new DeckTransactionEvents();
        stamp.AgentState = created;
        return created;
    }

    internal void Publish(ChangeSet changes)
    {
        Committed?.Invoke(changes);
    }
}
