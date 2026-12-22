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
/// <b>Window.</b> A surface can keep the pixels of a part of itself only, its <see cref="Window"/>: the tile of a pattern of which a few
/// rows are visible, and the layers in it. Its coordinates are those of the whole surface, so what is drawn is the same as on a surface
/// that keeps every pixel; code clips to the window and reaches the pixels with <see cref="GetPixels"/>. <see cref="GetRow"/> is for
/// surfaces that keep whole rows from row 0 on. The window of an ordinary surface is the surface.
/// </para>
/// <para>
/// <see cref="Dispose"/> returns the array to the pool and releases its bytes from the budget; it can be called more than once. After
/// that, every member that reaches the pixels throws <see cref="ObjectDisposedException"/>.
/// </para>
/// </remarks>
internal sealed class Surface : IRasterSurface
{
    /// <summary>The bytes of one pixel: red, green, blue and alpha.</summary>
    internal const int BytesPerPixel = 4;

    private readonly SurfacePool _owner;
    private readonly RentedBuffer<byte> _buffer;
    private int _disposed;

    internal Surface(SurfacePool owner, RentedBuffer<byte> buffer, int width, int height, int strideBytes)
        : this(owner, buffer, width, height, new LayerRect(0, 0, width, height), strideBytes)
    {
    }

    internal Surface(SurfacePool owner, RentedBuffer<byte> buffer, int width, int height, LayerRect window, int strideBytes)
    {
        Window = window;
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

    int IRasterSurface.Width => Width;

    int IRasterSurface.Height => Height;

    /// <summary>Gets the part of the surface whose pixels are kept, never empty and inside the surface; the whole surface unless it was rented with a window.</summary>
    internal LayerRect Window { get; }

    /// <summary>Gets a value that tells whether the surface keeps a part of its pixels only.</summary>
    internal bool IsWindowed => Window.Width != Width || Window.Height != Height;

    /// <summary>
    /// Gets the distance in bytes between the starts of two rows: the width of <see cref="Window"/> × 4 rounded up to a multiple of
    /// <see cref="SurfacePool.RowAlignment"/>. The first row of the window starts at offset 0 of the buffer.
    /// </summary>
    internal int StrideBytes { get; }

    /// <summary>Gets the length of <see cref="Bytes"/>: <see cref="StrideBytes"/> × the height of <see cref="Window"/>.</summary>
    internal int Length => _buffer.Length;

    /// <summary>Gets a value that tells whether the pixels belong to another surface (<see cref="ViewWindow"/>).</summary>
    internal bool IsView { get; private init; }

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
    /// <exception cref="InvalidOperationException">The surface keeps a part of its pixels only (<see cref="IsWindowed"/>).</exception>
    internal Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        if (IsWindowed)
        {
            throw new InvalidOperationException("The surface keeps the pixels of its window only, not whole rows.");
        }

        return Bytes.Slice(checked(y * StrideBytes), checked(Width * BytesPerPixel));
    }

    Span<byte> IRasterSurface.GetRow(int y)
    {
        return GetRow(y);
    }

    /// <summary>Gets the pixels of a part of one row, which must lie inside <see cref="Window"/>.</summary>
    /// <param name="x">The first column, in the coordinates of the whole surface.</param>
    /// <param name="y">The row, in the coordinates of the whole surface.</param>
    /// <param name="count">The number of pixels.</param>
    /// <returns>A span over <paramref name="count"/> × 4 bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A pixel is outside the window.</exception>
    /// <exception cref="ObjectDisposedException">The surface was returned.</exception>
    internal Span<byte> GetPixels(int x, int y, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(y, Window.Top);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Window.Bottom);
        ArgumentOutOfRangeException.ThrowIfLessThan(x, Window.Left);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, Window.Right - x);
        return Bytes.Slice(checked(((y - Window.Top) * StrideBytes) + ((x - Window.Left) * BytesPerPixel)), checked(count * BytesPerPixel));
    }

    /// <summary>
    /// Gives a surface of the size of <see cref="Window"/> over the same pixels, for code that works on whole surfaces. It must not be
    /// used after this surface was returned, and disposing it returns nothing.
    /// </summary>
    /// <returns>The view, whose pixel (0, 0) is the first pixel of the window.</returns>
    internal Surface ViewWindow()
    {
        return new Surface(_owner, _buffer, Window.Width, Window.Height, StrideBytes) { IsView = true };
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
        for (int y = Window.Top; y < Window.Bottom; y++)
        {
            Span<byte> row = GetPixels(Window.Left, y, Window.Width);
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
        if (Interlocked.Exchange(ref _disposed, 1) != 0 || IsView)
        {
            return;
        }

        _buffer.Dispose();
        _owner.OnReturned(this, _buffer.Length);
    }
}
