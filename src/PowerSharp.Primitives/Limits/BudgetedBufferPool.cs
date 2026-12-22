// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The arrays of one operation, rented from <see cref="ArrayPool{T}.Shared"/> or, above a size, allocated, and charged against
/// <see cref="ResourceLimits.MemoryBudgetBytes"/> (spec 05 section 3.3, FR-DIA-163).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Rent{T}"/> charges the bytes of the array, and returning it releases them, so the limit bounds the bytes that the
/// operation holds at the same time, not the bytes it rents over its lifetime. A rental that does not fit fails with
/// <see cref="ResourceLimitExceededException"/> (PS0511) before a large array is taken from the pool. The pool rounds a request up
/// to a bucket size; the budget is charged for the length of the array that was actually rented.
/// </para>
/// <para>
/// An array of more than <see cref="MaxSharedBytes"/> is allocated at its exact length and left to the garbage collector when it is
/// returned. The shared pool keeps returned arrays alive for the life of the process, several of each bucket size, so large arrays
/// would hold memory that no budget counts any more.
/// </para>
/// <para>
/// The pool knows every buffer that was rented and not yet returned. The operation scope returns them with
/// <see cref="ReturnOutstanding"/> when the operation ends, and reads <see cref="GetOutstanding"/> first to report the leaks. Where
/// stack capture is on, which is the default in debug builds only, each entry carries the stack of the call that rented the buffer.
/// A budget has one pool, <see cref="ResourceBudget.Buffers"/>; the pool is thread-safe.
/// </para>
/// </remarks>
public sealed class BudgetedBufferPool
{
    // The most bytes of an array that comes from, and goes back to, the shared pool: 16 MiB, the bucket of a 1920 x 1080 surface.
    internal const int MaxSharedBytes = 16 * 1024 * 1024;

    private readonly ResourceBudget _budget;
    private readonly bool _captureStacks;
    private readonly ConcurrentDictionary<long, IRentalRecord> _outstanding = new();
    private long _nextSequence;
    private long _outstandingBytes;

