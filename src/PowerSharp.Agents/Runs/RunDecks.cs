// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Shows a run the deck of its workspace and nothing else. Every change that a tool makes through it has the origin of the run and is made at the version that the model
/// saw last, whatever the call says.
/// </summary>
internal sealed class RunDecks(WorkspaceCatalog workspaces, AgentRun run) : ISharedDecks
{
    private readonly DeckHandle _deck = Workspace.HandleOf(run.Context.WorkspaceId);

    /// <summary>Gets or sets the interaction in which a person has approved the change that is being made, or <see langword="null"/>.</summary>
    internal string? ApprovedBy { get; set; }

    /// <summary>Gets the deck of the workspace: an outline is built into it.</summary>
    public DeckHandle? BuildTarget => _deck;

    public IReadOnlyList<OpenDeckInfo> GetDecks()
    {
        return workspaces.FindOpenDeck(run.Context.Principal, run.Context.WorkspaceId) is { } deck ? [deck] : [];
    }

    public bool Contains(DeckHandle deck)
    {
        return deck == _deck;
    }

    public async ValueTask<SharedDeckLease> EnterAsync(DeckHandle deck, bool exclusive, CancellationToken cancellationToken)
    {
        if (!Contains(deck))
        {
            throw new DeckNotOpenException(deck);
        }

        WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive, cancellationToken).ConfigureAwait(false);
        return new SharedDeckLease(access.Workspace.Owner.Session, OriginScope.Agent(run.Context.Channel, run.Id, ApprovedBy).ToTag(), access) { RequiredVersion = run.Observed.Value, IsAlone = true };
    }

    /// <summary>Reads the deck, next to others that read it.</summary>
    internal async ValueTask<TResult> ReadAsync<TResult>(Func<Presentation, TResult> read, CancellationToken cancellationToken)
    {
        using WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        return await access.ReadAsync(read, cancellationToken).ConfigureAwait(false);
    }
}
