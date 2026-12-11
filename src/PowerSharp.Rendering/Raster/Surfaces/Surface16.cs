// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>
/// A premultiplied RGBA surface with 16 bits per channel for the intermediates of filters and effects (spec 25 section 4.2,
/// FR-RAS-021, spec 03 section 6.2). Like <see cref="Surface"/> it is rented from the buffer pool of the session budget by a
/// <see cref="SurfacePool"/>, is cleared when it is rented, and has rows a multiple of 64 bytes apart.
/// </summary>
/// <remarks>
/// <para>
/// A sample is a <see cref="ushort"/> from 0 to 65,535, in the order red, green, blue, alpha. An 8-bit value v widens to
/// v × 257 (<see cref="Widen"/>), which maps 0 to 0 and 255 to 65,535, and a 16-bit value w narrows to (w × 255 + 32,767) ÷ 65,535
/// with integer division (<see cref="Narrow"/>), so that widening and narrowing again gives back the 8-bit value for all 256 values.
/// Both maps are the same for every channel and are monotonic, so a premultiplied pixel stays premultiplied.
/// </para>
/// <para>
/// <see cref="Dispose"/> returns the array to the pool; after that, members that reach the samples throw
/// <see cref="ObjectDisposedException"/>.
/// </para>
/// </remarks>
internal sealed class Surface16 : IDisposable
{
    /// <summary>The samples of one pixel: red, green, blue and alpha.</summary>
    internal const int SamplesPerPixel = 4;

    private readonly SurfacePool _owner;
    private readonly RentedBuffer<ushort> _buffer;
    private int _disposed;

    internal Surface16(SurfacePool owner, RentedBuffer<ushort> buffer, int width, int height, int strideSamples)
    {
        _owner = owner;
        _buffer = buffer;
        Width = width;
        Height = height;
        StrideSamples = strideSamples;
    }

    /// <summary>Gets the width in pixels; at least 1.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels; at least 1.</summary>
    internal int Height { get; }

    /// <summary>
    /// Gets the distance in samples between the starts of two rows: <see cref="Width"/> × 4 samples rounded up so that the distance in
    /// bytes is a multiple of <see cref="SurfacePool.RowAlignment"/>.
    /// </summary>
    internal int StrideSamples { get; }

    /// <summary>Gets the distance in bytes between the starts of two rows; a multiple of <see cref="SurfacePool.RowAlignment"/>.</summary>
    internal long StrideBytes => checked(StrideSamples * 2L);

    /// <summary>Gets a value that tells whether the surface was returned to the pool.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Gets every sample, rows and padding included: <see cref="StrideSamples"/> × <see cref="Height"/> of them.</summary>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal Span<ushort> Samples
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _buffer.Span;
        }
    }

    /// <summary>Widens an 8-bit channel value to 16 bits: v × 257.</summary>
    /// <param name="value">The 8-bit value.</param>
    /// <returns>The 16-bit value, from 0 to 65,535.</returns>
    internal static ushort Widen(byte value)
    {
        return (ushort)(value * 257);
    }

    /// <summary>Narrows a 16-bit channel value to 8 bits: (w × 255 + 32,767) ÷ 65,535 with integer division.</summary>
    /// <param name="value">The 16-bit value.</param>
    /// <returns>The 8-bit value, from 0 to 255.</returns>
    internal static byte Narrow(ushort value)
    {
        return (byte)(((uint)value * 255u + 32_767u) / 65_535u);
    }

    /// <summary>Gets the samples of one row: <see cref="Width"/> × 4 of them, without the padding.</summary>
    /// <param name="y">The row, from 0 to <see cref="Height"/> − 1.</param>
    /// <returns>A span over the row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the surface.</exception>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal Span<ushort> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return Samples.Slice(checked(y * StrideSamples), checked(Width * SamplesPerPixel));
    }

    /// <summary>Sets every sample, padding included, to zero: transparent black.</summary>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal void Clear()
    {
        Samples.Clear();
    }

    /// <summary>Widens the pixels of an 8-bit surface of the same size into this surface.</summary>
    /// <param name="source">The surface to read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    /// <exception cref="ObjectDisposedException">Either surface was returned.</exception>
    internal void CopyFrom(Surface source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ThrowIfSizeDiffers(source.Width, source.Height, nameof(source));
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> from = source.GetRow(y);
            Span<ushort> to = GetRow(y);
            for (int i = 0; i < from.Length; i++)
            {
                to[i] = Widen(from[i]);
            }
        }
    }

    /// <summary>Narrows the pixels of this surface into an 8-bit surface of the same size.</summary>
    /// <param name="destination">The surface to write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    /// <exception cref="ObjectDisposedException">Either surface was returned.</exception>
    internal void CopyTo(Surface destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ThrowIfSizeDiffers(destination.Width, destination.Height, nameof(destination));
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<ushort> from = GetRow(y);
            Span<byte> to = destination.GetRow(y);
            for (int i = 0; i < from.Length; i++)
            {
                to[i] = Narrow(from[i]);
            }
        }
    }

    /// <summary>Returns the samples to the pool and releases their bytes from the budget. Only the first call has an effect.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _buffer.Dispose();
        _owner.OnReturned(this, checked(_buffer.Length * 2L));
    }

    private void ThrowIfSizeDiffers(int width, int height, string paramName)
    {
        if (width != Width || height != Height)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The surface is {width} × {height} pixels, but this one is {Width} × {Height}."),
                paramName);
        }
    }
}
