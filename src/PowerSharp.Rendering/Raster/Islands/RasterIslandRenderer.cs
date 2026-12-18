// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Raster.Text;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// Renders raster islands for the vector exporters: the commands of an <see cref="IslandRequest"/> (the subtree of a layer, a part of a
/// page, a sub-list or the whole page) are drawn into a transparent premultiplied RGBA8 surface that covers the requested bounds at the
/// requested resolution, and the pixels come back with their page-space placement on the island grid (spec 25 section 4.11, FR-RAS-260,
/// FR-RAS-265; spec 03 FR-DLS-074).
/// </summary>
/// <remarks>
/// <para>
/// <b>Grid.</b> The island covers the bounds snapped outward to the pixel grid of the resolution that is anchored at the page origin: the
/// left and top edge are floored and the right and bottom edge ceiled in device pixels (<c>x × dpi ÷ 72</c>), with the arithmetic of
/// <see cref="IslandBounds"/>. The placement rectangle has the float edges on the inner side of the grid lines, the same ones that
/// <see cref="IslandBounds.Bounds"/> has, so a placement that is read back snaps to the same pixels. The device transform is a scale by
/// <c>dpi ÷ 72</c> and a translation by the whole pixels of the left and top edge, so a pixel of the island is the pixel of a full-page
/// render at the same scale that lies at that place.
/// </para>
/// <para>
/// <b>State.</b> The commands of a page range are executed after the transforms, clips and element annotations that are open around the
/// first command were replayed (<see cref="IslandScopePrefix"/>), so they draw under the transform and clip that they have on the page.
/// Enclosing layers are not replayed: the island is the subtree of its own layer, and what an enclosing layer does (its opacity, blend mode,
/// effects and soft mask) applies to the page, not to the island. Nothing else of the page is drawn. The clip stack starts with the
/// island surface, so nothing is drawn outside the bounds. A sub-list request draws the sub-list under the device transform alone.
/// </para>
/// <para>
/// <b>Background.</b> <see cref="IslandBackground.Transparent"/> starts with transparent pixels; <see cref="IslandBackground.PageBackground"/>
/// first fills the island with the background colour of the display list, when it has one. <see cref="IslandBackground.Backdrop"/>, the
/// page content under a blend-mode layer, is added by T25.06.03 and is refused with <see cref="NotSupportedException"/> until then.
/// </para>
/// <para>
/// <b>Limits.</b> The island size is checked against <see cref="RasterLimits.MaxRasterIslandPixels"/> before anything is allocated; the
/// island above it fails with <c>PS0511</c> until T25.06.04 lowers the resolution instead (FR-RAS-262). An instance has no state of its
/// own and renders on any number of threads at once; every render uses its own budget scope, surfaces and context.
/// </para>
/// </remarks>
internal sealed class RasterIslandRenderer
{
    // The offsets of an island are exact as floats in the device transform, and its placement stays on the grid, up to 2^24 pixels.
    private const double MaxDeviceOffset = 16_777_216.0;

    private readonly RasterBackendOptions _options;
    private readonly RasterSimd _simd;
    private readonly GlyphMaskCache? _glyphMasks;

