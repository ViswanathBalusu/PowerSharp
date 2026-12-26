// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security.Signatures;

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
/// <para>
/// A rollback also restores the ID allocators, so that the next run gives the same IDs and refs as the one that was rolled back
/// (FR-AIX-034); undo and redo of history do not. The rule and its reasons are in the remarks of <see cref="AllocatorJournal"/>. Handing out
/// an ID is not a change of the deck, so it is not in <see cref="Changes"/>.
/// </para>
/// <para>
/// History (spec 38 section 6.5) keeps one <em>ambient</em> transaction (<see cref="BeginAmbient"/>) attached to the presentation as the
/// journal whenever no real transaction is open, so that mutations made outside a transaction are described too. It never commits, rolls back
/// or nests: history takes what it recorded with <see cref="Drain"/> after each mutating call. A real transaction takes the journal over while
/// it is open and gives it back to the ambient one when it ends.
/// </para>
/// </remarks>
internal sealed class DeckTransaction : IChangeJournal, IDisposable
{
    private readonly PresentationVersion _stamp;
    private readonly List<ChangeRecord> _records = [];
    private readonly List<Savepoint> _savepoints = [];
    private readonly AllocatorJournal _allocators = new();
    private readonly IChangeJournal? _previousJournal;

    // The parts of the loaded package that edits had dirtied before the transaction, so that an exact rollback leaves the next save as it was.
    private readonly SourcePartTracker.Point _partsBefore;
    private int _irreversibleCount;
    private long _versionAtFirstRecord;

    private DeckTransaction(Presentation presentation, bool ambient)
    {
        Presentation = presentation;
        _stamp = presentation.VersionStamp;
        VersionBefore = _stamp.Current;
        _partsBefore = PartsNow(presentation);
        IsAmbient = ambient;
        _previousJournal = ambient ? null : _stamp.Journal;
    }

    /// <summary>Gets a value indicating whether this is the ambient transaction of history, which records for good and never ends.</summary>
    public bool IsAmbient { get; }

    /// <summary>Gets a value indicating whether the ambient transaction was detached from the presentation (history was replaced).</summary>
    public bool IsDetached { get; private set; }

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

