// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Progress;

namespace PowerSharp.Testing.Cancellation;

/// <summary>
/// Counts the checkpoints that an operation passes and, when asked, cancels at one of them (TR-DIA-007, FR-DIA-191). The code
/// under test, or the test double around it, calls <see cref="Hit"/> wherever the real code would look at the cancellation: per
/// part, per slide, per page, per batch of nodes. In the counting mode (no source) a hit only counts. In the cancelling mode the
/// hit with the given index cancels the source and throws through a real <see cref="CancellationCheckpoint"/>, so the exception is
/// exactly the one that the library raises for a cancelled caller (<see cref="OperationCanceledException"/> carrying the token), and
/// every later hit throws as well.
/// </summary>
/// <remarks>
/// Indices count from 1: index 1 cancels at the first checkpoint, index <see cref="Count"/> of a counting run at the last. The
/// counter is thread-safe, so parallel workers can hit it; which worker gets which index is then up to the scheduler, but the total
/// stays the same. A counter belongs to one run of an operation (see <see cref="CancellationSweep"/>). It does not own the
/// cancellation source.
/// </remarks>
public sealed class CheckpointCounter
{
    private readonly CancellationTokenSource? _source;
    private readonly CancellationToken _token;
    private int _count;
    private int _triggered;

    /// <summary>Initializes a counter that only counts; its <see cref="Token"/> is never cancelled.</summary>
    public CheckpointCounter()
    {
        CancelAtIndex = 0;
    }

    /// <summary>Initializes a counter that cancels a source at one checkpoint.</summary>
    /// <param name="source">The source that is cancelled at the checkpoint; its token is <see cref="Token"/>. The counter does not dispose it.</param>
    /// <param name="cancelAtIndex">The 1-based index of the checkpoint that cancels the source, or 0 to count only.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cancelAtIndex"/> is negative.</exception>
    public CheckpointCounter(CancellationTokenSource source, int cancelAtIndex)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(cancelAtIndex);
        _source = source;
        _token = source.Token;
        CancelAtIndex = cancelAtIndex;
    }

    /// <summary>Gets the number of checkpoints that were hit so far.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Gets the 1-based index of the checkpoint that cancels, or 0 when the counter only counts.</summary>
    public int CancelAtIndex { get; }

    /// <summary>Gets a value indicating whether the checkpoint with <see cref="CancelAtIndex"/> was reached and cancelled the source.</summary>
    public bool CancellationTriggered => Volatile.Read(ref _triggered) != 0;

    /// <summary>Gets the token that is cancelled at <see cref="CancelAtIndex"/>; <see cref="CancellationToken.None"/> for a counter that only counts.</summary>
    public CancellationToken Token => _token;

    /// <summary>
    /// Counts one checkpoint. At <see cref="CancelAtIndex"/> it cancels the source, and once the source is cancelled it throws like
    /// a checkpoint of the library does.
    /// </summary>
    /// <exception cref="OperationCanceledException">The source was cancelled by this or an earlier hit; the exception carries <see cref="Token"/>.</exception>
    public void Hit()
    {
        int index = Interlocked.Increment(ref _count);
        if (_source is null)
        {
            return;
        }

        if (CancelAtIndex > 0 && index == CancelAtIndex)
        {
            Volatile.Write(ref _triggered, 1);
            _source.Cancel();
        }

        new CancellationCheckpoint(_token, 1).Check();
    }

    /// <summary>
    /// Gets a progress handler that counts every report as a checkpoint, for operations whose only observable points are their
    /// progress reports (FR-DIA-214: a handler's exception propagates, so cancelling in a report cancels the operation).
    /// </summary>
    /// <typeparam name="T">The type of the progress value.</typeparam>
    /// <returns>The handler; its <see cref="IProgress{T}.Report"/> calls <see cref="Hit"/>.</returns>
    public IProgress<T> AsProgress<T>()
    {
        return new HitProgress<T>(this);
    }

    private sealed class HitProgress<T>(CheckpointCounter counter) : IProgress<T>
    {
        public void Report(T value)
        {
            counter.Hit();
        }
    }
}