    /// <summary>Initializes a renderer.</summary>
    /// <param name="options">The validated options of the backend: limits, budget, materializer and diagnostics sink.</param>
    /// <param name="simd">The compositing kernels of the backend.</param>
    /// <param name="glyphMasks">The glyph mask cache that the renders of the backend share, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="simd"/> is <see langword="null"/>.</exception>
    internal RasterIslandRenderer(RasterBackendOptions options, RasterSimd simd, GlyphMaskCache? glyphMasks)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _simd = simd;
        _glyphMasks = glyphMasks;
    }

    /// <summary>Renders the island that a request names.</summary>
    /// <param name="request">The request.</param>
    /// <param name="ct">The token that stops the render; it is checked between commands.</param>
    /// <returns>The island: premultiplied sRGB RGBA8 pixels with transparency and their placement on the grid. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The display list of the request is invalid, its commands are not whole scopes (<see cref="IslandRequestValidator"/>), or its bounds
    /// are further than 2^24 pixels from the page origin.
    /// </exception>
    /// <exception cref="NotSupportedException">The request asks for <see cref="IslandBackground.Backdrop"/> (T25.06.03).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The island has more pixels than <c>MaxRasterIslandPixels</c> or does not fit in the memory budget, or the time budget is spent.</exception>
    internal RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        IslandRequestValidator.Validate(request);
        if (request.Background == IslandBackground.Backdrop)
        {
            throw new NotSupportedException("The managed rasterizer cannot render an island with its backdrop yet: the backdrop is added by T25.06.03.");
        }

        Grid grid = Snap(request);
        ResourceBudget? owned = null;
        ResourceBudget budget = _options.Budget
            ?? (owned = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(_options.Diagnostics ?? DiagnosticsSinks.Null), ct));
        try
        {
            return RenderGrid(request, grid, budget, ct);
        }
        finally
        {
            owned?.Dispose();
        }
    }

    private RasterIsland RenderGrid(IslandRequest request, Grid grid, ResourceBudget budget, CancellationToken ct)
    {
        long limit = _options.Limits.MaxRasterIslandPixels;
        long pixels = (long)grid.Width * grid.Height;
        if (pixels > limit)
        {
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxRasterIslandPixels, limit, pixels, new DiagnosticLocation(PageIndex: request.Page.Info.Index));
        }

        float scale = (float)(request.Dpi / 72.0);
        var device = new Matrix3x2(scale, 0f, 0f, scale, -(float)grid.Left, -(float)grid.Top);
        using var pool = new SurfacePool(budget);
        Surface surface = pool.Rent(grid.Width, grid.Height);
        var context = new RenderContext(
            pool,
            surface,
            budget,
            _options.Limits,
            diagnostics: null,
            device,
            antialias: true,
            interpolationOverride: null,
            _simd,
            ct)
        {
            GlyphMasks = _glyphMasks,
            ImageMaterializer = _options.ImageMaterializer,
            StrokeOutlineCacheBytes = _options.StrokeOutlineCacheBytes,
        };

        if (request.Background == IslandBackground.PageBackground && request.Page.Background is { } background)
        {
            (byte red, byte green, byte blue, byte alpha) = SoftMaskRenderer.PremultipliedBackdrop(background);
            surface.Fill(red, green, blue, alpha);
        }

        var executor = new CommandExecutor();
        if (request.SubListId is { } subList)
        {
            executor.RenderSubList(request.Page, subList, context);
        }
        else
        {
            using var prefix = IslandScopePrefix.Collect(request.Page, request.FirstCommand);
            executor.RenderRange(request.Page, context, prefix.Indices, request.FirstCommand, request.FirstCommand + request.CommandCount);
        }

        // The pixels of the surface become the image of the island without a copy; the pool no longer tracks the surface.
        int stride = surface.StrideBytes;
        RentedBuffer<byte> buffer = surface.Detach();
        MaterializedImage image;
        try
        {
            image = new MaterializedImage(buffer, new Size2I(grid.Width, grid.Height), stride);
        }
        catch
        {
            buffer.Dispose();
            throw;
        }

        try
        {
            var island = new RasterIsland(image, grid.Placement(request.Dpi), request.Dpi);
            pool.Complete();
            return island;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // Snaps the bounds outward to the pixel grid of the resolution: floor of the left and top edge, ceiling of the right and bottom edge.
    private static Grid Snap(IslandRequest request)
    {
        RectangleF bounds = request.Bounds;
        float dpi = request.Dpi;
        double left = Math.Floor(Device(bounds.Left, dpi));
        double top = Math.Floor(Device(bounds.Top, dpi));
        double right = Math.Ceiling(Device(bounds.Right, dpi));
        double bottom = Math.Ceiling(Device(bounds.Bottom, dpi));

        // Bounds that are smaller than the resolution of a double still cover a pixel.
        if (right <= left)
        {
            right = left + 1.0;
        }

        if (bottom <= top)
        {
            bottom = top + 1.0;
        }

        if (Math.Abs(left) > MaxDeviceOffset || Math.Abs(top) > MaxDeviceOffset || Math.Abs(right) > MaxDeviceOffset || Math.Abs(bottom) > MaxDeviceOffset)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The bounds ({bounds.X}, {bounds.Y}, {bounds.Width}, {bounds.Height}) pt at {dpi} dpi reach further than {MaxDeviceOffset} pixels from the page origin, which an island cannot place exactly."),
                nameof(request));
        }

        return new Grid((long)left, (long)top, (long)right, (long)bottom);
    }

    // The same arithmetic as IslandBounds and IslandResolution: the product of two floats is exact in double, and the division rounds once.
    private static double Device(float point, float dpi)
    {
        return (double)point * dpi / 72.0;
    }

    // The float for the grid line at a whole device pixel, on the inner side of the island (IslandBounds.Bounds): the smallest float whose
    // device position is not below the line for a lower edge, or the largest whose position is not above it for an upper edge.
    private static float InnerEdge(double devicePixel, float dpi, bool isLowerEdge)
    {
        float edge = (float)(devicePixel * 72.0 / dpi);
        if (isLowerEdge)
        {
            while (Device(edge, dpi) < devicePixel)
            {
                edge = MathF.BitIncrement(edge);
            }

            for (float below = MathF.BitDecrement(edge); Device(below, dpi) >= devicePixel; below = MathF.BitDecrement(edge))
            {
                edge = below;
            }
        }
        else
        {
            while (Device(edge, dpi) > devicePixel)
            {
                edge = MathF.BitDecrement(edge);
            }

            for (float above = MathF.BitIncrement(edge); Device(above, dpi) <= devicePixel; above = MathF.BitIncrement(edge))
            {
                edge = above;
            }
        }

        return edge;
    }

    // The island on the grid: the device pixel of its left and top edge and of the edges after its last column and row. The offsets are
    // at most 2^24 in magnitude and the size is the difference, so it fits an int whenever the pixel limit was not far above it.
    private readonly struct Grid
    {
        internal Grid(long left, long top, long right, long bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        internal long Left { get; }

        internal long Top { get; }

        internal long Right { get; }

        internal long Bottom { get; }

        internal int Width => checked((int)(Right - Left));

        internal int Height => checked((int)(Bottom - Top));

        internal RectangleF Placement(float dpi)
        {
            return RectangleF.FromEdges(
                InnerEdge(Left, dpi, true),
                InnerEdge(Top, dpi, true),
                InnerEdge(Right, dpi, false),
                InnerEdge(Bottom, dpi, false));
        }
    }
}
