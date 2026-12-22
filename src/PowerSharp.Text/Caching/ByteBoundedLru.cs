// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Caching;

/// <summary>
/// A thread-safe least-recently-used cache bounded by the bytes that its caller charges to the entries, and optionally by their number
/// (spec 12 section 6.19, FR-LYT-414). Hits and misses are counted on <c>Meter("PowerSharp")</c> under the cache name.
/// </summary>
/// <typeparam name="TKey">The key.</typeparam>
/// <typeparam name="TValue">The value, immutable or thread-safe.</typeparam>
/// <remarks>
/// One lock guards the table and the order: a lookup moves its entry to the front, so reads write too. An entry that is larger than the
/// whole cache is not kept. Nothing is static: an owner makes its caches and clears them.
/// </remarks>
internal sealed class ByteBoundedLru<TKey, TValue>
    where TKey : notnull
{
    private readonly Lock _gate = new();
    private readonly Dictionary<TKey, LinkedListNode<Entry>> _table = [];
    private readonly LinkedList<Entry> _order = new();
    private readonly string _name;
    private long _bytes;
    private long _hits;
    private long _misses;

    internal ByteBoundedLru(string name, long capacityBytes, int maxEntries = int.MaxValue)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfNegative(capacityBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        _name = name;
        CapacityBytes = capacityBytes;
        MaxEntries = maxEntries;
    }

    internal long CapacityBytes { get; }

    internal int MaxEntries { get; }

    internal long SizeInBytes
    {
        get
        {
            lock (_gate)
            {
                return _bytes;
            }
        }
    }

    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _table.Count;
            }
        }
    }

    internal long Hits => Interlocked.Read(ref _hits);

    internal long Misses => Interlocked.Read(ref _misses);

    /// <summary>Finds an entry, makes it the most recently used and counts a hit or a miss.</summary>
    internal bool TryGet(TKey key, out TValue value)
    {
        if (TryPeek(key, out value))
        {
            _ = Interlocked.Increment(ref _hits);
            PowerSharpTelemetry.AddCacheHits(_name);
            return true;
        }

        _ = Interlocked.Increment(ref _misses);
        PowerSharpTelemetry.AddCacheMisses(_name);
        return false;
    }

    /// <summary>Finds an entry and makes it the most recently used, without counting.</summary>
    internal bool TryPeek(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_table.TryGetValue(key, out LinkedListNode<Entry>? node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }

        value = default!;
        return false;
    }

    /// <summary>Adds an entry and evicts the least recently used ones until the bounds hold.</summary>
    /// <returns>The value that the cache holds for the key: the one of an earlier caller when there is one, else <paramref name="value"/>.</returns>
    internal TValue Add(TKey key, TValue value, long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (_gate)
        {
            if (_table.TryGetValue(key, out LinkedListNode<Entry>? existing))
            {
                return existing.Value.Value;
            }

            if (bytes > CapacityBytes || MaxEntries == 0)
            {
                return value;
            }

            _table.Add(key, _order.AddFirst(new Entry(key, value, bytes)));
            _bytes += bytes;
            while (_bytes > CapacityBytes || _table.Count > MaxEntries)
            {
                Entry last = _order.Last!.Value;
                _order.RemoveLast();
                _ = _table.Remove(last.Key);
                _bytes -= last.Bytes;
            }
        }

        return value;
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _table.Clear();
            _order.Clear();
            _bytes = 0;
        }
    }

    private readonly record struct Entry(TKey Key, TValue Value, long Bytes);
}
