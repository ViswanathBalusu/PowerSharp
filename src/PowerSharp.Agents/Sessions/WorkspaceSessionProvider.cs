// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Shows the workspaces of each principal as the open decks of a session (FR-AGT-023). The decks stay with the host: each call takes the lock of the workspace, loads
/// the deck when it is not in memory, and leaves its changes with the origin of the channel.
/// </summary>
internal sealed class WorkspaceSessionProvider(WorkspaceCatalog workspaces, PresentationSessionOptions options, ChangeChannel channel)
    : IPresentationSessionProvider, IWorkspaceObserver
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Decks> _decks = new(StringComparer.Ordinal);
    private readonly string _origin = OriginScope.Agent(channel).ToTag();

    public async ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
    {
        // Listing comes first: it fails for a host that has ended, and nothing is kept for a principal that is not valid.
        var who = new Principal(principal);
        IReadOnlyList<WorkspaceInfo> infos = await workspaces.ListAsync(who, cancellationToken).ConfigureAwait(false);
        Decks? decks;
        lock (_lock)
        {
            if (!_decks.TryGetValue(who.Id, out decks))
            {
                decks = new Decks(workspaces, who, _origin, options);
                _decks.Add(who.Id, decks);
            }
        }

        decks.List = infos;
        return decks.Session;
    }

    public void OnCommit(Principal principal, SessionCommit commit)
    {
        Find(principal)?.Session.Forward(commit);
    }

    public void OnListChange(Principal principal)
    {
        Find(principal)?.Session.TellListChanged();
    }

    private Decks? Find(Principal principal)
    {
        lock (_lock)
        {
            return _decks.GetValueOrDefault(principal.Id);
        }
    }

    /// <summary>The decks of one principal.</summary>
    private sealed class Decks : ISharedDecks
    {
        private readonly WorkspaceCatalog _workspaces;
        private readonly Principal _principal;
        private readonly string _origin;

        internal Decks(WorkspaceCatalog workspaces, Principal principal, string origin, PresentationSessionOptions options)
        {
            _workspaces = workspaces;
            _principal = principal;
            _origin = origin;
            Session = new PresentationSession(options, this);
        }

        internal PresentationSession Session { get; }

        /// <summary>Gets or sets the workspaces as they were when the session was asked for last.</summary>
        internal IReadOnlyList<WorkspaceInfo> List
        {
            get => Volatile.Read(ref field);
            set => Volatile.Write(ref field, value);
        }
        = [];

        public IReadOnlyList<OpenDeckInfo> GetDecks()
        {
            return [.. List.Select(info => _workspaces.FindOpenDeck(_principal, info.Id)
                ?? new OpenDeckInfo(Workspace.HandleOf(info.Id), info.Title, info.DeckVersion, info.SlideCount, false))];
        }

        public bool Contains(DeckHandle deck)
        {
            return Find(deck) is not null;
        }

        public async ValueTask<SharedDeckLease> EnterAsync(DeckHandle deck, bool exclusive, CancellationToken cancellationToken)
        {
            if (Find(deck) is not { } info)
            {
                throw new DeckNotOpenException(deck);
            }

            try
            {
                WorkspaceAccess access = await _workspaces.AcquireAsync(_principal, info.Id, exclusive, cancellationToken).ConfigureAwait(false);
                return new SharedDeckLease(access.Workspace.Owner.Session, _origin, access);
            }
            catch (AgentHostException exception) when (exception.Code.ToString() == AgentHostCodes.WorkspaceNotFound)
            {
                // It was deleted in the meantime.
                throw new DeckNotOpenException(deck);
            }
        }

        private WorkspaceInfo? Find(DeckHandle deck)
        {
            return List.FirstOrDefault(info => Workspace.HandleOf(info.Id) == deck);
        }
    }
}
