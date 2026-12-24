// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Imaging;

/// <summary>
/// Applies image effects to straight RGBA pixels, with the formulas of spec 10 section 6.14 and, where PowerPoint differs, those of
/// <see cref="PowerPointEffects"/> (FR-IMG-633, FR-IMG-634).
/// </summary>
/// <remarks>Every effect is computed in double precision from the bytes that the one before it left, and rounded half to even.</remarks>
internal static class ImageEffectKernels
{
    /// <summary>Applies the effects in their order.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="image">The image, in <see cref="PixelFormat.Rgba32"/>. It is changed, or disposed and replaced by a growing blur.</param>
    /// <param name="context">What the effects need besides the pixels.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The result, which is <paramref name="image"/> unless a blur replaced it; the caller disposes it.</returns>
    internal static RasterImage Apply(IReadOnlyList<ImageEffect> effects, RasterImage image, EffectContext context, CancellationToken cancellationToken)
    {
        bool isDone = false;
        try
        {
            foreach (ImageEffect effect in effects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (effect)
                {
                    case AlphaModulateEffect modulate:
                        ApplyModulate(modulate, image, context, cancellationToken);
                        break;
                    case BlurImageEffect blur when context.BlurPixelsPerPoint is { } scale && blur.Radius > 0:
                        RasterImage blurred = BlurKernel.Apply(image, blur.Radius * (double)scale, blur.Grow, context.Limits, cancellationToken);
                        image.Dispose();
                        image = blurred;
                        break;
                    case FillOverlayImageEffect overlay when context.OverlayPaint is { } paints:
                        ApplyOverlay(overlay, image, paints, context.FollowPowerPoint, cancellationToken);
                        break;
                    default:
                        ApplyPixels(effect, image, context, cancellationToken);
                        break;
                }
            }

            isDone = true;
            return image;
        }
        finally
        {
            if (!isDone)
            {
                image.Dispose();
            }
        }
    }

    /// <summary>Gets the byte of a value from 0 to 1, rounded half to even.</summary>
    internal static byte ToByte(double value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.ToEven);
    }

    private static void ApplyPixels(ImageEffect effect, RasterImage image, EffectContext context, CancellationToken cancellationToken)
    {
        int tolerance = context.ColorChangeTolerance;
        if (context.FollowPowerPoint)
        {
            PowerPointEffects.Apply(effect, image, tolerance, cancellationToken);
            return;
        }

        if ((AlphaKernels.Get(effect) ?? ColorKernels.Get(effect, tolerance)) is not { } kernel)
        {
            return;
        }

        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < row.Length; i += 4)
            {
                EffectPixel pixel = kernel(new EffectPixel(row[i] / 255.0, row[i + 1] / 255.0, row[i + 2] / 255.0, row[i + 3] / 255.0));
                row[i] = ToByte(pixel.R);
                row[i + 1] = ToByte(pixel.G);
                row[i + 2] = ToByte(pixel.B);
                row[i + 3] = ToByte(pixel.A);
            }
        }
    }

    private static void ApplyOverlay(
        FillOverlayImageEffect overlay,
        RasterImage image,
        Func<Graphics.Resources.PaintId, Size2I, RasterImage?> paints,
        bool followPowerPoint,
        CancellationToken cancellationToken)
    {
        RasterImage? paint = paints(overlay.Paint, new Size2I(image.Width, image.Height));
        if (paint is null)
        {
            return;
        }

        using (paint)
        {
            if (paint.Width != image.Width || paint.Height != image.Height)
            {
                return;
            }

            using RasterImage? converted = paint.PixelFormat == PixelFormat.Rgba32 ? null : PixelConverter.Convert(paint, PixelFormat.Rgba32);
            // The mode Normal is the shading of a path, which stays inside the picture; the modes of a:fillOverlay paint over it.
            FillOverlayKernel.Apply(image, converted ?? paint, overlay.Blend, followPowerPoint && overlay.Blend != Graphics.Layers.BlendMode.Normal, cancellationToken);
        }
    }

    private static void ApplyModulate(AlphaModulateEffect effect, RasterImage image, EffectContext context, CancellationToken cancellationToken)
    {
        var content = RasterImage.Create(image.Width, image.Height, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y).CopyTo(content.GetRowSpan(y));
        }

        // A blur inside the container keeps the size, so that the two images stay aligned.
        using RasterImage modulating = Apply(effect.Content, content, context with { BlurPixelsPerPoint = null }, cancellationToken);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            ReadOnlySpan<byte> other = modulating.GetRowSpan(y);
            for (int i = 3; i < row.Length; i += 4)
            {
                if (other[i] != byte.MaxValue)
                {
                    row[i] = ToByte(row[i] * other[i] / (255.0 * 255.0));
                }
            }
        }
    }
}
