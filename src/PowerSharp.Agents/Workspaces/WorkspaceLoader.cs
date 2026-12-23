// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
}

/// <summary>
/// The workspaces in memory. It finds the workspace of a principal, loads it from the store on its first use, makes room when a principal has too many decks
/// open, and lets a workspace go. A workspace is found by the principal first and by its ID second, never by the ID alone (FR-AGT-020).
/// </summary>
internal sealed class WorkspaceLoader
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, WorkspaceOwner> _owners = new(StringComparer.Ordinal);
    private readonly IWorkspaceStore _store;
    private readonly PresentationSessionOptions _session;
    private readonly TimeProvider _clock;
    private readonly WorkspaceSaver _saver;
    private bool _closed;

    internal WorkspaceLoader(IWorkspaceStore store, PresentationSessionOptions session, TimeProvider clock, WorkspaceSaver saver)
    {
        _store = store;
        _session = session;
        _clock = clock;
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

    internal void Release(Workspace workspace, WorkspaceLock.Holder holder)
    {
        workspace.LastUsed = _clock.GetTimestamp();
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
            _ => workspace.Record is not null && workspace.Deck is not null,
        };
    }

    private async ValueTask LoadAsync(Workspace workspace, WorkspacePart part, CancellationToken cancellationToken)
    {
        Principal principal = workspace.Owner.Principal;
        workspace.Record ??= await StoreCall.RunAsync(() => _store.GetAsync(principal, workspace.Id, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw HostErrors.NotFound();
        if (part != WorkspacePart.Deck || workspace.Deck is not null)
        {
            return;
        }

        if (workspace.DeckFailure is { } failure)
        {
            // The file does not change by itself, so it is not read again until the workspace has left the memory.
            throw CannotLoad(failure);
        }

        await OpenDeckAsync(workspace, session => LoadDeckAsync(workspace, session, cancellationToken), cancellationToken).ConfigureAwait(false);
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
                        return await session.OpenAsync(stream, workspace.Record!.Title, cancellationToken: cancellationToken).ConfigureAwait(false);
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
        if (commit.Kind is SessionCommitKind.Save or SessionCommitKind.Close)
        {
            return;
        }

        Workspace? changed = null;
        lock (_lock)
        {
            foreach (Workspace workspace in owner.Workspaces.Values)
            {
                if (workspace.Deck?.Handle == commit.Deck)
                {
                    changed = workspace;
                    break;
                }
            }
        }

        if (changed is not null)
        {
            changed.Change();
            _saver.Schedule(changed);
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

                candidates = [.. owner.Workspaces.Values.Where(workspace => workspace.Deck is not null).OrderBy(workspace => workspace.LastUsed)];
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
            if (holder is not null && !candidate.IsRetired && candidate.Deck is not null && await TryUnloadAsync(candidate, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    private void ReturnPlace(WorkspaceOwner owner)
    {
        lock (_lock)
        {
            owner.Places--;
        }
    }
}
