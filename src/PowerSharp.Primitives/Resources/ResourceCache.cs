// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Resources;

/// <summary>The key of a cached resource: the normalized resolved URI (or the relative target as written) and the kind (FR-DIA-239).</summary>
/// <param name="Uri">The normalized absolute URI, or a marker and the target as written when the request had no resolved URI.</param>
/// <param name="Kind">The kind of the request.</param>
internal readonly record struct ResourceCacheKey(string Uri, ResourceKind Kind);

/// <summary>
/// The cache of resolved external resources of one presentation (spec 05 section 6.6 steps 4 and 6, FR-DIA-239): outcomes by resolved
/// URI and kind, with one resolver call for concurrent requests of the same key (single flight). The resolution service uses it; it is
/// released, with everything in it, when the presentation is disposed.
/// </summary>
/// <remarks>
/// <para>
/// A request that finds no entry becomes the owner of a new pending entry and must end it with <see cref="Complete"/> or
/// <see cref="Abandon"/>; every other request for the key waits on the entry's task. An abandoned entry is removed and its task is
/// cancelled, so that waiters retry and one of them becomes the next owner. An entry remembers the operation that created it, so that
/// a failed operation can release its entries (spec 05 section 6.7) with <see cref="RemoveCreatedBy"/>.
/// </para>
/// <para>
/// The outcomes refer to blobs of the presentation's blob store; the cache holds no streams and no buffers. All members are
/// thread-safe.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ResourceCache : IDisposable
{
    private readonly ConcurrentDictionary<ResourceCacheKey, Entry> _entries = new();
    private volatile bool _disposed;

    /// <summary>Gets the number of entries, pending ones included.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> was called.</summary>
    public bool IsDisposed => _disposed;

    /// <summary>Finds the entry of a key, or adds a pending one that the caller then owns.</summary>
    /// <param name="key">The key.</param>
    /// <param name="creator">The operation that would own a new entry.</param>
    /// <param name="entry">The entry found or added.</param>
    /// <returns><see langword="true"/> when the entry is new and the caller must complete or abandon it; <see langword="false"/> when it existed.</returns>
    /// <exception cref="ObjectDisposedException">The cache was disposed.</exception>
    internal bool TryBegin(ResourceCacheKey key, object creator, out Entry entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var created = new Entry(key, creator);
        entry = _entries.GetOrAdd(key, created);
        return ReferenceEquals(entry, created);
    }

    /// <summary>Gets the outcome of a completed entry, without waiting for a pending one.</summary>
    /// <param name="key">The key.</param>
    /// <param name="outcome">The outcome when there is a completed entry.</param>
    /// <returns><see langword="true"/> when a completed entry exists.</returns>
    internal bool TryGetCompleted(ResourceCacheKey key, out ResourceOutcome? outcome)
    {
        if (!_disposed && _entries.TryGetValue(key, out Entry? entry) && entry.Task.IsCompletedSuccessfully)
        {
            outcome = entry.Task.Result;
            return true;
        }

        outcome = null;
        return false;
    }

    /// <summary>Adds a completed entry under a further key (an alias), unless the key has an entry already.</summary>
    /// <param name="key">The key.</param>
    /// <param name="creator">The operation that creates the entry.</param>
    /// <param name="outcome">The outcome.</param>
    internal void TryAddCompleted(ResourceCacheKey key, object creator, ResourceOutcome outcome)
    {
        if (_disposed)
        {
            return;
        }

        var entry = new Entry(key, creator);
        if (_entries.TryAdd(key, entry))
        {
            entry.Source.TrySetResult(outcome);
        }
    }

    /// <summary>Ends an entry that the caller owns with its outcome.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="outcome">The outcome, which the waiters receive.</param>
    /// <param name="keep">
    /// <see langword="true"/> to keep the outcome for later requests; <see langword="false"/> for an outcome that a later request should
    /// not reuse (a timeout, a failure of the resolver), which only the requests that already wait receive.
    /// </param>
    internal void Complete(Entry entry, ResourceOutcome outcome, bool keep)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!keep || _disposed)
        {
            Remove(entry);
        }

        entry.Source.TrySetResult(outcome);
    }

    /// <summary>Ends an entry that the caller owns without an outcome: the entry is removed and the waiters retry.</summary>
    /// <param name="entry">The entry.</param>
    internal void Abandon(Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Remove(entry);
        entry.Source.TrySetCanceled();
    }

    /// <summary>Removes the entries that an operation created, for the cleanup of a failed or cancelled operation (spec 05 section 6.7).</summary>
    /// <param name="creator">The operation.</param>
    /// <returns>The number of entries removed.</returns>
    internal int RemoveCreatedBy(object creator)
    {
        int removed = 0;
        foreach (KeyValuePair<ResourceCacheKey, Entry> pair in _entries)
        {
            if (ReferenceEquals(pair.Value.Creator, creator) && Remove(pair.Value))
            {
                removed++;
            }
        }

        return removed;
    }

    /// <summary>Releases every entry (FR-DIA-239); later requests fail with <see cref="ObjectDisposedException"/>. Pending requests still end.</summary>
    public void Dispose()
    {
        _disposed = true;
        _entries.Clear();
    }

    private bool Remove(Entry entry)
    {
        return _entries.TryRemove(new KeyValuePair<ResourceCacheKey, Entry>(entry.Key, entry));
    }

    /// <summary>One entry: the key, the operation that created it, and the task of its outcome.</summary>
    internal sealed class Entry
    {
        public Entry(ResourceCacheKey key, object creator)
        {
            Key = key;
            Creator = creator;
        }

        /// <summary>Gets the key.</summary>
        public ResourceCacheKey Key { get; }

        /// <summary>Gets the operation that created the entry.</summary>
        public object Creator { get; }

        /// <summary>Gets the task of the outcome; it is cancelled when the owner abandons the entry.</summary>
        public Task<ResourceOutcome> Task => Source.Task;

        /// <summary>Gets the source of <see cref="Task"/>, which the cache completes.</summary>
        internal TaskCompletionSource<ResourceOutcome> Source { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
