// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The undo and redo history of one presentation (spec 38 section 6.5, FR-AIX-040), available as <c>Presentation.History</c> when the
/// presentation was created or loaded with <c>EnableHistory</c>.
/// </summary>
/// <remarks>
/// <para>
/// This type is the holder that belongs to the presentation for its whole life: it carries the <see cref="Options"/> that were in effect when
/// history was enabled, the <see cref="ChangeSets"/> recorded since, which <see cref="Undo"/> takes back, and the
/// <see cref="UndoneChangeSets"/>, which <see cref="Redo"/> makes again. History is in memory only (D-128) and is bounded by
/// <see cref="MaxBytes"/>.
/// </para>
/// <para>
/// <b>Undo and redo (FR-AIX-040, FR-AIX-153).</b> <see cref="Undo"/> undoes every change of the newest change set, in reverse order, as one
/// change of the presentation: <c>Presentation.Version</c> grows by one, and the undo is not recorded as a change set of its own but moves the
/// set to <see cref="UndoneChangeSets"/>. <see cref="Redo"/> makes the changes of the most recently undone set again, also as one change, and
/// moves the set back. Both restore the exact model, node identities included, so that saving gives the same bytes as before the undo or the
/// redo. Any new change set clears <see cref="UndoneChangeSets"/>. Both refuse while a transaction or a change-set scope is open, and
/// <see cref="Undo"/> refuses a set that is not <see cref="ChangeSet.IsReversible"/>.
/// </para>
/// <para>
/// <b>Detached nodes.</b> A change set holds the nodes it removed, not copies of them. A node that a call removed and that is then changed
/// while it is detached, outside a scope or transaction, changes nothing in the presentation, so history records nothing for that change; undoing
/// the removal puts the node back in its changed state. Make the removal and the later changes inside one <see cref="BeginChangeSet"/> scope or
/// one batch to have them undone together.
/// </para>
/// <para>
/// <b>What becomes a change set (FR-AIX-150).</b> A committed transaction, such as an applied batch of operations, is one change set
/// (<see cref="ChangeSetSource.Batch"/>). A mutation made outside a transaction is one change set of its own
/// (<see cref="ChangeSetSource.Call"/>): the unit is the mutation that the model counts as one change of the presentation, which is one
/// increment of <c>Presentation.Version</c>, so a call that the model makes one change (a composite call) is one set. <see cref="BeginChangeSet"/>
/// groups the calls and batches made while its scope is open into one set (<see cref="ChangeSetSource.Scope"/>). A rolled-back or dry-run
/// transaction leaves no change set. Work that ran while the history was off, loading included, is not in the history.
/// </para>
/// <para>
/// <b>Memory (FR-AIX-152).</b> Each set reports its <see cref="ChangeSet.SizeBytes"/>, undone sets included; when the sets together take more
/// than <see cref="MaxBytes"/>, the oldest are discarded until they fit (<see cref="EvictedCount"/> counts them). A single set larger than
/// <see cref="MaxBytes"/> is discarded at once. Discarding reports <c>PS3801</c> to the diagnostics of the presentation's edits, when it has
/// them.
/// </para>
/// <para>
/// <b>Checkpoints (FR-AIX-151).</b> <see cref="Checkpoint"/> names the present state, <see cref="Checkpoints"/> lists the names and
/// <see cref="UndoTo"/> undoes back to one of them. A checkpoint is dropped when undo can no longer reach its state.
/// </para>
/// <para>
/// Like every mutation, recording is single-threaded (spec 01 section 8): read the history on the thread that mutates the presentation.
/// </para>
/// </remarks>
public sealed partial class PresentationHistory
{
    /// <summary>The longest name of a checkpoint, in characters: 256.</summary>
    public const int MaxCheckpointNameLength = 256;

    private readonly List<ChangeSet> _sets = [];
    private readonly List<ChangeSet> _undone = [];
    private readonly DeckTransaction _ambient;
    private readonly DeckTransactionEvents _events;
    private readonly PresentationVersion _stamp;
    private long _usedBytes;
    private long _nextId = 1;
    private readonly CheckpointList _checkpoints = new();
    private long _evictedCount;

