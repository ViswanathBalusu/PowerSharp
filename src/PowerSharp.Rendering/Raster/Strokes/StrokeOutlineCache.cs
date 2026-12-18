// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// The stroke outlines of one page, kept by path, stroke style and the 2 × 2 part of the transform, so that a path that is stroked
/// again under a translation reuses its user-space outline instead of running the stroker and the dasher once more (spec 25 section 4.6,
/// FR-RAS-115, T25.02.05).
/// </summary>
/// <remarks>
/// <para>
/// <b>Key.</b> An outline is the output of <see cref="Stroker"/> in the user space of the path, with the flattening tolerance of
/// <see cref="StrokeTolerance"/>. The stroker reads the path, the style and that tolerance, and the tolerance, 0.1 ÷ s_max, is a function of
/// the 2 × 2 part of the transform alone, so the key is the path ID, the stroke ID and the bit patterns of the four entries M11, M12, M21
/// and M22. The translation is not part of the key: it only places the outline when it is mapped to device space, which happens for a hit
/// and for a miss in the same way, so a cached render and an uncached render run the same fill on the same points and are byte-identical.
/// Entries of the path and of the style are looked up by their IDs, which are those of one display list, so the owner clears the cache
/// when the page changes.
/// </para>
/// <para>
/// <b>Size.</b> An entry costs 8 bytes for each outline point and 12 bytes for each contour record. The cache holds entries up to a total of
/// the capacity (4 MiB by default), and when a new entry does not fit it drops the least recently used entries until it does. An entry that
/// is larger than the whole capacity is not kept. A capacity of 0 disables the cache. The arrays of the entries are rented from the memory
/// budget of the render and returned when an entry is dropped, so the cache is part of the accounting of NFR-RAS-003 like the outline
/// buffers; an entry is only taken when the budget has room for it twice over (the array pool rounds sizes up), so the cache can never be
/// the reason that a render exceeds its memory limit.
/// </para>
/// <para>A cache belongs to one render on one thread.</para>
/// </remarks>
internal sealed class StrokeOutlineCache : IDisposable
{
    /// <summary>The default capacity: 4 MiB of outline.</summary>
    internal const long DefaultCapacityBytes = 4L * 1024 * 1024;

    // sizeof(Vector2) and the size of a FlatSubpath (two ints and a bool, padded).
    private const long PointBytes = 8;
    private const long ContourBytes = 12;

    // The pool rounds an array up to a power of two, so an entry may be charged up to twice its size; the constant covers the smallest buckets.
    private const long BudgetSlackBytes = 1024;

    private readonly ResourceBudget _budget;
    private readonly long _capacityBytes;
    private readonly Dictionary<Key, LinkedListNode<Entry>> _entries = [];

    // The most recently used entry is first.
    private readonly LinkedList<Entry> _recency = new();
    private long _bytes;

