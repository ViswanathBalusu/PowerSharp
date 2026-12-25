// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Materializes an image and applies its fill overlays, whose paints only the page has. A materializer gets the image without them, so it can share
/// the pixels between pages.
/// </summary>
/// <remarks>The other effects of the chain are applied first, also those that come after an overlay.</remarks>
internal static class ImageOverlays
{
    /// <summary>Gets the pixels of an image; a vector image is drawn and does not need a materializer.</summary>
    internal static MaterializedImage Materialize(RenderContext context, IImageMaterializer? materializer, ImageResource image, Size2I target)
    {
        FillOverlayImageEffect[] overlays = [.. image.Effects.OfType<FillOverlayImageEffect>()];
        if (overlays.Length == 0)
        {
            return WithoutOverlays(context, materializer, image, target);
        }

        using MaterializedImage source = WithoutOverlays(context, materializer, image, target);
        int stride = source.Size.Width * Surface.BytesPerPixel;
        RentedBuffer<byte> pixels = context.Budget.Buffers.Rent<byte>(checked(stride * source.Size.Height));
        bool isDone = false;
        try
        {
            for (int y = 0; y < source.Size.Height; y++)
            {
                source.Pixels.Slice(y * source.Stride, stride).CopyTo(pixels.Span[(y * stride)..]);
            }

            foreach (FillOverlayImageEffect overlay in overlays)
            {
                Apply(context, image, overlay, pixels.Span, source.Size);
            }

            var result = new MaterializedImage(pixels, source.Size, stride);
            isDone = true;
            return result;
        }
        finally
        {
            if (!isDone)
            {
                pixels.Dispose();
            }
        }
    }

    private static MaterializedImage WithoutOverlays(RenderContext context, IImageMaterializer? materializer, ImageResource image, Size2I target)
    {
        if (image.IsVector)
        {
            return VectorImageRasterizer.Rasterize(context, image, target);
        }

        if (materializer is null)
        {
            throw new InvalidOperationException("There is no image materializer.");
        }

        if (image.Effects.Any(static effect => effect is FillOverlayImageEffect))
        {
            image = ImageResource.CreateRaster(
                image.Source,
                image.Format,
                image.PixelSize,
                image.DpiX,
                image.DpiY,
                image.ColorSpace,
                image.IccProfile,
                image.Crop,
                ImageEffectChain.Create([.. image.Effects.Where(static effect => effect is not FillOverlayImageEffect)]));
        }

        return materializer.Materialize(image, target, context.Cancellation);
    }

    // The part of source-over that the blend inside the picture leaves out: the premultiplied paint times what the picture did not cover.
    private static void AddOutside(Span<ushort> content, int outside, byte red, byte green, byte blue, byte alpha)
    {
        ReadOnlySpan<byte> paint = [red, green, blue, alpha];
        for (int channel = 0; channel < 4; channel++)
        {
            long added = (((long)paint[channel] * 257 * outside) + 32767) / 65535;
            content[channel] = (ushort)Math.Min(content[channel] + added, ushort.MaxValue);
        }
    }

    private static void Apply(RenderContext context, ImageResource image, FillOverlayImageEffect overlay, Span<byte> pixels, Size2I size)
    {
        // The paint is laid out over the pixels of the whole picture, before the crop (spec 03 section 4.6).
        SizeF whole = image.VectorSize ?? new SizeF(image.PixelSize.Width, image.PixelSize.Height);
        float width = whole.Width;
        float height = whole.Height;
        Matrix3x2 transform = Matrix3x2.CreateTranslation(-image.Crop.X * width, -image.Crop.Y * height)
            * Matrix3x2.CreateScale(size.Width / (image.Crop.Width * width), size.Height / (image.Crop.Height * height));
        if (context.Page is not { } page
            || !page.Resources.Paints.TryGet(overlay.Paint, out Paint? paint)
            || !ShaderFactory.TryCreate(context, paint, transform, out SpanSource source, new LayerRect(0, 0, size.Width, size.Height))
            || source.IsTransparent)
        {
            return;
        }

        // PowerPoint paints a:fillOverlay over the picture, so the paint shows where the picture is transparent; the mode Normal is the shading of a
        // path (lighten, darken), which stays inside the picture.
        bool overPicture = overlay.Blend != BlendMode.Normal;
        Span<byte> segment = stackalloc byte[SpanCompositor.MaxShaderSegment * Surface.BytesPerPixel];
        Span<ushort> content = stackalloc ushort[4];
        for (int y = 0; y < size.Height; y++)
        {
            context.ThrowIfCancellationRequested();
            Span<byte> row = pixels.Slice(y * size.Width * Surface.BytesPerPixel, size.Width * Surface.BytesPerPixel);
            for (int x = 0; x < size.Width; x += SpanCompositor.MaxShaderSegment)
            {
                Span<byte> part = row[(x * Surface.BytesPerPixel)..];
                part = part[..Math.Min(part.Length, segment.Length)];
                source.Shader?.Shade(x, y, segment[..part.Length]);
                for (int i = 0; i < part.Length; i += Surface.BytesPerPixel)
                {
                    for (int channel = 0; channel < 4; channel++)
                    {
                        content[channel] = (ushort)(part[i + channel] * 257);
                    }

                    (byte red, byte green, byte blue, byte alpha) = source.IsConstant
                        ? (source.Red, source.Green, source.Blue, source.Alpha)
                        : (segment[i], segment[i + 1], segment[i + 2], segment[i + 3]);
                    int outside = overPicture ? 65535 - content[3] : 0;
                    FillOverlay.BlendAtop(overlay.Blend, content, red, green, blue, alpha);
                    if (outside > 0)
                    {
                        AddOutside(content, outside, red, green, blue, alpha);
                    }

                    for (int channel = 0; channel < 4; channel++)
                    {
                        part[i + channel] = (byte)((content[channel] + 128) / 257);
                    }
                }
            }
        }
    }
}
