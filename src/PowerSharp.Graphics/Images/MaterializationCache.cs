// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics.Geometry;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// An <see cref="IImageMaterializer"/> that wraps another one with a bounded, thread-safe cache of the pixels it produced, keyed by the
/// image and the size bucket of the request (spec 03 section 4.6, FR-DLS-053).
/// </summary>
/// <remarks>
/// <para>
/// <b>Key.</b> A request is served from the entry of the same <see cref="ImageResource"/> (by structural equality: source, format,
/// description, crop and effect chain, floating-point values bit by bit) and the same <see cref="GetBucket">bucket</see> of the target size. A
/// request for 300 x 200 pixels and one for 400 x 250 pixels share the 512 x 256 entry. The wrapped materializer is asked for the bucket
/// size, not for the size of the request, so that every request of a bucket gets the same pixels. The structural equality of the
/// effect chain compares numbers with <c>==</c>, so two chains that differ only in the sign of a zero parameter share an entry; the
/// kernels of spec 14 give the same pixels for both.
/// </para>
/// <para>
/// <b>Bound.</b> The cache holds at most <see cref="CapacityBytes"/> bytes, counted as the length of the rented array behind each
/// entry, which is what the memory budget of the operation is charged for. When an entry would exceed the capacity, the entries that were
/// used longest ago are dropped first. The result of a request that is larger than the capacity by itself is not kept: the caller
/// gets it, and its buffer goes back to the pool when the caller disposes it. The cache has no default capacity because the spec does not catalog one (the
/// session image budget of spec 14 section 6.13.2 has no entry in <c>eng/limits/limits.json</c>); the owner of the session passes the number.
/// Bytes that the cache keeps stay charged against the operation whose pool the wrapped materializer rents from, so a cache that outlives an
/// operation needs a materializer that rents from a pool of its own lifetime.
/// </para>
/// <para>
/// <b>Sharing.</b> Each call returns a <see cref="MaterializedImage"/> of its own over the cached buffer, and the caller disposes it. The buffer goes
/// back to the pool when the cache has dropped the entry (eviction, <see cref="Clear"/> or <see cref="Dispose"/>) and the last image
/// that was handed out is disposed, so evicting an entry that a backend still draws from is safe.
/// </para>
/// <para>
/// <b>Concurrency.</b> All members are thread-safe. Concurrent requests for the same key run one call of the wrapped materializer and share its
/// result; requests for other keys proceed in parallel, because the cache holds no lock while it decodes. A caller that waits for another
/// thread's decode can cancel its wait with its own token. When the decode fails with an exception, the callers that waited for it get the same
/// exception and nothing is cached; when it is cancelled, the waiting callers start the decode again, one of them for all.
/// </para>
/// </remarks>
public sealed class MaterializationCache : IImageMaterializer, IDisposable
{
    private readonly IImageMaterializer _inner;
    private readonly Lock _gate = new();
    private readonly Dictionary<CacheKey, Entry> _entries = [];

    // Resident entries, most recently used first. Pending entries are in _entries only.
    private readonly LinkedList<Entry> _recency = new();
    private long _residentBytes;
    private long _hits;
    private long _misses;
    private bool _disposed;

