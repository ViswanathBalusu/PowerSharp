// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Ai;

/// <summary>
/// Delivers the notifications of a session, one at a time and in the order in which the changes were committed. A change is queued while its deck is
/// still locked, which fixes the order, and delivered after the lock is free, so a subscriber can use the session.
/// </summary>
internal sealed class CommitPublisher
{
    private readonly Lock _queueLock = new();
    private readonly Lock _deliveryLock = new();
    private readonly Queue<SessionCommit> _queue = [];
    private Subscription[] _subscriptions = [];
    private long _sequence;
    private bool _delivering;

    internal IDisposable Subscribe(Action<SessionCommit> observer)
    {
        var subscription = new Subscription(this, observer);
        lock (_queueLock)
        {
            _subscriptions = [.. _subscriptions, subscription];
        }

        return subscription;
    }

    /// <summary>Queues a notification. The caller holds the lock of the deck.</summary>
    internal void Enqueue(SessionCommit commit)
    {
        lock (_queueLock)
        {
            _queue.Enqueue(commit with { Sequence = ++_sequence });
        }
    }

    /// <summary>Delivers what is queued. When it returns, the notifications that the caller queued are delivered, by it or by another thread.</summary>
    internal void Deliver()
    {
        lock (_deliveryLock)
        {
            if (_delivering)
            {
                // A subscriber changed a deck: the loop that called it goes on with the new notification after everybody has the present one.
                return;
            }

            _delivering = true;
            try
            {
                while (true)
                {
                    SessionCommit? commit;
                    Subscription[] subscriptions;
                    lock (_queueLock)
                    {
                        if (!_queue.TryDequeue(out commit))
                        {
                            return;
                        }

                        subscriptions = _subscriptions;
                    }

                    foreach (Subscription subscription in subscriptions)
                    {
                        subscription.Send(commit);
                    }
                }
            }
            finally
            {
                _delivering = false;
            }
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_queueLock)
        {
            _subscriptions = Array.FindAll(_subscriptions, item => !ReferenceEquals(item, subscription));
        }
    }

    private sealed class Subscription(CommitPublisher owner, Action<SessionCommit> observer) : IDisposable
    {
        private volatile bool _disposed;

        public void Dispose()
        {
            _disposed = true;
            owner.Remove(this);
        }

        internal void Send(SessionCommit commit)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                observer(commit);
            }
            catch (Exception)
            {
                // The change is committed; what a subscriber does with the news cannot take it back or keep it from the others (FR-AIS-107).
            }
        }
    }
}
