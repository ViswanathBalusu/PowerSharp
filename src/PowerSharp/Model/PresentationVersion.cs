// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp;

/// <summary>The kind of a model mutation reported to <see cref="PresentationVersion"/> (spec 01 section 6.3, FR-ARC-031).</summary>
internal enum ChangeKind
{
    /// <summary>A value owned by a node changed: a property, an attribute or a preserved payload of the node.</summary>
    Property,

    /// <summary>A node was added to a collection or to an empty single-child slot.</summary>
    Insert,

    /// <summary>A node was removed from a collection or from a single-child slot.</summary>
    Remove,

    /// <summary>A node changed its position inside its collection.</summary>
    Move,

    /// <summary>The node held in a single-child slot, or at one position of a collection, was replaced by another node.</summary>
    Replace,

    /// <summary>Every node of a collection was removed in one step.</summary>
    Clear,
}

/// <summary>
/// One mutation of a presentation, as delivered to the observers of <see cref="PresentationVersion"/>. Observers use it
/// for history, diffing and change feeds (spec 38 sections 6.4 and 6.5).
/// </summary>
internal sealed class PresentationChange
{
    internal PresentationChange(
        long version,
        ChangeKind kind,
        object scope,
        ModelNode? node,
        int index,
        int previousIndex,
        ModelNode? previous,
        IReadOnlyList<ModelNode>? removed)
    {
        Version = version;
        Kind = kind;
        Scope = scope;
        Node = node;
        Index = index;
        PreviousIndex = previousIndex;
        Previous = previous;
        Removed = removed;
    }

    /// <summary>Gets the presentation version after this change.</summary>
    public long Version { get; }

    /// <summary>Gets the kind of the change.</summary>
    public ChangeKind Kind { get; }

    /// <summary>
    /// Gets the node or presentation whose state or children changed: the owner of the collection or slot for structural
    /// changes, the node itself for <see cref="ChangeKind.Property"/>.
    /// </summary>
    public object Scope { get; }

    /// <summary>
    /// Gets the node that was changed, inserted, removed, moved or put into a slot; <see langword="null"/> for
    /// <see cref="ChangeKind.Clear"/>. A removed node is detached by the time observers run.
    /// </summary>
    public ModelNode? Node { get; }

    /// <summary>Gets the position in the collection after the change (insert, remove, move), or -1 when not applicable.</summary>
    public int Index { get; }

    /// <summary>Gets the position before a <see cref="ChangeKind.Move"/>, or -1 when not applicable.</summary>
    public int PreviousIndex { get; }

    /// <summary>Gets the node that a <see cref="ChangeKind.Replace"/> took out of the slot, or <see langword="null"/>.</summary>
    public ModelNode? Previous { get; }

    /// <summary>Gets the nodes a <see cref="ChangeKind.Clear"/> removed, in their former order, or <see langword="null"/>.</summary>
    public IReadOnlyList<ModelNode>? Removed { get; }
}

/// <summary>Observes the mutations of a presentation one by one; see <see cref="PresentationVersion.Mutated"/>.</summary>
/// <param name="kind">The kind of the change.</param>
/// <param name="scope">The node or presentation whose state or children changed.</param>
/// <param name="node">The node that changed, was inserted, removed or moved; <see langword="null"/> for a clear.</param>
/// <param name="previous">The node a replace took out of a slot.</param>
/// <param name="removed">The nodes a clear removed.</param>
internal delegate void MutationObserver(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed);