    // The number of the newest change set that was discarded for MaxBytes, or 0: the state after it is the oldest one that undo can reach.
    private long _floorId;
    private bool _detached;

    // True while an undo or a redo changes the presentation: the one change it makes is not a change set of its own.
    private bool _replaying;

    // The open scopes, and what the outermost one collects: the changes of the calls and batches made while it is open.
    private int _scopeDepth;
    private string? _scopeLabel;
    private List<ChangeRecord>? _scopeRecords;
    private bool _scopeReversible;
    private long _scopeVersionBefore;

    internal PresentationHistory(Presentation presentation, HistoryOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Presentation = presentation;
        Options = options;
        _stamp = presentation.VersionStamp;
        _events = DeckTransactionEvents.Of(presentation);
        ChangeSets = _sets.AsReadOnly();
        UndoneChangeSets = _undone.AsReadOnly();

        // The ambient transaction describes every mutation made outside a transaction; the observers below turn what it recorded into sets.
        _ambient = DeckTransaction.BeginAmbient(presentation);
        _stamp.Changed += OnChanged;
        _events.Beginning += OnTransactionBeginning;
        _events.Committed += OnTransactionCommitted;
    }

    /// <summary>Gets the settings the history was enabled with.</summary>
    public HistoryOptions Options { get; }

    /// <summary>Gets the most memory that the change sets of the history may hold, in bytes: <see cref="HistoryOptions.MaxBytes"/> of <see cref="Options"/>.</summary>
    public long MaxBytes => Options.MaxBytes;

    /// <summary>
    /// Gets the change sets that the history holds, the oldest first: every set recorded and not discarded since history was enabled. The list
    /// is live: it follows the history as sets are recorded and discarded.
    /// </summary>
    public IReadOnlyList<ChangeSet> ChangeSets { get; }

