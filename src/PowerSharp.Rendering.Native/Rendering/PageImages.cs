// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Images;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>
/// Supplies the pixels of the images of one render call (T26.09.06, FR-NAT-029). Raster images are those of the materializer of the caller. A vector image that the core needs as
/// pixels, and the fill overlays of an image, need the page: they are drawn by the same code as in the managed rasterizer, with the settings of the call.
/// </summary>
internal sealed class PageImages(
    DisplayList page,
    IImageMaterializer? materializer,
    ResourceBudget budget,
    RasterLimits limits,
    bool antialias,
    ImageInterpolation? interpolation,
    CancellationToken cancellation) : IImageMaterializer, IDisposable
{
    private SurfacePool? _pool;
    private Surface? _surface;
    private RenderContext? _context;

    /// <inheritdoc/>
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.IsVector || image.Effects.Any(static effect => effect is FillOverlayImageEffect))
        {
            return ImageOverlays.Materialize(Context(), materializer, image, targetPixelSize);
        }

        return materializer is not null
            ? materializer.Materialize(image, targetPixelSize, cancellationToken)
            : throw new InvalidOperationException("There is no materializer for a raster image.");
    }

    /// <summary>Returns the memory of the drawing; the pictures stay valid.</summary>
    public void Dispose()
    {
        _context?.EndPage();
        _context = null;
        _surface?.Dispose();
        _pool?.Dispose();
    }

    // A context that has the page open but draws nothing of it.
    private RenderContext Context()
    {
        if (_context is null)
        {
            _pool ??= new SurfacePool(budget);
            _surface ??= _pool.Rent(1, 1);
            _context = new RenderContext(_pool, _surface, budget, limits, antialias: antialias, interpolationOverride: interpolation, cancellation: cancellation)
            {
                ImageMaterializer = materializer,
            };
            _context.BeginPage(page);
        }

        return _context;
    }
}