/// <summary>
/// The version stamp and change feed of one presentation (FR-ARC-031). Every mutation of the model calls
/// <see cref="Record"/> exactly once, which increments the version and tells the observers what changed. The version
/// grows and a number never names two different states: an exact rollback of an agent batch may set it back to the
/// version of the state it restored (<see cref="RestoreAfterExactRollback"/>), and the next mutation then continues above
/// every version handed out so far. Effective-value caches compare it to decide when to recompute (spec 01 section 6.3),
/// and agent guards (<c>ifMatchVersion</c>) compare it to detect a stale read (spec 38 section 6.4).
/// </summary>
/// <remarks>
/// Mutation is single-threaded (spec 01 section 8), so observers run synchronously on the mutating thread, after the
/// change is applied and the version is incremented. An observer must not throw and must not mutate the model. Reading
/// <see cref="Current"/> is safe from any thread.
/// </remarks>
internal sealed class PresentationVersion
{
    private long _current;

    // The largest version handed out before the version was set back by RestoreAfterExactRollback; the next mutation continues above it,
    // so that a version number never names two different states.
    private long _highest;

    // The number of open change batches and whether a mutation was swallowed by them (see ChangeBatch). Only the writer reads or writes them.
    private int _batchDepth;
    private bool _batchChanged;

    // The version of the first change since the load that touched more than the signatures, or 0, and whether the open batches have made such a change.
    private long _contentChange;
    private bool _batchContentChanged;

    private object _cacheOwner = new();

    // The detector of concurrent mutation (FR-ARC-071); null when it is off, which is the Release default.
    private MutationGuard? _guard = MutationGuard.CreateDefault();

    // The journal of the open transaction (FR-AIX-140), and whether the mutation about to be recorded has described itself to it.
    private IChangeJournal? _journal;
    private bool _journaled;

    /// <summary>Gets the detector of concurrent mutation of this presentation, or <see langword="null"/> when detection is off.</summary>
    internal MutationGuard? Guard => _guard;

    /// <summary>
    /// Turns the detector of concurrent mutation on or off for this presentation, overriding the build default
    /// (<see cref="MutationGuard.EnabledByDefault"/>). Call it before the presentation is shared between threads and while no
    /// mutation is running.
    /// </summary>
    /// <param name="enabled"><see langword="true"/> to detect concurrent mutation.</param>
    internal void UseConcurrentMutationDetection(bool enabled)
    {
        _guard = enabled ? new MutationGuard() : null;
    }

    /// <summary>Raised after every mutation with a description of it. Subscribing and unsubscribing is not thread-safe.</summary>
    internal event Action<PresentationChange>? Changed;

    /// <summary>
    /// Raised for every mutation with its own scope, also inside a change batch, for which <see cref="Changed"/> reports one change that names only the scope of the batch; that one change is not
    /// reported here. Whoever keeps state for each part of the presentation needs this event. The rules of <see cref="Changed"/> apply; inside a batch the version has not grown yet.
    /// </summary>
    internal event MutationObserver? Mutated;

    /// <summary>
    /// Gets the current version: it grows with every mutation, and only <see cref="RestoreAfterExactRollback"/> sets it back, to the
    /// version of a state that an exact rollback restored.
    /// </summary>
    internal long Current => Volatile.Read(ref _current);

    /// <summary>
    /// Gets or sets the object that the entries of <see cref="EffectiveCache"/> name as what they were computed for, together with the version. <see cref="EffectiveCache.Forget"/> replaces it,
    /// which makes every entry of the presentation stale.
    /// </summary>
    internal object CacheOwner { get => Volatile.Read(ref _cacheOwner); set => Volatile.Write(ref _cacheOwner, value); }

    /// <summary>Gets a value indicating whether anything observes changes, so callers can skip building snapshots for them.</summary>
    internal bool HasObservers => Changed is not null || Mutated is not null;

    /// <summary>
    /// Gets a value indicating whether a change batch is open: the model may then change without <see cref="Current"/> changing, so a result that is
    /// keyed by the version must not be cached until the batch ends.
    /// </summary>
    internal bool InBatch => _batchDepth > 0;

    /// <summary>
    /// Gets the journal of the transaction open on the presentation, or <see langword="null"/> when none is open or it is
    /// suspended while it rolls back (spec 38 section 6.2, FR-AIX-140). Set it with <see cref="SetJournal"/>.
    /// </summary>
    internal IChangeJournal? Journal => _journal;

