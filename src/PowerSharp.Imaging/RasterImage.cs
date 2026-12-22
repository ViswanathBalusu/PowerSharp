// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Internal;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using static PowerSharp.Imaging.Internal.PixelBufferPool;

namespace PowerSharp.Imaging;

/// <summary>
/// A decoded or generated raster image: <see cref="Height"/> rows of pixels in one <see cref="PixelFormat"/> (spec 14 section 3.5).
/// </summary>
/// <remarks>
/// <para>
/// The pixels are in one buffer that is rented from the buffer pool of the operation's <see cref="ResourceBudget"/>, so that they count
/// against <c>MemoryBudgetBytes</c> (FR-IMG-195, spec 05 section 3.3); <see cref="Dispose"/> returns it. A new image is cleared: every
/// sample, and the padding bytes at the end of each row, is zero. Row <c>y</c> starts at byte <c>y × <see cref="Stride"/></c>; rows do
/// not overlap, and <see cref="GetRowSpan"/> exposes the pixels of one row without its padding. The pixels are top-down: row 0 is the
/// top row.
/// </para>
/// <para>
/// An image is not thread-safe: one thread writes its rows, and the image is shared only after that, read-only.
/// </para>
/// </remarks>
public sealed partial class RasterImage : IDisposable
{
    /// <summary>The resolution that an image states when the file states none or states a value outside 1 to 100,000 (spec 14 section 6.1).</summary>
    private const double DefaultDpi = 96.0;

    private const double MinimumDpi = 1.0;

    private const double MaximumDpi = 100_000.0;

    private readonly PixelBuffer _pixels;
    private readonly ResourceBudget? _ownedBudget;
    private readonly int _rowBytes;
    private int _disposed;

    private RasterImage(PixelBuffer pixels, ResourceBudget? ownedBudget, int width, int height, PixelFormat format, int stride, int rowBytes)
    {
        _pixels = pixels;
        _ownedBudget = ownedBudget;
        Width = width;
        Height = height;
        PixelFormat = format;
        Stride = stride;
        _rowBytes = rowBytes;
    }

    /// <summary>Gets the width in pixels; at least 1.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels, which is the number of rows; at least 1.</summary>
    public int Height { get; }

    /// <summary>Gets the layout of the pixels.</summary>
    public PixelFormat PixelFormat { get; }

    /// <summary>Gets the distance in bytes between the starts of two rows: the bytes of a row rounded up to <see cref="PixelFormatExtensions.StrideAlignment"/>.</summary>
    public int Stride { get; }

    /// <summary>Gets the horizontal resolution in dots per inch; 96 when the source states none.</summary>
    public double DpiX { get; private set; } = DefaultDpi;

    /// <summary>Gets the vertical resolution in dots per inch; 96 when the source states none.</summary>
    public double DpiY { get; private set; } = DefaultDpi;

    /// <summary>
    /// Gets the ICC profile that describes the colours of the pixels, or <see langword="null"/> for sRGB.
    /// </summary>
    public IccProfile? Profile { get; private set; }

    /// <summary>Gets what the source file states besides the pixels; <see cref="ImageMetadata.Empty"/> when it states nothing.</summary>
    public ImageMetadata Metadata { get; private set; } = ImageMetadata.Empty;

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> returned the pixel buffer.</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Gets the length of the pixel buffer in bytes: <see cref="Stride"/> times <see cref="Height"/>.</summary>
    internal int BufferLength => _pixels.Length;

    /// <summary>
    /// Creates a cleared image whose pixels are charged against a budget of its own: the limits of <see cref="ResourceLimits.Server"/>
    /// without a time limit. The budget goes away with the image. Code that works under the budget of an operation passes it to
    /// <see cref="Create(int, int, PixelFormat, ResourceBudget)"/>.
    /// </summary>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <param name="format">The pixel format.</param>
    /// <returns>The image; dispose it to return its buffer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is below 1, or <paramref name="format"/> is not a defined value.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The pixels do not fit in <c>MemoryBudgetBytes</c> or in one array.</exception>
    public static RasterImage Create(int width, int height, PixelFormat format)
    {
        var budget = new ResourceBudget(
            ResourceLimits.Server with { MaxDuration = null },
            new DiagnosticsReporter(DiagnosticsSinks.Null),
            CancellationToken.None);
        try
        {
            return Allocate(PixelBufferPool.For(budget), budget, width, height, format);
        }
        catch
        {
            budget.Dispose();
            throw;
        }
    }

