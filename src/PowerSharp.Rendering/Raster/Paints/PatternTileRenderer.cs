// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;
using System.Runtime.InteropServices;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Renders the tile of a <see cref="PatternPaint"/> into a surface of whole device pixels and keeps the tiles of a page (spec 25 section
/// 4.7, FR-RAS-137, T25.03.07): the tile sub-list is drawn once per (paint, device tile size) through the command executor with
/// <c>DrawList</c> semantics, or the tile image is materialized at that size.
/// </summary>
/// <remarks>
/// <para>
/// <b>Tile size.</b> The device size of a tile is its tile-space size times the length of the device image of a unit step along the tile
/// axes, rounded half up to whole pixels with a minimum of 1 (<see cref="RoundTileSize"/>), so the scale of a tile changes by at most half
/// a pixel; a tile that is smaller than half a pixel is the one case that changes more, because a tile has at least one pixel. The tile
/// surface is rendered with the matrix that maps the tile rectangle exactly onto <c>[0, width] × [0, height]</c>, mirrored on an axis whose
/// device scale is negative.
/// </para>
/// <para>
/// <b>Cache.</b> The tiles are keyed by the content (sub-list or image) and rectangle of the pattern, the device size and the mirroring
/// of the two axes, so patterns that differ only in their transform share a tile, and live until the page ends (<see cref="Dispose"/>), so a pattern that fills several shapes renders its tile once.
/// Their pixels are rented from the surface pool of the render and so count against <c>MemoryBudgetBytes</c>; once the tiles that are
/// kept would exceed <see cref="MaxCachedBytes"/>, the ones that are kept are returned before another is rented. A shader never outlives
/// the command that created it, so no shader holds a tile that is returned this way.
/// </para>
/// <para>
/// <b>Limits.</b> A tile whose device size has a side above <see cref="RasterLimits.MaxRenderDimension"/> or more pixels than
/// <see cref="RasterLimits.MaxRasterLayerPixels"/> is not rendered: the paint draws nothing and <c>PS2502</c> reports the size. A tile
/// image that cannot be had (no materializer in the context, or an image resource that is not an <see cref="ImageResource"/>) makes the
/// paint draw nothing and reports <c>PS2504</c>. The renderer belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class PatternTileRenderer : IDisposable
{
    /// <summary>The most bytes of tile surfaces that one page keeps: 64 MiB.</summary>
    internal const long MaxCachedBytes = 64L * 1024 * 1024;

    private readonly Dictionary<TileKey, PatternTile> _tiles = [];
    private long _cachedBytes;

    /// <summary>Gets the number of tiles that were rendered or materialized.</summary>
    internal int Renders { get; private set; }

    /// <summary>Gets the number of requests that the cache served.</summary>
    internal int Hits { get; private set; }

    /// <summary>Gets the number of tiles that are kept.</summary>
    internal int CachedCount => _tiles.Count;

    /// <summary>Rounds the device extent of a tile to whole pixels: half up, at least 1.</summary>
    /// <param name="deviceExtent">The extent in device pixels; finite, not above <see cref="int.MaxValue"/> − 1.</param>
    /// <returns>The size in pixels. For an extent of at least 0.5 it differs from <paramref name="deviceExtent"/> by at most 0.5.</returns>
    internal static int RoundTileSize(double deviceExtent)
    {
        return (int)Math.Max(1.0, Math.Floor(deviceExtent + 0.5));
    }

    /// <summary>
    /// Gets the matrix that maps tile space onto a tile surface of <paramref name="width"/> × <paramref name="height"/> pixels: the tile
    /// rectangle onto the whole surface, mirrored along an axis when asked.
    /// </summary>
    /// <param name="tileRect">The tile rectangle in tile space.</param>
    /// <param name="width">The width of the surface in pixels.</param>
    /// <param name="height">The height of the surface in pixels.</param>
    /// <param name="flipX"><see langword="true"/> to mirror the horizontal axis.</param>
    /// <param name="flipY"><see langword="true"/> to mirror the vertical axis.</param>
    /// <returns>The matrix, in the row-vector convention.</returns>
    internal static Matrix3x2 TileToSurface(RectangleF tileRect, int width, int height, bool flipX, bool flipY)
    {
        double kx = width / (double)tileRect.Width;
        double ky = height / (double)tileRect.Height;
        double x0 = tileRect.X;
        double y0 = tileRect.Y;
        return new Matrix3x2(
            (float)(flipX ? -kx : kx),
            0f,
            0f,
            (float)(flipY ? -ky : ky),
            (float)(flipX ? width + (x0 * kx) : -(x0 * kx)),
            (float)(flipY ? height + (y0 * ky) : -(y0 * ky)));
    }

    /// <summary>Gets the tile of a pattern at a device size, rendering it when the page has none yet.</summary>
    /// <param name="context">The context of the render that needs the tile; the tile is rendered with its page, limits and budget.</param>
    /// <param name="paint">The pattern.</param>
    /// <param name="width">The device width of the tile in pixels; at least 1.</param>
    /// <param name="height">The device height of the tile in pixels; at least 1.</param>
    /// <param name="flipX"><see langword="true"/> when the device scale of the horizontal axis is negative.</param>
    /// <param name="flipY"><see langword="true"/> when the device scale of the vertical axis is negative.</param>
    /// <param name="tile">The tile when the method returns <see langword="true"/>; <see langword="null"/> otherwise.</param>
    /// <returns><see langword="false"/> when the pattern draws nothing: its tile image or sub-list cannot be had (reported), or the tile is too large (reported).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tile does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the tile was drawn.</exception>
    internal bool TryGetTile(RenderContext context, PatternPaint paint, int width, int height, bool flipX, bool flipY, out PatternTile? tile)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        tile = null;
        DisplayList? page = context.Page;
        if (page is null)
        {
            return false;
        }

        if (!FitsLimits(context, paint, width, height))
        {
            return false;
        }

        var key = new TileKey(paint.TileSubList, paint.TileImage, paint.TileRect, width, height, flipX, flipY);
        if (_tiles.TryGetValue(key, out PatternTile? cached))
        {
            Hits++;
            tile = cached;
            return true;
        }

        long bytes = checked((long)width * height * Surface.BytesPerPixel);
        if (_cachedBytes + bytes > MaxCachedBytes)
        {
            Clear();
        }

        PatternTile? created = paint.TileSubList is { } subList
            ? RenderSubList(context, page, paint, subList, width, height, flipX, flipY)
            : MaterializeImage(context, page, paint, width, height, flipX, flipY);
        if (created is null)
        {
            return false;
        }

        _tiles.Add(key, created);
        _cachedBytes += bytes;
        Renders++;
        tile = created;
        return true;
    }

    /// <summary>Returns every tile surface to the pool.</summary>
    public void Dispose()
    {
        Clear();
    }

    private void Clear()
    {
        foreach (PatternTile tile in _tiles.Values)
        {
            tile.Surface.Dispose();
        }

        _tiles.Clear();
        _cachedBytes = 0;
    }

    private static bool FitsLimits(RenderContext context, PatternPaint paint, int width, int height)
    {
        RasterLimits limits = context.Limits;
        long pixels = (long)width * height;
        if (width <= limits.MaxRenderDimension && height <= limits.MaxRenderDimension && pixels <= limits.MaxRasterLayerPixels)
        {
            return true;
        }

        ReportTooLarge(context, paint, width, height, pixels);
        return false;
    }

    // Draws the tile sub-list into a fresh surface with the matrix of the tile, through the executor, as a DrawList of the sub-list
    // under that matrix would.
    private static PatternTile? RenderSubList(
        RenderContext context,
        DisplayList page,
        PatternPaint paint,
        PowerSharp.Graphics.Resources.SubListId subList,
        int width,
        int height,
        bool flipX,
        bool flipY)
    {
        if (!page.Resources.SubLists.TryGet(subList, out _))
        {
            return null;
        }

        Surface surface = context.Surfaces.Rent(width, height);
        bool done = false;
        try
        {
            Matrix3x2 transform = TileToSurface(paint.TileRect, width, height, flipX, flipY);
            var tileContext = new RenderContext(
                context.Surfaces,
                surface,
                context.Budget,
                context.Limits,
                context.Diagnostics,
                transform,
                context.Antialias,
                context.InterpolationOverride,
                context.Simd,
                context.Cancellation)
            {
                ImageMaterializer = context.ImageMaterializer,
                SharedImages = context.Images ??= new Images.ImageSource(),
            };
            new CommandExecutor().RenderSubList(page, subList, tileContext);
            var tile = PatternTile.Scan(surface);
            done = true;
            return tile;
        }
        finally
        {
            if (!done)
            {
                surface.Dispose();
            }
        }
    }

    // Asks the materializer for the tile image at the device size of the tile and scales the result onto the tile surface.
    private static PatternTile? MaterializeImage(
        RenderContext context,
        DisplayList page,
        PatternPaint paint,
        int width,
        int height,
        bool flipX,
        bool flipY)
    {
        if (paint.TileImage is not { } id
            || !page.Resources.Images.TryGet(id, out object? resource)
            || resource is not ImageResource image
            || context.ImageMaterializer is null)
        {
            ReportImageUnavailable(context, paint);
            return null;
        }

        // The page's image source reports a failed materialization; the pattern then draws nothing.
        if ((context.Images ??= new Images.ImageSource()).Get(context, image, id, new Size2I(width, height)) is not { } materialized)
        {
            return null;
        }

        MaterializedImage pixels = materialized.Pixels;
        Surface surface = context.Surfaces.Rent(width, height);
        bool done = false;
        try
        {
            ScaleOnto(pixels, surface, flipX, flipY);
            var tile = PatternTile.Scan(surface);
            done = true;
            return tile;
        }
        finally
        {
            if (!done)
            {
                surface.Dispose();
            }
        }
    }

    // Copies a materialized image onto a surface of another size: a plain copy when the sizes are equal, otherwise a bilinear resample
    // at the pixel centres with 8-bit weights and wrap addressing, so that the tile is seamless like the reference tile source. The
    // weights are integers, so a colour channel never exceeds the alpha of its pixel.
    private static void ScaleOnto(MaterializedImage source, Surface target, bool flipX, bool flipY)
    {
        ReadOnlySpan<byte> pixels = source.Pixels;
        int sourceWidth = source.Size.Width;
        int sourceHeight = source.Size.Height;
        int stride = source.Stride;
        int width = target.Width;
        int height = target.Height;
        if (sourceWidth == width && sourceHeight == height)
        {
            for (int row = 0; row < height; row++)
            {
                ReadOnlySpan<byte> from = pixels.Slice((flipY ? height - 1 - row : row) * stride, width * Surface.BytesPerPixel);
                Span<byte> to = target.GetRow(row)[..(width * Surface.BytesPerPixel)];
                from.CopyTo(to);
                if (flipX)
                {
                    MemoryMarshal.Cast<byte, uint>(to).Reverse();
                }
            }

            return;
        }

        Resample(pixels, stride, sourceWidth, sourceHeight, target, flipX, flipY);
    }

    // The bilinear resample in two steps that give the bytes of the direct formula: each source row is interpolated horizontally once
    // for all the output rows that read it, with the two source columns and the weight of every output column computed once, and an
    // output row that reads the same two rows with the same weight as the row before it is a copy of that row.
    private static void Resample(ReadOnlySpan<byte> pixels, int stride, int sourceWidth, int sourceHeight, Surface target, bool flipX, bool flipY)
    {
        int width = target.Width;
        int height = target.Height;
        int samples = checked(width * Surface.BytesPerPixel);
        int[] columns = ArrayPool<int>.Shared.Rent(checked(width * 3));
        int[] upper = ArrayPool<int>.Shared.Rent(samples);
        int[] lower = ArrayPool<int>.Shared.Rent(samples);
        try
        {
            for (int column = 0; column < width; column++)
            {
                int outColumn = flipX ? width - 1 - column : column;
                double x = ((outColumn + 0.5) * sourceWidth / width) - 0.5;
                double fx = Math.Floor(x);
                columns[column * 3] = Wrap((int)fx, sourceWidth) * Surface.BytesPerPixel;
                columns[(column * 3) + 1] = Wrap((int)fx + 1, sourceWidth) * Surface.BytesPerPixel;
                columns[(column * 3) + 2] = (int)Math.Floor(((x - fx) * 256.0) + 0.5);
            }

            (int upperRow, int lowerRow) = (-1, -1);
            (int Top, int Bottom, int Weight) previous = (-1, -1, -1);
            for (int row = 0; row < height; row++)
            {
                int outRow = flipY ? height - 1 - row : row;
                double y = ((outRow + 0.5) * sourceHeight / height) - 0.5;
                double fy = Math.Floor(y);
                int wy = (int)Math.Floor(((y - fy) * 256.0) + 0.5);
                int y0 = Wrap((int)fy, sourceHeight);
                int y1 = Wrap((int)fy + 1, sourceHeight);
                Span<byte> destination = target.GetRow(row)[..samples];
                if (previous == (y0, y1, wy))
                {
                    target.GetRow(row - 1)[..samples].CopyTo(destination);
                    continue;
                }

                previous = (y0, y1, wy);

                // Moving down by one source row, the lower row becomes the upper one.
                if (y0 == lowerRow || y1 == upperRow)
                {
                    (upper, lower) = (lower, upper);
                    (upperRow, lowerRow) = (lowerRow, upperRow);
                }

                if (y0 != upperRow)
                {
                    Interpolate(pixels.Slice(y0 * stride, sourceWidth * Surface.BytesPerPixel), columns, upper.AsSpan(0, samples));
                    upperRow = y0;
                }

                if (y1 != lowerRow)
                {
                    Interpolate(pixels.Slice(y1 * stride, sourceWidth * Surface.BytesPerPixel), columns, lower.AsSpan(0, samples));
                    lowerRow = y1;
                }

                Mix(upper.AsSpan(0, samples), lower.AsSpan(0, samples), wy, destination);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(columns);
            ArrayPool<int>.Shared.Return(upper);
            ArrayPool<int>.Shared.Return(lower);
        }
    }

    // One source row resampled to the output columns: the samples times 256.
    private static void Interpolate(ReadOnlySpan<byte> source, int[] columns, Span<int> output)
    {
        for (int o = 0, c = 0; o < output.Length; o += Surface.BytesPerPixel, c += 3)
        {
            int left = columns[c];
            int right = columns[c + 1];
            int weight = columns[c + 2];
            for (int channel = 0; channel < Surface.BytesPerPixel; channel++)
            {
                output[o + channel] = (source[left + channel] * (256 - weight)) + (source[right + channel] * weight);
            }
        }
    }

    private static void Mix(ReadOnlySpan<int> upper, ReadOnlySpan<int> lower, int weight, Span<byte> destination)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var round = Vector128.Create(32768);
            for (; i <= destination.Length - 16; i += 16)
            {
                Vector128<int> a = ((Vector128.Create(upper.Slice(i, 4)) * (256 - weight)) + (Vector128.Create(lower.Slice(i, 4)) * weight) + round) >> 16;
                Vector128<int> b = ((Vector128.Create(upper.Slice(i + 4, 4)) * (256 - weight)) + (Vector128.Create(lower.Slice(i + 4, 4)) * weight) + round) >> 16;
                Vector128<int> c = ((Vector128.Create(upper.Slice(i + 8, 4)) * (256 - weight)) + (Vector128.Create(lower.Slice(i + 8, 4)) * weight) + round) >> 16;
                Vector128<int> d = ((Vector128.Create(upper.Slice(i + 12, 4)) * (256 - weight)) + (Vector128.Create(lower.Slice(i + 12, 4)) * weight) + round) >> 16;
                Vector128.Narrow(Vector128.Narrow(a, b), Vector128.Narrow(c, d)).AsByte().CopyTo(destination[i..]);
            }
        }

        for (; i < destination.Length; i++)
        {
            destination[i] = (byte)(((upper[i] * (256 - weight)) + (lower[i] * weight) + 32768) >> 16);
        }
    }
    private static int Wrap(int index, int size)
    {
        int r = index % size;
        return r < 0 ? r + size : r;
    }

    private static void ReportTooLarge(RenderContext context, PatternPaint paint, int width, int height, long pixels)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RasterLayerLimitReached;
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page!.Info.Index;
        bool tooWide = width > context.Limits.MaxRenderDimension || height > context.Limits.MaxRenderDimension;
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("limit", tooWide ? nameof(RasterLimits.MaxRenderDimension) : nameof(RasterLimits.MaxRasterLayerPixels)),
                new KeyValuePair<string, string>("configured", MessageText.Invariant(tooWide ? context.Limits.MaxRenderDimension : context.Limits.MaxRasterLayerPixels)),
                new KeyValuePair<string, string>("observed", MessageText.Invariant(tooWide ? Math.Max(width, height) : pixels)),
                new KeyValuePair<string, string>("tile", MessageText.Invariant(width) + "x" + MessageText.Invariant(height)),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", "pattern skipped"),
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|Pattern|", paint.GetHashCode().ToString("x8", System.Globalization.CultureInfo.InvariantCulture)),
            elementRef: context.State.ElementRef);
    }

    private static void ReportImageUnavailable(RenderContext context, PatternPaint paint)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageMaterializationFailed;
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page!.Info.Index;
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("reason", context.ImageMaterializer is null ? "no image materializer" : "no image resource"),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", "pattern skipped"),
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|PatternImage|", paint.GetHashCode().ToString("x8", System.Globalization.CultureInfo.InvariantCulture)),
            elementRef: context.State.ElementRef);
    }

    // What a tile surface depends on: its content, the rectangle that is mapped onto it, its size and its mirroring. The transform of the
    // pattern is not part of it, so paints that differ only in their transform share the tile.
    private readonly record struct TileKey(
        PowerSharp.Graphics.Resources.SubListId? SubList,
        PowerSharp.Graphics.Resources.ImageId? Image,
        RectangleF TileRect,
        int Width,
        int Height,
        bool FlipX,
        bool FlipY);
}

