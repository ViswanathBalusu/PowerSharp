// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// A buffer that the stroker, the flattener and the dasher write to, rented from the memory budget so that an outline that does not fit
/// fails with PS0511 before the memory is taken, and kept from stroke to stroke (NFR-RAS-003). It rents nothing until it is first written.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class OutlineBuffer<T> : IBufferWriter<T>, IDisposable
{
    private readonly ResourceBudget _budget;
    private readonly int _initialCapacity;
    private RentedBuffer<T>? _buffer;
    private int _count;

    /// <summary>Initializes a buffer that rents from a budget when it is first written.</summary>
    /// <param name="budget">The resource budget of the render.</param>
    /// <param name="initialCapacity">The number of elements of the first rented array.</param>
    internal OutlineBuffer(ResourceBudget budget, int initialCapacity)
    {
        _budget = budget;
        _initialCapacity = initialCapacity;
    }

    /// <summary>Gets the number of elements written since the last <see cref="Clear"/>.</summary>
    internal int Count => _count;

    /// <summary>Gets the elements written since the last <see cref="Clear"/>; they may be changed in place.</summary>
    internal Span<T> WrittenSpan => _buffer is null ? default : _buffer.Array.AsSpan(0, _count);

    /// <summary>Forgets the written elements and keeps the array.</summary>
    internal void Clear()
    {
        _count = 0;
    }

    /// <inheritdoc/>
    public void Advance(int count)
    {
        if (count < 0 || _buffer is null || count > _buffer.Length - _count)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "The count is negative or beyond the space that was handed out.");
        }

        _count += count;
    }

    /// <inheritdoc/>
    public Memory<T> GetMemory(int sizeHint = 0)
    {
        RentedBuffer<T> buffer = Ensure(sizeHint);
        return buffer.Array.AsMemory(_count, buffer.Length - _count);
    }

    /// <inheritdoc/>
    public Span<T> GetSpan(int sizeHint = 0)
    {
        RentedBuffer<T> buffer = Ensure(sizeHint);
        return buffer.Array.AsSpan(_count, buffer.Length - _count);
    }

    /// <summary>Returns the array to the budget.</summary>
    public void Dispose()
    {
        _buffer?.Dispose();
        _buffer = null;
        _count = 0;
    }

    private RentedBuffer<T> Ensure(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        int needed = Math.Max(sizeHint, 1);
        int capacity = _buffer?.Length ?? 0;
        if (_buffer is not null && capacity - _count >= needed)
        {
            return _buffer;
        }

        long wanted = Math.Max(Math.Max(2L * capacity, (long)_count + needed), _initialCapacity);
        if (wanted > Array.MaxLength)
        {
            // No array can hold the outline, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, wanted);
        }

        RentedBuffer<T> bigger = _budget.Buffers.Rent<T>((int)wanted);
        if (_buffer is not null)
        {
            Array.Copy(_buffer.Array, bigger.Array, _count);
            _buffer.Dispose();
        }

        _buffer = bigger;
        return bigger;
    }
}
