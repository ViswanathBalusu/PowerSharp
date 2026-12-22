// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Threading;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// An array that was rented from a <see cref="BudgetedBufferPool"/> and is returned to it when the buffer is disposed (spec 05
/// section 3.3, FR-DIA-163).
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
/// <remarks>
/// <para>
/// The buffer is a class, not a struct, so that copies of it cannot return the same array twice: an array that went to
/// <see cref="ArrayPool{T}"/> twice would be handed to two renters at once. <see cref="Dispose"/> returns the array exactly once, also
/// when it is called from several threads, and later calls do nothing.
/// </para>
/// <para>
/// The contents of a new buffer are undefined: pooled arrays are not cleared when they are rented. <see cref="Array"/> can be longer
/// than <see cref="Length"/>; the memory budget counts the actual length of the array, but code works on the first
/// <see cref="Length"/> elements, which <see cref="Span"/> and <see cref="Memory"/> expose. After the buffer was returned, its members
/// throw <see cref="ObjectDisposedException"/> instead of exposing an array that someone else may already own.
/// </para>
/// </remarks>
public sealed class RentedBuffer<T> : IDisposable, IRentalRecord
{
    private readonly BudgetedBufferPool _pool;
    private readonly bool _clearOnReturn;
    private readonly T[] _array;
    private readonly long _sequence;
    private readonly long _bytes;
    private readonly string? _allocationStack;
    private int _returned;

    internal RentedBuffer(BudgetedBufferPool pool, T[] array, int length, long sequence, long bytes, bool clearOnReturn, string? allocationStack)
    {
        _pool = pool;
        _array = array;
        Length = length;
        _sequence = sequence;
        _bytes = bytes;
        _clearOnReturn = clearOnReturn;
        _allocationStack = allocationStack;
    }

    /// <summary>Gets the number of elements that were asked for; the usable part of <see cref="Array"/>.</summary>
    public int Length { get; }

    /// <summary>Gets the rented array, which can be longer than <see cref="Length"/>.</summary>
    /// <exception cref="ObjectDisposedException">The buffer was returned.</exception>
    public T[] Array
    {
        get
        {
            ThrowIfReturned();
            return _array;
        }
    }

    /// <summary>Gets the first <see cref="Length"/> elements as a span.</summary>
    /// <exception cref="ObjectDisposedException">The buffer was returned.</exception>
    public Span<T> Span
    {
        get
        {
            ThrowIfReturned();
            return new Span<T>(_array, 0, Length);
        }
    }

    /// <summary>Gets the first <see cref="Length"/> elements as memory.</summary>
    /// <exception cref="ObjectDisposedException">The buffer was returned.</exception>
    public Memory<T> Memory
    {
        get
        {
            ThrowIfReturned();
            return new Memory<T>(_array, 0, Length);
        }
    }

    /// <summary>Gets a value that tells whether the buffer was returned to the pool.</summary>
    public bool IsReturned => Volatile.Read(ref _returned) != 0;

    /// <inheritdoc />
    long IRentalRecord.Sequence => _sequence;

    /// <inheritdoc />
    long IRentalRecord.Bytes => _bytes;

    /// <inheritdoc />
    string IRentalRecord.ElementType => typeof(T).FullName ?? typeof(T).Name;

    /// <inheritdoc />
    string? IRentalRecord.AllocationStack => _allocationStack;

    /// <summary>
    /// Returns the array to the pool and releases its bytes from the memory budget. Only the first call has an effect, and the call
    /// is safe from any thread.
    /// </summary>
    public void Dispose()
    {
        ((IRentalRecord)this).ReturnToPool();
    }

    /// <inheritdoc />
    void IRentalRecord.ReturnToPool()
    {
        if (Interlocked.Exchange(ref _returned, 1) != 0)
        {
            return;
        }

        _pool.Return(_sequence, _bytes);
        BudgetedBufferPool.GiveBack(_array, _clearOnReturn);
    }

    private void ThrowIfReturned()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _returned) != 0, this);
    }
}

/// <summary>What the pool needs to know about a rental of any element type.</summary>
internal interface IRentalRecord
{
    long Sequence { get; }

    long Bytes { get; }

    string ElementType { get; }

    string? AllocationStack { get; }

    void ReturnToPool();
}
