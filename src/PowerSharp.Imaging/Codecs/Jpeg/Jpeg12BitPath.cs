// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.InteropServices;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The part of the JPEG decode that depends on the sample precision, for frames of 12 bits (FR-IMG-264): the inverse DCT into samples from 0
/// to 4095, and the conversion of rows of samples to pixels of 16 bits a channel, or of 8 bits when the caller asks for such a format.
/// </summary>
/// <remarks>
/// The transform has the matrices, the shifts and the rounding of <see cref="IntegerIdct"/> and <see cref="ScaledIdct"/>, but sums in
/// 64 bits because the coefficients have 4 more bits. The colour formulas are those of <see cref="JpegColorConverter"/> with the offset 2048
/// and the white value 4095 (T.81 names no colour space; 6.4.6 and 6.4.7 give the formulas for 8 bits).
/// </remarks>
internal static class Jpeg12BitPath
{
    /// <summary>The precision that takes this path.</summary>
    internal const int Precision = 12;

    /// <summary>The sample of a block that was not decoded.</summary>
    internal const ushort MidGray = 2048;

    private const int MaxSample = 4095;
    private const int BlockSize = 8;
    private const int Pass1Shift = 11;
    private const int Pass2Shift = 19;
    private const long Pass1Rounding = 1L << (Pass1Shift - 1);
    private const long SampleBias = (1L << (Pass2Shift - 1)) + ((long)MidGray << Pass2Shift);

    // Ten bits more than the largest coefficient of a 12-bit image, so that damaged data cannot overflow the sums.
    private const int InputLimit = 1 << 25;

    /// <summary>Gets a row of a plane of 16-bit samples.</summary>
    /// <param name="plane">The plane, <see cref="PixelFormat.Gray16"/>.</param>
    /// <param name="row">The row.</param>
    /// <returns>The samples.</returns>
    internal static Span<ushort> GetRow(RasterImage plane, int row)
    {
        return MemoryMarshal.Cast<byte, ushort>(plane.GetRowSpan(row));
    }

    /// <summary>Transforms a block and writes its samples into a plane.</summary>
    /// <param name="plane">The plane, <see cref="PixelFormat.Gray16"/>.</param>
    /// <param name="blockColumn">The column of the block.</param>
    /// <param name="blockRow">The row of the block.</param>
    /// <param name="coefficients">The 64 dequantized coefficients in natural order.</param>
    /// <param name="shift">The DCT scale, 0 to 3: the block gives <c>8 ÷ 2ˢ</c> samples a side (FR-IMG-259).</param>
    internal static void WriteBlock(RasterImage plane, int blockColumn, int blockRow, ReadOnlySpan<int> coefficients, int shift)
    {
        int side = ScaledIdct.BlockSide(shift);
        ReadOnlySpan<int> pass1 = ScaledIdct.GetPass1(shift);
        ReadOnlySpan<int> pass2 = ScaledIdct.GetPass2(shift);
        Span<long> intermediate = stackalloc long[BlockSize * BlockSize];
        for (int y = 0; y < side; y++)
        {
            for (int u = 0; u < side; u++)
            {
                long sum = Pass1Rounding;
                for (int v = 0; v < side; v++)
                {
                    sum += (long)Math.Clamp(coefficients[(v * BlockSize) + u], -InputLimit, InputLimit) * pass1[(y * side) + v];
                }

                intermediate[(y * side) + u] = sum >> Pass1Shift;
            }
        }

        for (int y = 0; y < side; y++)
        {
            Span<ushort> output = GetRow(plane, (blockRow * side) + y).Slice(blockColumn * side, side);
            for (int x = 0; x < side; x++)
            {
                long sum = SampleBias;
                for (int u = 0; u < side; u++)
                {
                    sum += intermediate[(y * side) + u] * pass2[(u * side) + x];
                }

                output[x] = (ushort)Math.Clamp(sum >> Pass2Shift, 0, MaxSample);
            }
        }
    }

