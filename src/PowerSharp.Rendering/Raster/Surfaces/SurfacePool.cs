// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Clipping;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>
/// The surfaces of one render: rents <see cref="Surface"/> and <see cref="Surface16"/> pixels from the <see cref="BudgetedBufferPool"/>
/// of the session's <see cref="ResourceBudget"/>, so that they count against <c>MemoryBudgetBytes</c>, and tracks every one that is
/// not yet returned, so that all of them go back when the render finishes, fails or is cancelled (spec 25 section 4.2, FR-RAS-020,
/// FR-RAS-021, FR-RAS-024).
/// </summary>
/// <remarks>
/// <para>
/// The pool is the render scope of the rasterizer. A render creates one, rents its surfaces, disposes each layer surface when the
/// layer is composited, and ends the pool with <see cref="Complete"/> when it succeeded. A render that throws or is cancelled
/// leaves the pool without <see cref="Complete"/>, and <see cref="Dispose"/>, which belongs in a <see langword="finally"/> block or a
/// <see langword="using"/> statement, returns every surface that is still rented. <see cref="Complete"/> asserts in debug builds
/// that no surface is outstanding, so that a leak on the success path is found by the tests; a failing render is never a failed
/// assertion.
/// </para>
/// <para>
/// The sizes are checked before anything is rented, with checked arithmetic (FR-RAS-382): a surface that no array can hold is a
/// <c>MemoryBudgetBytes</c> failure (PS0511) however large the budget is. The pixel-count and dimension limits of the render are
/// applied earlier, by the size policy of the page (T25.08.05). Pooled arrays hold what their last user wrote, so every surface is
/// cleared when it is rented and its content is deterministic.
/// </para>
/// <para>
/// Managed arrays can move, so the alignment is the one inside the array: the first row starts at offset 0 and every row at a multiple
/// of <see cref="RowAlignment"/> bytes from it. The pool is thread-safe.
/// </para>
/// </remarks>
internal sealed class SurfacePool : IDisposable
{
    /// <summary>The alignment of the start of every row, in bytes (FR-RAS-020).</summary>
    internal const int RowAlignment = 64;

    private readonly ResourceBudget _budget;
    private readonly Lock _gate = new();
    private readonly HashSet<IDisposable> _outstanding = [];
    private long _outstandingBytes;
    private long _rented;
    private long _returned;
    private bool _disposed;

