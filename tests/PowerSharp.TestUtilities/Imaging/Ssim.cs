// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace PowerSharp.Testing.Imaging;

/// <summary>
/// The structural similarity index of Wang, Bovik, Sheikh and Simoncelli (IEEE Transactions on Image Processing 13(4), 2004) as spec 36 section 6.3 fixes it (FR-TST-141): BT.709
/// luma of gamma-encoded values, an 11 × 11 Gaussian window with σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, over the valid region, the mean of the windows.
/// </summary>
/// <remarks>Only additions, multiplications and divisions of doubles in a fixed order, and window weights that are constants, so the value is the same on every platform.</remarks>
public static class Ssim
{
    /// <summary>The side of the window. An image must be at least this large in both directions.</summary>
    public const int WindowSize = 11;

    private const int Radius = WindowSize / 2;
    private const double C1 = 6.5025; // (0.01 × 255)²
    private const double C2 = 58.5225; // (0.03 × 255)²

    // exp(-k² / 4.5) for k = 0 to 5, divided by the sum over the 11 taps.
    private static readonly double[] s_weights = [0.26601172486179436, 0.2130055377112537, 0.10936068950970002, 0.03600077212843083, 0.007598758135239185, 0.00102838008447911];

    /// <summary>Computes the index of two images over white.</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <param name="mask">Regions that do not count, or <see langword="null"/>.</param>
    /// <returns>The mean over the image; 1 for equal images.</returns>
    /// <exception cref="ArgumentException">The sizes differ, or the images are smaller than the window.</exception>
    public static double Compute(RgbaImage expected, RgbaImage actual, ImageMask? mask = null)
    {
        return Compute(expected, actual, 255, mask);
    }

    /// <summary>Computes the index of two images over a gray.</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <param name="background">The gray under transparent pixels: 255 for white, 0 for black (RR-TST-005).</param>
    /// <param name="mask">Regions that do not count, or <see langword="null"/>.</param>
    /// <returns>The mean over the image; 1 for equal images.</returns>
    /// <exception cref="ArgumentException">The sizes differ, or the images are smaller than the window.</exception>
    public static double Compute(RgbaImage expected, RgbaImage actual, byte background, ImageMask? mask = null)
    {
        ImageComparer.RequireSameSize(expected, actual);
        RgbaImage masked = mask is null ? actual : mask.Apply(expected, actual);
        return Compute(Luma(expected.Over(background)), Luma(masked.Over(background)), expected.Width, expected.Height);
    }

    /// <summary>Computes the index of two planes, for callers that have luma or coverage values and no images.</summary>
    /// <param name="expected">The values of the baseline from 0 to 255, row by row.</param>
    /// <param name="actual">The values of the image.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The mean over the planes.</returns>
    /// <exception cref="ArgumentException">A plane has a wrong length or is smaller than the window.</exception>
    public static double Compute(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, int width, int height)
    {
        if (width < WindowSize || height < WindowSize)
        {
            throw new ArgumentException($"SSIM needs at least {WindowSize} x {WindowSize} pixels; the image has {width} x {height}.", nameof(width));
        }

        if (expected.Length != (long)width * height || actual.Length != expected.Length)
        {
            throw new ArgumentException($"A plane of {width} x {height} needs {(long)width * height} values.", nameof(actual));
        }

        // Five blurred planes: x, y, x², y², xy. The rows blurred across are kept in a ring of 11; each output row then blurs down.
        int columns = width - (2 * Radius);
        double[][] ring = [.. Enumerable.Range(0, WindowSize * 5).Select(_ => new double[columns])];
        double[][] line = [.. Enumerable.Range(0, 5).Select(_ => new double[width])];
        double[][] blurred = [.. Enumerable.Range(0, 5).Select(_ => new double[columns])];
        double total = 0;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<double> x0 = expected.Slice(y * width, width);
            ReadOnlySpan<double> y0 = actual.Slice(y * width, width);
            x0.CopyTo(line[0]);
            y0.CopyTo(line[1]);
            Multiply(x0, x0, line[2]);
            Multiply(y0, y0, line[3]);
            Multiply(x0, y0, line[4]);
            for (int plane = 0; plane < 5; plane++)
            {
                BlurAcross(line[plane], ring[(plane * WindowSize) + (y % WindowSize)]);
            }

            if (y < WindowSize - 1)
            {
                continue;
            }

            int first = y - (WindowSize - 1);
            for (int plane = 0; plane < 5; plane++)
            {
                BlurDown(ring, plane * WindowSize, first, blurred[plane]);
            }

            double sum = 0;
            for (int i = 0; i < columns; i++)
            {
                double mx = blurred[0][i];
                double my = blurred[1][i];
                double vx = blurred[2][i] - (mx * mx);
                double vy = blurred[3][i] - (my * my);
                double covariance = blurred[4][i] - (mx * my);
                sum += ((2 * mx * my) + C1) * ((2 * covariance) + C2) / (((mx * mx) + (my * my) + C1) * (vx + vy + C2));
            }

            total += sum;
        }

