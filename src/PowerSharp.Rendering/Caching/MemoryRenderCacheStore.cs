// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Caching;

/// <summary>
/// A store in memory with a budget of bytes; the entry that was used longest ago goes first (FR-ENH-341, FR-ENH-409). It is safe to use
/// from several threads. Hits and misses are also counted on the meter <c>PowerSharp</c>, with the cache name <c>render</c>.
/// </summary>
public sealed class MemoryRenderCacheStore : IRenderCacheStore
{
    private const string CacheName = "render";

    private readonly Lock _gate = new();
    private readonly Dictionary<RenderCacheKey, LinkedListNode<(RenderCacheKey Key, byte[] Value)>> _entries = [];

    // The entry used last is at the front.
    private readonly LinkedList<(RenderCacheKey Key, byte[] Value)> _order = [];
    private long _bytes;
    private long _hits;
    private long _misses;

    /// <summary>Creates an empty store.</summary>
    /// <param name="maxBytes">The most bytes of all values together; 256 MiB unless given. A larger value than this is not stored.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is below 1.</exception>
    public MemoryRenderCacheStore(long maxBytes = EnhancementLimits.DefaultMaxRenderCacheBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1L);
        MaxBytes = maxBytes;
    }

    /// <summary>Gets the most bytes of all values together.</summary>
    public long MaxBytes { get; }

    /// <summary>Gets the bytes of the values that are stored.</summary>
    public long SizeInBytes
    {
        get
        {
            lock (_gate)
            {
                return _bytes;
            }
        }
    }

    /// <summary>Gets the number of values that are stored.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Gets how many lookups found a value.</summary>
    public long Hits => Interlocked.Read(ref _hits);

    /// <summary>Gets how many lookups found none.</summary>
    public long Misses => Interlocked.Read(ref _misses);

    /// <inheritdoc/>
    public ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[]? found = null;
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out LinkedListNode<(RenderCacheKey Key, byte[] Value)>? node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                found = node.Value.Value;
            }
        }

        if (found is null)
        {
            _ = Interlocked.Increment(ref _misses);
            PowerSharpTelemetry.AddCacheMisses(CacheName);
            return ValueTask.FromResult<ReadOnlyMemory<byte>?>(null);
        }

        _ = Interlocked.Increment(ref _hits);
        PowerSharpTelemetry.AddCacheHits(CacheName);
        return ValueTask.FromResult<ReadOnlyMemory<byte>?>(found);
    }

    /// <inheritdoc/>
    public ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (value.IsEmpty || value.Length > MaxBytes)
        {
            return ValueTask.CompletedTask;
        }

        // A copy, so that the budget counts exactly what the store keeps alive.
        byte[] copy = value.ToArray();
        lock (_gate)
        {
            if (_entries.Remove(key, out LinkedListNode<(RenderCacheKey Key, byte[] Value)>? old))
            {
                _order.Remove(old);
                _bytes -= old.Value.Value.Length;
            }

            while (_bytes + copy.Length > MaxBytes && _order.Last is { } last)
            {
                _order.RemoveLast();
                _ = _entries.Remove(last.Value.Key);
                _bytes -= last.Value.Value.Length;
            }

            _entries.Add(key, _order.AddFirst((key, copy)));
            _bytes += copy.Length;
        }

        return ValueTask.CompletedTask;
    }
}
