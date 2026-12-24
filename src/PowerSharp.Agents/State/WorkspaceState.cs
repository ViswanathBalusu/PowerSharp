// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The shared state of a workspace whose deck is in memory, with its change feed, its last events and its subscribers. Every update goes through here: it makes the
/// next state, and after it the event for everybody, in one order (FR-AGT-052, FR-AGT-072).
/// </summary>
internal sealed class WorkspaceState
{
    private readonly Lock _lock = new();
    private readonly AgentHostOptions _options;
    private readonly StateBuilder _builder;
    private readonly ChangeFeed _changes;
    private readonly WorkspaceEventLog _log;
    private readonly List<Subscription> _subscriptions = [];
    private readonly List<IStateObserver> _observers = [];
    private AgentUiState _current;
    private byte[] _json;
    private bool _isClosed;

    /// <summary>Makes the first state.</summary>
    /// <param name="options">The settings of the host.</param>
    /// <param name="owner">The owner of the workspace.</param>
    /// <param name="builder">The builder, which has read the deck.</param>
    /// <param name="state">The state. Its number is above all that the workspace had before.</param>
    internal WorkspaceState(AgentHostOptions options, Principal owner, StateBuilder builder, AgentUiState state)
    {
        _options = options;
        Clock = new StoppedClock(options.TimeProvider);
        _builder = builder;
        _changes = new ChangeFeed(owner, options.TimeProvider, state.Seq);
        _log = new WorkspaceEventLog(state.Seq, options.Limits.MaxRetainedWorkspaceEvents, options.Limits.MaxRetainedWorkspaceBytes);
        _current = state;
        _json = AgentUiStateJson.ToUtf8Json(state);
    }

    /// <summary>Gets the clock of the images of the deck. It stands still for as long as the deck is in memory (FR-AGT-160).</summary>
    internal TimeProvider Clock { get; }

    /// <summary>Gets the state.</summary>
    internal AgentUiState Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    internal bool HasSubscribers
    {
        get
        {
            lock (_lock)
            {
                return _subscriptions.Count > 0;
            }
        }
    }

    /// <summary>Gets the number of events that are kept, and about how many bytes they take.</summary>
    internal (int Events, long Bytes) Retained
    {
        get
        {
            lock (_lock)
            {
                return (_log.Count, _log.Bytes);
            }
        }
    }

    /// <summary>Brings a change of the deck into the state and to the subscribers. The changes of a workspace come one after another.</summary>
    /// <param name="deck">The deck, whose lock the caller has.</param>
    /// <param name="commit">The change.</param>
    /// <param name="complete">Adds what the host knows about the workspace apart from its deck.</param>
    internal void Change(OpenDeck deck, SessionCommit commit, Func<WorkspaceSummary, WorkspaceSummary> complete)
    {
        // Reading and checking the deck takes the longest, and is done before the lock: nobody waits for it but who made the change.
        DeckFacts facts = _builder.Read(deck, commit);
        DeckChange change = _changes.Next(commit, facts.Affected);
        Update(state => Apply(state, facts, complete), change);
    }

    /// <summary>Changes the state. When the new one says the same, nothing happens.</summary>
    internal void Update(Func<AgentUiState, AgentUiState> update)
    {
        Update(update, null);
    }

    /// <summary>
    /// Begins to deliver events: those after <paramref name="afterSequence"/> when all of them are still there, and otherwise the whole state first.
    /// </summary>
    internal Subscription Subscribe(long afterSequence, Action onEnd)
    {
        lock (_lock)
        {
            var subscription = new Subscription(this, _options.Limits, onEnd);
            subscription.Queue.Replay(_log.After(afterSequence) is { } missed ? missed : [new WorkspaceReset(_current, _options.TimeProvider.GetUtcNow())]);
            if (_isClosed)
            {
                subscription.Queue.End();
            }
            else
            {
                _subscriptions.Add(subscription);
            }

            return subscription;
        }
    }

