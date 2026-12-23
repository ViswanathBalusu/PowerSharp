// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Rendering.Scene;

/// <summary>Keeps the values that were asked for last. A value is made once, also when several threads ask for it at the same time.</summary>
/// <param name="maxEntries">The most values that are kept; with 0 every request makes its value.</param>
internal sealed class BoundedCache<TKey, TValue>(int maxEntries)
    where TKey : notnull
{
    private readonly Lock _gate = new();
    private readonly Dictionary<TKey, LinkedListNode<Entry>> _table = [];
    private readonly LinkedList<Entry> _order = new();
    private long _hits;
    private long _builds;

    /// <summary>Gets how often a value was found.</summary>
    internal long Hits => Interlocked.Read(ref _hits);

    /// <summary>Gets how often a value was made.</summary>
    internal long Builds => Interlocked.Read(ref _builds);

    /// <summary>Gets how often a value was asked for and given.</summary>
    internal long Lookups => Hits + Builds;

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

    /// <summary>Gets a value, made by <paramref name="create"/> if it is not there. When that throws, the next request tries again.</summary>
    internal TValue GetOrAdd(TKey key, Func<TValue> create)
    {
        if (maxEntries <= 0)
        {
            return Create(create);
        }

        Entry entry = GetEntry(key);
        lock (entry.Gate)
        {
            if (entry.HasValue)
            {
                Interlocked.Increment(ref _hits);
                return entry.Value!;
            }

            entry.Value = Create(create);
            entry.HasValue = true;
            return entry.Value;
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _table.Clear();
            _order.Clear();
        }
    }

    private Entry GetEntry(TKey key)
    {
        lock (_gate)
        {
            if (_table.TryGetValue(key, out LinkedListNode<Entry>? node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                return node.Value;
            }

            var entry = new Entry(key);
            _table.Add(key, _order.AddFirst(entry));
            if (_table.Count > maxEntries)
            {
                // Who still works with the entry that goes keeps it.
                _ = _table.Remove(_order.Last!.Value.Key);
                _order.RemoveLast();
            }

            return entry;
        }
    }

    private TValue Create(Func<TValue> create)
    {
        TValue value = create();
        Interlocked.Increment(ref _builds);
        return value;
    }

    private sealed class Entry(TKey key)
    {
        internal TKey Key { get; } = key;

        internal Lock Gate { get; } = new();

        internal bool HasValue { get; set; }

        internal TValue? Value { get; set; }
    }
}