        // History takes what the ambient transaction recorded before this transaction takes the journal over.
        events.RaiseBeginning();
        var transaction = new DeckTransaction(presentation, ambient: false);
        events.Open = transaction;
        presentation.VersionStamp.SetJournal(transaction);
        presentation.VersionStamp.AllocatorJournal = transaction._allocators;
        return transaction;
    }

    /// <summary>
    /// Starts the ambient transaction of history on <paramref name="presentation"/>: it becomes the journal that describes every mutation made
    /// while no real transaction is open.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The ambient transaction. Take its records with <see cref="Drain"/>; end it with <see cref="Detach"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction is open on the presentation, or another journal is attached to it.</exception>
    public static DeckTransaction BeginAmbient(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        if (GetOpen(presentation) is not null || presentation.VersionStamp.Journal is not null)
        {
            throw new InvalidOperationException("History cannot be turned on while a transaction is open on the presentation. Commit or roll it back first.");
        }

        var transaction = new DeckTransaction(presentation, ambient: true);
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
        ThrowIfAmbient();
        var savepoint = new Savepoint(this, _records.Count, _allocators.Position, PartsNow(Presentation), _savepoints.Count, name);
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
        UndoTo(savepoint.Position, savepoint.AllocatorPosition, savepoint.Parts, keepOpen: true);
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
        ThrowIfAmbient();
        Close(DeckTransactionState.Committed);
        var changes = new ChangeSet(Presentation, ChangeSetSource.Batch, null, VersionBefore, _stamp.Current, [.. _records], IsReversible);
        DeckTransactionEvents.Of(Presentation).Publish(changes);
        return changes;
    }

    /// <summary>
    /// Takes the changes recorded since the last call out of the ambient transaction of history, which goes on recording. The caller owns the
    /// returned records; the model nodes that the transaction tracks while they are detached stay tracked unless asked otherwise.
    /// </summary>
    /// <param name="untrack">
    /// <see langword="true"/> to end the tracking of detached subtrees that the records mention, as a commit does; <see langword="false"/> to
    /// keep them tracked until <see cref="UntrackNodes"/> is called, so that changes made to them meanwhile are recorded too.
    /// </param>
    /// <param name="isReversible"><see langword="true"/> when every returned change can be undone.</param>
    /// <param name="versionBefore">The presentation version before the first returned change, or the current version when there is none.</param>
    /// <returns>The changes in the order they happened, or an empty array.</returns>
    /// <exception cref="InvalidOperationException">The transaction is not the ambient transaction of history.</exception>
    public ChangeRecord[] Drain(bool untrack, out bool isReversible, out long versionBefore)
    {
        if (!IsAmbient)
        {
            throw new InvalidOperationException("Only the ambient transaction of history can be drained.");
        }

        versionBefore = _records.Count > 0 ? _versionAtFirstRecord : _stamp.Current;
        isReversible = _irreversibleCount == 0;
        ChangeRecord[] records = [.. _records];
        _records.Clear();
        _irreversibleCount = 0;
        if (untrack)
        {
            UntrackNodes(records, _stamp);
        }

        return records;
    }

    /// <summary>Ends the tracking of the detached subtrees that <paramref name="records"/> mention, so that they are plainly detached.</summary>
    /// <param name="records">The records of a change set.</param>
    /// <param name="stamp">The version stamp of the presentation.</param>
    internal static void UntrackNodes(IReadOnlyList<ChangeRecord> records, PresentationVersion stamp)
    {
        foreach (ChangeRecord record in records)
        {
            switch (record)
            {
                case CollectionChangeRecord { Kind: ChangeRecordKind.Clear } clear:
                    foreach (ModelNode removed in clear.Removed)
                    {
                        removed.Untrack(stamp);
                    }

                    break;
                case { Node: { } node }:
                    node.Untrack(stamp);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// Undoes the changes of a recorded change set as one change of the presentation, the way <see cref="Rollback"/> undoes those of an open
    /// transaction, and returns the records that describe the undo, so that reverting them in turn puts the changes back (history undo and
    /// redo, spec 38 FR-AIX-040, FR-AIX-153). The journal is suspended meanwhile, so the undo itself is recorded by no journal; the version
    /// grows by one.
    /// </summary>
    /// <param name="presentation">The presentation the changes were made to, in the state just after the last of them.</param>
    /// <param name="records">The changes in the order they happened; none of them may be irreversible.</param>
    /// <returns>The records of the undo, in the order its mutations happened.</returns>
    /// <exception cref="InvalidOperationException">
    /// A record cannot be undone, or the model is not in the state the changes left it in; the presentation may then hold part of the undo.
    /// </exception>
    internal static ChangeRecord[] Revert(Presentation presentation, IReadOnlyList<ChangeRecord> records)
    {
        PresentationVersion stamp = presentation.VersionStamp;
        IChangeJournal? journal = stamp.Journal;
        var inverses = new List<ChangeRecord>(records.Count);
        stamp.SetJournal(null);
        stamp.IsReplaying = true;
        try
        {
            using var mutation = MutationScope.Begin(stamp);
            stamp.BeginBatch();
            try
            {
                for (int i = records.Count - 1; i >= 0; i--)
                {
                    records[i].Revert(inverses);
                }
            }
            finally
            {
                stamp.EndBatch(presentation, changed: true, onlySignatures: records.All(static record => record.Scope is SignatureEdits));
            }
        }
        finally
        {
            stamp.IsReplaying = false;
            stamp.SetJournal(journal);
        }

        return [.. inverses];
    }

    /// <summary>Detaches the ambient transaction from the presentation: it stops describing mutations and drops what it recorded.</summary>
    /// <exception cref="InvalidOperationException">The transaction is not the ambient transaction of history.</exception>
    public void Detach()
    {
        if (!IsAmbient)
        {
            throw new InvalidOperationException("Only the ambient transaction of history can be detached.");
        }

        IsDetached = true;
        if (ReferenceEquals(_stamp.Journal, this))
        {
            _stamp.SetJournal(null);
        }

        UntrackNodes(_records, _stamp);
        _records.Clear();
        _irreversibleCount = 0;
    }

    // Lets the caller read the model, for the diff of a batch (FR-AIX-035). Reading can assign IDs, which are changes: they are undone,
    // so that the records, the allocated IDs, the version and the diagnostics are afterwards as before the call.
    internal void ReadWithoutChanging(Action read)
    {
        ThrowIfNotOpen();
        ThrowIfAmbient();
        long version = _stamp.Current;
        DiagnosticsReporter? diagnostics = Presentation.EditDiagnostics;
        Presentation.EditDiagnostics = null;
        Savepoint savepoint = CreateSavepoint("read");
        try
        {
            read();
        }
        finally
        {
            bool changed = _records.Count > savepoint.Position;
            RollbackTo(savepoint);
            Release(savepoint);
            if (changed && IsReversible)
            {
                // The numbers handed out meanwhile are not used again, so that a cache keyed by version stays right.
                _stamp.RestoreAfterExactRollback(version);
            }

            Presentation.EditDiagnostics = diagnostics;
        }
    }

    /// <summary>
    /// Makes every ID handed out since the transaction began stay used, also when the transaction rolls back. The operations engine calls it
    /// when it ends a batch that was applied without changing the deck, because the caller gets results that may name such an ID.
    /// </summary>
    /// <exception cref="InvalidOperationException">The transaction is not open.</exception>
    internal void KeepAllocatedIds()
    {
        ThrowIfNotOpen();
        _allocators.Keep();
    }

    /// <summary>
    /// Undoes every recorded change, in reverse order, restores the ID allocators and ends the transaction. Changes recorded as irreversible
    /// stay, and with them every ID that the transaction handed out.
    /// </summary>
    /// <exception cref="InvalidOperationException">The transaction is not open, or undoing a change failed (the transaction is then faulted).</exception>
    public void Rollback()
    {
        ThrowIfNotOpen();
        ThrowIfAmbient();
        UndoTo(0, 0, _partsBefore, keepOpen: false);
        Close(DeckTransactionState.RolledBack);
    }

    /// <summary>Rolls the transaction back when it is still open; does nothing otherwise.</summary>
    public void Dispose()
    {
        if (IsAmbient)
        {
            // The ambient transaction describes changes that stay; it is never rolled back.
            if (!IsDetached)
            {
                Detach();
            }
        }
        else if (IsOpen)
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
    void IChangeJournal.OnPageSlotChanging<TPage>(Presentation presentation, ref TPage? slot)
        where TPage : class
    {
        if (FieldAddress.TryGetOffset(presentation, ref slot, out nint offset))
        {
            Add(new PageSlotChangeRecord<TPage>(presentation, offset, slot));
        }
        else
        {
            Add(new IrreversibleChangeRecord(ChangeKind.Replace, presentation, slot));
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

    internal static SourcePartTracker.Point PartsNow(Presentation presentation)
    {
        return presentation.SourcePackage?.Content.Tracker?.Mark() ?? default;
    }

    private void Add(ChangeRecord record)
    {
        if (_records.Count == 0)
        {
            // The journal hears of a mutation before it is recorded, so this is the version before the first change.
            _versionAtFirstRecord = _stamp.Current;
        }

        _records.Add(record);
        if (!record.IsReversible)
        {
            _irreversibleCount++;
        }
    }

    private void UndoTo(int position, int allocatorPosition, SourcePartTracker.Point parts, bool keepOpen)
    {
        if (_records.Count == position)
        {
            // Nothing changed, but an ID may have been handed out, for example to an element that was then refused.
            _allocators.UndoTo(allocatorPosition);
            return;
        }

        bool exact = true;
        for (int i = position; i < _records.Count; i++)
        {
            if (!_records[i].IsReversible)
            {
                exact = false;

                // What the change did stays, and it may hold an element that carries one of the IDs.
                _allocators.Keep();
                break;
            }
        }

        // The undo goes through the model's own mutators; with the journal suspended they record nothing, and the batch makes the
        // whole rollback one change of the presentation.
        _stamp.SetJournal(null);
        _stamp.IsReplaying = true;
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
                _stamp.EndBatch(Presentation, changed: true, onlySignatures: _records.Skip(position).All(static record => record.Scope is SignatureEdits));
            }

            // Last, so that an ID that undoing a change handed out (a collection hook) is given back too.
            _allocators.UndoTo(allocatorPosition);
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
            _stamp.IsReplaying = false;
            if (completed)
            {
                if (exact)
                {
                    // The model is as it was, so the parts that only these changes touched are copied from the source again (spec 38 section 6.2, FR-AIX-032).
                    Presentation.SourcePackage?.Content.Tracker?.Restore(parts);
                }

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

        // The journal goes back to the one that the transaction took over (the ambient transaction of history), unless history was turned off meanwhile.
        _stamp.SetJournal(_previousJournal is DeckTransaction { IsDetached: true } ? null : _previousJournal);
        _stamp.AllocatorJournal = null;
        var events = DeckTransactionEvents.Of(Presentation);
        if (ReferenceEquals(events.Open, this))
        {
            events.Open = null;
        }

        UntrackNodes(_records, _stamp);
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

    private void ThrowIfAmbient()
    {
        if (IsAmbient)
        {
            throw new InvalidOperationException("The ambient transaction of history cannot be committed, rolled back or nested; history drains it.");
        }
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

/// <summary>
/// The transaction state the agent layer keeps for one presentation, in <see cref="PresentationVersion.AgentState"/>: the open
/// transaction and the handlers of committed change sets (history and change feeds, spec 38 section 6.5).
/// </summary>
internal sealed class DeckTransactionEvents
{
    /// <summary>Raised once per commit, after the transaction ended, with its change set. A handler must not throw.</summary>
    public event Action<ChangeSet>? Committed;

    /// <summary>
    /// Raised when a transaction is about to begin, before it takes the journal over; history takes what the ambient transaction recorded
    /// until then. A handler must not throw and must not change the presentation.
    /// </summary>
    public event Action? Beginning;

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

    internal void RaiseBeginning()
    {
        Beginning?.Invoke();
    }
}