/// <summary>A rendered pattern tile: its surface and what a scan of its alpha found.</summary>
internal sealed class PatternTile
{
    private PatternTile(Surface surface, bool isOpaque, bool isEmpty)
    {
        Surface = surface;
        IsOpaque = isOpaque;
        IsEmpty = isEmpty;
    }

    /// <summary>Gets the surface of the tile, premultiplied RGBA8, whose size is the device size of the tile.</summary>
    internal Surface Surface { get; }

    /// <summary>Gets a value that tells whether every pixel of the tile has alpha 255.</summary>
    internal bool IsOpaque { get; }

    /// <summary>Gets a value that tells whether every pixel of the tile has alpha 0, so that the pattern draws nothing.</summary>
    internal bool IsEmpty { get; }

    /// <summary>Scans the alpha channel of a surface that was just drawn.</summary>
    /// <param name="surface">The tile surface.</param>
    /// <returns>The tile.</returns>
    internal static PatternTile Scan(Surface surface)
    {
        bool opaque = true;
        bool empty = true;
        for (int y = 0; y < surface.Height; y++)
        {
            ReadOnlySpan<byte> row = surface.GetRow(y);
            for (int i = 3; i < row.Length; i += Surface.BytesPerPixel)
            {
                byte alpha = row[i];
                opaque &= alpha == 255;
                empty &= alpha == 0;
            }
        }

        return new PatternTile(surface, opaque, empty);
    }
}
