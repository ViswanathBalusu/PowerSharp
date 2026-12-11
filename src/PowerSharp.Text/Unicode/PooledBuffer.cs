// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// A growable buffer on a pooled array, for the scratch space of the Unicode algorithms (normalization, case mapping). It is a
/// mutable struct: keep it in a local, pass it by <see langword="ref"/> and always call <see cref="Dispose"/> in a
/// <see langword="finally"/> block.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
internal struct PooledBuffer<T> : IDisposable
{
    private T[]? _items;
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="PooledBuffer{T}"/> struct.</summary>
    /// <param name="capacity">The number of elements the buffer should hold without growing.</param>
    public PooledBuffer(int capacity)
    {
        _items = ArrayPool<T>.Shared.Rent(Math.Max(capacity, 32));
        _count = 0;
    }

    /// <summary>Gets the number of elements.</summary>
    public readonly int Count => _count;

    /// <summary>Gets the elements.</summary>
    public readonly Span<T> Span => _items.AsSpan(0, _count);

    /// <summary>Gets the backing array; the first <see cref="Count"/> elements are valid.</summary>
    public readonly T[] Items => _items ?? [];

    /// <summary>Appends an element.</summary>
    /// <param name="item">The element.</param>
    public void Add(T item)
    {
        if (_items is null || _count == _items.Length)
        {
            Grow(1);
        }

        _items![_count++] = item;
    }

    /// <summary>Appends elements.</summary>
    /// <param name="items">The elements.</param>
    public void Add(ReadOnlySpan<T> items)
    {
        if (_items is null || _items.Length - _count < items.Length)
        {
            Grow(items.Length);
        }

        items.CopyTo(_items.AsSpan(_count));
        _count += items.Length;
    }

    /// <summary>Removes the elements from <paramref name="count"/> on.</summary>
    /// <param name="count">The new number of elements; at most <see cref="Count"/>.</param>
    public void Truncate(int count)
    {
        _count = count;
    }

    /// <summary>Returns the array to the pool; the buffer is empty afterwards.</summary>
    public void Dispose()
    {
        T[]? items = _items;
        _items = null;
        _count = 0;
        if (items is not null)
        {
            ArrayPool<T>.Shared.Return(items);
        }
    }

    private void Grow(int additional)
    {
        long required = (long)_count + additional;
        long doubled = _items is null ? 32 : (long)_items.Length * 2;
        int size = (int)Math.Min(Math.Max(required, doubled), Array.MaxLength);
        if (size < required)
        {
            throw new InvalidOperationException("The buffer would exceed the maximum array length.");
        }

        T[] bigger = ArrayPool<T>.Shared.Rent(size);
        if (_items is not null)
        {
            _items.AsSpan(0, _count).CopyTo(bigger);
            ArrayPool<T>.Shared.Return(_items);
        }

        _items = bigger;
    }
}
