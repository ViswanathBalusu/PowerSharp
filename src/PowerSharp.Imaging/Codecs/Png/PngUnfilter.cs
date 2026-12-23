// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// Reverses the five filter types of PNG filter method 0 on one scanline (W3C PNG Third Edition, section 9; FR-IMG-214). All arithmetic
/// is on unsigned bytes modulo 256, exactly as section 9.2 defines it, so the result does not depend on the hardware.
/// </summary>
/// <remarks>
/// <para>
/// "Up" adds the byte above and has no dependency along the row, so it adds 32 or 16 bytes at a time when <see cref="Vector256"/> or
/// <see cref="Vector128"/> is accelerated, and the bytes that are left one by one; the result is the same as the scalar loop because
/// the vector addition of bytes wraps modulo 256 too. "Sub", "Average" and "Paeth" depend on the byte that was just reconstructed to
/// the left, so they stay one byte at a time.
/// </para>
/// <para>
/// The first row of a pass has no previous row: the caller passes an empty span, which section 9.2 treats as a row of zeros.
/// </para>
/// </remarks>
internal static class PngUnfilter
{
    /// <summary>Filter type 0: the bytes are stored as they are.</summary>
    internal const byte None = 0;

    /// <summary>Filter type 1: the difference to the corresponding byte of the pixel to the left.</summary>
    internal const byte Sub = 1;

    /// <summary>Filter type 2: the difference to the byte above.</summary>
    internal const byte Up = 2;

    /// <summary>Filter type 3: the difference to the mean of the byte to the left and the byte above, rounded down.</summary>
    internal const byte Average = 3;

    /// <summary>Filter type 4: the difference to the Paeth predictor of the bytes to the left, above and above left.</summary>
    internal const byte Paeth = 4;

    /// <summary>
    /// Reverses the filter of one scanline in place.
    /// </summary>
    /// <param name="filterType">The filter type byte that precedes the scanline.</param>
    /// <param name="row">The filtered bytes of the scanline, without the filter type byte; replaced by the reconstructed bytes.</param>
    /// <param name="previous">The reconstructed bytes of the previous scanline of the same pass, or an empty span for the first scanline of a pass.</param>
    /// <param name="unit">The distance in bytes to the corresponding byte of the pixel to the left (<see cref="PngHeader.FilterUnitBytes"/>): 1 to 8.</param>
    /// <returns><see langword="true"/> when the filter type is 0 to 4; <see langword="false"/> for any other value, which is corrupt data, and the row is left unchanged.</returns>
    /// <exception cref="ArgumentException"><paramref name="previous"/> is neither empty nor as long as <paramref name="row"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is outside 1 to 8.</exception>
    internal static bool TryReverse(byte filterType, Span<byte> row, ReadOnlySpan<byte> previous, int unit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(unit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(unit, 8);
        if (!previous.IsEmpty && previous.Length != row.Length)
        {
            throw new ArgumentException("The previous scanline must be empty or as long as the scanline.", nameof(previous));
        }

        switch (filterType)
        {
            case None:
                return true;
            case Sub:
                ReverseSub(row, unit);
                return true;
            case Up:
                if (!previous.IsEmpty)
                {
                    ReverseUp(row, previous);
                }

                return true;
            case Average:
                if (previous.IsEmpty)
                {
                    ReverseAverageFirstRow(row, unit);
                }
                else
                {
                    ReverseAverage(row, previous, unit);
                }

                return true;
            case Paeth:
                if (previous.IsEmpty)
                {
                    // With b = c = 0 the predictor is always a (section 9.4), which is Sub.
                    ReverseSub(row, unit);
                }
                else
                {
                    ReversePaeth(row, previous, unit);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>The Paeth predictor of section 9.4: the one of a, b and c that is closest to a + b - c, preferring a, then b.</summary>
    /// <param name="left">The byte to the left (a).</param>
    /// <param name="above">The byte above (b).</param>
    /// <param name="aboveLeft">The byte above and to the left (c).</param>
    /// <returns>The predictor.</returns>
    internal static byte PaethPredictor(byte left, byte above, byte aboveLeft)
    {
        int estimate = left + above - aboveLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceAbove = Math.Abs(estimate - above);
        int distanceAboveLeft = Math.Abs(estimate - aboveLeft);
        if (distanceLeft <= distanceAbove && distanceLeft <= distanceAboveLeft)
        {
            return left;
        }

        return distanceAbove <= distanceAboveLeft ? above : aboveLeft;
    }

    /// <summary>Reverses "Up" one byte at a time: the reference that the vector path of <see cref="ReverseUp"/> must equal.</summary>
    /// <param name="row">The scanline.</param>
    /// <param name="previous">The previous scanline, as long as <paramref name="row"/>.</param>
    internal static void ReverseUpScalar(Span<byte> row, ReadOnlySpan<byte> previous)
    {
        for (int index = 0; index < row.Length; index++)
        {
            row[index] = (byte)(row[index] + previous[index]);
        }
    }

    /// <summary>Reverses "Up" with 32- or 16-byte vectors where they are accelerated and one byte at a time for the rest.</summary>
    /// <param name="row">The scanline.</param>
    /// <param name="previous">The previous scanline, as long as <paramref name="row"/>.</param>
    internal static void ReverseUp(Span<byte> row, ReadOnlySpan<byte> previous)
    {
        int index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                Span<byte> target = row.Slice(index, Vector256<byte>.Count);
                (Vector256.Create<byte>(target) + Vector256.Create(previous.Slice(index, Vector256<byte>.Count))).CopyTo(target);
            }
        }

        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                Span<byte> target = row.Slice(index, Vector128<byte>.Count);
                (Vector128.Create<byte>(target) + Vector128.Create(previous.Slice(index, Vector128<byte>.Count))).CopyTo(target);
            }
        }

        ReverseUpScalar(row[index..], previous[index..]);
    }

