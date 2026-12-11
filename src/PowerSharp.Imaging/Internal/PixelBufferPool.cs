// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Internal;

/// <summary>
/// The pixel buffers of one operation: rents them from the <see cref="BudgetedBufferPool"/> of the operation's
/// <see cref="ResourceBudget"/>, so that they count against <c>MemoryBudgetBytes</c> (FR-IMG-195, FR-DIA-163), and counts the buffers
/// rented and returned. There is one instance per budget.
/// </summary>
internal sealed class PixelBufferPool
{
    private static readonly ConditionalWeakTable<ResourceBudget, PixelBufferPool> s_pools = new();

    private readonly ResourceBudget _budget;
    private long _rented;
    private long _returned;
    private long _outstandingBytes;

    private PixelBufferPool(ResourceBudget budget)
    {
        _budget = budget;
    }

    /// <summary>Gets the number of buffers that were rented from this pool.</summary>
    internal long RentedCount => Interlocked.Read(ref _rented);

    /// <summary>Gets the number of buffers that were returned to this pool.</summary>
    internal long ReturnedCount => Interlocked.Read(ref _returned);

    /// <summary>Gets the number of buffers that were rented and not returned.</summary>
    internal long OutstandingCount => RentedCount - ReturnedCount;

    /// <summary>Gets the pixel bytes of the buffers that were rented and not returned, as they were asked for.</summary>
    internal long OutstandingBytes => Interlocked.Read(ref _outstandingBytes);

    /// <summary>Gets the pool of a budget, which is created on first use.</summary>
    internal static PixelBufferPool For(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        return s_pools.GetValue(budget, static key => new PixelBufferPool(key));
    }

    /// <summary>
    /// Rents a buffer of the given length and clears it, so that the pixels of a new image are deterministic.
    /// </summary>
    /// <param name="length">The bytes that are needed; at least 1.</param>
    /// <returns>The buffer; dispose it to return it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is below 1.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The buffer is longer than an array can be, or does not fit in <c>MemoryBudgetBytes</c> with the buffers that are rented already
    /// (PS0511 is reported first).
    /// </exception>
    internal PixelBuffer Rent(long length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1L);
        if (length > Array.MaxLength)
        {
            // No array can hold the pixels, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, length);
        }

        RentedBuffer<byte> rented = _budget.Buffers.Rent<byte>((int)length);
        rented.Span.Clear();
        _ = Interlocked.Increment(ref _rented);
        _ = Interlocked.Add(ref _outstandingBytes, length);
        return new PixelBuffer(this, rented);
    }

    private void OnReturned(long length)
    {
        _ = Interlocked.Increment(ref _returned);
        _ = Interlocked.Add(ref _outstandingBytes, -length);
    }

    /// <summary>A pixel buffer of a <see cref="PixelBufferPool"/>; disposing it returns the array exactly once.</summary>
    internal sealed class PixelBuffer : IDisposable
    {
        private readonly PixelBufferPool _owner;
        private readonly RentedBuffer<byte> _rented;
        private int _disposed;

        internal PixelBuffer(PixelBufferPool owner, RentedBuffer<byte> rented)
        {
            _owner = owner;
            _rented = rented;
        }

        /// <summary>Gets the length in bytes that was asked for.</summary>
        internal int Length => _rented.Length;

        /// <summary>Gets a value that tells whether the buffer was returned.</summary>
        internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        /// <summary>Gets the bytes of the buffer.</summary>
        /// <exception cref="ObjectDisposedException">The buffer was returned.</exception>
        internal Span<byte> Span
        {
            get
            {
                ObjectDisposedException.ThrowIf(IsDisposed, this);
                return _rented.Span;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            int length = _rented.Length;
            _rented.Dispose();
            _owner.OnReturned(length);
        }
    }
}
