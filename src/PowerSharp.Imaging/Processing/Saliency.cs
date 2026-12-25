// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging;

public static partial class ImageProcessor
{
    private const int SaliencySide = 128;
    private const double SaliencyBlur = 4;
    private const double CenterBias = 0.3;
    private const int WeightBits = 16;
    private const int BlurRadius = 12;

    /// <summary>
    /// Estimates the point of an image that draws the eye (spec 14 section 6.4.4): edges, blurred and weighted towards the centre, on a gray thumbnail with a long side of 128 pixels;
    /// the point is the mean of the tenth of the pixels with the most of it. The weights are rounded to integers, so the same image gives the same point on every platform.
    /// </summary>
    /// <param name="image">The image, without a palette.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The point as fractions of the width and the height; the centre for an image without edges.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public static (double X, double Y) EstimateSaliency(RasterImage image, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        int longSide = Math.Max(image.Width, image.Height);
        int width = Math.Max(1, (int)((((long)image.Width * SaliencySide) + (longSide / 2)) / longSide));
        int height = Math.Max(1, (int)((((long)image.Height * SaliencySide) + (longSide / 2)) / longSide));

        // An enlarged thumbnail needs a filter without steps, which would be edges.
        ResampleFilter filter = longSide >= SaliencySide ? ResampleFilter.Box : ResampleFilter.Triangle;
        using RasterImage gray = ToGray(image, width, height, filter, cancellationToken);
        int[] energy = Blur(Gradient(gray), width, height);

        int[] columns = Gaussian(width, (width - 1) / 2.0, CenterBias * SaliencySide);
        int[] rows = Gaussian(height, (height - 1) / 2.0, CenterBias * SaliencySide);
        long[] weighted = new long[energy.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                long bias = ((long)columns[x] * rows[y]) >> WeightBits;
                weighted[(y * width) + x] = (energy[(y * width) + x] * bias) >> WeightBits;
            }
        }

        // Every pixel with the energy of the last one of the top tenth counts, so equal pixels are treated alike.
        long[] ordered = (long[])weighted.Clone();
        Array.Sort(ordered);
        long threshold = Math.Max(1, ordered[ordered.Length - Math.Max(1, (ordered.Length + 9) / 10)]);
        long total = 0;
        long sumX = 0;
        long sumY = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                long value = weighted[(y * width) + x];
                if (value >= threshold)
                {
                    total += value;
                    sumX += value * ((2 * x) + 1);
                    sumY += value * ((2 * y) + 1);
                }
            }
        }

        return total == 0 ? (0.5, 0.5) : ((double)sumX / total / (2 * width), (double)sumY / total / (2 * height));
    }

    // The magnitude of the Sobel gradient in sixteenths, with the pixels of the edge repeated.
    private static int[] Gradient(RasterImage gray)
    {
        int width = gray.Width;
        int height = gray.Height;
        int[] result = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> above = gray.GetRowSpan(Math.Max(y - 1, 0));
            ReadOnlySpan<byte> row = gray.GetRowSpan(y);
            ReadOnlySpan<byte> below = gray.GetRowSpan(Math.Min(y + 1, height - 1));
            for (int x = 0; x < width; x++)
            {
                int left = Math.Max(x - 1, 0);
                int right = Math.Min(x + 1, width - 1);
                int horizontal = above[right] + (2 * row[right]) + below[right] - above[left] - (2 * row[left]) - below[left];
                int vertical = below[left] + (2 * below[x]) + below[right] - above[left] - (2 * above[x]) - above[right];
                result[(y * width) + x] = (int)Math.Round(16 * Math.Sqrt((horizontal * horizontal) + (vertical * vertical)));
            }
        }

        return result;
    }

    // A Gaussian blur over 3 standard deviations, first along the rows and then along the columns.
    private static int[] Blur(int[] values, int width, int height)
    {
        int[] kernel = Gaussian((2 * BlurRadius) + 1, BlurRadius, SaliencyBlur);
        long sum = 0;
        foreach (int weight in kernel)
        {
            sum += weight;
        }

        int[] across = new int[values.Length];
        int[] result = new int[values.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            int[] source = pass == 0 ? values : across;
            int[] target = pass == 0 ? across : result;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    long value = sum / 2;
                    for (int i = -BlurRadius; i <= BlurRadius; i++)
                    {
                        int at = pass == 0
                            ? (y * width) + Math.Clamp(x + i, 0, width - 1)
                            : (Math.Clamp(y + i, 0, height - 1) * width) + x;
                        value += (long)source[at] * kernel[i + BlurRadius];
                    }

                    target[(y * width) + x] = (int)(value / sum);
                }
            }
        }

        return result;
    }

    // Values of a Gaussian as fractions of 65,536; the rounding hides the last bits in which the exponential function of platforms can differ.
    private static int[] Gaussian(int count, double center, double deviation)
    {
        int[] result = new int[count];
        for (int i = 0; i < count; i++)
        {
            double distance = (i - center) / deviation;
            result[i] = (int)Math.Round((1 << WeightBits) * DeterministicMath.Exp(-0.5 * distance * distance));
        }

        return result;
    }
}