    /// <summary>
    /// Gets the change sets that were undone and can be made again, in the order they were undone: <see cref="Redo"/> makes the last one again.
    /// The list is live; a new change set clears it (FR-AIX-153).
    /// </summary>
    public IReadOnlyList<ChangeSet> UndoneChangeSets { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Undo"/> has a set to undo: <see cref="ChangeSets"/> is not empty, its newest set is
    /// <see cref="ChangeSet.IsReversible"/>, and the history was not replaced. <see cref="Undo"/> also refuses while a transaction or a scope is open.
    /// </summary>
    public bool CanUndo => !_detached && _sets.Count > 0 && _sets[^1].IsReversible;

    /// <summary>
    /// Gets a value indicating whether <see cref="Redo"/> has a set to make again: <see cref="UndoneChangeSets"/> is not empty and the history was
    /// not replaced. <see cref="Redo"/> also refuses while a transaction or a scope is open.
    /// </summary>
    public bool CanRedo => !_detached && _undone.Count > 0;

    /// <summary>
    /// Gets the memory that the change sets held now take, in bytes: the sum of the <see cref="ChangeSet.SizeBytes"/> of
    /// <see cref="ChangeSets"/> and <see cref="UndoneChangeSets"/>. It never exceeds <see cref="MaxBytes"/>.
    /// </summary>
    public long UsedBytes => _usedBytes;

    /// <summary>Gets the number of change sets that were discarded because the history took more than <see cref="MaxBytes"/>.</summary>
    public long EvictedCount => _evictedCount;

    /// <summary>
    /// Gets the checkpoints that <see cref="Checkpoint"/> made and undo can still reach (FR-AIX-151), in the order they were made. The list is
    /// live: a checkpoint leaves it when its state can no longer be reached, see <see cref="HistoryCheckpoint"/>.
    /// </summary>
    public IReadOnlyList<HistoryCheckpoint> Checkpoints => _checkpoints.Items;

    /// <summary>Gets a value indicating whether a <see cref="ChangeSetScope"/> is open.</summary>
    public bool IsScopeOpen => _scopeDepth > 0;

    /// <summary>Gets the presentation that the history belongs to.</summary>
    internal Presentation Presentation { get; }

    /// <summary>
    /// Begins a scope that makes everything done to the presentation until it ends one <see cref="ChangeSet"/> (FR-AIX-150). Work that is
    /// pending outside the scope is recorded first, as its own set.
    /// </summary>
    /// <param name="label">A short description of the step, kept on the change set, or <see langword="null"/>.</param>
    /// <returns>The scope. End it with <see cref="ChangeSetScope.End"/> or dispose it.</returns>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction is open on the presentation, or this history was replaced by another.</exception>
    public ChangeSetScope BeginChangeSet(string? label = null)
    {
        ObjectDisposedException.ThrowIf(Presentation.IsDisposed, Presentation);
        if (_detached)
        {
            throw new InvalidOperationException("This history was replaced when history was enabled again; use Presentation.History.");
        }

        if (DeckTransaction.GetOpen(Presentation) is not null)
        {
            throw new InvalidOperationException("A change-set scope cannot begin while a transaction is open; begin it before the transaction or after it ends.");
        }

        if (_scopeDepth == 0)
        {
            _ = RecordAmbient();
            _scopeRecords = [];
            _scopeReversible = true;
            _scopeLabel = label;
            _scopeVersionBefore = _stamp.Current;
        }

        _scopeDepth++;
        return new ChangeSetScope(this, label);
    }

    /// <summary>
    /// Undoes the newest change set (FR-AIX-040): its changes are taken back in reverse order as one change of the presentation, which increments
    /// <c>Presentation.Version</c> once (FR-AIX-153), and the set moves from <see cref="ChangeSets"/> to the end of <see cref="UndoneChangeSets"/>.
    /// The undo is not recorded as a change set of its own.
    /// </summary>
    /// <returns>The change set that was undone, or <see langword="null"/> when <see cref="ChangeSets"/> is empty; nothing changes then.</returns>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction or a <see cref="ChangeSetScope"/> is open, this history was replaced by another, or the newest change set is not
    /// <see cref="ChangeSet.IsReversible"/>; nothing changes then. Also thrown, with the cause as the inner exception, when undoing a change
    /// failed; the presentation may then hold part of the undo, and the history is cleared.
    /// </exception>
    public ChangeSet? Undo()
    {
        ThrowIfCannotReplay("undo");
        return UndoNewest();
    }

    /// <summary>
    /// Marks the present state of the presentation with a name (FR-AIX-151): the mark belongs to the newest change set, and
    /// <see cref="UndoTo"/> goes back to it. A checkpoint made under a name that is in use already moves that checkpoint to the present state.
    /// Checkpoints are not change sets and do not change the presentation or its version.
    /// </summary>
    /// <param name="name">The name, from 1 to <see cref="MaxCheckpointNameLength"/> characters, compared ordinally.</param>
    /// <returns>The checkpoint.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or longer than <see cref="MaxCheckpointNameLength"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction or a <see cref="ChangeSetScope"/> is open, or this history was replaced by another.</exception>
    public HistoryCheckpoint Checkpoint(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (name.Length > MaxCheckpointNameLength)
        {
            throw new ArgumentException(
                "A checkpoint name has at most " + MaxCheckpointNameLength.ToString(CultureInfo.InvariantCulture) + " characters.",
                nameof(name));
        }

        ThrowIfCannotReplay("set a checkpoint");
        return _checkpoints.Set(name, CurrentChangeSetId, _stamp.Current);
    }

    /// <summary>
    /// Undoes change sets, newest first, until the state of the checkpoint <paramref name="name"/> is back (FR-AIX-151). Each set is undone as
    /// <see cref="Undo"/> does it, so the version grows by one for each and every undone set can be made again with <see cref="Redo"/>, which
    /// leaves the checkpoint where it is. When the presentation is in the state of the checkpoint already, nothing changes.
    /// </summary>
    /// <param name="name">The name of the checkpoint.</param>
    /// <returns>The number of change sets that were undone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">No checkpoint has the name.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction or a <see cref="ChangeSetScope"/> is open, this history was replaced by another, the checkpoint is ahead of the present
    /// state (it was made before change sets were undone; use <see cref="Redo"/>), or one of the change sets to undo is not
    /// <see cref="ChangeSet.IsReversible"/>; nothing changes then. Also thrown, with the cause as the inner exception, when undoing a change
    /// failed; the presentation may then hold part of the undo, and the history is cleared.
    /// </exception>
    public int UndoTo(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfCannotReplay("undo");
        HistoryCheckpoint checkpoint = _checkpoints.Find(name)
            ?? throw new ArgumentException("The history has no checkpoint named '" + name + "'.", nameof(name));
        long target = checkpoint.ChangeSetId;
        if (target > CurrentChangeSetId)
        {
            throw new InvalidOperationException(
                "The checkpoint '" + name + "' marks a state that was undone since; make it again with Redo.");
        }

        int count = 0;
        for (int i = _sets.Count - 1; i >= 0 && _sets[i].Id > target; i--)
        {
            if (!_sets[i].IsReversible)
            {
                throw new InvalidOperationException(
                    "Change set " + _sets[i].Id.ToString(CultureInfo.InvariantCulture)
                    + " holds a change that did not describe itself to the journal, so the history cannot be undone back to the checkpoint '" + name + "'.");
            }

            count++;
        }

        // A checkpoint marks the state after a set that the history holds, so the sets that stay end exactly there.
        long reached = count == _sets.Count ? _floorId : _sets[_sets.Count - count - 1].Id;
        if (reached != target)
        {
            throw new InvalidOperationException("The checkpoint '" + name + "' marks a state that undo can no longer reach.");
        }

        for (int i = 0; i < count; i++)
        {
            _ = UndoNewest();
        }

        return count;
    }

    private ChangeSet? UndoNewest()
    {
        if (_sets.Count == 0)
        {
            return null;
        }

        ChangeSet set = _sets[^1];
        if (!set.IsReversible)
        {
            throw new InvalidOperationException(
                "The newest change set (" + set.Id.ToString(CultureInfo.InvariantCulture) + ") holds a change that did not describe itself to the journal, so it cannot be undone.");
        }

        Replay(set, "Undoing");
        _sets.RemoveAt(_sets.Count - 1);
        _undone.Add(set);
        return set;
    }

    // The number of the newest change set that belongs to the present state, or the last one that was discarded when none is left.
    private long CurrentChangeSetId => _sets.Count > 0 ? _sets[^1].Id : _floorId;

    /// <summary>
    /// Makes the most recently undone change set again (FR-AIX-040), as one change of the presentation that increments
    /// <c>Presentation.Version</c> once (FR-AIX-153); the set moves from the end of <see cref="UndoneChangeSets"/> back to the end of
    /// <see cref="ChangeSets"/>. The redo is not recorded as a change set of its own.
    /// </summary>
    /// <returns>The change set that was made again, or <see langword="null"/> when <see cref="UndoneChangeSets"/> is empty; nothing changes then.</returns>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction or a <see cref="ChangeSetScope"/> is open, or this history was replaced by another; nothing changes then. Also thrown, with
    /// the cause as the inner exception, when making a change again failed; the presentation may then hold part of the redo, and the history is
    /// cleared.
    /// </exception>
    public ChangeSet? Redo()
    {
        ThrowIfCannotReplay("redo");
        if (_undone.Count == 0)
        {
            return null;
        }

        ChangeSet set = _undone[^1];
        Replay(set, "Redoing");
        _undone.RemoveAt(_undone.Count - 1);
        _sets.Add(set);
        return set;
    }

    /// <summary>Ends one open scope; the last one records the set of the scopes.</summary>
    /// <returns>The set recorded, or <see langword="null"/>.</returns>
    internal ChangeSet? EndScope()
    {
        if (_scopeDepth == 0 || --_scopeDepth > 0)
        {
            return null;
        }

        List<ChangeRecord> records = _scopeRecords!;
        _scopeRecords = null;
        if (_detached)
        {
            return null;
        }

        records.AddRange(_ambient.Drain(untrack: false, out bool reversible, out _));
        DeckTransaction.UntrackNodes(records, _stamp);
        var set = new ChangeSet(
            Presentation,
            ChangeSetSource.Scope,
            _scopeLabel,
            _scopeVersionBefore,
            _stamp.Current,
            [.. records],
            _scopeReversible && reversible);
        return Record(set);
    }

    /// <summary>
    /// Stops the history: it no longer observes the presentation and drops what the ambient transaction recorded. The sets it holds stay
    /// readable. Called when history is enabled again on the same presentation, which replaces it.
    /// </summary>
    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        _stamp.Changed -= OnChanged;
        _events.Beginning -= OnTransactionBeginning;
        _events.Committed -= OnTransactionCommitted;
        _ambient.Detach();
    }

