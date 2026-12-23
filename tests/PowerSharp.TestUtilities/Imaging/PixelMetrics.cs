// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Testing.Imaging;

/// <summary>The differences of one channel.</summary>
/// <param name="Mean">The mean absolute difference, from 0 to 255.</param>
/// <param name="Max">The largest absolute difference.</param>
public sealed record ChannelStats(double Mean, int Max);

/// <summary>The differences of the pixels of two images, on straight-alpha values (FR-TST-142).</summary>
/// <param name="ShareAbove2">The share of the pixels, from 0 to 1, with a channel that differs by more than 2.</param>
/// <param name="ShareAbove16">The share of the pixels with a channel that differs by more than 16.</param>
/// <param name="MaxChannelDifference">The largest difference of any channel.</param>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
/// <param name="Alpha">The alpha channel.</param>
public sealed record PixelMetrics(double ShareAbove2, double ShareAbove16, int MaxChannelDifference, ChannelStats Red, ChannelStats Green, ChannelStats Blue, ChannelStats Alpha)
{
    /// <summary>Compares two images.</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <param name="mask">Regions that count as equal, or <see langword="null"/>.</param>
    /// <returns>The metrics.</returns>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    public static PixelMetrics Compute(RgbaImage expected, RgbaImage actual, ImageMask? mask = null)
    {
        ImageComparer.RequireSameSize(expected, actual);
        byte[] a = expected.Pixels;
        byte[] b = (mask is null ? actual : mask.Apply(expected, actual)).Pixels;
        Span<long> sums = stackalloc long[4];
        Span<int> largest = stackalloc int[4];
        int above2 = 0;
        int above16 = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            int pixel = 0;
            for (int c = 0; c < 4; c++)
            {
                int difference = Math.Abs(a[i + c] - b[i + c]);
                sums[c] += difference;
                largest[c] = Math.Max(largest[c], difference);
                pixel = Math.Max(pixel, difference);
            }

            above2 += pixel > 2 ? 1 : 0;
            above16 += pixel > 16 ? 1 : 0;
        }

        double count = a.Length / 4;
        var channels = new ChannelStats[4];
        for (int c = 0; c < 4; c++)
        {
            channels[c] = new ChannelStats(sums[c] / count, largest[c]);
        }

        return new PixelMetrics(above2 / count, above16 / count, channels.Max(static channel => channel.Max), channels[0], channels[1], channels[2], channels[3]);
    }
}

/// <summary>All metrics of two images (spec 36 section 3.4).</summary>
/// <param name="Ssim">The structural similarity (FR-TST-141).</param>
/// <param name="Pixels">The differences of the pixels (FR-TST-142).</param>
public sealed record ImageComparison(double Ssim, PixelMetrics Pixels)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"SSIM {Ssim:F5}, {Pixels.ShareAbove2:P3} of the pixels above 2/255, {Pixels.ShareAbove16:P3} above 16/255, largest difference {Pixels.MaxChannelDifference}");
    }
}

/// <summary>Compares images with the metrics of spec 36 section 6.3.</summary>
public static class ImageComparer
{
    /// <summary>Compares two images.</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <param name="mask">Regions that do not count, or <see langword="null"/>.</param>
    /// <returns>The metrics; the SSIM is that of the images over white.</returns>
    /// <exception cref="ArgumentException">The sizes differ, or the images are smaller than the SSIM window.</exception>
    public static ImageComparison Compare(RgbaImage expected, RgbaImage actual, ImageMask? mask = null)
    {
        RequireSameSize(expected, actual);
        RgbaImage masked = mask is null ? actual : mask.Apply(expected, actual);
        return new ImageComparison(Imaging.Ssim.Compute(expected, masked), PixelMetrics.Compute(expected, masked));
    }

    internal static void RequireSameSize(RgbaImage expected, RgbaImage actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            throw new ArgumentException($"The images have different sizes: {expected.Width} x {expected.Height} and {actual.Width} x {actual.Height}.", nameof(actual));
        }
    }
}
