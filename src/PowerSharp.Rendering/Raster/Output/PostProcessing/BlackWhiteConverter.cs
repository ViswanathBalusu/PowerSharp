// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Reduces a grey image to black and white (FR-RAS-303, spec 25 section 6.8, T25.09.06).</summary>
internal static class BlackWhiteConverter
{
    private const int DarkestMidTone = 32;
    private const int LightestMidTone = 223;

    private static readonly byte[] s_palette = [0, 0, 0, 255, 255, 255, 255, 255];

    /// <summary>Converts an image.</summary>
    /// <param name="gray">The luminance of the page, <see cref="PixelFormat.Gray8"/>.</param>
    /// <param name="conversion">The conversion.</param>
    /// <param name="ct">The token that stops the work.</param>
    /// <returns>The image, in which a set bit is white, its palette and the conversion that <see cref="BlackWhiteConversion.Auto"/> chose; the caller disposes the image.</returns>
    internal static ConvertedPixels Convert(RasterImage gray, BlackWhiteConversion conversion, CancellationToken ct)
    {
        BlackWhiteConversion used = conversion == BlackWhiteConversion.Auto ? Choose(gray, ct) : conversion;
        BilevelOptions options = used switch
        {
            BlackWhiteConversion.Threshold25 => new BilevelOptions { Threshold = 64 },
            BlackWhiteConversion.Threshold75 => new BilevelOptions { Threshold = 192 },
            BlackWhiteConversion.Otsu => new BilevelOptions { Method = BilevelMethod.Otsu },
            BlackWhiteConversion.OrderedDither => new BilevelOptions { Method = BilevelMethod.Bayer8x8 },
            BlackWhiteConversion.FloydSteinberg => new BilevelOptions { Method = BilevelMethod.FloydSteinberg },
            _ => new BilevelOptions { Threshold = 128 },
        };
        return new ConvertedPixels(ImageProcessor.Threshold(gray, options, ct), s_palette, used);
    }

    // Line art and text have few mid-tones and stay sharp with a threshold; pictures and gradients need the diffusion.
    private static BlackWhiteConversion Choose(RasterImage gray, CancellationToken ct)
    {
        long midTones = 0;
        for (int y = 0; y < gray.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            foreach (byte value in gray.GetRowSpan(y))
            {
                midTones += value is >= DarkestMidTone and <= LightestMidTone ? 1 : 0;
            }
        }

        return midTones * 10 < (long)gray.Width * gray.Height ? BlackWhiteConversion.Threshold50 : BlackWhiteConversion.FloydSteinberg;
    }
}