    /// <summary>Initializes an empty cache.</summary>
    /// <param name="budget">The resource budget of the render, which the arrays of the entries are rented from.</param>
    /// <param name="capacityBytes">The most bytes of outline to keep; 0 disables the cache.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacityBytes"/> is negative.</exception>
    internal StrokeOutlineCache(ResourceBudget budget, long capacityBytes)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentOutOfRangeException.ThrowIfNegative(capacityBytes);
        _budget = budget;
        _capacityBytes = capacityBytes;
    }

    /// <summary>Gets a value that tells whether the cache keeps anything: its capacity is above 0.</summary>
    internal bool IsEnabled => _capacityBytes > 0;

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _entries.Count;

    /// <summary>Gets the bytes of the entries, which never exceed the capacity.</summary>
    internal long Bytes => _bytes;

    /// <summary>Gets the number of lookups that found an entry since the cache was created.</summary>
    internal long Hits { get; private set; }

    /// <summary>Gets the number of lookups that found nothing since the cache was created.</summary>
    internal long Misses { get; private set; }

    /// <summary>Gets the number of entries that were dropped to make room since the cache was created.</summary>
    internal long Evictions { get; private set; }

    /// <summary>Looks up the outline of a path and a style under the 2 × 2 part of a transform, and makes it the most recently used.</summary>
    /// <param name="key">The key.</param>
    /// <param name="points">The outline points in user space when the result is <see langword="true"/>; valid until the next call that adds or clears.</param>
    /// <param name="contours">The contours of the outline when the result is <see langword="true"/>; valid like <paramref name="points"/>.</param>
    /// <returns><see langword="true"/> when the outline is cached.</returns>
    internal bool TryGet(Key key, out ReadOnlySpan<Vector2> points, out ReadOnlySpan<FlatSubpath> contours)
    {
        if (_capacityBytes > 0 && _entries.TryGetValue(key, out LinkedListNode<Entry>? node))
        {
            if (!ReferenceEquals(node, _recency.First))
            {
                _recency.Remove(node);
                _recency.AddFirst(node);
            }

            Entry entry = node.Value;
            points = entry.Points.Span;
            contours = entry.Contours.Span;
            Hits++;
            return true;
        }

        points = default;
        contours = default;
        if (_capacityBytes > 0)
        {
            Misses++;
        }

        return false;
    }

    /// <summary>
    /// Keeps a copy of an outline, dropping the least recently used entries to make room. Does nothing when the cache is disabled, when the
    /// outline is larger than the capacity or when the memory budget has no room for it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="points">The outline points in user space.</param>
    /// <param name="contours">The contours of the outline.</param>
    internal void Add(Key key, ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> contours)
    {
        long cost = (points.Length * PointBytes) + (contours.Length * ContourBytes);
        if (_capacityBytes == 0 || points.IsEmpty || contours.IsEmpty || cost > _capacityBytes)
        {
            return;
        }

        long free = _budget.Limits.MemoryBudgetBytes - _budget.GetCharged(LimitIds.MemoryBudgetBytes);
        if (free < (2 * cost) + BudgetSlackBytes)
        {
            return;
        }

        if (_entries.TryGetValue(key, out LinkedListNode<Entry>? existing))
        {
            Remove(existing);
        }

        while (_bytes + cost > _capacityBytes && _recency.Last is { } oldest)
        {
            Remove(oldest);
            Evictions++;
        }

        RentedBuffer<Vector2>? pointBuffer = null;
        RentedBuffer<FlatSubpath>? contourBuffer = null;
        bool linked = false;
        try
        {
            pointBuffer = _budget.Buffers.Rent<Vector2>(points.Length);
            contourBuffer = _budget.Buffers.Rent<FlatSubpath>(contours.Length);
            points.CopyTo(pointBuffer.Span);
            contours.CopyTo(contourBuffer.Span);
            _entries[key] = _recency.AddFirst(new Entry(key, pointBuffer, contourBuffer, cost));
            _bytes += cost;
            linked = true;
        }
        finally
        {
            if (!linked)
            {
                contourBuffer?.Dispose();
                pointBuffer?.Dispose();
            }
        }
    }

    /// <summary>Drops every entry and returns their arrays to the budget; the counters are kept.</summary>
    internal void Clear()
    {
        foreach (Entry entry in _recency)
        {
            entry.Dispose();
        }

        _recency.Clear();
        _entries.Clear();
        _bytes = 0;
    }

    /// <summary>Drops every entry.</summary>
    public void Dispose()
    {
        Clear();
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        Entry entry = node.Value;
        _recency.Remove(node);
        _ = _entries.Remove(entry.Key);
        _bytes -= entry.Bytes;
        entry.Dispose();
    }

    /// <summary>The key of a cached outline: a path, a stroke style and the bit patterns of the 2 × 2 part of the transform.</summary>
    /// <param name="Path">The index of the path.</param>
    /// <param name="Stroke">The index of the stroke style.</param>
    /// <param name="M11">The bits of the entry M11.</param>
    /// <param name="M12">The bits of the entry M12.</param>
    /// <param name="M21">The bits of the entry M21.</param>
    /// <param name="M22">The bits of the entry M22.</param>
    internal readonly record struct Key(int Path, int Stroke, int M11, int M12, int M21, int M22)
    {
        /// <summary>Creates the key of a path and a style under a transform; the translation is not part of it.</summary>
        /// <param name="path">The path.</param>
        /// <param name="stroke">The stroke style.</param>
        /// <param name="transform">The transform from user space to device space.</param>
        /// <returns>The key.</returns>
        internal static Key For(PathId path, StrokeId stroke, in Matrix3x2 transform)
        {
            return new Key(
                path.Index,
                stroke.Index,
                BitConverter.SingleToInt32Bits(transform.M11),
                BitConverter.SingleToInt32Bits(transform.M12),
                BitConverter.SingleToInt32Bits(transform.M21),
                BitConverter.SingleToInt32Bits(transform.M22));
        }
    }

    private sealed class Entry : IDisposable
    {
        internal Entry(Key key, RentedBuffer<Vector2> points, RentedBuffer<FlatSubpath> contours, long bytes)
        {
            Key = key;
            Points = points;
            Contours = contours;
            Bytes = bytes;
        }

        internal Key Key { get; }

        internal RentedBuffer<Vector2> Points { get; }

        internal RentedBuffer<FlatSubpath> Contours { get; }

        internal long Bytes { get; }

        public void Dispose()
        {
            Points.Dispose();
            Contours.Dispose();
        }
    }
}
