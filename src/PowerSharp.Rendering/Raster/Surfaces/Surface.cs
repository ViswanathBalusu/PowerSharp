// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>
/// A premultiplied RGBA surface with 8 bits per channel, row-major, whose rows are a multiple of 64 bytes apart (spec 25 section 4.2,
/// FR-RAS-020). Its pixels are rented from the buffer pool of the session's <see cref="ResourceBudget"/> by a
/// <see cref="SurfacePool"/>.
/// </summary>
/// <remarks>
/// <para>
/// The channels of a pixel are in the order red, green, blue, alpha, and every colour channel is at most the alpha of its pixel.
/// A new surface is transparent black, so that its content does not depend on what the pooled array held before. The bytes between
/// the end of a row (<see cref="Width"/> × 4) and the next row (<see cref="StrideBytes"/>) are padding: they are cleared with the
/// surface and code never needs to write them.
/// </para>
/// <para>
/// <see cref="Dispose"/> returns the array to the pool and releases its bytes from the budget; it can be called more than once. After
/// that, every member that reaches the pixels throws <see cref="ObjectDisposedException"/>.
/// </para>
/// </remarks>
internal sealed class Surface : IDisposable
{
    /// <summary>The bytes of one pixel: red, green, blue and alpha.</summary>
    internal const int BytesPerPixel = 4;

    private readonly SurfacePool _owner;
    private readonly RentedBuffer<byte> _buffer;
    private int _disposed;

    internal Surface(SurfacePool owner, RentedBuffer<byte> buffer, int width, int height, int strideBytes)
    {
        _owner = owner;
        _buffer = buffer;
        Width = width;
        Height = height;
        StrideBytes = strideBytes;
    }

    /// <summary>Gets the width in pixels; at least 1.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels; at least 1.</summary>
    internal int Height { get; }

    /// <summary>
    /// Gets the distance in bytes between the starts of two rows: <see cref="Width"/> × 4 rounded up to a multiple of
    /// <see cref="SurfacePool.RowAlignment"/>. The first row starts at offset 0 of the buffer.
    /// </summary>
    internal int StrideBytes { get; }

    /// <summary>Gets the length of <see cref="Bytes"/>: <see cref="StrideBytes"/> × <see cref="Height"/>.</summary>
    internal int Length => _buffer.Length;

    /// <summary>Gets a value that tells whether the surface was returned to the pool.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Gets every byte of the surface, rows and padding included.</summary>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal Span<byte> Bytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _buffer.Span;
        }
    }

    /// <summary>Gets the pixels of one row: <see cref="Width"/> × 4 bytes, without the padding.</summary>
    /// <param name="y">The row, from 0 to <see cref="Height"/> − 1.</param>
    /// <returns>A span over the row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the surface.</exception>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return Bytes.Slice(checked(y * StrideBytes), checked(Width * BytesPerPixel));
    }

    /// <summary>Sets every byte, padding included, to zero: transparent black.</summary>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal void Clear()
    {
        Bytes.Clear();
    }

    /// <summary>Sets every pixel to one premultiplied colour.</summary>
    /// <param name="red">The red channel, at most <paramref name="alpha"/>.</param>
    /// <param name="green">The green channel, at most <paramref name="alpha"/>.</param>
    /// <param name="blue">The blue channel, at most <paramref name="alpha"/>.</param>
    /// <param name="alpha">The alpha channel.</param>
    /// <exception cref="ArgumentOutOfRangeException">A colour channel is above <paramref name="alpha"/>, which no premultiplied pixel can be.</exception>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal void Fill(byte red, byte green, byte blue, byte alpha)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(red, alpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(green, alpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blue, alpha);
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = GetRow(y);
            for (int i = 0; i < row.Length; i += BytesPerPixel)
            {
                row[i] = red;
                row[i + 1] = green;
                row[i + 2] = blue;
                row[i + 3] = alpha;
            }
        }
    }

    /// <summary>
    /// Hands the pixel buffer to the caller, who owns it from now on and disposes it: the surface is then disposed and its pool no longer
    /// tracks it, but the bytes stay charged to the budget until the caller disposes the buffer. The raster island renderer wraps the
    /// buffer of a finished island as a <c>MaterializedImage</c> this way, without copying the pixels (T25.06.01).
    /// </summary>
    /// <returns>The rented buffer: <see cref="Length"/> bytes, rows <see cref="StrideBytes"/> apart.</returns>
    /// <exception cref="ObjectDisposedException">The surface was returned or detached.</exception>
    internal RentedBuffer<byte> Detach()
    {
        ObjectDisposedException.ThrowIf(Interlocked.Exchange(ref _disposed, 1) != 0, this);
        _owner.OnReturned(this, _buffer.Length);
        return _buffer;
    }

    /// <summary>Returns the pixels to the pool and releases their bytes from the budget. Only the first call has an effect.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _buffer.Dispose();
        _owner.OnReturned(this, _buffer.Length);
    }
}
