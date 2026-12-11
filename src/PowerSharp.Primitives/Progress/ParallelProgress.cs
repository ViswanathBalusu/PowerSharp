// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// Aggregates the progress of parallel workers into one phase of a <see cref="ProgressReporter"/>, so that the fractions the caller
/// sees stay monotonic across threads (spec 05 section 6.5, FR-DIA-217).
/// </summary>
/// <remarks>
/// <para>
/// A parallel operation (rendering many slides on several threads) opens one phase for the whole job, wraps its
/// <see cref="ProgressScope"/> in a <see cref="ParallelProgress"/>, and gives every worker its own <see cref="Worker"/> from
/// <see cref="CreateWorker"/>. A worker counts its finished units on its own counter, which no other worker touches; the aggregate is
/// the sum of the counters. After each advance the sum is handed to the scope, which keeps the largest count it has seen, so a
/// thread that was slower to publish its sum never moves the fraction back, and the reporter's own rules apply to the aggregate:
/// a change of phase and the final report are never throttled, and everything else is reported only after a growth of 0.01 and
/// 50 ms on the operation's <see cref="TimeProvider"/> (FR-DIA-212).
/// </para>
/// <para>
/// The scope's <see cref="ProgressScope.Total"/> is the total over all workers. Without a total, each advance of a worker advances
/// the phase by one step (1% of its weight, to at most 90%), as for a single thread. Work that the workers count beyond the total is
/// clamped by the scope. A handler runs under the reporter's lock on the thread whose advance caused the report, and an exception
/// it throws propagates out of that worker's <see cref="Worker.Advance"/>.
/// </para>
/// <para>
/// The aggregator never waits for another worker: advancing a worker is a few atomic operations on the worker's counter, a read of
/// the other counters, and, only when the sum grew past what is published, one call to the scope.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ParallelProgress
{
    private readonly ProgressScope _scope;
    private readonly Lock _workersGate = new();
    private Worker[] _workers = [];
    private long _published;

    /// <summary>Initializes the aggregation of the workers of one phase.</summary>
    /// <param name="scope">The phase the workers share; the owner completes and disposes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public ParallelProgress(ProgressScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    /// <summary>Gets how many workers were created.</summary>
    public int WorkerCount => Volatile.Read(ref _workers).Length;

    /// <summary>Gets how many units all workers finished together; it never decreases.</summary>
    public long Completed => Sum();

    /// <summary>Creates the counter of one worker. Create one per worker thread (or per work item); a worker's finished units stay counted.</summary>
    /// <returns>The worker.</returns>
    public Worker CreateWorker()
    {
        var worker = new Worker(this);
        lock (_workersGate)
        {
            Worker[] current = _workers;
            var next = new Worker[current.Length + 1];
            current.CopyTo(next, 0);
            next[current.Length] = worker;
            Volatile.Write(ref _workers, next);
        }

        return worker;
    }

    /// <summary>
    /// Finishes the shared phase: its whole span counts as done, and the report goes through the throttle (see
    /// <see cref="ProgressScope.Complete"/>). Call it after every worker is done and the operation succeeded.
    /// </summary>
    /// <exception cref="Exception">Anything the handler throws.</exception>
    public void Complete()
    {
        _scope.Complete();
    }

    private static long AddSaturating(long a, long b)
    {
        return a > long.MaxValue - b ? long.MaxValue : a + b;
    }

    private long Sum()
    {
        long sum = 0;
        foreach (Worker worker in Volatile.Read(ref _workers))
        {
            sum = AddSaturating(sum, worker.Completed);
        }

        return sum;
    }

    private void Publish(long delta, string? currentItem, int? slideIndex)
    {
        if (_scope.Total is null)
        {
            _scope.Advance(delta, currentItem, slideIndex);
            return;
        }

        long sum = Sum();
        long published = Volatile.Read(ref _published);
        while (sum > published)
        {
            long seen = Interlocked.CompareExchange(ref _published, sum, published);
            if (seen == published)
            {
                _scope.SetCompleted(sum, currentItem, slideIndex);
                return;
            }

            published = seen;
        }

        // Another worker already published a sum at least this large, which includes this worker's units.
    }

    /// <summary>The counter of one worker of a <see cref="ParallelProgress"/>.</summary>
    public sealed class Worker
    {
        private readonly ParallelProgress _owner;
        private long _completed;

        internal Worker(ParallelProgress owner)
        {
            _owner = owner;
        }

        /// <summary>Gets how many units this worker finished.</summary>
        public long Completed => Volatile.Read(ref _completed);

        /// <summary>Counts units that this worker finished and publishes the aggregate through the throttle of the reporter.</summary>
        /// <param name="delta">How many units were finished since the previous call; not negative.</param>
        /// <param name="currentItem">The part name, file name or slide number in progress, or <see langword="null"/>; never document text (FR-DIA-215).</param>
        /// <param name="slideIndex">The zero-based index of the slide in progress, or <see langword="null"/>.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delta"/> is negative.</exception>
        /// <exception cref="ObjectDisposedException">The shared scope was disposed.</exception>
        /// <exception cref="InvalidOperationException">The shared scope or the reporter was completed.</exception>
        /// <exception cref="Exception">Anything the handler throws.</exception>
        public void Advance(long delta = 1, string? currentItem = null, int? slideIndex = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(delta);
            long current = Volatile.Read(ref _completed);
            while (true)
            {
                long updated = AddSaturating(current, delta);
                long seen = Interlocked.CompareExchange(ref _completed, updated, current);
                if (seen == current)
                {
                    break;
                }

                current = seen;
            }

            _owner.Publish(delta, currentItem, slideIndex);
        }
    }
}
