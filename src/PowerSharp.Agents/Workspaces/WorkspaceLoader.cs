// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>How much of a workspace a call needs.</summary>
internal enum WorkspacePart
{
    /// <summary>The lock only: the call works with the store and finds out there whether the workspace exists. It takes the lock alone.</summary>
    Lock = 0,

    /// <summary>The record, which proves that the principal has the workspace.</summary>
    Record = 1,

    /// <summary>The record and the deck in memory.</summary>
    Deck = 2,

    /// <summary>The record, the deck and the shared state. Whoever is going to change the deck gets this in any case, because a change is measured against the state before it.</summary>
    State = 3,
}

/// <summary>
/// The workspaces in memory. It finds the workspace of a principal, loads it from the store on its first use, makes room when a principal has too many decks
/// open, and lets a workspace go. A workspace is found by the principal first and by its ID second, never by the ID alone (FR-AGT-020).
/// </summary>
internal sealed class WorkspaceLoader
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, WorkspaceOwner> _owners = new(StringComparer.Ordinal);
    private readonly AgentHostOptions _options;
    private readonly IWorkspaceStore _store;
    private readonly PresentationSessionOptions _session;
    private readonly TimeProvider _clock;
    private readonly WorkspaceSaver _saver;
    private IWorkspaceObserver[] _observers = [];
    private long _lastSequence;
    private long _loads;
    private bool _closed;

    internal WorkspaceLoader(AgentHostOptions options, WorkspaceSaver saver)
    {
        _options = options;
        _store = options.WorkspaceStore;
        _session = options.Session;
        _clock = options.TimeProvider;
        _saver = saver;
    }

    /// <summary>Gets the number of principals that have something in memory.</summary>
    internal int OwnerCount
    {
        get
        {
            lock (_lock)
            {
                return _owners.Count;
            }
        }
    }

    /// <summary>Waits for a workspace and loads what the call needs of it.</summary>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), or it cannot be loaded (<c>PSA4114</c>).</exception>
    internal async ValueTask<WorkspaceAccess> AcquireAsync(
        Principal principal, string workspaceId, bool exclusive, WorkspacePart part, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        if (!EntityId.Is(workspaceId, EntityKind.Workspace))
        {
            throw HostErrors.NotFound();
        }

        bool alone = exclusive || part == WorkspacePart.Lock;
        part = exclusive && part == WorkspacePart.Deck ? WorkspacePart.State : part;
        while (true)
        {
            Workspace workspace = GetOrAdd(principal, workspaceId);
            WorkspaceLock.Holder holder = await workspace.Lock.EnterAsync(alone, cancellationToken).ConfigureAwait(false);
            bool isHandedOver = false;
            try
            {
                if (workspace.IsRetired)
                {
                    continue;
                }

                if (!Has(workspace, part))
                {
                    if (!alone)
                    {
                        // Only one call loads; the others find it loaded.
                        alone = true;
                        continue;
                    }

                    await LoadAsync(workspace, part, cancellationToken).ConfigureAwait(false);
                }

                if (!exclusive && part != WorkspacePart.Lock)
                {
                    holder.Downgrade();
                }

                isHandedOver = true;
                return new WorkspaceAccess(this, workspace, holder);
            }
            finally
            {
                if (!isHandedOver)
                {
                    Release(workspace, holder);
                }
            }
        }
    }

    /// <summary>Makes a place for a workspace that is about to be created, which the caller has alone.</summary>
    internal WorkspaceAccess Add(Principal principal, string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(principal);
        lock (_lock)
        {
            WorkspaceOwner owner = GetOwner(principal);
            var workspace = new Workspace(owner, workspaceId);
            if (!owner.Workspaces.TryAdd(workspaceId, workspace))
            {
                throw HostErrors.Store("The new ID is in use.");
            }

            return new WorkspaceAccess(this, workspace, workspace.Lock.TryEnterExclusive()!);
        }
    }

    /// <summary>Finds a workspace that is in memory, without waiting for it.</summary>
    internal Workspace? Find(Principal principal, string workspaceId)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_closed, typeof(AgentHost));
            return _owners.TryGetValue(principal.Id, out WorkspaceOwner? owner) ? owner.Workspaces.GetValueOrDefault(workspaceId) : null;
        }
    }

    /// <summary>Finds a run of a principal that is active, or that ended last in a workspace that is in memory.</summary>
    internal AgentRun? FindRun(Principal principal, string runId)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_closed, typeof(AgentHost));
            return _owners.TryGetValue(principal.Id, out WorkspaceOwner? owner)
                ? owner.Workspaces.Values.Select(workspace => workspace.Run).FirstOrDefault(run => run?.Id == runId)
                : null;
        }
    }

    internal Workspace[] GetAll()
    {
        lock (_lock)
        {
            return [.. _owners.Values.SelectMany(owner => owner.Workspaces.Values)];
        }
    }

    /// <summary>Lets nobody find a workspace any more.</summary>
    internal void Close()
    {
        lock (_lock)
        {
            _closed = true;
        }
    }

    /// <summary>Opens a deck in the session of the owner. The caller has the lock of the workspace alone.</summary>
    internal async ValueTask OpenDeckAsync(Workspace workspace, Func<PresentationSession, ValueTask<DeckHandle>> open, CancellationToken cancellationToken)
    {
        await TakePlaceAsync(workspace.Owner, cancellationToken).ConfigureAwait(false);
        bool isOpen = false;
        try
        {
            workspace.Deck = new Workspace.OpenHandle(await open(workspace.Owner.Session).ConfigureAwait(false));
            isOpen = true;
        }
        finally
        {
            if (!isOpen)
            {
                ReturnPlace(workspace.Owner);
            }
        }
    }

    /// <summary>Lets a workspace go, saved or not. The caller has its lock alone.</summary>
    internal async ValueTask DropAsync(Workspace workspace)
    {
        DropState(workspace);
        if (workspace.Deck is { } deck)
        {
            workspace.Deck = null;
            _ = await workspace.Owner.Session.CloseAsync(deck.Handle).ConfigureAwait(false);
            ReturnPlace(workspace.Owner);
        }

        Retire(workspace);
    }

    /// <summary>Saves a workspace and lets it go. The caller has its lock alone.</summary>
    /// <returns>Whether it is gone; it stays when it cannot be saved.</returns>
    internal async ValueTask<bool> TryUnloadAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        try
        {
            await _saver.SaveAsync(workspace, cancellationToken).ConfigureAwait(false);
        }
        catch (AgentHostException)
        {
            return false;
        }

        await DropAsync(workspace).ConfigureAwait(false);
        return true;
    }

    /// <summary>Notes that a workspace was in use until now.</summary>
    internal void Touch(Workspace workspace)
    {
        workspace.LastUsed = _clock.GetTimestamp();
    }

    internal void Release(Workspace workspace, WorkspaceLock.Holder holder)
    {
        Touch(workspace);
        if (holder.IsExclusive && workspace.Record is null && workspace.Deck is null)
        {
            // It was asked for and does not exist, or nothing of it is known: asking for IDs must not fill the memory.
            Retire(workspace);
        }

        holder.Dispose();
    }

    private static bool Has(Workspace workspace, WorkspacePart part)
    {
        return part switch
        {
            WorkspacePart.Lock => true,
            WorkspacePart.Record => workspace.Record is not null,
            WorkspacePart.Deck => workspace.Record is not null && workspace.Deck is not null,
            _ => workspace.Record is not null && workspace.State is not null,
        };
    }

    private async ValueTask LoadAsync(Workspace workspace, WorkspacePart part, CancellationToken cancellationToken)
    {
        Principal principal = workspace.Owner.Principal;
        workspace.Record ??= await StoreCall.RunAsync(() => _store.GetAsync(principal, workspace.Id, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw HostErrors.NotFound();
        if (workspace is { Record.Run: { } broken, Run: null })
        {
            // A run that is active is in memory with its workspace, so this one belonged to a host that is gone.
            workspace.Run = await new RunRecovery(_options).BreakOffAsync(workspace, broken).ConfigureAwait(false);
            try
            {
                await _saver.SaveRunAsync(workspace, CancellationToken.None).ConfigureAwait(false);
            }
            catch (AgentHostException)
            {
                // The next try is scheduled. Until then another host would find the run once more, which does no harm.
            }
        }

        if (part >= WorkspacePart.Deck && workspace.Deck is null)
        {
            await LoadDeckAsync(workspace, cancellationToken).ConfigureAwait(false);
        }

        if (part == WorkspacePart.State)
        {
            workspace.State ??= await LoadStateAsync(workspace, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask LoadDeckAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        if (workspace.DeckFailure is { } failure)
        {
            // The file does not change by itself, so it is not read again until the workspace has left the memory.
            throw CannotLoad(failure);
        }

        await OpenDeckAsync(workspace, session => LoadDeckAsync(workspace, session, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<WorkspaceState> LoadStateAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        Principal principal = workspace.Owner.Principal;
        IReadOnlyList<StoredFile> files = await StoreCall.RunAsync(
            () => _options.ArtifactStore.ListAsync(principal, workspace.Id, StoredFileKind.Artifact, cancellationToken), cancellationToken).ConfigureAwait(false);
        var builder = new StateBuilder(_options);
        DeckFacts facts = await workspace.Owner.Session.UseAsync(workspace.Deck!.Handle, deck => builder.Read(deck, null), cancellationToken).ConfigureAwait(false);
        AgentUiState state = WorkspaceState.Apply(
            new AgentUiState
            {
                Seq = FirstSequence(),
                Workspace = new WorkspaceSummary(workspace.Id, workspace.Record!.Title, 0, string.Empty, facts.SlideSize, false, false, true, null),
                Run = workspace.Run?.Summarize(),
                Lint = facts.Lint,
                Artifacts = Array.AsReadOnly<ArtifactSummary>(
                    [.. ArtifactCatalog.Present(files, _options).Select(ArtifactRecord.Summarize)]),
            },
            facts,
            workspace.Complete);
        return new WorkspaceState(_options, principal, builder, state);
    }

    // A workspace that comes into memory again, also after a restart, must not use a number a second time: a subscriber that comes back with an old number would get
    // events that do not follow on what it has. Counting from the time in milliseconds does that without keeping anything, because a workspace never has a thousand
    // events in each second of its life; the last number that was used helps when the clock stands still or goes back.
    private long FirstSequence()
    {
        lock (_lock)
        {
            return Math.Max(_clock.GetUtcNow().ToUnixTimeMilliseconds(), _lastSequence + 1);
        }
    }

    // The versions of a deck begin again when it is loaded again, and its identity must not: it is part of the tag in the state, and by both together a front end knows the picture
    // of a slide. The reader would make the identity from a part of the file that an edit of a slide does not touch.
    private Guid NewIdentity(Workspace workspace)
    {
        string load = string.Create(CultureInfo.InvariantCulture, $"{workspace.Id}\n{_clock.GetUtcNow().UtcTicks}\n{Interlocked.Increment(ref _loads)}");
        return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(load)).AsSpan(0, 16));
    }

    private async ValueTask<DeckHandle> LoadDeckAsync(Workspace workspace, PresentationSession session, CancellationToken cancellationToken)
    {
        try
        {
            return await StoreCall.RunAsync(
                async () =>
                {
                    Stream stream = await _store.OpenDeckAsync(workspace.Owner.Principal, workspace.Id, cancellationToken).ConfigureAwait(false) ?? throw HostErrors.NotFound();
                    await using (stream.ConfigureAwait(false))
                    {
                        return await session.OpenAsync(
                            workspace.Handle, stream, workspace.Record!.Title, OperationLogBinding.Enable(new LoadOptions { TimeProvider = _clock, IdSeed = NewIdentity(workspace) }), cancellationToken).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (AgentHostException exception) when (exception.InnerException is PowerSharpException cause)
        {
            workspace.DeckFailure = cause;
            throw CannotLoad(cause);
        }
    }

    private static AgentHostException CannotLoad(Exception cause)
    {
        return HostErrors.Store("The stored deck cannot be loaded. It is kept as it is and can be downloaded.", cause);
    }

    private Workspace GetOrAdd(Principal principal, string workspaceId)
    {
        lock (_lock)
        {
            WorkspaceOwner owner = GetOwner(principal);
            if (!owner.Workspaces.TryGetValue(workspaceId, out Workspace? workspace))
            {
                workspace = new Workspace(owner, workspaceId);
                owner.Workspaces.Add(workspaceId, workspace);
            }

            return workspace;
        }
    }

    // The caller holds the lock, and adds a workspace: an owner without one would stay for ever.
    private WorkspaceOwner GetOwner(Principal principal)
    {
        ObjectDisposedException.ThrowIf(_closed, typeof(AgentHost));
        if (!_owners.TryGetValue(principal.Id, out WorkspaceOwner? owner))
        {
            owner = new WorkspaceOwner(principal, new PresentationSession(_session));
            _ = owner.Session.Subscribe(commit => OnCommit(owner, commit));
            _owners.Add(principal.Id, owner);
        }

        return owner;
    }

    private void OnCommit(WorkspaceOwner owner, SessionCommit commit)
    {
        if (commit.Kind == SessionCommitKind.Close)
        {
            // The deck left the memory. For its owner the workspace is still there.
            return;
        }

        Workspace? workspace = Find(owner, commit.Deck);

        // The run hears of it first: what it may do next depends on who changed the deck, also when the state cannot follow.
        workspace?.Run?.OnCommit(commit);
        if (workspace is not null && ChangeFeed.IsChange(commit))
        {
            workspace.FollowForDoors(commit);
            OnChange(workspace, commit);
        }

        foreach (IWorkspaceObserver observer in Volatile.Read(ref _observers))
        {
            observer.OnCommit(owner.Principal, commit);
        }
    }

    private Workspace? Find(WorkspaceOwner owner, DeckHandle deck)
    {
        lock (_lock)
        {
            return owner.Workspaces.Values.FirstOrDefault(workspace => workspace.Deck?.Handle == deck);
        }
    }

    private void OnChange(Workspace changed, SessionCommit commit)
    {
        changed.Change();
        _saver.Schedule(changed);

        // The session tells of a change before the call that made it returns. So whoever changed the deck still has the workspace alone, and nobody hears of the change,
        // not even who made it, before it is in the state (FR-AGT-074).
        if (changed.State is { } state)
        {
            try
            {
                _ = changed.Owner.Session.Use(
                    commit.Deck,
                    deck =>
                    {
                        state.Change(deck, commit, changed.Complete);
                        return true;
                    });
            }
            catch (Exception)
            {
                // A state that missed a change is wrong from here on. Without it, the subscribers come back and get one that is made from the deck.
                DropState(changed);
            }
        }
    }

    /// <summary>Has an observer told of the changes of all workspaces from now on.</summary>
    internal void Observe(IWorkspaceObserver observer)
    {
        lock (_lock)
        {
            Volatile.Write(ref _observers, [.. _observers, observer]);
        }
    }

    /// <summary>Tells the observers that a principal has other workspaces now, or that one has another title.</summary>
    internal void TellListChanged(Principal principal)
    {
        foreach (IWorkspaceObserver observer in Volatile.Read(ref _observers))
        {
            observer.OnListChange(principal);
        }
    }

    /// <summary>Gets the facts of a deck that is in memory, without waiting for anything.</summary>
    internal OpenDeckInfo? FindOpenDeck(Principal principal, string workspaceId)
    {
        lock (_lock)
        {
            if (!_owners.TryGetValue(principal.Id, out WorkspaceOwner? owner) || !owner.Workspaces.TryGetValue(workspaceId, out Workspace? workspace) || workspace.Deck is null)
            {
                return null;
            }

            OpenDeckInfo? info = owner.Session.GetDecks().FirstOrDefault(item => item.Deck == workspace.Handle);
            return info is null ? null : info with { Name = workspace.Record?.Title ?? info.Name, IsModified = workspace.HasUnsavedChanges };
        }
    }

    private void DropState(Workspace workspace)
    {
        if (workspace.State is { } state)
        {
            workspace.State = null;
            long last = state.Close();
            lock (_lock)
            {
                _lastSequence = Math.Max(_lastSequence, last);
            }
        }
    }

    private void Retire(Workspace workspace)
    {
        WorkspaceOwner owner = workspace.Owner;
        bool isLast = false;
        lock (_lock)
        {
            workspace.Retire();
            if (owner.Workspaces.TryGetValue(workspace.Id, out Workspace? present) && ReferenceEquals(present, workspace))
            {
                _ = owner.Workspaces.Remove(workspace.Id);
                isLast = owner.Workspaces.Count == 0;
                if (isLast)
                {
                    _ = _owners.Remove(owner.Principal.Id);
                }
            }
        }

        if (isLast)
        {
            owner.Dispose();
        }
    }

    private async ValueTask TakePlaceAsync(WorkspaceOwner owner, CancellationToken cancellationToken)
    {
        while (true)
        {
            Workspace[] candidates;
            lock (_lock)
            {
                if (owner.Places < _session.MaxOpenDecks)
                {
                    owner.Places++;
                    return;
                }

                candidates = [.. owner.Workspaces.Values.Where(IsFree).OrderBy(workspace => workspace.LastUsed)];
            }

            if (!await FreeOneAsync(candidates, cancellationToken).ConfigureAwait(false))
            {
                throw HostErrors.Rejected("Too many workspaces are in use at the same time. Wait until one is not used any more.");
            }
        }
    }

    // It never waits for a lock, because the caller has one already.
    private async ValueTask<bool> FreeOneAsync(Workspace[] candidates, CancellationToken cancellationToken)
    {
        foreach (Workspace candidate in candidates)
        {
            using WorkspaceLock.Holder? holder = candidate.Lock.TryEnterExclusive();
            if (holder is not null && !candidate.IsRetired && IsFree(candidate) && await TryUnloadAsync(candidate, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFree(Workspace workspace)
    {
        return workspace.Deck is not null && !workspace.IsInUse;
    }

    private void ReturnPlace(WorkspaceOwner owner)
    {
        lock (_lock)
        {
            owner.Places--;
        }
    }
}
