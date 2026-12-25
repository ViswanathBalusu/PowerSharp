// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using VectorImage = PowerSharp.Graphics.Images.VectorImage;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Draws the sub-list of a vector image into pixels, for what needs pixels (docs/formats/psdl.md section 9.3): an image with effects, an image
/// paint and a pattern tile. The core gets the same pixels through <c>get_image</c>.
/// </summary>
internal static class VectorImageRasterizer
{
    /// <summary>Draws the visible part of an image over a number of pixels and applies its effects, except fill overlays.</summary>
    /// <param name="context">The context whose page has the image; the content is drawn with its settings and limits.</param>
    /// <param name="image">The vector image.</param>
    /// <param name="size">The number of pixels, both greater than zero.</param>
    /// <returns>The premultiplied pixels, which the caller disposes.</returns>
    internal static MaterializedImage Rasterize(RenderContext context, ImageResource image, Size2I size)
    {
        DisplayList page = context.Page ?? throw new InvalidOperationException("The render context is not executing a page.");
        SubListId content = image.VectorContent ?? throw new ArgumentException("The image is not a vector image.", nameof(image));
        using Surface surface = context.Surfaces.Rent(size.Width, size.Height);
        var inner = new RenderContext(
            context.Surfaces,
            surface,
            context.Budget,
            context.Limits,
            context.Diagnostics,
            VectorImage.DestinationTransform(image, Matrix3x2.CreateScale(size.Width, size.Height)),
            context.Antialias,
            context.InterpolationOverride,
            context.Simd,
            context.State.SubListDepth,
            context.Cancellation)
        {
            ImageMaterializer = context.ImageMaterializer,
            SharedImages = context.Images ??= new ImageSource(),
            SharedLayerPixels = context.Layers.Allocator,
        };
        new CommandExecutor().RenderSubList(page, content, inner);
        ImageEffect[] effects = [.. image.Effects.Where(static effect => effect is not FillOverlayImageEffect)];
        if (effects.Length == 0)
        {
            return Copy(context, surface.GetRow, size);
        }

        using var drawn = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied, context.Budget);
        for (int y = 0; y < size.Height; y++)
        {
            surface.GetRow(y)[..(size.Width * Surface.BytesPerPixel)].CopyTo(drawn.GetRowSpan(y));
        }

        using RasterImage result = ImageEffectKernels.Apply(effects, PixelConverter.Convert(drawn, PixelFormat.Rgba32), EffectContext.None, context.Cancellation);
        using RasterImage premultiplied = PixelConverter.Convert(result, PixelFormat.Rgba32Premultiplied);
        return Copy(context, premultiplied.GetRowSpan, new Size2I(premultiplied.Width, premultiplied.Height));
    }

    private static MaterializedImage Copy(RenderContext context, RowSource rows, Size2I size)
    {
        int stride = size.Width * Surface.BytesPerPixel;
        RentedBuffer<byte> pixels = context.Budget.Buffers.Rent<byte>(checked(stride * size.Height));
        for (int y = 0; y < size.Height; y++)
        {
            rows(y)[..stride].CopyTo(pixels.Span[(y * stride)..]);
        }

        return new MaterializedImage(pixels, size, stride);
    }

    private delegate Span<byte> RowSource(int y);
}
