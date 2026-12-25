// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// A list that grows in arrays of the shared pool. A display list gets arrays of exactly its size at the end, so that recording a long one allocates nothing besides them (NFR-CHR-010).
/// </summary>
/// <typeparam name="T">The entry, a struct without references: an array goes back as it is.</typeparam>
internal sealed class PooledBuffer<T>
    where T : unmanaged
{
    private const int FirstLength = 16;

    private T[] _items = [];

    /// <summary>Gets the number of entries.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets or sets an entry.</summary>
    /// <param name="index">The place.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such entry.</exception>
    internal T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count, nameof(index));
            return _items[index];
        }

        set
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count, nameof(index));
            _items[index] = value;
        }
    }

    /// <summary>Adds an entry.</summary>
    /// <param name="item">The entry.</param>
    internal void Add(T item)
    {
        if (Count == _items.Length)
        {
            Grow();
        }

        _items[Count++] = item;
    }

    /// <summary>Copies the entries.</summary>
    /// <returns>An array of exactly their number.</returns>
    internal T[] ToArray()
    {
        return _items.AsSpan(0, Count).ToArray();
    }

    /// <summary>Removes the entries and gives the array back.</summary>
    internal void Clear()
    {
        T[] items = _items;
        (_items, Count) = ([], 0);
        if (items.Length > 0)
        {
            ArrayPool<T>.Shared.Return(items);
        }
    }

    private void Grow()
    {
        T[] items = _items;
        T[] larger = ArrayPool<T>.Shared.Rent(Math.Max(FirstLength, checked(items.Length * 2)));
        items.AsSpan(0, Count).CopyTo(larger);
        _items = larger;
        if (items.Length > 0)
        {
            ArrayPool<T>.Shared.Return(items);
        }
    }
}
