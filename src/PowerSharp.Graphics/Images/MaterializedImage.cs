// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// The decoded, cropped and effect-processed pixels of an <see cref="ImageResource"/>: premultiplied sRGB RGBA8 in a pooled buffer
/// (spec 03 section 4.6, FR-DLS-053).
/// </summary>
/// <remarks>
/// <para>
/// Pixels are stored row by row from the top; a pixel is four bytes in the order red, green, blue, alpha, and the color channels are
/// premultiplied by alpha (spec 03 section 6.2). Row <c>y</c> starts at <c>y * <see cref="Stride"/></c>; <see cref="Stride"/> is at least
/// four times the width, and the bytes of a row after the last pixel are padding with no meaning.
/// </para>
/// <para>
/// An image owns a <see cref="RentedBuffer{T}"/> of the memory budget of its operation and returns it to the pool when it is disposed. The
/// pixels are read-only so that one buffer can serve many readers: <see cref="MaterializationCache"/> hands out a separate
/// <see cref="MaterializedImage"/> to each caller, all backed by the same buffer, and the buffer goes back to the pool when the cache has
/// dropped it and the last of them is disposed. Disposing an image that is a copy of another does not affect the others. After disposal
/// <see cref="Pixels"/> and <see cref="Memory"/> throw <see cref="ObjectDisposedException"/> instead of exposing a buffer that another
/// renter may own; <see cref="Size"/> and <see cref="Stride"/> stay readable. <see cref="Dispose"/> may be called more than once and from
/// any thread. Reading the pixels from several threads is safe.
/// </para>
/// </remarks>
public sealed class MaterializedImage : IDisposable
{
    private readonly SharedPixels _shared;
    private int _disposed;

    /// <summary>Wraps the pixels that a materializer has written into a rented buffer; the image takes over the buffer.</summary>
    /// <param name="pixels">The rented buffer that holds the pixels. It must hold at least <paramref name="stride"/> times the height of <paramref name="size"/> bytes. It belongs to the image once this constructor returns; when the constructor throws it still belongs to the caller.</param>
    /// <param name="size">The size in pixels; both components greater than zero.</param>
    /// <param name="stride">The distance in bytes between the starts of two rows; at least four times the width.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pixels"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="size"/> has a component that is zero or negative, <paramref name="stride"/> is less than four times the width, or
    /// <paramref name="pixels"/> is shorter than the image needs.
    /// </exception>
    /// <exception cref="ObjectDisposedException"><paramref name="pixels"/> was returned to its pool.</exception>
    public MaterializedImage(RentedBuffer<byte> pixels, Size2I size, int stride)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (size.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "A materialized image has at least one pixel in each direction.");
        }

        long minimumStride = 4L * size.Width;
        if (stride < minimumStride)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), stride, string.Create(CultureInfo.InvariantCulture, $"The stride must be at least four times the width, {minimumStride}."));
        }

        long needed = (long)stride * size.Height;
        if (pixels.Length < needed)
        {
            throw new ArgumentOutOfRangeException(nameof(pixels), pixels.Length, string.Create(CultureInfo.InvariantCulture, $"The buffer must hold at least {needed} bytes, the stride times the height."));
        }

        // The array of a returned buffer is not available; this also rejects a buffer that was disposed.
        long heldBytes = pixels.Array.LongLength;
        _shared = new SharedPixels(pixels, heldBytes);
        Size = size;
        Stride = stride;
    }

    private MaterializedImage(SharedPixels shared, Size2I size, int stride)
    {
        _shared = shared;
        Size = size;
        Stride = stride;
    }

    /// <summary>Gets the size in pixels.</summary>
    public Size2I Size { get; }

    /// <summary>Gets the distance in bytes between the starts of two rows; at least four times the width.</summary>
    public int Stride { get; }

    /// <summary>Gets the number of bytes of the pixel data, <see cref="Stride"/> times the height.</summary>
    public long ByteCount => (long)Stride * Size.Height;

    /// <summary>Gets a value that tells whether the image was disposed.</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Gets the pixels: <see cref="ByteCount"/> bytes, premultiplied RGBA8, row by row from the top.</summary>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public ReadOnlySpan<byte> Pixels
    {
        get
        {
            ThrowIfDisposed();
            return _shared.Buffer.Span[..checked((int)ByteCount)];
        }
    }

    /// <summary>Gets the pixels as memory, with the contents of <see cref="Pixels"/>.</summary>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public ReadOnlyMemory<byte> Memory
    {
        get
        {
            ThrowIfDisposed();
            return _shared.Buffer.Memory[..checked((int)ByteCount)];
        }
    }

    /// <summary>Gets the bytes of the rented array behind the image, which is what the memory budget is charged for; the cache bounds this number.</summary>
    internal long HeldBytes => _shared.HeldBytes;

    /// <summary>Releases this image; the pixel buffer goes back to the pool when no copy of the image is left. Later calls do nothing.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _shared.Release();
        }
    }

    /// <summary>Formats the image for debugging, with the invariant culture.</summary>
    /// <returns>For example <c>MaterializedImage 512 x 256, stride 2048</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"MaterializedImage {Size}, stride {Stride}{(IsDisposed ? ", disposed" : string.Empty)}");
    }

    /// <summary>Creates another image over the same pixel buffer, which the buffer outlives until both are disposed.</summary>
    /// <returns>The new image.</returns>
    /// <exception cref="ObjectDisposedException">This image was disposed.</exception>
    internal MaterializedImage Share()
    {
        ThrowIfDisposed();
        _shared.Retain();
        return new MaterializedImage(_shared, Size, Stride);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
    }

    /// <summary>The pixel buffer and the number of images that use it; the last release returns the buffer.</summary>
    private sealed class SharedPixels
    {
        private int _references = 1;

        public SharedPixels(RentedBuffer<byte> buffer, long heldBytes)
        {
            Buffer = buffer;
            HeldBytes = heldBytes;
        }

        public RentedBuffer<byte> Buffer { get; }

        public long HeldBytes { get; }

        public void Retain()
        {
            int current = Volatile.Read(ref _references);
            while (true)
            {
                ObjectDisposedException.ThrowIf(current <= 0, typeof(MaterializedImage));

                int seen = Interlocked.CompareExchange(ref _references, current + 1, current);
                if (seen == current)
                {
                    return;
                }

                current = seen;
            }
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _references) == 0)
            {
                Buffer.Dispose();
            }
        }
    }
}