    /// <summary>Creates a cleared image with a resolution, which the encoders write into the file.</summary>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <param name="format">The pixel format.</param>
    /// <param name="dpiX">The horizontal resolution in dots per inch; a value outside 1 to 100,000 counts as not given.</param>
    /// <param name="dpiY">The vertical resolution. When one of the two is not given it takes the other; when neither is, both are 96.</param>
    /// <param name="budget">The budget of the operation that the pixels are charged to, which the image does not dispose, or <see langword="null"/> for a budget of its own.</param>
    /// <returns>The image; dispose it to return its buffer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is below 1, or <paramref name="format"/> is not a defined value.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The pixels exceed <c>MemoryBudgetBytes</c> (PS0511 is reported first).</exception>
    public static RasterImage Create(int width, int height, PixelFormat format, double dpiX, double dpiY, ResourceBudget? budget)
    {
        RasterImage image = budget is null ? Create(width, height, format) : Create(width, height, format, budget);
        image.SetDpi(dpiX, dpiY);
        return image;
    }

    /// <summary>
    /// Creates a cleared image whose pixels are charged against <c>MemoryBudgetBytes</c> of an operation's budget; disposing the image
    /// releases them.
    /// </summary>
    /// <param name="width">The width in pixels; at least 1.</param>
    /// <param name="height">The height in pixels; at least 1.</param>
    /// <param name="format">The pixel format.</param>
    /// <param name="budget">The budget of the operation that creates the image. The image does not dispose it.</param>
    /// <returns>The image; dispose it to return its buffer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is below 1, or <paramref name="format"/> is not a defined value.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The pixels, with the buffers that the budget holds already, exceed <c>MemoryBudgetBytes</c>, or they do not fit in one array
    /// (PS0511 is reported first).
    /// </exception>
    public static RasterImage Create(int width, int height, PixelFormat format, ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        return Allocate(PixelBufferPool.For(budget), null, width, height, format);
    }

    /// <summary>Gets the pixels of one row, without the padding at its end.</summary>
    /// <param name="y">The row, from 0 (the top row) to <see cref="Height"/> minus 1.</param>
    /// <returns>A span over the row in the buffer of the image: writing it changes the image and no other row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the image.</exception>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public Span<byte> GetRowSpan(int y)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _pixels.Span.Slice(y * Stride, _rowBytes);
    }

    /// <summary>Returns the pixel buffer to the pool and releases its bytes from the budget. Only the first call has an effect.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _pixels.Dispose();
        _ownedBudget?.Dispose();
    }

    /// <summary>
    /// Sets the resolution from what the source states. A value that is not finite or is outside 1 to 100,000 is unspecified, which
    /// is 96 (spec 14 section 6.1); an unspecified axis takes the value of the other axis.
    /// </summary>
    internal void SetDpi(double dpiX, double dpiY)
    {
        bool xSpecified = IsSpecifiedDpi(dpiX);
        bool ySpecified = IsSpecifiedDpi(dpiY);
        DpiX = xSpecified ? dpiX : (ySpecified ? dpiY : DefaultDpi);
        DpiY = ySpecified ? dpiY : (xSpecified ? dpiX : DefaultDpi);
    }

    /// <summary>Sets the colour profile; <see langword="null"/> means sRGB.</summary>
    internal void SetProfile(IccProfile? profile)
    {
        Profile = profile;
    }

    /// <summary>Sets what the source file states besides the pixels.</summary>
    internal void SetMetadata(ImageMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        Metadata = metadata;
    }

    private static bool IsSpecifiedDpi(double dpi)
    {
        return double.IsFinite(dpi) && dpi >= MinimumDpi && dpi <= MaximumDpi;
    }

    private static RasterImage Allocate(PixelBufferPool pool, ResourceBudget? ownedBudget, int width, int height, PixelFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        long stride = format.GetStride(width);
        long rowBytes = format.GetRowBytes(width);
        long length = stride > long.MaxValue / height ? long.MaxValue : stride * height;

        // A stride above int.MaxValue cannot be an array length either, so the one check says it: the call below reports it.
        PixelBuffer pixels = pool.Rent(length);
        return new RasterImage(pixels, ownedBudget, width, height, format, (int)stride, (int)rowBytes);
    }
}