    private void ThrowIfCannotReplay(string action)
    {
        ObjectDisposedException.ThrowIf(Presentation.IsDisposed, Presentation);
        if (_detached)
        {
            throw new InvalidOperationException("This history was replaced when history was enabled again; use Presentation.History.");
        }

        if (DeckTransaction.GetOpen(Presentation) is not null)
        {
            throw new InvalidOperationException("Cannot " + action + " while a transaction is open on the presentation; commit or roll it back first.");
        }

        if (_scopeDepth > 0)
        {
            throw new InvalidOperationException("Cannot " + action + " while a change-set scope is open; end the scope first.");
        }
    }

    // Undoes the current records of the set as one change of the presentation and keeps the records of that undo, which the next replay
    // of the set reverts. A failure leaves the model and the history out of step, so the history is cleared.
    private void Replay(ChangeSet set, string action)
    {
        _replaying = true;
        try
        {
            set.Records = DeckTransaction.Revert(Presentation, set.Records);
        }
        catch (Exception exception)
        {
            Clear();
            throw new InvalidOperationException(
                action + " change set " + set.Id.ToString(CultureInfo.InvariantCulture)
                + " failed; the presentation may hold part of it, and the history was cleared.",
                exception);
        }
        finally
        {
            _replaying = false;
        }
    }

