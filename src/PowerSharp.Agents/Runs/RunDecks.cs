// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Shows a run the deck of its workspace, for reading the presentations that people attached to the workspace, and nothing else. Every change that a tool makes through it has the origin of the run and is made at the version that the model
/// saw last, whatever the call says.
/// </summary>
internal sealed class RunDecks(WorkspaceCatalog workspaces, AgentRun run, AttachedDecks attached, DisclosureBinding? disclosure) : ISharedDecks
{
    private readonly DeckHandle _deck = Workspace.HandleOf(run.Context.WorkspaceId);

    /// <summary>Gets or sets the interaction in which a person has approved the change that is being made, or <see langword="null"/>.</summary>
    internal string? ApprovedBy { get; set; }

    /// <summary>Gets whether the deck that a tool has entered last is the one of the workspace, and not one that a person attached.</summary>
    internal bool IsAtWorkspace { get; private set; }

    /// <summary>Gets the deck of the workspace: an outline is built into it.</summary>
    public DeckHandle? BuildTarget => _deck;

    public IReadOnlyList<OpenDeckInfo> GetDecks()
    {
        return workspaces.FindOpenDeck(run.Context.Principal, run.Context.WorkspaceId) is { } deck ? [deck] : [];
    }

    public bool Contains(DeckHandle deck)
    {
        return deck == _deck || attached.Contains(deck);
    }

    public ValueTask<IReadOnlyDictionary<string, Presentation>> OpenSourcesAsync(IReadOnlyList<DeckOperation> operations, CancellationToken cancellationToken)
    {
        return attached.OpenSourcesAsync(operations, cancellationToken);
    }

    public async ValueTask<SharedDeckLease> EnterAsync(DeckHandle deck, bool exclusive, CancellationToken cancellationToken)
    {
        IsAtWorkspace = deck == _deck;
        if (deck != _deck)
        {
            // An attached deck is there to be read. Its versions are its own, so what the run saw of the deck of the workspace does not count for it.
            return exclusive || !attached.Contains(deck)
                ? throw new DeckNotOpenException(deck)
                : new SharedDeckLease(await attached.OpenAsync(deck, cancellationToken).ConfigureAwait(false), origin: null, NoLock.Instance) { IsAlone = true };
        }

        WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive, cancellationToken).ConfigureAwait(false);
        return new SharedDeckLease(access.Workspace.Owner.Session, OriginScope.Agent(run.Context.Channel, run.Id, ApprovedBy).ToTag(), access)
        {
            RequiredVersion = run.Observed.Value,
            IsAlone = true,
            Committing = disclosure is null ? null : disclosure.OnCommitting,
        };
    }

    /// <summary>Reads the deck, next to others that read it.</summary>
    internal async ValueTask<TResult> ReadAsync<TResult>(Func<Presentation, TResult> read, CancellationToken cancellationToken)
    {
        using WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        return await access.ReadAsync(read, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Copies the deck as it is to a file that nobody keeps, for the host itself. It does not count as a save.</summary>
    internal async ValueTask<SpoolFile> CopyAsync(CancellationToken cancellationToken)
    {
        using WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        return await access.CopyAsync(cancellationToken).ConfigureAwait(false);
    }

    // The session of the attached decks has its own locks.
    private sealed class NoLock : IDisposable
    {
        internal static NoLock Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
