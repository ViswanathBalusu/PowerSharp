// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Rendering.Images.Compression;

/// <summary>Tells a graphic, such as a screenshot or a chart, from a photograph, and an opaque image from one with alpha (spec 14 section 6.5.4, FR-IMG-137).</summary>
internal static class ContentClassifier
{
    private const int LongSide = 256;
    private const int BitsPerChannel = 5;
    private const int MaxColors = 4096;
    private const int FrequentColors = 16;

    /// <summary>
    /// Decides whether an opaque image is a graphic: on a thumbnail with a long side of 256 pixels and 5 bits per channel it has at most 4,096 colours, of which 16 cover half of the
    /// pixels or more.
    /// </summary>
    /// <param name="image">The image, without a palette.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns><see langword="true"/> for a graphic, <see langword="false"/> for a photograph.</returns>
    internal static bool IsGraphic(RasterImage image, CancellationToken cancellationToken)
    {
        int longSide = Math.Max(image.Width, image.Height);
        if (longSide <= LongSide)
        {
            return HasFewColors(image, cancellationToken);
        }

        int width = Math.Max(1, (int)((((long)image.Width * LongSide) + (longSide / 2)) / longSide));
        int height = Math.Max(1, (int)((((long)image.Height * LongSide) + (longSide / 2)) / longSide));
        cancellationToken.ThrowIfCancellationRequested();
        using RasterImage thumbnail = Resampler.Resample(image, width, height, ResampleFilter.Box);
        return HasFewColors(thumbnail, cancellationToken);
    }

    /// <summary>Tells whether every pixel of an image is opaque.</summary>
    /// <param name="image">The image, without a palette.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns><see langword="true"/> when no pixel is translucent.</returns>
    internal static bool IsOpaque(RasterImage image, CancellationToken cancellationToken)
    {
        if (image.PixelFormat is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.Rgb24 or PixelFormat.Rgb48)
        {
            return true;
        }

        byte[] row = new byte[image.Width * 4];
        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, row, PixelFormat.Rgba32, image.Width);
            for (int alpha = 3; alpha < row.Length; alpha += 4)
            {
                if (row[alpha] != 255)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool HasFewColors(RasterImage image, CancellationToken cancellationToken)
    {
        const int Drop = 8 - BitsPerChannel;
        int[] counts = new int[1 << (3 * BitsPerChannel)];
        int colors = 0;
        byte[] row = new byte[image.Width * 3];
        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, row, PixelFormat.Rgb24, image.Width);
            for (int x = 0; x < row.Length; x += 3)
            {
                int color = (row[x] >> Drop << (2 * BitsPerChannel)) | (row[x + 1] >> Drop << BitsPerChannel) | (row[x + 2] >> Drop);
                if (counts[color]++ == 0)
                {
                    colors++;
                }
            }
        }

        if (colors > MaxColors)
        {
            return false;
        }

        Array.Sort(counts);
        long frequent = 0;
        for (int i = 1; i <= FrequentColors; i++)
        {
            frequent += counts[^i];
        }

        return frequent * 2 >= (long)image.Width * image.Height;
    }
}
