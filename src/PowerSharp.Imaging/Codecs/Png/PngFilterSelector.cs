// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// Filters the scanlines that the PNG encoder writes (W3C PNG Third Edition, section 9 for the filters and section 12.8 for the choice;
/// FR-IMG-232): the five filter types, and the adaptive heuristic that takes, for every scanline, the filter whose output has the smallest
/// sum of absolute values when its bytes are read as signed numbers. The fixed strategies force one filter type.
/// </summary>
/// <remarks>
/// When two filters have the same sum the lower filter type wins, so the choice is deterministic. The filters work on the bytes of the
/// scanline, with <c>unit</c> the number of bytes per pixel (at least 1), exactly as the decoder reverses them (<see cref="PngUnfilter"/>).
/// </remarks>
internal static class PngFilterSelector
{
    /// <summary>The number of filter types.</summary>
    internal const int FilterCount = 5;

    /// <summary>Filters one scanline and writes the filter type byte followed by the filtered bytes.</summary>
    /// <param name="strategy">The strategy; <see cref="PngFilterStrategy.Adaptive"/> compares the five filters.</param>
    /// <param name="unit">The bytes per pixel: the distance to the corresponding byte of the previous pixel; at least 1.</param>
    /// <param name="raw">The packed bytes of the scanline.</param>
    /// <param name="previous">The packed bytes of the scanline above, or zeros for the first scanline; as long as <paramref name="raw"/>.</param>
    /// <param name="line">Receives the filter type and the filtered bytes; <c>raw.Length + 1</c> bytes.</param>
    /// <param name="scratch">A buffer of <c>raw.Length</c> bytes for the candidates of the adaptive strategy.</param>
    /// <returns>The filter type that was used.</returns>
    internal static byte Apply(PngFilterStrategy strategy, int unit, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> previous, Span<byte> line, Span<byte> scratch)
    {
        if (strategy != PngFilterStrategy.Adaptive)
        {
            byte type = FixedType(strategy);
            line[0] = type;
            Filter(type, unit, raw, previous, line[1..]);
            return type;
        }

        byte best = 0;
        long bestSum = long.MaxValue;
        for (byte type = 0; type < FilterCount; type++)
        {
            Span<byte> candidate = scratch[..raw.Length];
            Filter(type, unit, raw, previous, candidate);
            long sum = AbsoluteSum(candidate);
            if (sum < bestSum)
            {
                bestSum = sum;
                best = type;
                candidate.CopyTo(line[1..]);
            }
        }

        line[0] = best;
        return best;
    }

    /// <summary>Gets the filter type that a fixed strategy forces.</summary>
    /// <param name="strategy">A strategy other than <see cref="PngFilterStrategy.Adaptive"/>.</param>
    /// <returns>The filter type 0 to 4.</returns>
    internal static byte FixedType(PngFilterStrategy strategy)
    {
        return strategy switch
        {
            PngFilterStrategy.Sub => 1,
            PngFilterStrategy.Up => 2,
            PngFilterStrategy.Average => 3,
            PngFilterStrategy.Paeth => 4,
            _ => 0,
        };
    }

    /// <summary>Applies one filter to a scanline (PNG section 9.2): each byte minus the prediction from the bytes before and above it.</summary>
    /// <param name="type">The filter type 0 to 4.</param>
    /// <param name="unit">The bytes per pixel; at least 1.</param>
    /// <param name="raw">The packed bytes of the scanline.</param>
    /// <param name="previous">The scanline above, or zeros.</param>
    /// <param name="output">Receives <c>raw.Length</c> filtered bytes.</param>
    internal static void Filter(byte type, int unit, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> previous, Span<byte> output)
    {
        int length = raw.Length;
        switch (type)
        {
            case 1:
                for (int index = 0; index < length; index++)
                {
                    output[index] = (byte)(raw[index] - (index >= unit ? raw[index - unit] : 0));
                }

                break;
            case 2:
                for (int index = 0; index < length; index++)
                {
                    output[index] = (byte)(raw[index] - previous[index]);
                }

                break;
            case 3:
                for (int index = 0; index < length; index++)
                {
                    int left = index >= unit ? raw[index - unit] : 0;
                    output[index] = (byte)(raw[index] - ((left + previous[index]) >> 1));
                }

                break;
            case 4:
                for (int index = 0; index < length; index++)
                {
                    int left = index >= unit ? raw[index - unit] : 0;
                    int upperLeft = index >= unit ? previous[index - unit] : 0;
                    output[index] = (byte)(raw[index] - Paeth(left, previous[index], upperLeft));
                }

                break;
            default:
                raw.CopyTo(output);
                break;
        }
    }

    /// <summary>Sums the absolute values of the bytes read as signed numbers (PNG section 12.8): the lower the sum, the nearer the bytes are to zero.</summary>
    /// <param name="bytes">The filtered bytes.</param>
    /// <returns>The sum.</returns>
    internal static long AbsoluteSum(ReadOnlySpan<byte> bytes)
    {
        long sum = 0;
        foreach (byte value in bytes)
        {
            int signed = (sbyte)value;
            sum += signed < 0 ? -signed : signed;
        }

        return sum;
    }

    // The Paeth predictor (PNG section 9.4): the neighbour nearest to a + b - c, ties in the order left, above, upper left.
    private static int Paeth(int left, int above, int upperLeft)
    {
        int estimate = left + above - upperLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceAbove = Math.Abs(estimate - above);
        int distanceUpperLeft = Math.Abs(estimate - upperLeft);
        if (distanceLeft <= distanceAbove && distanceLeft <= distanceUpperLeft)
        {
            return left;
        }

        return distanceAbove <= distanceUpperLeft ? above : upperLeft;
    }
}
