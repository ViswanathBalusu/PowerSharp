// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
    private readonly string _origin = OriginScope.Agent(run.Context.Channel, run.Id).ToTag();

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
        return new SharedDeckLease(access.Workspace.Owner.Session, _origin, access) { RequiredVersion = run.Observed.Value, IsAlone = true };
    }
}