    /// <summary>Initializes a pool that charges the given budget.</summary>
    /// <param name="budget">The budget whose <c>MemoryBudgetBytes</c> limits the surfaces and whose buffer pool they are rented from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal SurfacePool(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
    }

    /// <summary>Gets the number of surfaces that were rented from this pool and not returned.</summary>
    internal int OutstandingCount
    {
        get
        {
            lock (_gate)
            {
                return _outstanding.Count;
            }
        }
    }

    /// <summary>Gets the bytes of the surfaces that were rented from this pool and not returned, as the surfaces were asked for.</summary>
    internal long OutstandingBytes
    {
        get
        {
            lock (_gate)
            {
                return _outstandingBytes;
            }
        }
    }

    /// <summary>Gets the number of surfaces that were rented from this pool.</summary>
    internal long RentedCount
    {
        get
        {
            lock (_gate)
            {
                return _rented;
            }
        }
    }

    /// <summary>Gets the number of surfaces that were returned to this pool.</summary>
    internal long ReturnedCount
    {
        get
        {
            lock (_gate)
            {
                return _returned;
            }
        }
    }

    /// <summary>
    /// Gets the row stride and the byte length of a surface, after checking its size.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="bytesPerPixel">The bytes of one pixel: 4 for <see cref="Surface"/>, 8 for <see cref="Surface16"/>.</param>
    /// <returns>The distance between rows in bytes, a multiple of <see cref="RowAlignment"/>, and the length of the whole surface in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1.</exception>
    /// <remarks>
    /// The stride is below 2^35 in 64-bit arithmetic, so it cannot overflow. The length is the product of the stride and the height and
    /// saturates at <see cref="long.MaxValue"/> when that product would overflow (FR-RAS-382); such a length is always refused later
    /// as longer than an array can be.
    /// </remarks>
    internal static (long StrideBytes, long LengthBytes) ComputeLayout(int width, int height, int bytesPerPixel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        long rowBytes = checked((long)width * bytesPerPixel);
        long stride = checked((rowBytes + RowAlignment - 1) / RowAlignment * RowAlignment);

        // Saturates instead of wrapping: a length above Array.MaxLength is refused by the caller before anything is rented.
        long length = stride > long.MaxValue / height ? long.MaxValue : checked(stride * height);
        return (stride, length);
    }

    /// <summary>Rents a transparent 8-bit surface.</summary>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <returns>The surface; dispose it to return it, or leave that to <see cref="Dispose"/> of the pool.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The pool was ended.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The surface is longer than an array can be, or does not fit in <c>MemoryBudgetBytes</c> with the buffers that are rented
    /// already (PS0511 is reported first). Nothing stays rented.
    /// </exception>
    internal Surface Rent(int width, int height)
    {
        return Rent(width, height, new LayerRect(0, 0, width, height));
    }

    /// <summary>Rents a transparent 8-bit surface that keeps the pixels of a part of itself only (<see cref="Surface.Window"/>).</summary>
    /// <param name="width">The width of the whole surface in pixels; at least 1.</param>
    /// <param name="height">The height of the whole surface in pixels; at least 1.</param>
    /// <param name="window">The part whose pixels are kept, not empty and inside the surface. Only its bytes are rented and charged.</param>
    /// <returns>The surface; dispose it to return it, or leave that to <see cref="Dispose"/> of the pool.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="window"/> is empty or not inside the surface.</exception>
    /// <exception cref="ObjectDisposedException">The pool was ended.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The window is longer than an array can be, or does not fit in <c>MemoryBudgetBytes</c> with the buffers that are rented
    /// already (PS0511 is reported first). Nothing stays rented.
    /// </exception>
    internal Surface Rent(int width, int height, LayerRect window)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (window.IsEmpty || window.Left < 0 || window.Top < 0 || window.Right > width || window.Bottom > height)
        {
            throw new ArgumentException("The window must have pixels and lie inside the surface.", nameof(window));
        }

        (long stride, long length) = ComputeLayout(window.Width, window.Height, Surface.BytesPerPixel);
        ThrowIfEnded();
        int bytes = CheckArrayLength(length);
        RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(bytes);
        buffer.Span.Clear();
        var surface = new Surface(this, buffer, width, height, window, checked((int)stride));
        Register(surface, bytes);
        return surface;
    }

    /// <summary>Rents a transparent 16-bit surface.</summary>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <returns>The surface; dispose it to return it, or leave that to <see cref="Dispose"/> of the pool.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The pool was ended.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The surface is longer than an array can be, or does not fit in <c>MemoryBudgetBytes</c> with the buffers that are rented
    /// already (PS0511 is reported first). Nothing stays rented.
    /// </exception>
    internal Surface16 Rent16(int width, int height)
    {
        (long stride, long length) = ComputeLayout(width, height, Surface16.SamplesPerPixel * sizeof(ushort));
        ThrowIfEnded();
        int samples = CheckArrayLength(length / sizeof(ushort));
        RentedBuffer<ushort> buffer = _budget.Buffers.Rent<ushort>(samples);
        buffer.Span.Clear();
        var surface = new Surface16(this, buffer, width, height, checked((int)(stride / sizeof(ushort))));
        Register(surface, length);
        return surface;
    }

    /// <summary>Rents a clip mask of zero coverage over a rectangle of device pixels (spec 25 section 4.4, FR-RAS-072, FR-RAS-074).</summary>
    /// <param name="left">The first column of the mask.</param>
    /// <param name="top">The first row of the mask.</param>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <returns>The mask, one byte per pixel and <paramref name="width"/> bytes per row; dispose it to return it, or leave that to <see cref="Dispose"/> of the pool.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The pool was ended.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The mask is longer than an array can be, or does not fit in <c>MemoryBudgetBytes</c> with the buffers that are rented already
    /// (PS0511 is reported first). Nothing stays rented.
    /// </exception>
    internal ClipMask RentMask(int left, int top, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ThrowIfEnded();
        int bytes = CheckArrayLength((long)width * height);
        RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(bytes);
        buffer.Span.Clear();
        var mask = new ClipMask(this, buffer, left, top, width, height);
        Register(mask, bytes);
        return mask;
    }

    /// <summary>
    /// Ends the pool after a render that succeeded. In debug builds it asserts that every surface was returned; in every build it then
    /// returns the ones that were not, like <see cref="Dispose"/>.
    /// </summary>
    /// <returns>The number of surfaces that were still rented, which is 0 unless the render leaked.</returns>
    internal int Complete()
    {
        int leaked = OutstandingCount;
        Debug.Assert(leaked == 0, FormattableString.Invariant($"{leaked} surface(s) were still rented when the render finished."));
        Dispose();
        return leaked;
    }

    /// <summary>
    /// Ends the pool and returns every surface that is still rented, whatever the outcome of the render was. Later calls do nothing,
    /// and renting from an ended pool throws.
    /// </summary>
    public void Dispose()
    {
        IDisposable[] leftovers;
        lock (_gate)
        {
            _disposed = true;
            leftovers = new IDisposable[_outstanding.Count];
            _outstanding.CopyTo(leftovers);
        }

        foreach (IDisposable surface in leftovers)
        {
            surface.Dispose();
        }
    }

    /// <summary>Forgets a surface that was returned; called by the surface after its array went back.</summary>
    internal void OnReturned(IDisposable surface, long bytes)
    {
        lock (_gate)
        {
            if (_outstanding.Remove(surface))
            {
                _outstandingBytes -= bytes;
                _returned++;
            }
        }
    }

    private int CheckArrayLength(long elements)
    {
        if (elements > Array.MaxLength)
        {
            // No array can hold the surface, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, elements);
        }

        return (int)elements;
    }

    private void Register(IDisposable surface, long bytes)
    {
        bool rejected;
        lock (_gate)
        {
            rejected = _disposed;
            if (!rejected)
            {
                _ = _outstanding.Add(surface);
                _outstandingBytes += bytes;
                _rented++;
            }
        }

        if (rejected)
        {
            // The pool ended while the surface was being rented: give it back and report the misuse.
            surface.Dispose();
            throw new ObjectDisposedException(nameof(SurfacePool));
        }
    }

    private void ThrowIfEnded()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }
    }
}