    private static void ReverseSub(Span<byte> row, int unit)
    {
        for (int index = unit; index < row.Length; index++)
        {
            row[index] = (byte)(row[index] + row[index - unit]);
        }
    }

    private static void ReverseAverageFirstRow(Span<byte> row, int unit)
    {
        // The byte above is 0, so the mean is the byte to the left halved; the first pixel has neither and is stored as it is.
        for (int index = unit; index < row.Length; index++)
        {
            row[index] = (byte)(row[index] + (row[index - unit] >> 1));
        }
    }

    private static void ReverseAverage(Span<byte> row, ReadOnlySpan<byte> previous, int unit)
    {
        int head = Math.Min(unit, row.Length);
        for (int index = 0; index < head; index++)
        {
            row[index] = (byte)(row[index] + (previous[index] >> 1));
        }

        for (int index = Vector128.IsHardwareAccelerated && unit is 3 or 4 ? ReverseAveragePixels(row, previous, unit) : head; index < row.Length; index++)
        {
            row[index] = (byte)(row[index] + ((row[index - unit] + previous[index]) >> 1));
        }
    }

    private static void ReversePaeth(Span<byte> row, ReadOnlySpan<byte> previous, int unit)
    {
        int head = Math.Min(unit, row.Length);
        for (int index = 0; index < head; index++)
        {
            // a = c = 0, so the predictor is b.
            row[index] = (byte)(row[index] + previous[index]);
        }

        for (int index = Vector128.IsHardwareAccelerated && unit is 3 or 4 ? ReversePaethPixels(row, previous, unit) : head; index < row.Length; index++)
        {
            row[index] = (byte)(row[index] + PaethPredictor(row[index - unit], previous[index], previous[index - unit]));
        }
    }

    // A pixel needs the one before it, so only the bytes of one pixel are worked on together. Returns the index of the first byte that is left, near the end of the row, where four
    // bytes cannot be read any more.
    private static int ReversePaethPixels(Span<byte> row, ReadOnlySpan<byte> previous, int unit)
    {
        int index = unit;
        if (row.Length < unit + sizeof(uint))
        {
            return Math.Min(unit, row.Length);
        }

        Vector128<byte> left = Pixel(row, 0);
        Vector128<byte> upperLeft = Pixel(previous, 0);
        for (; index <= row.Length - sizeof(uint); index += unit)
        {
            // PngFilterSelector explains the predictor in bytes.
            Vector128<byte> above = Pixel(previous, index);
            var higherAbove = Vector128.Max(above, upperLeft);
            var higherLeft = Vector128.Max(left, upperLeft);
            Vector128<byte> distanceLeft = higherAbove - Vector128.Min(above, upperLeft);
            Vector128<byte> distanceAbove = higherLeft - Vector128.Min(left, upperLeft);
            var sameSide = Vector128.Equals(Vector128.Equals(higherAbove, above), Vector128.Equals(higherLeft, left));
            var nearer = Vector128.Min(distanceLeft, distanceAbove);
            Vector128<byte> distanceUpperLeft = sameSide | (Vector128.Max(distanceLeft, distanceAbove) - nearer);
            var takeLeft = Vector128.Equals(Vector128.Min(nearer, distanceUpperLeft), distanceLeft);
            var takeAbove = Vector128.Equals(Vector128.Min(distanceAbove, distanceUpperLeft), distanceAbove);
            var predicted = Vector128.ConditionalSelect(takeLeft, left, Vector128.ConditionalSelect(takeAbove, above, upperLeft));
            left = Pixel(row, index) + predicted;
            Store(row.Slice(index, unit), left);
            upperLeft = above;
        }

        return index;
    }

    // As ReversePaethPixels, for the mean of left and above, rounded down.
    private static int ReverseAveragePixels(Span<byte> row, ReadOnlySpan<byte> previous, int unit)
    {
        int index = unit;
        if (row.Length < unit + sizeof(uint))
        {
            return Math.Min(unit, row.Length);
        }

        Vector128<byte> left = Pixel(row, 0);
        for (; index <= row.Length - sizeof(uint); index += unit)
        {
            Vector128<byte> above = Pixel(previous, index);
            left = Pixel(row, index) + (left & above) + (Vector128.ShiftRightLogical(left ^ above, 1) & Vector128.Create((byte)0x7F));
            Store(row.Slice(index, unit), left);
        }

        return index;
    }

    private static Vector128<byte> Pixel(ReadOnlySpan<byte> row, int index)
    {
        return Vector128.CreateScalar(BinaryPrimitives.ReadUInt32LittleEndian(row[index..])).AsByte();
    }

    private static void Store(Span<byte> pixel, Vector128<byte> value)
    {
        uint bytes = value.AsUInt32().ToScalar();
        pixel[0] = (byte)bytes;
        pixel[1] = (byte)(bytes >> 8);
        pixel[2] = (byte)(bytes >> 16);
        if (pixel.Length == sizeof(uint))
        {
            pixel[3] = (byte)(bytes >> 24);
        }
    }
}
