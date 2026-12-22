// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Tests.Raster.Images;

internal static class ImageTestSupport
{
    internal static readonly RectangleF Whole = new(0f, 0f, 1f, 1f);

    internal static ImageResource Raster(int width, int height, string name = "image")
    {
        return ImageResource.CreateRaster(BlobId.Compute(System.Text.Encoding.UTF8.GetBytes(name)), ImageFormat.Png, new Size2I(width, height));
    }

    internal static DisplayList Page(int size, Action<DisplayListBuilder> draw)
    {
        var builder = new DisplayListBuilder(new SizeF(size, size));
        draw(builder);
        return builder.Build();
    }

    // Renders one page and returns its premultiplied RGBA8 rows.
    internal static byte[] Render(
        DisplayList page,
        int size,
        IImageMaterializer? materializer,
        CollectingDiagnosticsSink? sink = null,
        CancellationToken cancellation = default)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(size, size);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, cancellation: cancellation)
        {
            ImageMaterializer = materializer,
        };
        new CommandExecutor().RenderToSurface(page, context);
        byte[] pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            target.GetRow(y)[..(size * 4)].CopyTo(pixels.AsSpan(y * size * 4));
        }

        return pixels;
    }

    internal static (int R, int G, int B, int A) Pixel(byte[] pixels, int size, int x, int y)
    {
        int o = ((y * size) + x) * 4;
        return (pixels[o], pixels[o + 1], pixels[o + 2], pixels[o + 3]);
    }
}

// Wraps a materializer and keeps the images it handed out.
internal sealed class KeepingMaterializer(IImageMaterializer inner) : IImageMaterializer
{
    internal List<MaterializedImage> Results { get; } = [];

    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        MaterializedImage result = inner.Materialize(image, targetPixelSize, cancellationToken);
        Results.Add(result);
        return result;
    }
}
