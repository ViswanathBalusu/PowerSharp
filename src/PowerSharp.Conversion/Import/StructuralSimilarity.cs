// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Conversion;

/// <summary>
/// The structural similarity index (SSIM) of Wang, Bovik, Sheikh and Simoncelli (IEEE Transactions on Image Processing 13(4), 2004) as spec 36 section 6.3 fixes it for the tests of
/// PowerSharp: a Gaussian window of 11 by 11 with a deviation of 1.5, K1 = 0.01, K2 = 0.03, L = 255, over the region where the window is inside, the mean of the windows.
/// </summary>
/// <remarks>Only additions, multiplications and divisions in a fixed order, so the value is the same everywhere.</remarks>
internal static class StructuralSimilarity
{
    /// <summary>The side of the window. A picture has to be at least this large.</summary>
    public const int WindowSize = 11;

    private const int Radius = WindowSize / 2;
    private const int Planes = 5;
    private const double C1 = 6.5025; // (0.01 * 255) squared
    private const double C2 = 58.5225; // (0.03 * 255) squared

    // exp(-k * k / 4.5) for k from 0 to 5, divided by the sum over the window.
    private static readonly double[] s_weights = [0.26601172486179436, 0.2130055377112537, 0.10936068950970002, 0.03600077212843083, 0.007598758135239185, 0.00102838008447911];

    /// <summary>Computes the index.</summary>
    /// <param name="expected">The luma of the first picture from 0 to 255, row by row.</param>
    /// <param name="actual">The luma of the second picture.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The mean over the picture; 1 for equal pictures.</returns>
    /// <exception cref="ArgumentException">A picture has another size, or is smaller than the window.</exception>
    public static double Compute(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, WindowSize);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, WindowSize);
        if (expected.Length != (long)width * height || actual.Length != expected.Length)
        {
            throw new ArgumentException("The pictures do not have this size.", nameof(actual));
        }

        // The means of x, y, x * x, y * y and x * y in the window. The last rows, averaged across, are kept in a ring.
        int columns = width - (2 * Radius);
        double[] ring = new double[WindowSize * Planes * columns];
        double[] products = new double[Planes * width];
        double total = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double a = expected[(y * width) + x];
                double b = actual[(y * width) + x];
                products[x] = a;
                products[width + x] = b;
                products[(2 * width) + x] = a * a;
                products[(3 * width) + x] = b * b;
                products[(4 * width) + x] = a * b;
            }

            Span<double> row = ring.AsSpan(y % WindowSize * Planes * columns, Planes * columns);
            for (int plane = 0; plane < Planes; plane++)
            {
                AverageAcross(products.AsSpan(plane * width, width), row.Slice(plane * columns, columns));
            }

            if (y >= WindowSize - 1)
            {
                total += AddRow(ring, y - Radius, columns);
            }
        }

        return total / ((double)columns * (height - (2 * Radius)));
    }

    private static void AverageAcross(ReadOnlySpan<double> source, Span<double> result)
    {
        for (int i = 0; i < result.Length; i++)
        {
            double sum = source[i + Radius] * s_weights[0];
            for (int k = 1; k <= Radius; k++)
            {
                sum += (source[i + Radius - k] + source[i + Radius + k]) * s_weights[k];
            }

            result[i] = sum;
        }
    }

    private static double AddRow(double[] ring, int middle, int columns)
    {
        Span<double> mean = stackalloc double[Planes];
        double sum = 0;
        for (int i = 0; i < columns; i++)
        {
            for (int plane = 0; plane < Planes; plane++)
            {
                double value = At(ring, middle, plane, i, columns) * s_weights[0];
                for (int k = 1; k <= Radius; k++)
                {
                    value += (At(ring, middle - k, plane, i, columns) + At(ring, middle + k, plane, i, columns)) * s_weights[k];
                }

                mean[plane] = value;
            }

            double both = mean[0] * mean[1];
            double squares = (mean[0] * mean[0]) + (mean[1] * mean[1]);
            double variances = mean[2] + mean[3] - squares;
            sum += ((2 * both) + C1) * ((2 * (mean[4] - both)) + C2) / ((squares + C1) * (variances + C2));
        }

        return sum;
    }

    private static double At(double[] ring, int row, int plane, int column, int columns)
    {
        return ring[(((row % WindowSize * Planes) + plane) * columns) + column];
    }
}