    /// <summary>Upsamples the rows of the components and converts them to the pixels of one row of the image.</summary>
    /// <param name="decoded">The decoded planes.</param>
    /// <param name="upsamplers">The upsampler of each component.</param>
    /// <param name="y">The row of the image.</param>
    /// <param name="transform">The colour transform.</param>
    /// <param name="format">The format of the pixels: one of 16 bits a channel, or one that <see cref="JpegColorConverter"/> writes.</param>
    /// <param name="samples">Scratch space for one row of every component.</param>
    /// <param name="destination">Receives the pixels.</param>
    internal static void ConvertRow(
        JpegDecodedFrame decoded,
        ReadOnlySpan<JpegUpsampler> upsamplers,
        int y,
        JpegColorTransform transform,
        PixelFormat format,
        Span<ushort> samples,
        Span<byte> destination)
    {
        int width = decoded.OutputWidth;
        int count = upsamplers.Length;
        for (int c = 0; c < count; c++)
        {
            upsamplers[c].ReadRow(decoded.GetPlane(c), y, samples.Slice(c * width, width));
        }

        if (format is not (PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Cmyk32))
        {
            // A format of 8 bits: the colours are converted with all bits and rounded last.
            PixelFormat wide = count == 1 ? PixelFormat.Gray16 : PixelFormat.Rgb48;
            byte[] row = ArrayPool<byte>.Shared.Rent(width * wide.GetBytesPerPixel());
            try
            {
                ConvertRow(decoded, upsamplers, y, transform, wide, samples, row);
                PixelConverter.ConvertRow(row, wide, destination, format, width);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(row);
            }

            return;
        }

        if (format == PixelFormat.Cmyk32)
        {
            ConvertToBytes(decoded, count, transform, format, samples[..(count * width)], destination);
            return;
        }

        Span<ushort> pixels = MemoryMarshal.Cast<byte, ushort>(destination);
        ReadOnlySpan<ushort> first = samples[..width];
        if (format == PixelFormat.Gray16)
        {
            for (int x = 0; x < width; x++)
            {
                pixels[x] = Widen(first[x]);
            }

            return;
        }

        ReadOnlySpan<ushort> second = count > 1 ? samples.Slice(width, width) : first;
        ReadOnlySpan<ushort> third = count > 1 ? samples.Slice(2 * width, width) : first;
        ReadOnlySpan<ushort> fourth = count > 3 ? samples.Slice(3 * width, width) : first;
        bool inks = transform == JpegColorTransform.Cmyk && !decoded.Metadata.HasAdobe;
        for (int x = 0; x < width; x++)
        {
            int red = first[x];
            int green = second[x];
            int blue = third[x];
            if (transform is JpegColorTransform.YCbCr or JpegColorTransform.Ycck)
            {
                int cb = green - MidGray;
                int cr = blue - MidGray;
                int luma = red;
                red = Clamp(luma + (((91881 * cr) + 32768) >> 16));
                green = Clamp(luma + (((-22554 * cb) - (46802 * cr) + 32768) >> 16));
                blue = Clamp(luma + (((116130 * cb) + 32768) >> 16));
            }

            if (transform is JpegColorTransform.Cmyk or JpegColorTransform.Ycck)
            {
                // Adobe stores 4095 for no ink; in YCCK the result of the transform is the ink amount, and only K is stored as Adobe does.
                int key = inks ? MaxSample - fourth[x] : fourth[x];
                bool complement = inks || transform == JpegColorTransform.Ycck;
                red = Multiply(complement ? MaxSample - red : red, key);
                green = Multiply(complement ? MaxSample - green : green, key);
                blue = Multiply(complement ? MaxSample - blue : blue, key);
            }

            pixels[3 * x] = Widen(red);
            pixels[(3 * x) + 1] = Widen(green);
            pixels[(3 * x) + 2] = Widen(blue);
        }
    }

    // The ink amounts of 8 bits: the samples are rounded to bytes, and the conversion for bytes does the rest.
    private static void ConvertToBytes(JpegDecodedFrame decoded, int count, JpegColorTransform transform, PixelFormat format, ReadOnlySpan<ushort> samples, Span<byte> destination)
    {
        int width = decoded.OutputWidth;
        byte[] bytes = ArrayPool<byte>.Shared.Rent(samples.Length);
        try
        {
            for (int i = 0; i < samples.Length; i++)
            {
                bytes[i] = (byte)(((samples[i] * 255) + (MaxSample / 2)) / MaxSample);
            }

            JpegColorConverter.ConvertRow(
                transform,
                decoded.Metadata.HasAdobe,
                bytes.AsSpan(0, width),
                count > 1 ? bytes.AsSpan(width, width) : default,
                count > 1 ? bytes.AsSpan(2 * width, width) : default,
                count > 3 ? bytes.AsSpan(3 * width, width) : default,
                format,
                destination);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    private static int Clamp(int value)
    {
        return Math.Clamp(value, 0, MaxSample);
    }

    private static int Multiply(int value, int key)
    {
        return ((value * key) + (MaxSample / 2)) / MaxSample;
    }

    // 0 to 4095 onto 0 to 65535 by repeating the high bits.
    private static ushort Widen(int value)
    {
        return (ushort)((value << 4) | (value >> 8));
    }
}
