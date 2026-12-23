// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Server;

/// <summary>
/// The changes that clients can subscribe to (FR-AIS-221). Deck changes come from the commits of the session of the caller, and from no other, so a client
/// cannot hear of a deck that its principal does not own.
/// </summary>
internal sealed class SubscriptionHandler
{
    /// <summary>The most resources of a subscription.</summary>
    internal const int MaxResources = 1000;

    private readonly Lock _lock = new();
    private Action<McpChange>[] _listObservers = [];

    internal McpSubscription Subscribe(PresentationSession session, McpSubscriptionFilter filter, Action<McpChange> notify)
    {
        if (filter.Uris.Count > MaxResources)
        {
            throw new McpFailureException(McpFailureKind.InvalidParameters, "A subscription takes at most 1000 resources.");
        }

        var uris = new Dictionary<DeckHandle, List<string>>();
        var accepted = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string uri in filter.Uris)
        {
            // Schemas never change, and other decks are nobody's business here: the acknowledgement leaves both out.
            if (!ResourceHandler.TryGetDeck(uri, out DeckHandle deck) || !session.Contains(deck) || !seen.Add(uri))
            {
                continue;
            }

            if (!uris.TryGetValue(deck, out List<string>? ofDeck))
            {
                uris.Add(deck, ofDeck = []);
            }

            ofDeck.Add(uri);
            accepted.Add(uri);
        }

        var parts = new List<IDisposable>();
        if (uris.Count > 0)
        {
            parts.Add(session.Subscribe(commit =>
            {
                foreach (string uri in uris.GetValueOrDefault(commit.Deck) ?? [])
                {
                    notify(new McpChange(McpChangeKind.ResourceUpdated, uri));
                }
            }));
        }

        if (filter.Resources)
        {
            parts.Add(session.SubscribeToDeckList(() => notify(new McpChange(McpChangeKind.Resources))));
        }

        if (filter.Tools || filter.Prompts)
        {
            parts.Add(new ListObserver(this, change =>
            {
                if ((change.Kind == McpChangeKind.Tools && filter.Tools) || (change.Kind == McpChangeKind.Prompts && filter.Prompts))
                {
                    notify(change);
                }
            }));
        }

        return new McpSubscription(filter with { Uris = accepted }, parts);
    }

    internal void NotifyListChanged(McpChangeKind kind)
    {
        foreach (Action<McpChange> observer in Volatile.Read(ref _listObservers))
        {
            observer(new McpChange(kind));
        }
    }

    private sealed class ListObserver : IDisposable
    {
        private readonly SubscriptionHandler _owner;
        private readonly Action<McpChange> _observer;

        internal ListObserver(SubscriptionHandler owner, Action<McpChange> observer)
        {
            _owner = owner;
            _observer = observer;
            lock (owner._lock)
            {
                owner._listObservers = [.. owner._listObservers, observer];
            }
        }

        public void Dispose()
        {
            lock (_owner._lock)
            {
                _owner._listObservers = Array.FindAll(_owner._listObservers, item => !ReferenceEquals(item, _observer));
            }
        }
    }
}
