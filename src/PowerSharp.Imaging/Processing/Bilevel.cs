// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using System.Threading;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Dithering;
using PowerSharp.Imaging.Processing.Quantization;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

/// <summary>Bilevel thresholding (spec 14 FR-IMG-594).</summary>
public static partial class ImageProcessor
{
    /// <summary>
    /// Reduces an image to black and white: an image of <see cref="PixelFormat.Indexed1"/> in which a set bit is white. The luminance
    /// is <c>(77R + 150G + 29B + 128) >> 8</c> of the pixel composited over white.
    /// </summary>
    /// <param name="source">The image; it is not changed. Its format is not an indexed one.</param>
    /// <param name="options">The method and the fixed threshold.</param>
    /// <param name="cancellationToken">The token that stops the work, checked once per row.</param>
    /// <returns>The 1-bit image; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static RasterImage Threshold(RasterImage source, BilevelOptions options, CancellationToken cancellationToken = default)
    {
        return ThresholdAt(source, options, SimdLevels.Best, cancellationToken);
    }

    /// <summary>Converts with the vector kernels of one level, for the determinism tests.</summary>
    internal static RasterImage ThresholdAt(RasterImage source, BilevelOptions options, SimdLevel level, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);

        int width = source.Width;
        byte[] row = ArrayPool<byte>.Shared.Rent(checked(width * 4));
        RasterImage? result = null;
        try
        {
            // The lowest luminance that is white.
            int white = options.Threshold;
            if (options.Method == BilevelMethod.Otsu)
            {
                long[] histogram = new long[256];
                for (int y = 0; y < source.Height; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ReadOnlySpan<byte> gray = LoadGray(source, y, row, level);
                    for (int i = 0; i < gray.Length; i += 4)
                    {
                        histogram[gray[i]]++;
                    }
                }

                white = OtsuThreshold(histogram) + 1;
            }

            result = RasterImage.Create(width, source.Height, PixelFormat.Indexed1);
            result.SetDpi(source.DpiX, source.DpiY);
            FloydSteinberg? diffusion = options.Method == BilevelMethod.FloydSteinberg ? new FloydSteinberg(width) : null;
            PaletteLookup? blackAndWhite = options.Method is BilevelMethod.FloydSteinberg or BilevelMethod.Bayer8x8
                ? new PaletteLookup([0, 0, 0, 255, 255, 255, 255, 255], alphaBreaksTies: false)
                : null;
            byte[] indices = new byte[width];
            for (int y = 0; y < source.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Span<byte> gray = LoadGray(source, y, row, level);
                if (diffusion is not null)
                {
                    diffusion.MapRow(gray, indices, blackAndWhite!);
                }
                else if (blackAndWhite is not null)
                {
                    BayerDither.Apply(gray, y, 2);
                    for (int x = 0; x < width; x++)
                    {
                        indices[x] = (byte)(gray[x * 4] >= 128 ? 1 : 0);
                    }
                }
                else
                {
                    for (int x = 0; x < width; x++)
                    {
                        indices[x] = (byte)(gray[x * 4] >= white ? 1 : 0);
                    }
                }

                // The new image is clear, so only the white pixels are written.
                Span<byte> output = result.GetRowSpan(y);
                for (int x = 0; x < width; x++)
                {
                    output[x >> 3] |= (byte)(indices[x] << (7 - (x & 7)));
                }
            }

            return result;
        }
        catch
        {
            result?.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }

    /// <summary>
    /// Otsu's threshold (1979): the level k that maximizes the between-class variance of the classes [0, k] and [k + 1, 255], ties to
    /// the lower level. The comparison is exact.
    /// </summary>
    /// <param name="histogram">The number of pixels of each of the 256 levels.</param>
    internal static int OtsuThreshold(ReadOnlySpan<long> histogram)
    {
        long count = 0;
        long sum = 0;
        for (int i = 0; i < histogram.Length; i++)
        {
            count += histogram[i];
            sum += i * histogram[i];
        }

        // The variance is proportional to (N × S0 − n0 × S)² ÷ (n0 × (N − n0)), n0 and S0 being the count and sum of the dark class.
        int best = 0;
        BigInteger bestNumerator = BigInteger.Zero;
        BigInteger bestDenominator = BigInteger.One;
        long dark = 0;
        long darkSum = 0;
        for (int k = 0; k < histogram.Length - 1; k++)
        {
            dark += histogram[k];
            darkSum += k * histogram[k];
            if (dark == 0 || dark == count)
            {
                continue;
            }

            BigInteger difference = ((BigInteger)count * darkSum) - ((BigInteger)dark * sum);
            BigInteger numerator = difference * difference;
            BigInteger denominator = (BigInteger)dark * (count - dark);
            if (numerator * bestDenominator > bestNumerator * denominator)
            {
                (best, bestNumerator, bestDenominator) = (k, numerator, denominator);
            }
        }

        return best;
    }

    // One row as opaque RGBA8 grays: composited over white, then the luminance in all three channels.
    private static Span<byte> LoadGray(RasterImage source, int y, byte[] row, SimdLevel level)
    {
        Span<byte> rgba = row.AsSpan(0, source.Width * 4);
        PixelConverter.Convert(source.GetRowSpan(y), source.PixelFormat, rgba, PixelFormat.Rgba32, source.Width, default, null, new Rgba32(255, 255, 255, 255), level);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            byte gray = (byte)(((77 * rgba[i]) + (150 * rgba[i + 1]) + (29 * rgba[i + 2]) + 128) >> 8);
            rgba[i] = gray;
            rgba[i + 1] = gray;
            rgba[i + 2] = gray;
            rgba[i + 3] = 255;
        }

        return rgba;
    }
}
