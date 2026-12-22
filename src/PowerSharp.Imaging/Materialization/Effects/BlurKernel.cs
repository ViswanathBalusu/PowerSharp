// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Svg.Filters;

namespace PowerSharp.Imaging;

/// <summary>
/// The <c>blur</c> image effect (spec 14 T14.15.05, FR-IMG-633, FR-FMT-159): a Gaussian with σ = radius ÷ 2 on premultiplied values of more
/// than 16 bits, with the blur of the SVG filters.
/// </summary>
internal static class BlurKernel
{
    // The exact Gaussian up to this standard deviation, as the raster backend does (spec 25 FR-RAS-231); three boxes above it.
    private const double BoxFromSigma = 8;

    /// <summary>Gets the pixels that <c>grow</c> adds on each side.</summary>
    internal static int Growth(double radiusPixels)
    {
        return (int)Math.Ceiling(radiusPixels);
    }

    /// <summary>Blurs an image with straight alpha.</summary>
    /// <param name="image">The image in <see cref="PixelFormat.Rgba32"/>; it is not changed.</param>
    /// <param name="radiusPixels">The radius in pixels of the image.</param>
    /// <param name="grow">Whether the result is larger by the radius on every side; otherwise the samples clamp to the edges.</param>
    /// <param name="limits">The limits that the grown size must keep.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>A new image in <see cref="PixelFormat.Rgba32"/>; the caller disposes it.</returns>
    internal static RasterImage Apply(RasterImage image, double radiusPixels, bool grow, ImageLimits limits, CancellationToken cancellationToken)
    {
        double radius = double.IsFinite(radiusPixels) ? Math.Clamp(radiusPixels, 0, limits.MaxDimension) : 0;
        int margin = grow ? Growth(radius) : 0;

        // A radius that would grow the picture past the limits is cut to what fits.
        long room = (limits.MaxDimension - Math.Max(image.Width, image.Height)) / 2;
        margin = (int)Math.Clamp(margin, 0, Math.Max(room, 0));
        int width = image.Width + (2 * margin);
        int height = image.Height + (2 * margin);
        if ((long)width * height > limits.MaxPixels)
        {
            (width, height, margin) = (image.Width, image.Height, 0);
        }

        var source = new FilterImage(width, height);
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            int at = (((y + margin) * width) + margin) * 4;
            for (int i = 0; i < row.Length; i += 4)
            {
                float alpha = row[i + 3] / 255f;
                source.Pixels[at + i] = row[i] / 255f * alpha;
                source.Pixels[at + i + 1] = row[i + 1] / 255f * alpha;
                source.Pixels[at + i + 2] = row[i + 2] / 255f * alpha;
                source.Pixels[at + i + 3] = alpha;
            }
        }

        double sigma = radius / 2;
        FilterImage blurred = FilterPrimitives.GaussianBlur(
            source,
            new PixelRect(0, 0, width, height),
            sigma,
            sigma,
            grow ? FilterEdgeMode.None : FilterEdgeMode.Duplicate,
            BoxFromSigma,
            cancellationToken);
        var result = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = result.GetRowSpan(y);
            for (int i = 0; i < row.Length; i += 4)
            {
                int at = (y * width * 4) + i;
                float alpha = blurred.Pixels[at + 3];
                if (alpha > 0)
                {
                    row[i] = ImageEffectKernels.ToByte(blurred.Pixels[at] / alpha);
                    row[i + 1] = ImageEffectKernels.ToByte(blurred.Pixels[at + 1] / alpha);
                    row[i + 2] = ImageEffectKernels.ToByte(blurred.Pixels[at + 2] / alpha);
                    row[i + 3] = ImageEffectKernels.ToByte(alpha);
                }
            }
        }

        return result;
    }
}