    /// <summary>Initializes a cache around a materializer.</summary>
    /// <param name="inner">The materializer that does the work on a miss. It must be thread-safe.</param>
    /// <param name="capacityBytes">The most bytes of rented arrays that the cache keeps; greater than zero.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacityBytes"/> is zero or negative.</exception>
    public MaterializationCache(IImageMaterializer inner, long capacityBytes)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacityBytes);
        _inner = inner;
        CapacityBytes = capacityBytes;
    }

    /// <summary>Gets the most bytes of rented arrays that the cache keeps.</summary>
    public long CapacityBytes { get; }

    /// <summary>Gets the number of entries that hold pixels. A decode that is still running is not counted.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _recency.Count;
            }
        }
    }

    /// <summary>Gets the bytes of the rented arrays that the cache keeps; never more than <see cref="CapacityBytes"/>.</summary>
    public long ResidentBytes
    {
        get
        {
            lock (_gate)
            {
                return _residentBytes;
            }
        }
    }

    /// <summary>Gets the number of requests that were served without a decode of their own: from an entry or from a decode that another thread ran.</summary>
    public long HitCount => Interlocked.Read(ref _hits);

    /// <summary>Gets the number of requests that called the wrapped materializer, including those that failed or were cancelled.</summary>
    public long MissCount => Interlocked.Read(ref _misses);

    /// <summary>Computes the size bucket of a request: the target size rounded up to the next power of two in each direction, but not above the intrinsic pixel size of the image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="targetPixelSize">The size of the destination in device pixels; both components greater than zero.</param>
    /// <returns>
    /// The bucket. A direction in which <see cref="ImageResource.PixelSize"/> is zero (a vector image without a pixel size) is not capped.
    /// The bucket of a direction is at most <see cref="int.MaxValue"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetPixelSize"/> has a component that is zero or negative.</exception>
    public static Size2I GetBucket(ImageResource image, Size2I targetPixelSize)
    {
        ArgumentNullException.ThrowIfNull(image);
        RequireTarget(targetPixelSize, nameof(targetPixelSize));
        return new Size2I(
            BucketOf(targetPixelSize.Width, image.PixelSize.Width),
            BucketOf(targetPixelSize.Height, image.PixelSize.Height));
    }

    /// <summary>Returns the pixels of an image for a target size, from the cache when the bucket was materialized before.</summary>
    /// <param name="image">The image to materialize.</param>
    /// <param name="targetPixelSize">The size of the destination in device pixels; both components greater than zero.</param>
    /// <param name="cancellationToken">A token that cancels the call, including the wait for a decode that another thread runs.</param>
    /// <returns>An image over the pixels of the bucket; the caller disposes it. Its size is the bucket size or whatever the wrapped materializer returned for it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetPixelSize"/> has a component that is zero or negative.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The cache was disposed.</exception>
    /// <exception cref="InvalidOperationException">The wrapped materializer returned <see langword="null"/>.</exception>
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        Size2I bucket = GetBucket(image, targetPixelSize);
        var key = new CacheKey(image, bucket.Width, bucket.Height);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Entry entry;
            bool leader;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_entries.TryGetValue(key, out Entry? existing))
                {
                    if (existing.State == EntryState.Ready)
                    {
                        _hits++;
                        Touch(existing);
                        return existing.Image!.Share();
                    }

                    // A decode of this key is running on another thread; wait for it. The count keeps the pixels of a result that is not
                    // kept alive until every waiter has taken its copy.
                    existing.Waiters++;
                    entry = existing;
                    leader = false;
                }
                else
                {
                    entry = new Entry(key);
                    _entries.Add(key, entry);
                    _misses++;
                    leader = true;
                }
            }

            if (leader)
            {
                return Decode(entry, bucket, cancellationToken);
            }

            MaterializedImage? shared = Wait(entry, cancellationToken);
            if (shared is not null)
            {
                return shared;
            }
        }
    }

    /// <summary>Drops every entry. Images that were handed out stay valid; their buffers go back to the pool as they are disposed. A decode that is running finishes and delivers its result to its callers without keeping it.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            DropResident();
        }
    }

    /// <summary>Drops every entry and refuses further requests. Images that were handed out stay valid. The call is idempotent.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            DropResident();
        }
    }

    private static void RequireTarget(Size2I target, string paramName)
    {
        if (target.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(paramName, target, "The target size must be greater than zero in both directions.");
        }
    }

    private static int BucketOf(int target, int intrinsic)
    {
        // Next power of two on 64 bits, so that a target above 2^30 does not wrap.
        long bucket = (long)BitOperations.RoundUpToPowerOf2((ulong)target);
        if (intrinsic > 0 && bucket > intrinsic)
        {
            bucket = intrinsic;
        }

        return (int)Math.Min(bucket, int.MaxValue);
    }

    private MaterializedImage Decode(Entry entry, Size2I bucket, CancellationToken cancellationToken)
    {
        MaterializedImage result;
        try
        {
            result = _inner.Materialize(entry.Key.Image, bucket, cancellationToken)
                ?? throw new InvalidOperationException("The wrapped materializer returned null.");
        }
        catch (Exception exception)
        {
            lock (_gate)
            {
                RemovePending(entry);
                if (exception is OperationCanceledException)
                {
                    entry.State = EntryState.Abandoned;
                }
                else
                {
                    entry.State = EntryState.Failed;
                    entry.Failure = ExceptionDispatchInfo.Capture(exception);
                }
            }

            entry.Completion.TrySetResult();
            throw;
        }

        MaterializedImage copy;
        lock (_gate)
        {
            entry.Image = result;
            entry.State = EntryState.Ready;
            copy = result.Share();
            long held = result.HeldBytes;
            if (_disposed || held > CapacityBytes)
            {
                RemovePending(entry);
            }
            else
            {
                entry.Resident = true;
                entry.HeldBytes = held;
                _residentBytes += held;
                entry.Node = _recency.AddFirst(entry);
                EvictToCapacity();
            }

            ReleaseIfUnowned(entry);
        }

        entry.Completion.TrySetResult();
        return copy;
    }

    // Waits for the decode of an entry that another thread runs. Returns the copy for this caller, or null to start over.
    private MaterializedImage? Wait(Entry entry, CancellationToken cancellationToken)
    {
        try
        {
            entry.Completion.Task.Wait(cancellationToken);
        }
        catch
        {
            // The caller cancelled while waiting (or the wait failed): give up its claim on the result.
            lock (_gate)
            {
                entry.Waiters--;
                ReleaseIfUnowned(entry);
            }

            throw;
        }

        lock (_gate)
        {
            entry.Waiters--;
            try
            {
                switch (entry.State)
                {
                    case EntryState.Ready:
                        _hits++;
                        if (entry.Resident)
                        {
                            Touch(entry);
                        }

                        return entry.Image!.Share();
                    case EntryState.Failed:
                        entry.Failure!.Throw();
                        return null;
                    default:
                        return null;
                }
            }
            finally
            {
                ReleaseIfUnowned(entry);
            }
        }
    }

    private void Touch(Entry entry)
    {
        if (entry.Node is { } node && node != _recency.First)
        {
            _recency.Remove(node);
            _recency.AddFirst(node);
        }
    }

    private void EvictToCapacity()
    {
        while (_residentBytes > CapacityBytes && _recency.Last is { } last)
        {
            Evict(last.Value);
        }
    }

    private void Evict(Entry entry)
    {
        _recency.Remove(entry.Node!);
        entry.Node = null;
        entry.Resident = false;
        _residentBytes -= entry.HeldBytes;
        _ = _entries.Remove(entry.Key);
        ReleaseIfUnowned(entry);
    }

    private void DropResident()
    {
        while (_recency.Last is { } last)
        {
            Evict(last.Value);
        }
    }

    // A finished decode that is not kept: forget it, so that new requests start their own. Waiters still hold the entry object.
    private void RemovePending(Entry entry)
    {
        if (_entries.TryGetValue(entry.Key, out Entry? current) && ReferenceEquals(current, entry))
        {
            _ = _entries.Remove(entry.Key);
        }
    }

    // The cache's own copy of the pixels is disposed when it no longer keeps the entry and no waiter still has to take a copy.
    private static void ReleaseIfUnowned(Entry entry)
    {
        if (!entry.Resident && entry.Waiters == 0 && entry.Image is { } image)
        {
            entry.Image = null;
            image.Dispose();
        }
    }

    private enum EntryState
    {
        Pending,
        Ready,
        Failed,
        Abandoned,
    }

    private readonly record struct CacheKey(ImageResource Image, int BucketWidth, int BucketHeight);

    private sealed class Entry
    {
        public Entry(CacheKey key)
        {
            Key = key;
        }

        public CacheKey Key { get; }

        public EntryState State { get; set; }

        public MaterializedImage? Image { get; set; }

        public ExceptionDispatchInfo? Failure { get; set; }

        public bool Resident { get; set; }

        public long HeldBytes { get; set; }

        public int Waiters { get; set; }

        public LinkedListNode<Entry>? Node { get; set; }

        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
