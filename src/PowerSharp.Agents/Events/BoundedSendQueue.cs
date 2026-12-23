// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// The events that wait for one subscriber (FR-AGT-510). Who adds an event never waits. When more events or bytes wait than allowed, the queue ends and lets go of
/// everything: the subscriber has read without a gap up to some event and can come back from there.
/// </summary>
/// <typeparam name="T">The type of the events.</typeparam>
/// <param name="maxItems">The most events that wait.</param>
/// <param name="maxBytes">The most bytes that wait.</param>
/// <param name="sizeOf">Tells how many bytes an event takes.</param>
internal sealed class BoundedSendQueue<T>(int maxItems, long maxBytes, Func<T, long> sizeOf)
    where T : class
{
    private readonly Lock _lock = new();
    private readonly Queue<T> _replay = new();
    private readonly Queue<T> _items = new();
    private TaskCompletionSource? _reader;
    private long _bytes;
    private bool _isEnded;

    /// <summary>Gets the number of events that wait.</summary>
    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _replay.Count + _items.Count;
            }
        }
    }

    /// <summary>
    /// Adds what the subscriber missed, before anything else is added. It does not count: it is bounded already by what the host keeps, and a subscriber that has just come
    /// back is not slow.
    /// </summary>
    internal void Replay(IEnumerable<T> items)
    {
        lock (_lock)
        {
            foreach (T item in items)
            {
                _replay.Enqueue(item);
            }

            Wake();
        }
    }

    /// <summary>Adds an event.</summary>
    /// <returns>Whether the queue goes on. It does not when it has ended, also just now because the subscriber is too slow.</returns>
    internal bool TryAdd(T item)
    {
        long size = sizeOf(item);
        lock (_lock)
        {
            if (_isEnded)
            {
                return false;
            }

            if (_items.Count >= maxItems || _bytes + size > maxBytes)
            {
                _isEnded = true;
                _replay.Clear();
                _items.Clear();
                _bytes = 0;
            }
            else
            {
                _items.Enqueue(item);
                _bytes += size;
            }

            Wake();
            return !_isEnded;
        }
    }

    /// <summary>Lets nothing more in. The subscriber still gets what waits.</summary>
    internal void End()
    {
        lock (_lock)
        {
            _isEnded = true;
            Wake();
        }
    }

    /// <summary>Waits for the next event. There is one reader.</summary>
    /// <returns>The event, or <see langword="null"/> at the end.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal async ValueTask<T?> TakeAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task added;
            lock (_lock)
            {
                if (_replay.TryDequeue(out T? item))
                {
                    return item;
                }

                if (_items.TryDequeue(out item))
                {
                    _bytes -= sizeOf(item);
                    return item;
                }

                if (_isEnded)
                {
                    return null;
                }

                // The reader goes on elsewhere, and not on the thread that adds an event under the lock of a workspace.
                _reader = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                added = _reader.Task;
            }

            await added.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // The caller has the lock.
    private void Wake()
    {
        _reader?.TrySetResult();
        _reader = null;
    }
}
