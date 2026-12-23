// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// An immutable map from ranges of unsigned keys to values, as character codes map to CIDs and CIDs to widths: sorted ranges that do not overlap, found by
/// binary search.
/// </summary>
/// <typeparam name="T">The type of a value.</typeparam>
/// <remarks>A value belongs to the range as the source gave it, so <see cref="TryGet"/> also returns the distance of the key from the start of that range.</remarks>
internal sealed class RangeTable<T>
{
    private readonly ulong[] _lows;
    private readonly ulong[] _highs;
    private readonly ulong[] _origins;
    private readonly T[] _values;

    private RangeTable(ulong[] lows, ulong[] highs, ulong[] origins, T[] values)
    {
        _lows = lows;
        _highs = highs;
        _origins = origins;
        _values = values;
    }

    /// <summary>Gets the table without ranges.</summary>
    public static RangeTable<T> Empty { get; } = new([], [], [], []);

    /// <summary>Gets the number of ranges.</summary>
    public int Count => _lows.Length;

    /// <summary>Finds the range that holds a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value of the range.</param>
    /// <param name="offset">The distance of the key from the first key of the range that the source gave.</param>
    /// <returns><see langword="false"/> when no range holds the key.</returns>
    public bool TryGet(ulong key, out T value, out ulong offset)
    {
        int index = Array.BinarySearch(_lows, key);
        if (index < 0)
        {
            index = ~index - 1;
        }

        if (index < 0 || key > _highs[index])
        {
            value = default!;
            offset = 0;
            return false;
        }

        value = _values[index];
        offset = key - _origins[index];
        return true;
    }

    /// <summary>Determines whether a range starts between two keys.</summary>
    /// <param name="first">The first key.</param>
    /// <param name="last">The last key.</param>
    /// <returns>Whether one does.</returns>
    public bool HasAny(ulong first, ulong last)
    {
        int index = Array.BinarySearch(_lows, first);
        index = index < 0 ? ~index : index;
        return index < _lows.Length && _lows[index] <= last;
    }

    /// <summary>Gets a range by its position in key order.</summary>
    /// <param name="index">The position.</param>
    /// <returns>The first key, the last key, the first key of the source range, and the value.</returns>
    public (ulong Low, ulong High, ulong Origin, T Value) GetRange(int index)
    {
        return (_lows[index], _highs[index], _origins[index], _values[index]);
    }

    /// <summary>Collects ranges in the order of the source; where ranges overlap, the later one wins.</summary>
    internal sealed class Builder
    {
        private readonly List<(ulong Low, ulong High, T Value)> _ranges = [];
        private bool _isSorted = true;

        /// <summary>Gets the number of ranges that were added.</summary>
        public int Count => _ranges.Count;

        /// <summary>Adds a range.</summary>
        /// <param name="low">The first key.</param>
        /// <param name="high">The last key; a range that ends before it starts is ignored.</param>
        /// <param name="value">The value.</param>
        public void Add(ulong low, ulong high, T value)
        {
            if (high < low || high == ulong.MaxValue)
            {
                return;
            }

            _isSorted &= _ranges.Count == 0 || _ranges[^1].High < low;
            _ranges.Add((low, high, value));
        }

        /// <summary>Makes the table: at most two ranges for every range that was added, in time n log n whatever the overlaps.</summary>
        /// <returns>The table.</returns>
        public RangeTable<T> Build()
        {
            int count = _ranges.Count;
            if (count == 0)
            {
                return Empty;
            }

            var lows = new List<ulong>(count);
            var highs = new List<ulong>(count);
            var origins = new List<ulong>(count);
            var values = new List<T>(count);
            if (_isSorted)
            {
                foreach ((ulong low, ulong high, T value) in _ranges)
                {
                    lows.Add(low);
                    highs.Add(high);
                    origins.Add(low);
                    values.Add(value);
                }

                return new RangeTable<T>([.. lows], [.. highs], [.. origins], [.. values]);
            }

            int[] order = new int[count];
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) => _ranges[a].Low != _ranges[b].Low ? _ranges[a].Low.CompareTo(_ranges[b].Low) : a.CompareTo(b));

            // A sweep over the keys: the queue holds the ranges that have started, the latest of the source first.
            var open = new PriorityQueue<int, int>();
            int next = 0;
            int lastSource = -1;
            ulong position = 0;
            while (next < count || open.Count > 0)
            {
                if (open.Count == 0)
                {
                    position = Math.Max(position, _ranges[order[next]].Low);
                }

                while (next < count && _ranges[order[next]].Low <= position)
                {
                    open.Enqueue(order[next], -order[next]);
                    next++;
                }

                int top = open.Peek();
                (ulong low, ulong high, T value) = _ranges[top];
                if (high < position)
                {
                    _ = open.Dequeue();
                    continue;
                }

                ulong end = next < count ? Math.Min(high, _ranges[order[next]].Low - 1) : high;
                if (lastSource == top && highs[^1] + 1 == position)
                {
                    highs[^1] = end;
                }
                else
                {
                    lows.Add(position);
                    highs.Add(end);
                    origins.Add(low);
                    values.Add(value);
                    lastSource = top;
                }

                position = end + 1;
            }

            return new RangeTable<T>([.. lows], [.. highs], [.. origins], [.. values]);
        }
    }
}
