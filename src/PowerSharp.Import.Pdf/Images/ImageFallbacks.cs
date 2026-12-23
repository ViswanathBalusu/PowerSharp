// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>What happens to images that are too large or cannot be decoded (spec 31 FR-IMP-168, FR-IMP-169).</summary>
internal static class ImageFallbacks
{
    /// <summary>The alt text of a placeholder.</summary>
    public const string AlternateText = "Image could not be imported";

    // Neutral gray.
    private const byte Gray = 0x80;

    /// <summary>Gets the factor by which an image is reduced in both directions to stay within the limit.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="maxPixels">The most pixels of an image.</param>
    /// <returns>The smallest whole factor; 1 when the image fits.</returns>
    public static int ReductionFactor(long width, long height, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPixels, 1);
        if (Pixels(width, height, 1) <= maxPixels)
        {
            return 1;
        }

        // The square root is a lower bound up to rounding; the pixels at the edges can need a little more.
        int factor = (int)Math.Max(1, Math.Min(int.MaxValue / 2, Math.Sqrt((double)width * height / maxPixels)) - 1);
        int above = factor;
        while (Pixels(width, height, above) > maxPixels)
        {
            above = (int)Math.Min(int.MaxValue, above * 2L);
        }

        while (factor < above)
        {
            int middle = factor + ((above - factor) / 2);
            if (Pixels(width, height, middle) <= maxPixels)
            {
                above = middle;
            }
            else
            {
                factor = middle + 1;
            }
        }

        return factor;
    }

    /// <summary>Gets a length after the reduction.</summary>
    /// <param name="length">The width or height.</param>
    /// <param name="factor">The factor.</param>
    /// <returns>The length, rounded up.</returns>
    public static int Reduce(int length, int factor)
    {
        return (int)(((long)length + factor - 1) / factor);
    }

    /// <summary>Makes the PNG file of the placeholder: one gray pixel, which is stretched to the bounds of the image.</summary>
    /// <returns>The file.</returns>
    public static byte[] CreatePlaceholder()
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Rgb24);
        image.GetRowSpan(0)[..3].Fill(Gray);
        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }

    /// <summary>Reports a placeholder (PS3113).</summary>
    /// <param name="guard">The guard of the import.</param>
    public static void ReportPlaceholder(LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        guard.Aggregator?.Report(DiagnosticDescriptors.PdfImageUnsupported);
    }

    private static long Pixels(long width, long height, int factor)
    {
        return ((width + factor - 1) / factor) * ((height + factor - 1) / factor);
    }
}
