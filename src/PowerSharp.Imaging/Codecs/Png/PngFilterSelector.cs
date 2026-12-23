// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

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
        previous = type is 2 or 3 or 4 ? previous[..length] : previous;
        output = output[..length];
        if (type == 0)
        {
            raw.CopyTo(output);
            return;
        }

        // The first pixel has no left neighbour. From the second on every predictor reads bytes that are known, so the bytes of a vector do not depend on each other.
        int head = Math.Min(unit, length);
        for (int index = 0; index < head; index++)
        {
            output[index] = (byte)(raw[index] - (type switch { 1 => 0, 3 => previous[index] >> 1, _ => previous[index] }));
        }

        int position = head;
        if (Vector.IsHardwareAccelerated)
        {
            for (; position <= length - Vector<byte>.Count; position += Vector<byte>.Count)
            {
                var value = new Vector<byte>(raw[position..]);
                Vector<byte> predicted = type switch
                {
                    1 => new Vector<byte>(raw[(position - unit)..]),
                    2 => new Vector<byte>(previous[position..]),
                    3 => Mean(new Vector<byte>(raw[(position - unit)..]), new Vector<byte>(previous[position..])),
                    _ => Paeth(new Vector<byte>(raw[(position - unit)..]), new Vector<byte>(previous[position..]), new Vector<byte>(previous[(position - unit)..])),
                };
                (value - predicted).CopyTo(output[position..]);
            }
        }

        for (; position < length; position++)
        {
            int left = raw[position - unit];
            output[position] = (byte)(raw[position] - (type switch
            {
                1 => left,
                2 => previous[position],
                3 => (left + previous[position]) >> 1,
                _ => Paeth(left, previous[position], previous[position - unit]),
            }));
        }
    }

    /// <summary>Sums the absolute values of the bytes read as signed numbers (PNG section 12.8): the lower the sum, the nearer the bytes are to zero.</summary>
    /// <param name="bytes">The filtered bytes.</param>
    /// <returns>The sum.</returns>
    internal static long AbsoluteSum(ReadOnlySpan<byte> bytes)
    {
        long sum = 0;
        int position = 0;
        while (Vector.IsHardwareAccelerated && bytes.Length - position >= Vector<byte>.Count)
        {
            // A lane of 16 bits holds the sum of 128 vectors of two values of at most 128 each.
            Vector<ushort> partial = Vector<ushort>.Zero;
            for (int count = 0; count < 128 && bytes.Length - position >= Vector<byte>.Count; count++, position += Vector<byte>.Count)
            {
                var value = new Vector<byte>(bytes[position..]);
                Vector.Widen(Vector.Min(value, Vector<byte>.Zero - value), out Vector<ushort> low, out Vector<ushort> high);
                partial += low + high;
            }

            Vector.Widen(partial, out Vector<uint> first, out Vector<uint> second);
            sum += Vector.Sum(first + second);
        }

        foreach (byte value in bytes[position..])
        {
            int signed = (sbyte)value;
            sum += signed < 0 ? -signed : signed;
        }

        return sum;
    }

    // The mean of two bytes, rounded down, without a carry into the next byte.
    private static Vector<byte> Mean(Vector<byte> left, Vector<byte> above)
    {
        return (left & above) + (Vector.ShiftRightLogical(left ^ above, 1) & new Vector<byte>(0x7F));
    }

    // The Paeth predictor in bytes. The distances of the estimate a + b - c are |b - c| from a, |a - c| from b, and from c the difference of the two when b and a lie on
    // different sides of c. On the same side the distance from c is their sum, which is never the smallest, so that any value that is not smaller stands for it.
    private static Vector<byte> Paeth(Vector<byte> left, Vector<byte> above, Vector<byte> upperLeft)
    {
        var higherAbove = Vector.Max(above, upperLeft);
        var higherLeft = Vector.Max(left, upperLeft);
        Vector<byte> distanceLeft = higherAbove - Vector.Min(above, upperLeft);
        Vector<byte> distanceAbove = higherLeft - Vector.Min(left, upperLeft);
        var sameSide = Vector.Equals(Vector.Equals(higherAbove, above), Vector.Equals(higherLeft, left));
        var nearer = Vector.Min(distanceLeft, distanceAbove);
        Vector<byte> distanceUpperLeft = sameSide | (Vector.Max(distanceLeft, distanceAbove) - nearer);
        var takeLeft = Vector.Equals(Vector.Min(nearer, distanceUpperLeft), distanceLeft);
        var takeAbove = Vector.Equals(Vector.Min(distanceAbove, distanceUpperLeft), distanceAbove);
        return Vector.ConditionalSelect(takeLeft, left, Vector.ConditionalSelect(takeAbove, above, upperLeft));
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