    // Drops every set, undone ones included.
    private void Clear()
    {
        _sets.Clear();
        _undone.Clear();
        _checkpoints.Clear();
        _usedBytes = 0;
    }

    // One mutation of the presentation was recorded; outside a transaction and a scope, what the ambient transaction described is one call.
    private void OnChanged(PresentationChange change)
    {
        if (_replaying || _scopeDepth > 0 || DeckTransaction.GetOpen(Presentation) is not null)
        {
            return;
        }

        _ = RecordAmbient();
    }

    // A transaction takes the journal over: what the ambient transaction recorded so far is complete, and comes first.
    private void OnTransactionBeginning()
    {
        if (_scopeDepth > 0)
        {
            _scopeRecords!.AddRange(_ambient.Drain(untrack: false, out bool reversible, out _));
            _scopeReversible &= reversible;
            return;
        }

        _ = RecordAmbient();
    }

    private void OnTransactionCommitted(ChangeSet committed)
    {
        if (_scopeDepth > 0)
        {
            _scopeRecords!.AddRange(committed.Records);
            _scopeReversible &= committed.IsReversible;
            return;
        }

        _ = Record(committed);
    }

    // Records what the ambient transaction holds as one change set of a call.
    private ChangeSet? RecordAmbient()
    {
        ChangeRecord[] records = _ambient.Drain(untrack: true, out bool reversible, out long versionBefore);
        if (records.Length == 0)
        {
            return null;
        }

        return Record(new ChangeSet(Presentation, ChangeSetSource.Call, null, versionBefore, _stamp.Current, records, reversible));
    }

    // Adds a set to the history, then discards the oldest sets until the history fits MaxBytes. A set without a change is not recorded; a set
    // with changes ends what could be redone (FR-AIX-153).
    private ChangeSet? Record(ChangeSet set)
    {
        if (set.ChangeCount == 0)
        {
            return null;
        }

        foreach (ChangeSet undone in _undone)
        {
            _usedBytes -= undone.SizeBytes;
        }

        _checkpoints.RemoveAfter(_undone);
        _undone.Clear();

        set.Id = _nextId++;
        _sets.Add(set);
        _usedBytes += set.SizeBytes;
        int evicted = HistoryBudget.CountEvictions(_sets, _usedBytes, Options.MaxBytes, out long used);
        if (evicted > 0)
        {
            long lastId = _sets[evicted - 1].Id;
            _sets.RemoveRange(0, evicted);
            _usedBytes = used;
            _evictedCount += evicted;
            _floorId = lastId;
            _checkpoints.RemoveBefore(lastId);
            HistoryBudget.Report(Presentation, evicted, lastId, Options.MaxBytes);
        }

        return set;
    }
}