    /// <summary>Initializes a pool that charges the given budget.</summary>
    /// <param name="budget">The budget whose <see cref="ResourceLimits.MemoryBudgetBytes"/> limits the pool.</param>
    /// <param name="captureAllocationStacks">
    /// Whether each rental records the stack of its caller. <see langword="null"/> selects the default of the build: on in debug
    /// builds, off in release builds, where the capture would cost a stack walk per rental.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    public BudgetedBufferPool(ResourceBudget budget, bool? captureAllocationStacks = null)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
#if DEBUG
        _captureStacks = captureAllocationStacks ?? true;
#else
        _captureStacks = captureAllocationStacks ?? false;
#endif
    }

    /// <summary>Gets the number of buffers that were rented and not returned.</summary>
    public int OutstandingCount => _outstanding.Count;

    /// <summary>Gets the bytes of the buffers that were rented and not returned.</summary>
    public long OutstandingBytes => Interlocked.Read(ref _outstandingBytes);

    /// <summary>Gets a value that tells whether rentals record the stack of their caller.</summary>
    public bool CapturesAllocationStacks => _captureStacks;

    /// <summary>Rents an array of at least the requested length and charges its bytes against <see cref="ResourceLimits.MemoryBudgetBytes"/>.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="minimumLength">The number of elements that are needed; zero or more.</param>
    /// <param name="clearOnReturn">Whether the array is cleared when it goes back to the pool; set it for buffers that held secrets.</param>
    /// <returns>The buffer, whose <see cref="RentedBuffer{T}.Length"/> is <paramref name="minimumLength"/>. Dispose it to return the array.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimumLength"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The bytes that are rented at the same time would exceed <see cref="ResourceLimits.MemoryBudgetBytes"/>, after PS0511 was
    /// delivered. Nothing stays charged and nothing stays rented.
    /// </exception>
    public RentedBuffer<T> Rent<T>(int minimumLength, bool clearOnReturn = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minimumLength);
        long elementSize = Unsafe.SizeOf<T>();
        long requestedBytes = minimumLength * elementSize;

        // Charge the request first, so that a request the budget cannot hold fails before a large array is taken from the pool.
        _budget.Charge(LimitIds.MemoryBudgetBytes, requestedBytes);
        T[]? array = null;
        long chargedBytes = requestedBytes;
        bool rented = false;
        try
        {
            array = IsShared<T>(minimumLength) ? ArrayPool<T>.Shared.Rent(minimumLength) : GC.AllocateUninitializedArray<T>(minimumLength);
            long actualBytes = array.Length * elementSize;
            if (actualBytes > requestedBytes)
            {
                // The pool rounds up to a bucket; the bytes of the whole array are held.
                _budget.Charge(LimitIds.MemoryBudgetBytes, actualBytes - requestedBytes);
                chargedBytes = actualBytes;
            }

            long sequence = Interlocked.Increment(ref _nextSequence);
            string? stack = _captureStacks ? new StackTrace(1, fNeedFileInfo: true).ToString() : null;
            var buffer = new RentedBuffer<T>(this, array, minimumLength, sequence, chargedBytes, clearOnReturn, stack);
            _ = Interlocked.Add(ref _outstandingBytes, chargedBytes);
            _outstanding[sequence] = buffer;
            rented = true;
            return buffer;
        }
        finally
        {
            if (!rented)
            {
                if (array is not null)
                {
                    GiveBack(array, clear: false);
                }

                _budget.Release(LimitIds.MemoryBudgetBytes, chargedBytes);
            }
        }
    }

    /// <summary>
    /// Lists the buffers that were rented and not returned, in the order of their rental, for the leak report at the end of an
    /// operation.
    /// </summary>
    /// <returns>A snapshot; empty when every buffer was returned.</returns>
    public IReadOnlyList<OutstandingBuffer> GetOutstanding()
    {
        return
        [
            .. _outstanding.Values
                .OrderBy(static record => record.Sequence)
                .Select(static record => new OutstandingBuffer(record.ElementType, record.Bytes, record.AllocationStack)),
        ];
    }

    /// <summary>
    /// Returns every buffer that is still rented to <see cref="ArrayPool{T}.Shared"/> and releases its bytes, which the cleanup after
    /// a cancelled or failed operation does (spec 05 section 6.7). Owners of those buffers must not use them afterwards: their
    /// members throw <see cref="ObjectDisposedException"/>.
    /// </summary>
    /// <returns>The number of buffers that were returned.</returns>
    public int ReturnOutstanding()
    {
        int returned = 0;
        foreach (IRentalRecord record in _outstanding.Values.OrderBy(static record => record.Sequence).ToArray())
        {
            if (_outstanding.ContainsKey(record.Sequence))
            {
                record.ReturnToPool();
                returned++;
            }
        }

        return returned;
    }

    /// <summary>Gives an array back to the shared pool when it came from there; a larger one is left to the garbage collector.</summary>
    internal static void GiveBack<T>(T[] array, bool clear)
    {
        // The pool rounds a length up to a power of two, and the limit is one for the element sizes that are powers of two; for the
        // others a rounded array can be above the limit and is then dropped, which is safe.
        if (IsShared<T>(array.Length))
        {
            ArrayPool<T>.Shared.Return(array, clear);
        }
        else if (clear)
        {
            Array.Clear(array);
        }
    }

    /// <summary>Forgets a returned rental and releases its bytes; called by <see cref="RentedBuffer{T}"/> before the array goes back.</summary>
    internal void Return(long sequence, long bytes)
    {
        if (_outstanding.TryRemove(sequence, out _))
        {
            _ = Interlocked.Add(ref _outstandingBytes, -bytes);
            _budget.Release(LimitIds.MemoryBudgetBytes, bytes);
        }
    }

    private static bool IsShared<T>(int length)
    {
        return (long)length * Unsafe.SizeOf<T>() <= MaxSharedBytes;
    }
}

/// <summary>A buffer that was rented from a <see cref="BudgetedBufferPool"/> and not returned.</summary>
/// <param name="ElementType">The full name of the element type.</param>
/// <param name="Bytes">The bytes of the array that are charged against the memory budget.</param>
/// <param name="AllocationStack">The stack of the call that rented the buffer, or <see langword="null"/> when the pool does not capture stacks.</param>
public readonly record struct OutstandingBuffer(string ElementType, long Bytes, string? AllocationStack);
