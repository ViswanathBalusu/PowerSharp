// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Finds the crossings of segments in O((n + k) log n) for n segments with k crossings, by the plane sweep of Bentley and Ottmann with the exact and cheap
/// predicates of Boissonnat and Preparata ("Robust plane sweep for intersecting segments").
/// </summary>
/// <remarks>
/// The sweep stops only where segments start or end, at whole x. Between two stops every crossing exchanges two neighbors of the order along the sweep line, and
/// as with a bubble sort the sequence of these exchanges does not matter: each one is a crossing, and when no neighbors are left that cross before the next stop,
/// the order is right there. So no two crossings have to be compared with each other, only a crossing with a whole number.
/// </remarks>
internal sealed class CrossingSweep
{
    private const int CancellationInterval = 4096;

    private readonly SweepOrder _order;
    private readonly List<Pair> _due = [];
    private readonly PriorityQueue<Pair, long> _later = new();
    private long _limit;
    private int _steps;

    /// <summary>Initializes a new instance of the <see cref="CrossingSweep"/> class.</summary>
    /// <param name="order">The order to work with.</param>
    public CrossingSweep(SweepOrder order)
    {
        _order = order;
    }

    /// <summary>Gets the number of places in the tables, for the decision to keep them.</summary>
    public int Capacity => Math.Max(_due.Capacity, _later.EnsureCapacity(0));

    /// <summary>Adds the crossings of segments to a list, each rounded to the grid.</summary>
    /// <param name="segments">The segments, in the order of their start points and without two that have both ends in common.</param>
    /// <param name="hot">The list. Its equal points are merged from time to time, which also sorts it.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public void Collect(ReadOnlySpan<SweepSegment> segments, List<GridPoint> hot, CancellationToken cancellationToken)
    {
        _order.Reset(segments.Length);
        _due.Clear();
        _later.Clear();
        _steps = 0;

        long[] rented = ArrayPool<long>.Shared.Rent(segments.Length);
        Span<long> ends = rented.AsSpan(0, segments.Length);
        for (int i = 0; i < ends.Length; i++)
        {
            ends[i] = ((long)segments[i].X1 << 32) | (uint)i;
        }

        ends.Sort();
        int start = 0;
        int end = 0;
        int merge = Math.Max(1024, 4 * hot.Count);
        while (end < ends.Length)
        {
            int x = (int)(ends[end] >> 32);
            if (start < segments.Length)
            {
                x = Math.Min(x, segments[start].X0);
            }

            // The crossings before x, then those at x that are not at an end of a segment.
            Exchange(segments, (2L * x) - 1, hot, ref merge, cancellationToken);
            int firstStart = start;
            for (; end < ends.Length && (int)(ends[end] >> 32) == x; end++)
            {
                int segment = (int)(uint)ends[end];
                if (segments[segment].IsVertical)
                {
                    continue;
                }

                int below = _order.Below(segment);
                int above = _order.Above(segment);
                _order.Remove(segment);
                Check(segments, below, above);
            }

            Exchange(segments, 2L * x, hot, ref merge, cancellationToken);
            for (; start < segments.Length && segments[start].X0 == x; start++)
            {
                ref readonly SweepSegment vertical = ref segments[start];
                if (!vertical.IsVertical)
                {
                    continue;
                }

                for (int k = _order.FirstAbove(segments, x, vertical.Y0); k >= 0 && segments[k].Side(x, vertical.Y1) > 0; k = _order.Above(k))
                {
                    if (SweepSegment.TryCross(in vertical, in segments[k], out GridPoint crossing, out _, out _))
                    {
                        Add(hot, crossing, ref merge, cancellationToken);
                    }
                }
            }

            for (int i = firstStart; i < start; i++)
            {
                if (!segments[i].IsVertical)
                {
                    _order.Insert(segments, i);
                    Check(segments, _order.Below(i), i);
                    Check(segments, i, _order.Above(i));
                }

                Step(cancellationToken);
            }
        }

        ArrayPool<long>.Shared.Return(rented);
    }

    // Exchanges the neighbors that cross up to a limit, twice the x of the crossing with one taken off before a whole x, until there are none.
    private void Exchange(ReadOnlySpan<SweepSegment> segments, long limit, List<GridPoint> hot, ref int merge, CancellationToken cancellationToken)
    {
        _limit = limit;
        while (true)
        {
            Pair pair;
            if (_due.Count > 0)
            {
                pair = _due[^1];
                _due.RemoveAt(_due.Count - 1);
            }
            else if (!_later.TryPeek(out pair, out long key) || key > limit)
            {
                return;
            }
            else
            {
                _ = _later.Dequeue();
            }

            // Another segment came between them, or they were exchanged already. Whatever parted two segments checks them again when they meet. Both are still
            // in the order, because the crossing lies inside both.
            if (_order.Above(pair.Lower) != pair.Upper)
            {
                continue;
            }

            Add(hot, pair.Crossing, ref merge, cancellationToken);
            _order.Swap(pair.Lower, pair.Upper);
            Check(segments, _order.Below(pair.Upper), pair.Upper);
            Check(segments, pair.Lower, _order.Above(pair.Lower));
        }
    }

    // Remembers two neighbors that cross further on: the lower one is steeper, and the crossing lies inside both.
    private void Check(ReadOnlySpan<SweepSegment> segments, int lower, int upper)
    {
        if (lower < 0 || upper < 0)
        {
            return;
        }

        ref readonly SweepSegment a = ref segments[lower];
        ref readonly SweepSegment b = ref segments[upper];
        long turn = (((long)a.X1 - a.X0) * ((long)b.Y1 - b.Y0)) - (((long)a.Y1 - a.Y0) * ((long)b.X1 - b.X0));
        if (turn >= 0 || !SweepSegment.TryCross(in a, in b, out GridPoint crossing, out int ceiling, out bool isExact))
        {
            return;
        }

        var pair = new Pair(lower, upper, crossing);
        long key = (2L * ceiling) - (isExact ? 0 : 1);
        if (key <= _limit)
        {
            _due.Add(pair);
        }
        else
        {
            _later.Enqueue(pair, key);
        }
    }

    private void Add(List<GridPoint> hot, GridPoint crossing, ref int merge, CancellationToken cancellationToken)
    {
        // Many crossings can fall on few points of the grid; their number must not set the memory.
        if (hot.Count >= merge)
        {
            SweepLine.SortAndMerge(hot);
            merge = Math.Max(merge, 2 * hot.Count);
        }

        hot.Add(crossing);
        Step(cancellationToken);
    }

    private void Step(CancellationToken cancellationToken)
    {
        if (++_steps % CancellationInterval == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private readonly record struct Pair(int Lower, int Upper, GridPoint Crossing);
}
