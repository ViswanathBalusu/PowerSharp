// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Immutable;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Collects the points of a series in a pooled array (T17.29.01, NFR-CHR-010). The geometry of a chart is kept in caches, so it gets an array of exactly its size at the end;
/// nothing else is allocated, however many points there are.
/// </summary>
/// <typeparam name="T">The point, a struct without references.</typeparam>
internal ref struct PointBuffer<T>
    where T : unmanaged
{
    private readonly int _capacity;
    private T[]? _items;
    private int _count;

    /// <summary>Rents an array.</summary>
    /// <param name="capacity">The most points that are added.</param>
    internal PointBuffer(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _capacity = capacity;
        _items = ArrayPool<T>.Shared.Rent(capacity);
    }

    /// <summary>Gets the points.</summary>
    internal readonly ReadOnlySpan<T> Points => _items.AsSpan(0, _count);

    /// <summary>Adds a point.</summary>
    /// <exception cref="InvalidOperationException">There are as many points as the buffer has places, or it was disposed.</exception>
    internal void Add(T point)
    {
        if (_items is null || _count >= _capacity)
        {
            throw new InvalidOperationException("The buffer has no more room for points.");
        }

        _items[_count++] = point;
    }

    /// <summary>Copies the points.</summary>
    internal readonly ImmutableArray<T> ToImmutable()
    {
        return [.. Points];
    }

    /// <summary>Gives the array back.</summary>
    public void Dispose()
    {
        if (_items is { } items)
        {
            (_items, _count) = (null, 0);
            ArrayPool<T>.Shared.Return(items);
        }
    }
}
