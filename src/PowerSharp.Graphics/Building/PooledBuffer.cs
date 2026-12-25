// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// A list that grows in arrays of the shared pool. A display list gets arrays of exactly its size at the end, so that recording a long one allocates nothing besides them (NFR-CHR-010).
/// </summary>
/// <typeparam name="T">The entry. References are removed from an array before it goes back.</typeparam>
internal sealed class PooledBuffer<T>
{
    private const int FirstLength = 16;

    // A hint is a guess: a wrong one must not take gigabytes.
    private const int MostExpected = 1 << 16;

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

    /// <summary>Gets the entries; valid until the next <see cref="Add"/> or <see cref="Clear"/>.</summary>
    /// <returns>The entries.</returns>
    internal ReadOnlySpan<T> AsSpan()
    {
        return _items.AsSpan(0, Count);
    }

    /// <summary>Makes room for a number of entries at once, so that adding them copies nothing.</summary>
    /// <param name="count">The number of entries that are expected in all; a hint.</param>
    internal void EnsureCapacity(int count)
    {
        count = Math.Min(count, MostExpected);
        if (count > _items.Length)
        {
            Replace(count);
        }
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
        int count = Count;
        (_items, Count) = ([], 0);
        Return(items, count);
    }

    private void Grow()
    {
        Replace(Math.Max(FirstLength, checked(_items.Length * 2)));
    }

    private void Replace(int length)
    {
        T[] items = _items;
        T[] larger = ArrayPool<T>.Shared.Rent(length);
        items.AsSpan(0, Count).CopyTo(larger);
        _items = larger;
        Return(items, Count);
    }

    private static void Return(T[] items, int count)
    {
        if (items.Length == 0)
        {
            return;
        }

        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            items.AsSpan(0, count).Clear();
        }

        ArrayPool<T>.Shared.Return(items);
    }
}
