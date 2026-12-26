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
/// left and top edge are floored and the right and bottom edge ceiled in device pixels (<c>x × dpi ÷ 72</c>), by
/// <see cref="IslandGrid"/>, which has the arithmetic of <see cref="IslandBounds"/>. The placement rectangle has the float edges on the
/// inner side of the grid lines, the same ones that <see cref="IslandBounds.Bounds"/> has, so a placement that is read back snaps to the
/// same pixels. The device transform is a scale by <c>dpi ÷ 72</c> and a translation by the whole pixels of the left and top edge
/// (<see cref="IslandGrid.DeviceTransform"/>), so a pixel of the island is the pixel of a full-page render at the same scale that lies
/// at that place.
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
/// first fills the island with the background colour of the display list, when it has one. <see cref="IslandBackground.Backdrop"/> fills
/// the background too and then draws the page content under the first command of the request that can paint into the island, in the
/// scopes that are open where it lies (<see cref="IslandBackdrop"/>), before the commands of the request, so a layer with a blend mode is
/// composited against what is under it. A sub-list has no page content before it: its backdrop is the page background alone.
/// </para>
/// <para>
/// <b>Limits.</b> The island size is checked against <see cref="RasterLimits.MaxRasterIslandPixels"/> before anything is allocated; an
/// island above it is rendered at the highest resolution that fits and <c>PS0510</c> names its bounds and both resolutions
/// (<see cref="IslandResolutionPolicy"/>, FR-RAS-262), and the placement and <see cref="RasterIsland.Dpi"/> of the result are those of the
/// used resolution. An instance has no state of its own and renders on any number of threads at once; every render uses its own
/// budget scope, surfaces and context.
/// </para>
/// </remarks>
internal sealed class RasterIslandRenderer
{
    private readonly RasterBackendOptions _options;
    private readonly RasterSimd _simd;
    private readonly GlyphMaskCache? _glyphMasks;
    private readonly CommandExecutor _executor;

    /// <summary>Initializes a renderer.</summary>
    /// <param name="options">The validated options of the backend: limits, budget, materializer and diagnostics sink.</param>
    /// <param name="simd">The compositing kernels of the backend.</param>
    /// <param name="glyphMasks">The glyph mask cache that the renders of the backend share, or <see langword="null"/> for none.</param>
    /// <param name="executor">The executor that draws the commands, or <see langword="null"/> for a <see cref="CommandExecutor"/>; tests pass one that records what it draws.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    internal RasterIslandRenderer(RasterBackendOptions options, RasterSimd simd, GlyphMaskCache? glyphMasks, CommandExecutor? executor = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _simd = simd;
        _glyphMasks = glyphMasks;
        _executor = executor ?? new CommandExecutor();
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
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The island does not fit in the memory budget, the time budget is spent, or <c>MaxRasterIslandPixels</c> is below 16 pixels and the island has more.</exception>
    internal RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        IslandRequestValidator.Validate(request);
        ResourceBudget? owned = null;
        ResourceBudget budget = _options.Budget
            ?? (owned = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(_options.Diagnostics ?? DiagnosticsSinks.Null), ct));
        try
        {
            // The resolution is lowered here, before any surface exists, when the island has more pixels than the limit allows.
            IslandGrid grid = IslandResolutionPolicy.Resolve(
                request.Bounds,
                request.Dpi,
                _options.Limits.MaxRasterIslandPixels,
                budget,
                new DiagnosticLocation(PageIndex: request.Page.Info.Index));
            return RenderGrid(request, grid, budget, ct);
        }
        finally
        {
            owned?.Dispose();
        }
    }

    private RasterIsland RenderGrid(IslandRequest request, IslandGrid grid, ResourceBudget budget, CancellationToken ct)
    {
        using var pool = new SurfacePool(budget);
        Surface surface = pool.Rent(grid.Width, grid.Height);
        var context = new RenderContext(
            pool,
            surface,
            budget,
            _options.Limits,
            diagnostics: null,
            grid.DeviceTransform,
            antialias: true,
            interpolationOverride: null,
            _simd,
            cancellation: ct)
        {
            GlyphMasks = _glyphMasks,
            ImageMaterializer = _options.ImageMaterializer,
            StrokeOutlineCacheBytes = _options.StrokeOutlineCacheBytes,
            GridOrigin = (unchecked((int)grid.Left), unchecked((int)grid.Top)),
        };

        // The backdrop of an island starts with the page background, like a whole page does.
        if (request.Background != IslandBackground.Transparent && request.Page.Background is { } background)
        {
            (byte red, byte green, byte blue, byte alpha) = SoftMaskRenderer.PremultipliedBackdrop(background);
            surface.Fill(red, green, blue, alpha);
        }

        if (request.SubListId is { } subList)
        {
            // A sub-list has no place on the page and no page content before it: its backdrop is the page background alone.
            _executor.RenderSubList(request.Page, subList, context);
        }
        else if (request.Background == IslandBackground.Backdrop)
        {
            int first = request.FirstCommand;
            var backdrop = IslandBackdrop.Collect(request.Page, first, first + request.CommandCount, grid.Placement);
            _executor.RenderSpans(request.Page, context, backdrop.Spans);
        }
        else
        {
            using var prefix = IslandScopePrefix.Collect(request.Page, request.FirstCommand);
            _executor.RenderRange(request.Page, context, prefix.Indices, request.FirstCommand, request.FirstCommand + request.CommandCount);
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
            var island = new RasterIsland(image, grid.Placement, grid.Dpi);
            pool.Complete();
            return island;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }
}