    /// <summary>
    /// Has an observer told of the state as it is and of every update after it, in their order and before the call that led to an update returns.
    /// </summary>
    /// <returns>Whether the state goes on. When it does not, there is another one that is made from the deck.</returns>
    internal bool Attach(IStateObserver observer)
    {
        lock (_lock)
        {
            if (_isClosed)
            {
                return false;
            }

            _observers.Add(observer);
            observer.OnState(null, _current);
            return true;
        }
    }

    internal void Detach(IStateObserver observer)
    {
        lock (_lock)
        {
            _ = _observers.Remove(observer);
        }
    }

    /// <summary>Ends every subscription after what was sent to it already.</summary>
    /// <returns>The last number that the workspace had.</returns>
    internal long Close()
    {
        lock (_lock)
        {
            _isClosed = true;
            foreach (Subscription subscription in _subscriptions)
            {
                subscription.Queue.End();
            }

            _subscriptions.Clear();
            _observers.Clear();
            return _current.Seq;
        }
    }

    /// <summary>Puts what was read of a deck into a state.</summary>
    internal static AgentUiState Apply(AgentUiState state, DeckFacts facts, Func<WorkspaceSummary, WorkspaceSummary> complete)
    {
        return state with
        {
            Workspace = complete(state.Workspace with
            {
                Version = facts.Version,
                Etag = facts.Etag,
                SlideSize = facts.SlideSize,
                CanUndo = facts.CanUndo,
                CanRedo = facts.CanRedo,
            }),
            Slides = facts.Slides,
            Lint = facts.Lint,
        };
    }

    private void Update(Func<AgentUiState, AgentUiState> update, DeckChange? change)
    {
        lock (_lock)
        {
            if (_isClosed)
            {
                return;
            }

            AgentUiState next = update(_current);
            if (next.Run is { } run && change is not null && change.Origin.RunId == run.Id)
            {
                next = next with { Run = run with { Versions = Array.AsReadOnly<long>([.. run.Versions, change.VersionAfter]) } };
            }

            next = next with { Seq = _current.Seq, Focus = StateBuilder.FocusAfter(next, change) };
            if (change is null && AgentUiStateJson.ToUtf8Json(next).AsSpan().SequenceEqual(_json))
            {
                return;
            }

            next = next with { Seq = _current.Seq + 1 };
            byte[] json = AgentUiStateJson.ToUtf8Json(next);
            StatePatch? patch = StatePatchWriter.Write(_json, json);
            _current = next;
            _json = json;
            var item = new WorkspaceUpdate(next.Seq, _options.TimeProvider.GetUtcNow(), change, patch, patch is null ? next : null, json.Length);
            _log.Add(item);
            foreach (IStateObserver observer in _observers)
            {
                observer.OnState(item, next);
            }

            // One that is too slow has ended with this. It does not hold up the others.
            foreach (Subscription subscription in _subscriptions.Where(subscription => !subscription.Queue.TryAdd(item)).ToArray())
            {
                _ = _subscriptions.Remove(subscription);
            }
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_lock)
        {
            _ = _subscriptions.Remove(subscription);
        }
    }

    /// <summary>One subscriber. It is in the way of unloading the workspace until it is disposed or was too slow.</summary>
    internal sealed class Subscription(WorkspaceState owner, AgentHostLimits limits, Action onEnd) : IDisposable
    {
        internal BoundedSendQueue<WorkspaceEvent> Queue { get; } =
            new(limits.MaxQueuedEvents, limits.MaxQueuedBytes, static item => item is WorkspaceUpdate update ? update.Size : 0);

        public void Dispose()
        {
            owner.Remove(this);
            onEnd();
        }
    }
}

/// <summary>Follows the shared state of a workspace. It is called under the lock of the state: it must neither wait nor call the state.</summary>
internal interface IStateObserver
{
    /// <summary>Tells of the state.</summary>
    /// <param name="update">The update that led to the state, or <see langword="null"/> for the state with which the observer begins.</param>
    /// <param name="state">The state.</param>
    void OnState(WorkspaceUpdate? update, AgentUiState state);
}
