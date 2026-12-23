// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// The lock of a workspace (FR-AGT-022): one writer or any number of readers. Who comes later waits behind who waits already, so a stream of readers does not keep
/// a writer out, nor the other way round.
/// </summary>
internal sealed class WorkspaceLock
{
    private readonly Lock _lock = new();
    private readonly LinkedList<Waiter> _waiters = new();
    private int _readers;
    private bool _hasWriter;

    /// <summary>Waits for the lock. A wait that is cancelled leaves nothing behind.</summary>
    internal async ValueTask<Holder> EnterAsync(bool exclusive, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Waiter waiter;
        lock (_lock)
        {
            if (_waiters.Count == 0 && IsFree(exclusive))
            {
                return Take(exclusive);
            }

            waiter = new Waiter(this, exclusive);
            _ = _waiters.AddLast(waiter);
        }

        CancellationTokenRegistration registration = cancellationToken.UnsafeRegister(static (state, token) => ((Waiter)state!).Cancel(token), waiter);
        await using (registration.ConfigureAwait(false))
        {
            return await waiter.Task.ConfigureAwait(false);
        }
    }

    /// <summary>Takes the lock for a writer if nobody has it or waits for it.</summary>
    internal Holder? TryEnterExclusive()
    {
        lock (_lock)
        {
            return _waiters.Count == 0 && IsFree(exclusive: true) ? Take(exclusive: true) : null;
        }
    }

    private bool IsFree(bool exclusive)
    {
        return !_hasWriter && (!exclusive || _readers == 0);
    }

    private Holder Take(bool exclusive)
    {
        if (exclusive)
        {
            _hasWriter = true;
        }
        else
        {
            _readers++;
        }

        return new Holder(this, exclusive);
    }

    private void Release(bool exclusive)
    {
        if (exclusive)
        {
            _hasWriter = false;
        }
        else
        {
            _readers--;
        }
    }

    private void Admit()
    {
        while (_waiters.First is { Value: { } next } && IsFree(next.IsExclusive))
        {
            _waiters.RemoveFirst();
            next.SetResult(Take(next.IsExclusive));
        }
    }

    /// <summary>A share of the lock, or the whole of it. Disposing it a second time does nothing.</summary>
    internal sealed class Holder(WorkspaceLock owner, bool exclusive) : IDisposable
    {
        private bool _released;

        internal bool IsExclusive { get; private set; } = exclusive;

        /// <summary>Turns the lock of a writer into that of a reader, without anybody in between.</summary>
        internal void Downgrade()
        {
            lock (owner._lock)
            {
                if (IsExclusive && !_released)
                {
                    IsExclusive = false;
                    owner._hasWriter = false;
                    owner._readers++;
                    owner.Admit();
                }
            }
        }

        public void Dispose()
        {
            lock (owner._lock)
            {
                if (!_released)
                {
                    _released = true;
                    owner.Release(IsExclusive);
                    owner.Admit();
                }
            }
        }
    }

    // The continuations run elsewhere: they must not run under the lock.
    private sealed class Waiter(WorkspaceLock owner, bool exclusive) : TaskCompletionSource<Holder>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        internal bool IsExclusive { get; } = exclusive;

        internal void Cancel(CancellationToken cancellationToken)
        {
            lock (owner._lock)
            {
                // When it is not in the list any more, it has the lock.
                if (owner._waiters.Remove(this))
                {
                    _ = TrySetCanceled(cancellationToken);
                    owner.Admit();
                }
            }
        }
    }
}
