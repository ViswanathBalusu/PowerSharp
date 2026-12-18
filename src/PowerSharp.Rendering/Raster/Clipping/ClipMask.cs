// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Clipping;

/// <summary>
/// An 8-bit coverage mask over a rectangle of device pixels: the clip of a path that is not a rectangle on whole pixels (spec 25 section
/// 4.4, FR-RAS-072, FR-RAS-074, T25.01.07). Its pixels are rented from the <see cref="SurfacePool"/> of the render, so they count against
/// <c>MemoryBudgetBytes</c> and go back with the pool.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bounds.</b> The mask covers exactly <see cref="Bounds"/>, which the clip stack sets to the device bounds of the clip path rounded
/// outward and cut to the clip it is nested in, and nothing outside them: a pixel outside <see cref="Bounds"/> has coverage 0. Rows are
/// <see cref="Width"/> bytes apart, without padding, and the first byte of a row is the pixel at column <see cref="Left"/>.
/// </para>
/// <para>
/// <b>Nesting.</b> A mask that is built inside another mask holds the product of its own coverage and the coverage of the outer mask,
/// <c>div255(inner × outer)</c> with the exact rounding of <see cref="Div255"/> (two 50% masks, 128 each, give 64). The mask of the innermost
/// clip is therefore the whole clip: a draw multiplies its coverage by that one mask and never by the outer ones.
/// </para>
/// <para>
/// <b>Use.</b> <see cref="Apply"/> multiplies the spans of one row of a fill by the mask, so that the compositor sees the coverage that is
/// left (FR-RAS-072: "span coverage is multiplied by the active mask before compositing"). <see cref="Dispose"/> returns the pixels to the
/// pool and can be called more than once.
/// </para>
/// </remarks>
internal sealed class ClipMask : IDisposable
{
    private readonly SurfacePool _owner;
    private readonly RentedBuffer<byte> _buffer;
    private int _disposed;

    internal ClipMask(SurfacePool owner, RentedBuffer<byte> buffer, int left, int top, int width, int height)
    {
        _owner = owner;
        _buffer = buffer;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    /// <summary>Gets the first column of the mask.</summary>
    internal int Left { get; }

    /// <summary>Gets the first row of the mask.</summary>
    internal int Top { get; }

    /// <summary>Gets the width in pixels; at least 1.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels; at least 1.</summary>
    internal int Height { get; }

    /// <summary>Gets the column after the last column of the mask.</summary>
    internal int Right => Left + Width;

    /// <summary>Gets the row after the last row of the mask.</summary>
    internal int Bottom => Top + Height;

    /// <summary>Gets the pixels that the mask covers.</summary>
    internal RectClip Bounds => new(Left, Top, Right, Bottom);

    /// <summary>Gets the number of bytes of the mask: <see cref="Width"/> × <see cref="Height"/>.</summary>
    internal int Length => _buffer.Length;

    /// <summary>Gets a value that tells whether the mask was returned to the pool.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Gets every coverage byte, row after row.</summary>
    /// <exception cref="ObjectDisposedException">The mask was returned.</exception>
    internal Span<byte> Bytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _buffer.Span;
        }
    }

    /// <summary>Gets the coverage of one row.</summary>
    /// <param name="y">The row in device pixels, from <see cref="Top"/> up to but excluding <see cref="Bottom"/>.</param>
    /// <returns>A span of <see cref="Width"/> bytes; the first is the pixel at column <see cref="Left"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the mask.</exception>
    /// <exception cref="ObjectDisposedException">The mask was returned.</exception>
    internal Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(y, Top);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Bottom);
        return Bytes.Slice((y - Top) * Width, Width);
    }

    /// <summary>Gets the coverage of one pixel.</summary>
    /// <param name="x">The column in device pixels.</param>
    /// <param name="y">The row in device pixels.</param>
    /// <returns>The coverage from 0 to 255; 0 outside <see cref="Bounds"/>.</returns>
    /// <exception cref="ObjectDisposedException">The mask was returned.</exception>
    internal byte CoverageAt(int x, int y)
    {
        return x < Left || x >= Right || y < Top || y >= Bottom ? (byte)0 : GetRow(y)[x - Left];
    }

    /// <summary>
    /// Replaces the contents of <paramref name="output"/> with the spans of one row of a fill, each pixel's coverage multiplied by the mask:
    /// <c>div255(coverage × mask)</c>. Pixels outside the mask, and pixels where the product is 0, are left out.
    /// </summary>
    /// <param name="y">The row in device pixels.</param>
    /// <param name="spans">The spans of the fill in this row.</param>
    /// <param name="output">Receives the spans that are left; it is cleared first. Neighbouring pixels of equal coverage merge into one span.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The mask was returned.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The spans do not fit in the memory budget.</exception>
    internal void Apply(int y, ReadOnlySpan<CoverageSpan> spans, SpanList output)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Clear();
        if (y < Top || y >= Bottom)
        {
            return;
        }

        Span<byte> row = GetRow(y);
        foreach (CoverageSpan span in spans)
        {
            // 64-bit arithmetic: a damaged span cannot overflow.
            int start = (int)Math.Max((long)span.X, Left);
            int end = (int)Math.Min((long)span.X + span.Length, Right);
            for (int x = start; x < end; x++)
            {
                byte mask = row[x - Left];
                if (mask != 0)
                {
                    output.Add(x, 1, Div255.Multiply(span.Coverage, mask));
                }
            }
        }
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