        return total / ((double)columns * (height - (2 * Radius)));
    }

    /// <summary>Gets the BT.709 luma of an opaque image from its gamma-encoded values.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The values from 0 to 255, row by row.</returns>
    public static double[] Luma(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        double[] luma = new double[image.Width * image.Height];
        byte[] pixels = image.Pixels;
        for (int i = 0, p = 0; i < luma.Length; i++, p += 4)
        {
            luma[i] = (0.2126 * pixels[p]) + (0.7152 * pixels[p + 1]) + (0.0722 * pixels[p + 2]);
        }

        return luma;
    }

    // The loops below work element by element, so the vector width changes no result.
    private static void Multiply(ReadOnlySpan<double> a, ReadOnlySpan<double> b, Span<double> result)
    {
        int i = 0;
        for (; i <= result.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            (new Vector<double>(a[i..]) * new Vector<double>(b[i..])).CopyTo(result[i..]);
        }

        for (; i < result.Length; i++)
        {
            result[i] = a[i] * b[i];
        }
    }

    private static void BlurAcross(ReadOnlySpan<double> source, Span<double> result)
    {
        int i = 0;
        for (; i <= result.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            Vector<double> sum = new Vector<double>(source[(i + Radius)..]) * s_weights[0];
            for (int k = 1; k <= Radius; k++)
            {
                sum += (new Vector<double>(source[(i + Radius - k)..]) + new Vector<double>(source[(i + Radius + k)..])) * s_weights[k];
            }

            sum.CopyTo(result[i..]);
        }

        for (; i < result.Length; i++)
        {
            double sum = source[i + Radius] * s_weights[0];
            for (int k = 1; k <= Radius; k++)
            {
                sum += (source[i + Radius - k] + source[i + Radius + k]) * s_weights[k];
            }

            result[i] = sum;
        }
    }

    private static void BlurDown(double[][] ring, int start, int first, Span<double> result)
    {
        double[] Row(int offset)
        {
            return ring[start + ((first + offset) % WindowSize)];
        }

        Multiply(Row(Radius), s_weights[0], result);
        for (int k = 1; k <= Radius; k++)
        {
            AddScaledSum(Row(Radius - k), Row(Radius + k), s_weights[k], result);
        }
    }

    private static void Multiply(ReadOnlySpan<double> a, double factor, Span<double> result)
    {
        ReadOnlySpan<Vector<double>> vectors = MemoryMarshal.Cast<double, Vector<double>>(a);
        Span<Vector<double>> targets = MemoryMarshal.Cast<double, Vector<double>>(result);
        for (int i = 0; i < targets.Length; i++)
        {
            targets[i] = vectors[i] * factor;
        }

        for (int i = targets.Length * Vector<double>.Count; i < result.Length; i++)
        {
            result[i] = a[i] * factor;
        }
    }

    private static void AddScaledSum(ReadOnlySpan<double> a, ReadOnlySpan<double> b, double factor, Span<double> result)
    {
        ReadOnlySpan<Vector<double>> first = MemoryMarshal.Cast<double, Vector<double>>(a);
        ReadOnlySpan<Vector<double>> second = MemoryMarshal.Cast<double, Vector<double>>(b);
        Span<Vector<double>> targets = MemoryMarshal.Cast<double, Vector<double>>(result);
        for (int i = 0; i < targets.Length; i++)
        {
            targets[i] += (first[i] + second[i]) * factor;
        }

        for (int i = targets.Length * Vector<double>.Count; i < result.Length; i++)
        {
            result[i] += (a[i] + b[i]) * factor;
        }
    }
}
