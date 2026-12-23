// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Islands;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Raster.Text;

namespace PowerSharp.Rendering.Raster;

/// <summary>The managed engine: the command executor over pooled surfaces (T25.09.08). It keeps the glyph masks of its renders and nothing else.</summary>
internal sealed class ManagedRasterEngine : IRasterEngine
{
    private readonly RasterBackendOptions _options;
    private readonly RasterIslandRenderer _islands;
    private readonly CommandExecutor _executor;

    /// <summary>Initializes an engine.</summary>
    /// <param name="options">The validated options.</param>
    /// <param name="executor">The executor, or <see langword="null"/> for the normal one; tests pass one that records.</param>
    internal ManagedRasterEngine(RasterBackendOptions options, CommandExecutor? executor = null)
    {
        _options = options;
        _executor = executor ?? new CommandExecutor();
        Simd = RasterSimd.Select(options.ForcedSimdWidth);
        GlyphMasks = new GlyphMaskCache(options.GlyphCacheBytes);
        _islands = new RasterIslandRenderer(options, Simd, GlyphMasks);
    }

    /// <inheritdoc />
    public RasterBackendKind Kind => RasterBackendKind.Managed;

    /// <summary>Gets the compositing kernels.</summary>
    internal RasterSimd Simd { get; }

    /// <summary>Gets the glyph coverage masks that all renders of the engine share.</summary>
    internal GlyphMaskCache GlyphMasks { get; }

    /// <inheritdoc />
    public IRasterSurface RentSurface(int width, int height, ResourceBudget budget)
    {
        return new ManagedRasterSurface(width, height, budget);
    }

    /// <inheritdoc />
    public void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(parameters);
        if (target is not ManagedRasterSurface own)
        {
            throw new ArgumentException("The surface was not rented from this engine.", nameof(target));
        }

        var context = new RenderContext(
            own.Pool,
            own.Surface,
            parameters.Budget,
            _options.Limits,
            diagnostics: null,
            parameters.DeviceTransform,
            parameters.Antialias,
            parameters.InterpolationOverride,
            Simd,
            cancellation: ct)
        {
            GlyphMasks = GlyphMasks,
            ImageMaterializer = _options.ImageMaterializer,
            StrokeOutlineCacheBytes = _options.StrokeOutlineCacheBytes,
            SkipBackgroundArtifacts = parameters.SkipBackgroundArtifacts,
            SkipGlyphs = parameters.SkipGlyphs,
        };
        _executor.RenderToSurface(page, context);
    }

    /// <inheritdoc />
    public RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        return _islands.Render(request, ct);
    }

    /// <summary>Does nothing: the engine holds managed memory only.</summary>
    public void Dispose()
    {
    }
}

/// <summary>A page surface with the pool that its layers come from; both end together.</summary>
internal sealed class ManagedRasterSurface : IRasterSurface
{
    internal ManagedRasterSurface(int width, int height, ResourceBudget budget)
    {
        Pool = new SurfacePool(budget);
        Surface = Pool.Rent(width, height);
    }

    /// <summary>Gets the pool of the render.</summary>
    internal SurfacePool Pool { get; }

    /// <summary>Gets the page surface.</summary>
    internal Surface Surface { get; }

    /// <inheritdoc />
    public int Width => Surface.Width;

    /// <inheritdoc />
    public int Height => Surface.Height;

    /// <inheritdoc />
    public Span<byte> GetRow(int y)
    {
        return Surface.GetRow(y);
    }

    /// <summary>Returns the pixels.</summary>
    public void Dispose()
    {
        Surface.Dispose();
        Pool.Dispose();
    }
}
