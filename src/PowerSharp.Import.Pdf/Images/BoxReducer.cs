// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>Averages squares of pixels while an image is decoded (spec 31 FR-IMP-168). Transparent pixels do not add to the color.</summary>
/// <param name="width">The width of the rows.</param>
/// <param name="factor">The side of the squares.</param>
internal sealed class BoxReducer(int width, int factor)
{
    // Red, green, blue and the weight of each square, and the number of its pixels.
    private const int Sums = 5;

    private readonly long[] _sums = new long[ImageFallbacks.Reduce(width, factor) * Sums];

    /// <summary>Adds a row.</summary>
    /// <param name="rgb">Its colors.</param>
    /// <param name="alpha">Its opacity, or nothing.</param>
    public void Add(ReadOnlySpan<byte> rgb, ReadOnlySpan<byte> alpha)
    {
        for (int x = 0; x < width; x++)
        {
            Span<long> sum = _sums.AsSpan(x / factor * Sums, Sums);
            sum[4]++;
            int weight = alpha.IsEmpty ? 1 : alpha[x] / 255;
            sum[0] += rgb[3 * x] * weight;
            sum[1] += rgb[(3 * x) + 1] * weight;
            sum[2] += rgb[(3 * x) + 2] * weight;
            sum[3] += weight;
        }
    }

    /// <summary>Writes the averages of the rows since the last call.</summary>
    /// <param name="rgb">Receives the colors.</param>
    /// <param name="alpha">Receives the opacity, unless it is empty.</param>
    public void Flush(Span<byte> rgb, Span<byte> alpha)
    {
        for (int x = 0; x < _sums.Length / Sums; x++)
        {
            Span<long> sum = _sums.AsSpan(x * Sums, Sums);
            long weight = Math.Max(1, sum[3]);
            for (int c = 0; c < 3; c++)
            {
                rgb[(3 * x) + c] = (byte)((sum[c] + (weight / 2)) / weight);
            }

            if (!alpha.IsEmpty)
            {
                alpha[x] = (byte)(((sum[3] * 255) + (sum[4] / 2)) / sum[4]);
            }
        }

        Array.Clear(_sums);
    }
}
