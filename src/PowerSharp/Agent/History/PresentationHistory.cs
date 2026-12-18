// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The undo and redo history of one presentation (spec 38 section 6.5, FR-AIX-040), available as <c>Presentation.History</c> when the
/// presentation was created or loaded with <c>EnableHistory</c>.
/// </summary>
/// <remarks>
/// <para>
/// This type is the holder that belongs to the presentation for its whole life: it carries the <see cref="Options"/> that were in effect when
/// history was enabled and the <see cref="ChangeSets"/> recorded since, and the undo, redo and checkpoints that later work in section 6.5 adds to
/// them. History is in memory only (D-128) and is bounded by <see cref="MaxBytes"/>.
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
/// <b>Memory (FR-AIX-152).</b> Each set reports its <see cref="ChangeSet.SizeBytes"/>; when the sets together take more than
/// <see cref="MaxBytes"/>, the oldest are discarded until they fit (<see cref="EvictedCount"/> counts them). A single set larger than
/// <see cref="MaxBytes"/> is discarded at once.
/// </para>
/// <para>
/// Like every mutation, recording is single-threaded (spec 01 section 8): read the history on the thread that mutates the presentation.
/// </para>
/// </remarks>
public sealed class PresentationHistory
{
    private readonly List<ChangeSet> _sets = [];
    private readonly DeckTransaction _ambient;
    private readonly DeckTransactionEvents _events;
    private readonly PresentationVersion _stamp;
    private long _usedBytes;
    private long _nextId = 1;
    private long _evictedCount;
    private bool _detached;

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

    /// <summary>Gets the memory that the change sets held now take, in bytes: the sum of their <see cref="ChangeSet.SizeBytes"/>. It never exceeds <see cref="MaxBytes"/>.</summary>
    public long UsedBytes => _usedBytes;

    /// <summary>Gets the number of change sets that were discarded because the history took more than <see cref="MaxBytes"/>.</summary>
    public long EvictedCount => _evictedCount;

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

    // One mutation of the presentation was recorded; outside a transaction and a scope, what the ambient transaction described is one call.
    private void OnChanged(PresentationChange change)
    {
        if (_scopeDepth > 0 || DeckTransaction.GetOpen(Presentation) is not null)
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

    // Adds a set to the history, then discards the oldest sets until the history fits MaxBytes. A set without a change is not recorded.
    private ChangeSet? Record(ChangeSet set)
    {
        if (set.ChangeCount == 0)
        {
            return null;
        }

        set.Id = _nextId++;
        _sets.Add(set);
        _usedBytes += set.SizeBytes;
        int evicted = 0;
        long used = _usedBytes;
        long maxBytes = Options.MaxBytes;
        while (used > maxBytes && evicted < _sets.Count)
        {
            used -= _sets[evicted].SizeBytes;
            evicted++;
        }

        if (evicted > 0)
        {
            _sets.RemoveRange(0, evicted);
            _usedBytes = used;
            _evictedCount += evicted;
        }

        return set;
    }
}
