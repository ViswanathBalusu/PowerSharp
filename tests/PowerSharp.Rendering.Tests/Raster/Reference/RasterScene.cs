// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>Renders a display list with the managed executor and returns its premultiplied RGBA8 bytes.</summary>
internal static class RasterScene
{
    internal static byte[] Render(
        DisplayList page,
        int width,
        int height,
        int? simdWidth = null,
        IImageMaterializer? materializer = null,
        ImageInterpolation? interpolationOverride = null,
        bool antialias = true,
        bool white = false)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(width, height);
        if (white)
        {
            target.Fill(255, 255, 255, 255);
        }

        var context = new RenderContext(
            pool,
            target,
            budget,
            RasterLimits.Default,
            antialias: antialias,
            interpolationOverride: interpolationOverride,
            simd: RasterSimd.Select(simdWidth))
        {
            ImageMaterializer = materializer,
        };
        new CommandExecutor().RenderToSurface(page, context);
        // The rows of a surface may be padded to its stride.
        byte[] pixels = new byte[width * height * Surface.BytesPerPixel];
        for (int y = 0; y < height; y++)
        {
            target.GetRow(y)[..(width * Surface.BytesPerPixel)].CopyTo(pixels.AsSpan(y * width * Surface.BytesPerPixel));
        }

        return pixels;
    }
}

/// <summary>A materializer that gives the same texels whatever size is asked for, and records the sizes.</summary>
internal sealed class TexelMaterializer : IImageMaterializer, IDisposable
{
    private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    private readonly byte[] _texels;
    private readonly Size2I _size;

    internal TexelMaterializer(int width, int height, byte[] texels)
    {
        _size = new Size2I(width, height);
        _texels = texels;
    }

    internal System.Collections.Generic.List<Size2I> Requests { get; } = [];

    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        Requests.Add(targetPixelSize);
        PowerSharp.Primitives.Limits.RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(_texels.Length);
        _texels.CopyTo(buffer.Span);
        return new MaterializedImage(buffer, _size, _size.Width * 4);
    }

    public void Dispose()
    {
        _budget.Dispose();
    }
}