    /// <summary>
    /// Gets or sets the journal of the ID allocators of the open transaction, or <see langword="null"/> when none is open. The journal of
    /// history never sets it, and it stays attached while a transaction rolls back, unlike <see cref="Journal"/>.
    /// </summary>
    internal IAllocatorJournal? AllocatorJournal { get; set; }

    /// <summary>
    /// Gets or sets the state the agent layer keeps for this presentation (its transaction events); the model does not read it.
    /// </summary>
    internal object? AgentState { get; set; }

    /// <summary>Gets or sets what the connectors have to follow when the open change batch ends (FR-SHP-184), or <see langword="null"/>; see <see cref="Shapes.ConnectorUpdater"/>.</summary>
    internal Shapes.ConnectorUpdater? Connectors { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether recorded changes are being undone or redone: state that a node derives from the fact that something inside it changes comes back with the records then
    /// and must not be derived again.
    /// </summary>
    internal bool IsReplaying { get; set; }

    /// <summary>Attaches, suspends or detaches the journal that receives the reversible description of every mutation.</summary>
    /// <param name="journal">The journal, or <see langword="null"/>.</param>
    internal void SetJournal(IChangeJournal? journal)
    {
        _journal = journal;
        _journaled = false;
    }

    /// <summary>
    /// Notes that the mutation about to be recorded described itself to <see cref="Journal"/>, so that <see cref="Record"/> does
    /// not report it as one the journal cannot undo. Call it only when <see cref="Record"/> follows for this presentation.
    /// </summary>
    internal void MarkJournaled()
    {
        _journaled = true;
    }

    /// <summary>
    /// Returns the version stamp of the presentation that <paramref name="scope"/> belongs to.
    /// </summary>
    /// <param name="scope">A <see cref="ModelNode"/>, a <see cref="Presentation"/> or <see langword="null"/>.</param>
    /// <returns>The stamp, or <see langword="null"/> when the node is not (yet) part of a presentation, in which case its
    /// mutations are not versioned.</returns>
    internal static PresentationVersion? Find(object? scope)
    {
        return scope switch
        {
            Presentation presentation => presentation.VersionStamp,
            ModelNode node => node.Presentation?.VersionStamp,
            _ => null,
        };
    }

    /// <summary>
    /// Records a mutation under the presentation of <paramref name="scope"/>: increments its version once and notifies
    /// its observers. A mutation of a detached subtree is not part of any presentation and does nothing.
    /// </summary>
    /// <param name="scope">The node or presentation whose state or children changed.</param>
    /// <param name="kind">The kind of the change.</param>
    /// <param name="node">The node that changed, was inserted, removed or moved; <see langword="null"/> for a clear.</param>
    /// <param name="index">The position after the change, or -1.</param>
    /// <param name="previousIndex">The position before a move, or -1.</param>
    /// <param name="previous">The node a replace took out of a slot.</param>
    /// <param name="removed">The nodes a clear removed; only needed when <see cref="HasObservers"/> is true.</param>
    internal static void Notify(
        object scope,
        ChangeKind kind,
        ModelNode? node,
        int index = -1,
        int previousIndex = -1,
        ModelNode? previous = null,
        IReadOnlyList<ModelNode>? removed = null)
    {
        Find(scope)?.Record(kind, scope, node, index, previousIndex, previous, removed);
    }

    /// <summary>Increments the version once and notifies the observers; see <see cref="Notify"/> for the parameters.</summary>
    /// <param name="kind">The kind of the change.</param>
    /// <param name="scope">The node or presentation whose state or children changed.</param>
    /// <param name="node">The node that changed.</param>
    /// <param name="index">The position after the change, or -1.</param>
    /// <param name="previousIndex">The position before a move, or -1.</param>
    /// <param name="previous">The node a replace took out of a slot.</param>
    /// <param name="removed">The nodes a clear removed.</param>
    /// <returns>The new version.</returns>
    /// <exception cref="InvalidOperationException">
    /// Another thread is inside a mutation of this presentation and the concurrent mutation detector is on (PS0101,
    /// FR-ARC-071). The version is not incremented.
    /// </exception>
    internal long Record(
        ChangeKind kind,
        object scope,
        ModelNode? node,
        int index = -1,
        int previousIndex = -1,
        ModelNode? previous = null,
        IReadOnlyList<ModelNode>? removed = null)
    {
        if (_journal is { } journal)
        {
            if (_journaled)
            {
                _journaled = false;
            }
            else
            {
                journal.OnUnjournaledChange(kind, scope, node);
            }
        }

        return RecordCore(kind, scope, node, index, previousIndex, previous, removed);
    }

    /// <summary>
    /// Sets the version back to <paramref name="version"/> after a transaction that began at that version was rolled back exactly, so
    /// that a dry run or a rejected batch leaves the version as it was (spec 38 FR-AIX-031, FR-AIX-032). The model is in the state it had
    /// at <paramref name="version"/>, so what was computed for that version stays valid. The versions that the rolled-back changes used
    /// are never handed out again: the next mutation continues above the largest version so far, so that a cache keyed by a version
    /// never mistakes another state for the one it was computed for (FR-ARC-031).
    /// </summary>
    /// <param name="version">The version when the rolled-back transaction began, at most <see cref="Current"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is negative or above <see cref="Current"/>.</exception>
    /// <exception cref="InvalidOperationException">A change batch is open.</exception>
    internal void RestoreAfterExactRollback(long version)
    {
        long current = Current;
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(version, current);
        if (_batchDepth > 0)
        {
            throw new InvalidOperationException("The version cannot be set back while a change batch is open.");
        }

        if (current > _highest)
        {
            _highest = current;
        }

        Volatile.Write(ref _current, version);
        if (_contentChange > version)
        {
            _contentChange = 0;
        }
    }

    /// <summary>Gets a value indicating whether more than the signatures changed since <see cref="ForgetContentChanges"/>, also in a batch that is still open.</summary>
    internal bool HasContentChanged => _contentChange != 0 || _batchContentChanged;

    /// <summary>Makes the content as it is now the one that <see cref="HasContentChanged"/> compares with; the last step of a load.</summary>
    internal void ForgetContentChanges()
    {
        _contentChange = 0;
        _batchContentChanged = false;
    }

    /// <summary>Goes back to version 0, for a presentation that <c>Create</c> has read from a template and that nobody has seen yet.</summary>
    internal void Reset()
    {
        _highest = 0;
        Volatile.Write(ref _current, 0);
        ForgetContentChanges();
    }

    /// <summary>
    /// Moves to a version of its own when an agent batch begins, before it read or changed anything, so that the batch finds no effective value cached
    /// for the version it began at: computing one can report diagnostics, and a dry run and the real run after it must report the same (spec 38
    /// FR-AIX-032). The observers are not told, because the model did not change. A batch that changes nothing or is rolled back exactly goes
    /// back with <see cref="RestoreAfterExactRollback"/>.
    /// </summary>
    internal void EnterBatchVersion()
    {
        Volatile.Write(ref _current, Math.Max(_current, _highest) + 1);
    }

    /// <summary>Opens a change batch: until <see cref="EndBatch(ModelNode)"/>, mutations of this presentation change the model but are not recorded one by one.</summary>
    internal void BeginBatch()
    {
        _batchDepth++;
    }

    /// <summary>
    /// Closes a change batch. When the outermost batch closes and a mutation happened inside it, records one
    /// <see cref="ChangeKind.Property"/> change of <paramref name="scope"/> (the version increases once and observers see one
    /// change of the content of <paramref name="scope"/>).
    /// </summary>
    /// <param name="scope">The node whose content the batch changed.</param>
    internal void EndBatch(ModelNode scope)
    {
        EndBatch(scope, changed: false);
    }

    /// <summary>
    /// Closes a change batch over any scope; see <see cref="EndBatch(ModelNode)"/>. A rollback uses it with the presentation as the
    /// scope and <paramref name="changed"/> set when it undid anything, also changes that are not versioned on their own.
    /// </summary>
    /// <param name="scope">The node or presentation whose content the batch changed.</param>
    /// <param name="changed"><see langword="true"/> to record the change even when no mutation inside the batch was recorded.</param>
    /// <param name="onlySignatures"><see langword="true"/> when <paramref name="changed"/> is about nothing but the signatures.</param>
    internal void EndBatch(object scope, bool changed, bool onlySignatures = false)
    {
        UpdateConnectors();
        _batchChanged |= changed;
        _batchContentChanged |= changed && !onlySignatures;
        if (--_batchDepth > 0 || !_batchChanged)
        {
            return;
        }

        _batchChanged = false;

        // The one change of a batch is made of mutations that were each journaled (or reported) already.
        _ = RecordCore(ChangeKind.Property, scope, scope as ModelNode, endsBatch: true);
    }

    /// <summary>
    /// Closes a change batch that is one structural change with its consequences, such as the removal of a shape and of what refers to it, and records it as that change; see
    /// <see cref="EndBatch(ModelNode)"/>. Observers then learn which node left, which the content change of a batch does not tell.
    /// </summary>
    /// <param name="kind">The kind of the change.</param>
    /// <param name="scope">The node whose children changed.</param>
    /// <param name="node">The node that changed, or <see langword="null"/> for a clear.</param>
    /// <param name="index">The position, or -1.</param>
    /// <param name="removed">The nodes a clear removed.</param>
    internal void EndBatch(ChangeKind kind, object scope, ModelNode? node, int index, IReadOnlyList<ModelNode>? removed)
    {
        UpdateConnectors();
        if (--_batchDepth > 0 || !_batchChanged)
        {
            return;
        }

        _batchChanged = false;
        _ = RecordCore(kind, scope, node, index, removed: removed, endsBatch: true);
    }

    // The last part of the outermost batch, so that shapes and their connectors are one change.
    private void UpdateConnectors()
    {
        if (_batchDepth != 1 || Connectors is not { } connectors)
        {
            return;
        }

        try
        {
            connectors.Update();
        }
        finally
        {
            Connectors = null;
        }
    }

    private long RecordCore(
        ChangeKind kind,
        object scope,
        ModelNode? node,
        int index = -1,
        int previousIndex = -1,
        ModelNode? previous = null,
        IReadOnlyList<ModelNode>? removed = null,
        bool endsBatch = false)
    {
        // The span of the recording, observers included, is a mutation as far as the detector is concerned. Structural
        // mutators already hold a scope that began before they changed their storage; the guard counts nested scopes of the
        // same thread.
        using var mutation = MutationScope.Begin(this);
        if (!endsBatch)
        {
            Mutated?.Invoke(kind, scope, node, previous, removed);
        }

        if (_batchDepth > 0)
        {
            // Inside a change batch the mutation is part of the one change that the batch records when it ends.
            _batchChanged = true;
            _batchContentChanged |= scope is not Security.Signatures.SignatureEdits;
            return Current;
        }

        if (_highest > _current)
        {
            // The version was set back after an exact rollback; continue above every version handed out so far.
            Volatile.Write(ref _current, _highest);
        }

        long version = Interlocked.Increment(ref _current);
        bool isContent = endsBatch ? _batchContentChanged : scope is not Security.Signatures.SignatureEdits;
        _batchContentChanged = false;
        if (isContent && _contentChange == 0)
        {
            _contentChange = version;
        }

        Changed?.Invoke(new PresentationChange(version, kind, scope, node, index, previousIndex, previous, removed));
        return version;
    }
}
