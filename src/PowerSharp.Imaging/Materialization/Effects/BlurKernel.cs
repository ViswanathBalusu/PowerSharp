// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;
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
            ReadRow(row, source.Pixels.AsSpan((((y + margin) * width) + margin) * 4, row.Length));
        }

        double sigma = radius / 2;
        FilterPrimitives.BlurInPlace(source.Pixels, width, height, sigma, sigma, grow ? FilterEdgeMode.None : FilterEdgeMode.Duplicate, BoxFromSigma, cancellationToken);
        var result = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            WriteRow(source.Pixels.AsSpan(y * width * 4, width * 4), result.GetRowSpan(y));
        }

        return result;
    }

    // Methods of their own, so that the runtime optimizes the loops during the first image.
    private static void ReadRow(ReadOnlySpan<byte> row, Span<float> samples)
    {
        for (int i = 0; i + 3 < row.Length; i += 4)
        {
            float alpha = row[i + 3] / 255f;
            Vector128<float> straight = Vector128.Create((float)row[i], row[i + 1], row[i + 2], row[i + 3]) / Vector128.Create(255f);
            (straight * Vector128.Create(alpha, alpha, alpha, 1f)).CopyTo(samples.Slice(i, 4));
        }
    }

    private static void WriteRow(ReadOnlySpan<float> samples, Span<byte> row)
    {
        for (int i = 0; i + 3 < samples.Length; i += 4)
        {
            float alpha = samples[i + 3];
            if (alpha > 0)
            {
                WriteBytes(Vector128.Create(samples.Slice(i, 4)) / Vector128.Create(alpha, alpha, alpha, 1f), row.Slice(i, 4));
            }
        }
    }

    // Does what ImageEffectKernels.ToByte does with each channel: a number that is added to 2^52 is rounded half to even to an integer, which its lowest
    // bits then hold.
    private static void WriteBytes(Vector128<float> channels, Span<byte> pixel)
    {
        (Vector128<double> low, Vector128<double> high) = Vector128.Widen(channels);
        var values = Vector128.Narrow(Round(low), Round(high));
        pixel[0] = (byte)values[0];
        pixel[1] = (byte)values[1];
        pixel[2] = (byte)values[2];
        pixel[3] = (byte)values[3];

        static Vector128<ulong> Round(Vector128<double> value)
        {
            var clamped = Vector128.Min(Vector128.Max(value, Vector128<double>.Zero), Vector128<double>.One);
            return ((clamped * 255.0) + Vector128.Create(4503599627370496.0)).AsUInt64();
        }
    }
}
