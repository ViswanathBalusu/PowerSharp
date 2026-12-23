// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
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
/// <b>Visible part.</b> Of a tile of more than <see cref="TileCoverage.WholePixels"/> pixels only the parts that the surface can show are
/// rendered, each on a surface that keeps those pixels only (<see cref="Surface.Window"/>) and so with the pixels of the whole tile
/// (<see cref="TileCoverage"/>). A tile whose sub-list has a layer that cannot be drawn in parts (<see cref="TileReach"/>) is rendered
/// whole, and at a lower resolution, with <c>PS2502</c>, when it has more than <see cref="MaxWholePixels"/> pixels and more than four times
/// the pixels that are read. The layers in a tile count against <c>MaxRasterLayerPixels</c> together with those of the page, and a tile that would be drawn
/// more than <c>MaxRasterLayerDepth</c> sub-lists deep, tiles included, is skipped with <c>PS2502</c>.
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

    /// <summary>The most pixels of a tile that is rendered whole for a few pixels of it: 2^24, 64 MiB.</summary>
    internal const long MaxWholePixels = 1L << 24;

    private readonly Dictionary<TileKey, PatternTile> _tiles = [];
    private readonly Dictionary<int, double> _reach = [];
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
    /// <param name="coverage">The parts of the tile that are read; by default the whole tile.</param>
    /// <param name="read">The number of pixels that are shaded, which bounds the resolution of a tile that has to be rendered whole.</param>
    /// <returns><see langword="false"/> when the pattern draws nothing: its tile image or sub-list cannot be had (reported), or the tile is too large (reported).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tile does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the tile was drawn.</exception>
    internal bool TryGetTile(RenderContext context, PatternPaint paint, int width, int height, bool flipX, bool flipY, out PatternTile? tile, TileCoverage coverage = default, long read = long.MaxValue)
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

        long most = Math.Max(MaxWholePixels, read > long.MaxValue / 4 ? long.MaxValue : read * 4);
        if (coverage != default && paint.TileSubList is { } parts)
        {
            Matrix3x2 transform = TileToSurface(paint.TileRect, width, height, flipX, flipY);
            coverage = coverage.WithReach(ReachOf(page, parts.Index, transform, context.Limits.MaxEffectRadiusPoints), width, height, most);
        }
        var key = new TileKey(paint.TileSubList, paint.TileImage, paint.TileRect, width, height, flipX, flipY, coverage with { Shape = default }, coverage == default && (long)width * height > most ? most : 0L);
        if (_tiles.TryGetValue(key, out PatternTile? cached))
        {
            Hits++;
            tile = cached;
            return true;
        }

        if (paint.TileSubList is not null && context.State.SubListDepth + 1 > context.Limits.MaxRasterLayerDepth)
        {
            CommandExecutor.ReportSubListTooDeep(context, paint.TileSubList.Value.Index, context.State.SubListDepth + 1);
            return false;
        }

        long bytes = checked(Math.Min(coverage.PixelsOf(width, height), coverage == default ? most : long.MaxValue / Surface.BytesPerPixel) * Surface.BytesPerPixel);
        if (_cachedBytes + bytes > MaxCachedBytes)
        {
            Clear();
        }

        PatternTile? created = coverage.IsCells
            ? CreateCells(context, page, paint, width, height, flipX, flipY, coverage.CellSize)
            : coverage == default
                ? CreateWhole(context, page, paint, width, height, flipX, flipY, most)
                : CreateParts(context, page, paint, width, height, flipX, flipY, coverage);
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

    // The reach of the effects in a sub-list (TileReach); that of most, 0 or infinity whatever the transform, is found once.
    private double ReachOf(DisplayList page, int subList, Matrix3x2 transform, float maxRadius)
    {
        if (_reach.TryGetValue(subList, out double known))
        {
            return known;
        }

        double reach = TileReach.Of(page, subList, transform, maxRadius);
        if (reach == 0.0 || double.IsInfinity(reach))
        {
            _reach.Add(subList, reach);
        }

        return reach;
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
            tile.Dispose();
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

    // The whole tile, or, when it has too many pixels for what is read of it, the whole tile in fewer pixels, which are then sampled with
    // the matrix of the pattern and so are not mirrored.
    private static PatternTile? CreateWhole(RenderContext context, DisplayList page, PatternPaint paint, int width, int height, bool flipX, bool flipY, long most)
    {
        long pixels = (long)width * height;
        if (pixels <= most)
        {
            return CreateParts(context, page, paint, width, height, flipX, flipY, default);
        }

        int fewerColumns = Math.Max(1, (int)(width * Math.Sqrt(most / (double)pixels)));
        int fewerRows = (int)Math.Clamp(most / fewerColumns, 1L, height);
        ReportTooLarge(context, paint, width, height, pixels, most);
        PatternTile? tile = CreateParts(context, page, paint, fewerColumns, fewerRows, flipX: false, flipY: false, default);
        if (tile is not null)
        {
            tile.IsReduced = true;
        }

        return tile;
    }

    // The parts of a tile that are known before it is read: the whole tile, or the ranges of columns and rows of an integer wrap.
    private static PatternTile? CreateParts(
        RenderContext context,
        DisplayList page,
        PatternPaint paint,
        int width,
        int height,
        bool flipX,
        bool flipY,
        TileCoverage coverage)
    {
        var parts = new List<Surface>(4);
        bool done = false;
        try
        {
            foreach (LayerRect window in coverage.Parts(width, height))
            {
                if (RenderPart(context, page, paint, width, height, flipX, flipY, window) is not { } part)
                {
                    return null;
                }

                parts.Add(part);
            }

            var tile = PatternTile.Scan(width, height, [.. parts]);
            done = true;
            return tile;
        }
        finally
        {
            if (!done)
            {
                foreach (Surface part in parts)
                {
                    part.Dispose();
                }
            }
        }
    }

    // A tile whose cells are rendered when a pixel of theirs is first read, or null when the content of the tile cannot be had, which the
    // first cell tells. What is rendered later belongs to the same page and context, and is counted when it is.
    private PatternTile? CreateCells(RenderContext context, DisplayList page, PatternPaint paint, int width, int height, bool flipX, bool flipY, int size)
    {
        if (RenderPart(context, page, paint, width, height, flipX, flipY, TileCoverage.CellAt(0, 0, width, height, size)) is not { } first)
        {
            return null;
        }

        _cachedBytes += first.Bytes.Length;
        return new PatternTile(width, height, size, first, window =>
        {
            Surface next = RenderPart(context, page, paint, width, height, flipX, flipY, window) ?? context.Surfaces.Rent(width, height, window);
            _cachedBytes += next.Bytes.Length;
            return next;
        });
    }
    private static Surface? RenderPart(
        RenderContext context,
        DisplayList page,
        PatternPaint paint,
        int width,
        int height,
        bool flipX,
        bool flipY,
        LayerRect window)
    {
        return paint.TileSubList is { } subList
            ? RenderSubList(context, page, paint, subList, width, height, flipX, flipY, window)
            : MaterializeImage(context, page, paint, width, height, flipX, flipY, window);
    }
    // Draws the tile sub-list into a fresh surface with the matrix of the tile, through the executor, as a DrawList of the sub-list
    // under that matrix would.
    private static Surface? RenderSubList(
        RenderContext context,
        DisplayList page,
        PatternPaint paint,
        PowerSharp.Graphics.Resources.SubListId subList,
        int width,
        int height,
        bool flipX,
        bool flipY,
        LayerRect window)
    {
        if (!page.Resources.SubLists.TryGet(subList, out _))
        {
            return null;
        }

        Surface surface = context.Surfaces.Rent(width, height, window);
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
                context.State.SubListDepth,
                context.Cancellation)
            {
                ImageMaterializer = context.ImageMaterializer,
                SharedImages = context.Images ??= new Images.ImageSource(),
                SharedLayerPixels = context.Layers.Allocator,
            };
            new CommandExecutor().RenderSubList(page, subList, tileContext);
            done = true;
            return surface;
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
    private static Surface? MaterializeImage(
        RenderContext context,
        DisplayList page,
        PatternPaint paint,
        int width,
        int height,
        bool flipX,
        bool flipY,
        LayerRect window)
    {
        if (paint.TileImage is not { } id
            || !page.Resources.Images.TryGet(id, out object? resource)
            || resource is not ImageResource image
            || (context.ImageMaterializer is null && !image.IsVector))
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
        Surface surface = context.Surfaces.Rent(width, height, window);
        bool done = false;
        try
        {
            ScaleOnto(context, pixels, surface, flipX, flipY);
            done = true;
            return surface;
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
    private static void ScaleOnto(RenderContext context, MaterializedImage source, Surface target, bool flipX, bool flipY)
    {
        ReadOnlySpan<byte> pixels = source.Pixels;
        int sourceWidth = source.Size.Width;
        int sourceHeight = source.Size.Height;
        int stride = source.Stride;
        int width = target.Width;
        int height = target.Height;
        if (sourceWidth == width && sourceHeight == height)
        {
            LayerRect window = target.Window;
            int first = flipX ? width - window.Right : window.Left;
            for (int row = window.Top; row < window.Bottom; row++)
            {
                ReadOnlySpan<byte> from = pixels.Slice(((flipY ? height - 1 - row : row) * stride) + (first * Surface.BytesPerPixel), window.Width * Surface.BytesPerPixel);
                Span<byte> to = target.GetPixels(window.Left, row, window.Width);
                from.CopyTo(to);
                if (flipX)
                {
                    MemoryMarshal.Cast<byte, uint>(to).Reverse();
                }
            }

            return;
        }

        Resample(context, pixels, stride, sourceWidth, sourceHeight, target, flipX, flipY);
    }

    // The bilinear resample in two steps that give the bytes of the direct formula: each source row is interpolated horizontally once
    // for all the output rows that read it, with the two source columns and the weight of every output column computed once, and an
    // output row that reads the same two rows with the same weight as the row before it is a copy of that row. Only the pixels that the
    // target keeps are computed.
    private static void Resample(RenderContext context, ReadOnlySpan<byte> pixels, int stride, int sourceWidth, int sourceHeight, Surface target, bool flipX, bool flipY)
    {
        int width = target.Width;
        int height = target.Height;
        LayerRect window = target.Window;
        int samples = checked(window.Width * Surface.BytesPerPixel);
        using RentedBuffer<int> columnBuffer = context.Budget.Buffers.Rent<int>(checked(window.Width * 3));
        using RentedBuffer<int> upperBuffer = context.Budget.Buffers.Rent<int>(samples);
        using RentedBuffer<int> lowerBuffer = context.Budget.Buffers.Rent<int>(samples);
        Span<int> columns = columnBuffer.Span;
        Span<int> upper = upperBuffer.Span;
        Span<int> lower = lowerBuffer.Span;
        for (int column = 0; column < window.Width; column++)
        {
            int outColumn = flipX ? width - 1 - (window.Left + column) : window.Left + column;
            double x = ((outColumn + 0.5) * sourceWidth / width) - 0.5;
            double fx = Math.Floor(x);
            columns[column * 3] = Wrap((int)fx, sourceWidth) * Surface.BytesPerPixel;
            columns[(column * 3) + 1] = Wrap((int)fx + 1, sourceWidth) * Surface.BytesPerPixel;
            columns[(column * 3) + 2] = (int)Math.Floor(((x - fx) * 256.0) + 0.5);
        }

        (int upperRow, int lowerRow) = (-1, -1);
        (int Top, int Bottom, int Weight) previous = (-1, -1, -1);
        for (int row = window.Top; row < window.Bottom; row++)
        {
            int outRow = flipY ? height - 1 - row : row;
            double y = ((outRow + 0.5) * sourceHeight / height) - 0.5;
            double fy = Math.Floor(y);
            int wy = (int)Math.Floor(((y - fy) * 256.0) + 0.5);
            int y0 = Wrap((int)fy, sourceHeight);
            int y1 = Wrap((int)fy + 1, sourceHeight);
            Span<byte> destination = target.GetPixels(window.Left, row, window.Width);
            if (previous == (y0, y1, wy))
            {
                target.GetPixels(window.Left, row - 1, window.Width).CopyTo(destination);
                continue;
            }

            previous = (y0, y1, wy);

            // Moving down by one source row, the lower row becomes the upper one.
            if (y0 == lowerRow || y1 == upperRow)
            {
                Span<int> swap = upper;
                upper = lower;
                lower = swap;
                (upperRow, lowerRow) = (lowerRow, upperRow);
            }

            if (y0 != upperRow)
            {
                Interpolate(pixels.Slice(y0 * stride, sourceWidth * Surface.BytesPerPixel), columns, upper[..samples]);
                upperRow = y0;
            }

            if (y1 != lowerRow)
            {
                Interpolate(pixels.Slice(y1 * stride, sourceWidth * Surface.BytesPerPixel), columns, lower[..samples]);
                lowerRow = y1;
            }

            Mix(upper[..samples], lower[..samples], wy, destination);
        }
    }
    // One source row resampled to the output columns: the samples times 256.
    private static void Interpolate(ReadOnlySpan<byte> source, ReadOnlySpan<int> columns, Span<int> output)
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

    private static void ReportTooLarge(RenderContext context, PatternPaint paint, int width, int height, long pixels, long most = 0)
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
                new KeyValuePair<string, string>("limit", most > 0 ? "tile pixels" : tooWide ? nameof(RasterLimits.MaxRenderDimension) : nameof(RasterLimits.MaxRasterLayerPixels)),
                new KeyValuePair<string, string>("configured", MessageText.Invariant(most > 0 ? most : tooWide ? context.Limits.MaxRenderDimension : context.Limits.MaxRasterLayerPixels)),
                new KeyValuePair<string, string>("observed", MessageText.Invariant(most == 0 && tooWide ? Math.Max(width, height) : pixels)),
                new KeyValuePair<string, string>("tile", MessageText.Invariant(width) + "x" + MessageText.Invariant(height)),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", most > 0 ? "pattern drawn at a lower resolution" : "pattern skipped"),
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
        bool FlipY,
        TileCoverage Coverage,
        long MostPixels);
}

/// <summary>
/// The parts of a pattern tile that a surface can show. The default value is the whole tile; otherwise the parts are the products of up to
/// two column ranges and up to two row ranges, the second of which starts at 0 (what a surface shows of an integer wrap that crosses the
/// seam of the tile), or square cells that are rendered when they are read.
/// </summary>
internal readonly record struct TileCoverage
{
    /// <summary>The most pixels of a tile that is always rendered whole: 2^20, 4 MiB.</summary>
    internal const long WholePixels = 1L << 20;

    /// <summary>The preferred side of a cell in pixels; smaller cells are taken where few pixels of each are read, down to <see cref="SmallestCell"/>.</summary>
    internal const int PreferredCell = 512;

    /// <summary>The smallest side of a cell in pixels.</summary>
    internal const int SmallestCell = 128;
    private readonly int _left;
    private readonly int _right;
    private readonly int _wrapRight;
    private readonly int _top;
    private readonly int _bottom;
    private readonly int _wrapBottom;

    private TileCoverage((int Start, int End, int Wrap) columns, (int Start, int End, int Wrap) rows)
    {
        (_left, _right, _wrapRight) = columns;
        (_top, _bottom, _wrapBottom) = rows;
    }

    /// <summary>Gets a value that tells whether the tile is rendered cell by cell, when a cell is first read.</summary>
    internal bool IsCells => CellSize > 0;

    /// <summary>Gets the side of the cells in pixels; 0 when the tile is not rendered cell by cell.</summary>
    internal int CellSize { get; private init; }

    /// <summary>Gets what is read of a tile that is rendered cell by cell. It is not a part of the key of a tile.</summary>
    internal SampledArea Shape { get; init; }

    /// <summary>Gives the parts that an integer wrap reads for a rectangle of the surface; the whole tile when it is small or more than half of it is read.</summary>
    /// <param name="area">The pixels of the surface.</param>
    /// <param name="phaseX">The device column, modulo the width, of column 0 of the tile.</param>
    /// <param name="phaseY">The device row, modulo the height, of row 0 of the tile.</param>
    /// <param name="width">The width of the tile.</param>
    /// <param name="height">The height of the tile.</param>
    internal static TileCoverage OfWrap(LayerRect area, int phaseX, int phaseY, int width, int height)
    {
        long pixels = (long)width * height;
        if (pixels <= WholePixels || area.IsEmpty)
        {
            return default;
        }

        var parts = new TileCoverage(Range(area.Left, area.Right, phaseX, width), Range(area.Top, area.Bottom, phaseY, height));
        return parts.PixelsOf(width, height) * 2 <= pixels ? parts : default;
    }

    /// <summary>Chooses cells or the whole tile for a mapping that is sampled: the largest cells that together have at most half the pixels of the tile.</summary>
    /// <param name="width">The width of the tile.</param>
    /// <param name="height">The height of the tile.</param>
    /// <param name="shape">What is read of the tile.</param>
    internal static TileCoverage OfSampled(int width, int height, SampledArea shape)
    {
        if ((long)width * height <= WholePixels)
        {
            return default;
        }

        for (int size = PreferredCell; size >= SmallestCell; size /= 2)
        {
            if (Pays(shape, size, 0, width, height))
            {
                return new TileCoverage { CellSize = size, Shape = shape };
            }
        }

        return default;
    }

    /// <summary>
    /// Gives the parts for a tile whose layers have effects: each part is drawn with the reach of the effects around it, so cells of less
    /// than twice the reach cost more than larger ones. The whole tile is chosen when that is more than half of its pixels, or more than
    /// a whole tile may have for one part.
    /// </summary>
    /// <param name="reach">The pixels that the effects need around a part; infinite when the tile cannot be drawn in parts.</param>
    /// <param name="width">The width of the tile.</param>
    /// <param name="height">The height of the tile.</param>
    /// <param name="most">The most pixels of one part, its surroundings included.</param>
    internal TileCoverage WithReach(double reach, int width, int height, long most)
    {
        if (reach == 0.0 || this == default)
        {
            return this;
        }

        if (!(reach < Math.Max(width, height)))
        {
            return default;
        }

        if (IsCells)
        {
            long size = CellSize;
            while (size < 2.0 * reach)
            {
                size *= 2;
            }

            double side = size + (2.0 * reach);
            return side * side <= most && Pays(Shape, (int)size, reach, width, height) ? this with { CellSize = (int)size } : default;
        }

        double drawn = 0.0;
        foreach (LayerRect part in Parts(width, height))
        {
            double pixels = Math.Min(part.Width + (2.0 * reach), width) * Math.Min(part.Height + (2.0 * reach), height);
            if (pixels > most)
            {
                return default;
            }

            drawn += pixels;
        }

        return drawn * 2.0 <= (double)width * height ? this : default;
    }
    /// <summary>Gives the pixels of the cell that holds a pixel of the tile.</summary>
    internal static LayerRect CellAt(int x, int y, int width, int height, int size)
    {
        int left = x / size * size;
        int top = y / size * size;
        return new LayerRect(left, top, Math.Min(left + size, width), Math.Min(top + size, height));
    }

    private static bool Pays(SampledArea shape, int size, double reach, int width, int height)
    {
        double drawn = size + (2.0 * reach);
        return shape.CellCount(size) * drawn * drawn * 2.0 <= (double)width * height;
    }
    /// <summary>Gives the number of pixels of the parts that are known before the tile is read: 0 for cells.</summary>
    internal long PixelsOf(int width, int height)
    {
        if (IsCells)
        {
            return 0L;
        }

        return this == default ? (long)width * height : (long)(_right - _left + _wrapRight) * (_bottom - _top + _wrapBottom);
    }

    /// <summary>Gives the parts of a tile that is not rendered cell by cell.</summary>
    internal List<LayerRect> Parts(int width, int height)
    {
        if (this == default)
        {
            return [new LayerRect(0, 0, width, height)];
        }

        var parts = new List<LayerRect>(4);
        foreach ((int top, int bottom) in ((int, int)[])[(_top, _bottom), (0, _wrapBottom)])
        {
            foreach ((int left, int right) in ((int, int)[])[(_left, _right), (0, _wrapRight)])
            {
                var part = new LayerRect(left, top, right, bottom);
                if (!part.IsEmpty)
                {
                    parts.Add(part);
                }
            }
        }

        return parts;
    }

    // The tile positions of [from, to): [Start, End), and [0, Wrap) after the seam.
    private static (int Start, int End, int Wrap) Range(int from, int to, int phase, int period)
    {
        long count = (long)to - from;
        if (count >= period)
        {
            return (0, period, 0);
        }

        long start = ((long)from - phase) % period;
        if (start < 0)
        {
            start += period;
        }

        long end = start + count;
        return end <= period ? ((int)start, (int)end, 0) : ((int)start, period, (int)(end - period));
    }
}

/// <summary>A rectangle of a surface and how far its sampled mapping moves in the tile, in tile pixels, from one device pixel to the next.</summary>
/// <param name="Width">The width of the rectangle.</param>
/// <param name="Height">The height of the rectangle.</param>
/// <param name="XX">The step along the tile's columns for one device column.</param>
/// <param name="XY">The step along the tile's rows for one device column.</param>
/// <param name="YX">The step along the tile's columns for one device row.</param>
/// <param name="YY">The step along the tile's rows for one device row.</param>
internal readonly record struct SampledArea(int Width, int Height, double XX, double XY, double YX, double YY)
{
    /// <summary>
    /// Estimates how many square cells of a side the rectangle reads: the least of the cells along its rows, along its columns and in the
    /// parallelogram that it covers in the tile, and half as many again for the second texels and the seams.
    /// </summary>
    internal double CellCount(int size)
    {
        double alongRow = Width * (Math.Abs(XX) + Math.Abs(XY)) / size;
        double alongColumn = Height * (Math.Abs(YX) + Math.Abs(YY)) / size;
        double rows = Height * (1.0 + alongRow);
        double columns = Width * (1.0 + alongColumn);
        double inside = 1.0 + (2.0 * (alongRow + alongColumn)) + (Width * (double)Height * Math.Abs((XX * YY) - (XY * YX)) / ((double)size * size));
        return 1.5 * Math.Min(inside, Math.Min(rows, columns));
    }
}
/// <summary>A rendered pattern tile: its surfaces, which hold the whole tile or the parts of it that are read, and what a scan of their alpha found.</summary>
internal sealed class PatternTile : IDisposable
{
    private readonly Surface[] _parts;
    private readonly Dictionary<LayerRect, Surface>? _cells;
    private readonly Func<LayerRect, Surface>? _render;
    private readonly int _cellSize;
    private Surface _last;

    /// <summary>Creates a tile whose cells are rendered when they are read.</summary>
    /// <param name="width">The device width of the tile.</param>
    /// <param name="height">The device height of the tile.</param>
    /// <param name="cellSize">The side of a cell.</param>
    /// <param name="first">The cell that holds pixel (0, 0).</param>
    /// <param name="render">Renders the cell with the given pixels.</param>
    internal PatternTile(int width, int height, int cellSize, Surface first, Func<LayerRect, Surface> render)
        : this(width, height, [first], isOpaque: false, isEmpty: false)
    {
        _cells = new Dictionary<LayerRect, Surface> { [first.Window] = first };
        _render = render;
        _cellSize = cellSize;
    }

    private PatternTile(int width, int height, Surface[] parts, bool isOpaque, bool isEmpty)
    {
        Width = width;
        Height = height;
        _parts = parts;
        _last = parts[0];
        IsOpaque = isOpaque;
        IsEmpty = isEmpty;
    }

    /// <summary>Gets the device width of the tile in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the device height of the tile in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets the surface of the whole tile, premultiplied RGBA8, or <see langword="null"/> when only parts of it are rendered.</summary>
    internal Surface? Whole => _parts.Length == 1 && _render is null && !_parts[0].IsWindowed ? _parts[0] : null;

    /// <summary>Gets a value that tells whether the tile has fewer pixels than its device size asks for, so that it has to be sampled.</summary>
    internal bool IsReduced { get; set; }

    /// <summary>Gets a value that tells whether every pixel that is read is known to have alpha 255.</summary>
    internal bool IsOpaque { get; }

    /// <summary>Gets a value that tells whether every pixel that is read is known to have alpha 0, so that the pattern draws nothing.</summary>
    internal bool IsEmpty { get; }

    /// <summary>Gets the bytes of the surfaces that are rendered.</summary>
    internal long ByteCount
    {
        get
        {
            long bytes = 0;
            foreach (Surface surface in _cells is null ? _parts : (IEnumerable<Surface>)_cells.Values)
            {
                bytes += surface.Bytes.Length;
            }

            return bytes;
        }
    }

    /// <summary>Makes a tile of its rendered parts and scans their alpha channel.</summary>
    /// <param name="width">The device width of the tile.</param>
    /// <param name="height">The device height of the tile.</param>
    /// <param name="parts">The surfaces of the parts, at least one.</param>
    /// <returns>The tile, which disposes the surfaces.</returns>
    internal static PatternTile Scan(int width, int height, Surface[] parts)
    {
        bool opaque = true;
        bool empty = true;
        foreach (Surface surface in parts)
        {
            LayerRect window = surface.Window;
            for (int y = window.Top; y < window.Bottom; y++)
            {
                ReadOnlySpan<byte> row = surface.GetPixels(window.Left, y, window.Width);
                for (int i = 3; i < row.Length; i += Surface.BytesPerPixel)
                {
                    byte alpha = row[i];
                    opaque &= alpha == 255;
                    empty &= alpha == 0;
                }
            }
        }

        return new PatternTile(width, height, parts, opaque, empty);
    }

    /// <summary>Gives pixels of a row from a column on, rendering the cell that holds the first when there is none yet.</summary>
    /// <param name="x">The column of the first pixel.</param>
    /// <param name="y">The row.</param>
    /// <param name="most">The most pixels to give; at least 1.</param>
    /// <returns>At least one pixel: those up to the end of the part that holds the first one.</returns>
    /// <exception cref="InvalidOperationException">The pixel is in no part, which is a bug of the coverage.</exception>
    internal ReadOnlySpan<byte> GetRun(int x, int y, int most)
    {
        if (!Holds(_last, x, y))
        {
            _last = Find(x, y);
        }

        return _last.GetPixels(x, y, Math.Min(most, _last.Window.Right - x));
    }

    /// <summary>Returns the surfaces to the pool.</summary>
    public void Dispose()
    {
        foreach (Surface part in _parts)
        {
            part.Dispose();
        }

        if (_cells is not null)
        {
            foreach (Surface cell in _cells.Values)
            {
                cell.Dispose();
            }
        }
    }

    private static bool Holds(Surface surface, int x, int y)
    {
        LayerRect window = surface.Window;
        return x >= window.Left && x < window.Right && y >= window.Top && y < window.Bottom;
    }

    private Surface Find(int x, int y)
    {
        if (_cells is not null)
        {
            LayerRect window = TileCoverage.CellAt(x, y, Width, Height, _cellSize);
            if (!_cells.TryGetValue(window, out Surface? cell))
            {
                cell = _render!(window);
                _cells.Add(window, cell);
            }

            return cell;
        }

        foreach (Surface part in _parts)
        {
            if (Holds(part, x, y))
            {
                return part;
            }
        }

        throw new InvalidOperationException("The pixel is outside the rendered parts of the pattern tile.");
    }
}
