// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PowerSharp.Imaging.Processing.Simd;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// The integer kernels of the pixel conversions (spec 14 section 6.11.1, FR-IMG-580, FR-IMG-582): the scalar formulas, which finish every
/// row, and the vector kernels of <see cref="ConvertSimd"/> that do the bulk of the hot ones with the same bytes. Every kernel that has a
/// vector path takes the <see cref="SimdLevel"/> it may use; <see cref="SimdLevel.Scalar"/> forces the scalar path, which the equivalence
/// tests compare every level with (TR-IMG-018).
/// </summary>
/// <remarks>
/// <para>
/// A chunk of pixels is held either as straight-alpha <c>R, G, B, A</c> bytes (the 8-bit pivot) or as straight-alpha <c>R, G, B, A</c>
/// 16-bit samples in native byte order (the 16-bit pivot). All arithmetic is integer, so the results do not depend on the machine
/// (<see cref="ConvertSimd"/> explains the one floating-point step).
/// </para>
/// </remarks>
internal static class PixelKernels
{
    /// <summary>The number of pixels that one pass of a conversion holds in its stack buffers; a multiple of 8, so that every chunk of a row of any format starts on a byte.</summary>
    internal const int ChunkPixels = 256;

    // ------------------------------------------------------------------ scalar formulas of section 6.11.1

    /// <summary>div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8, the rounded quotient x ÷ 255 for x from 0 to 65,025.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Div255(int value)
    {
        return (value + 128 + ((value + 128) >> 8)) >> 8;
    }

    /// <summary>Gray = (77 R + 150 G + 29 B + 128) >> 8; with samples of 8 or 16 bits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Gray(int red, int green, int blue)
    {
        return ((77 * red) + (150 * green) + (29 * blue) + 128) >> 8;
    }

    /// <summary>Unpremultiply: 0 when the alpha is 0, else min(255, (c' × 255 + a ÷ 2) ÷ a) with integer divisions.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Unpremultiply(int color, int alpha)
    {
        if (alpha == 0)
        {
            return 0;
        }

        int value = ((color * 255) + (alpha >> 1)) / alpha;
        return value > 255 ? 255 : value;
    }

    /// <summary>16 to 8 bits: (v × 255 + 32,767) ÷ 65,535.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int To8(int sample16)
    {
        return ((sample16 * 255) + 32_767) / 65_535;
    }

    /// <summary>Naive CMYK to RGB without inversion: round((255 - c) × (255 - k) ÷ 255) (spec 14 section 6.4.7).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CmykToChannel(int ink, int key)
    {
        return Div255((255 - ink) * (255 - key));
    }

    // ------------------------------------------------------------------ premultiplication

    /// <summary>
    /// Premultiplies 8-bit straight pixels: c' = div255(c × a), the alpha unchanged, optionally exchanging the first and third sample. The
    /// buffers may be the same memory.
    /// </summary>
    internal static void PremultiplyRgba(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, SimdLevel level)
    {
        int length = source.Length;
        int i = ConvertSimd.PremultiplyRgba(source, destination, swapRedBlue, level);
        int first = swapRedBlue ? 2 : 0;
        int third = swapRedBlue ? 0 : 2;
        for (; i < length; i += 4)
        {
            int alpha = source[i + 3];
            int c0 = source[i];
            int c1 = source[i + 1];
            int c2 = source[i + 2];
            destination[i + first] = (byte)Div255(c0 * alpha);
            destination[i + 1] = (byte)Div255(c1 * alpha);
            destination[i + third] = (byte)Div255(c2 * alpha);
            destination[i + 3] = (byte)alpha;
        }
    }

    /// <summary>
    /// Unpremultiplies 8-bit pixels: c = 0 when a = 0, else min(255, (c' × 255 + a ÷ 2) ÷ a), the alpha unchanged, optionally exchanging
    /// the first and third sample. The buffers may be the same memory.
    /// </summary>
    internal static void UnpremultiplyRgba(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, SimdLevel level)
    {
        int length = source.Length;
        int i = ConvertSimd.UnpremultiplyRgba(source, destination, swapRedBlue, level);
        int first = swapRedBlue ? 2 : 0;
        int third = swapRedBlue ? 0 : 2;
        for (; i < length; i += 4)
        {
            int alpha = source[i + 3];
            int c0 = source[i];
            int c1 = source[i + 1];
            int c2 = source[i + 2];
            destination[i + first] = (byte)Unpremultiply(c0, alpha);
            destination[i + 1] = (byte)Unpremultiply(c1, alpha);
            destination[i + third] = (byte)Unpremultiply(c2, alpha);
            destination[i + 3] = (byte)alpha;
        }
    }

    /// <summary>Exchanges the first and third sample of every four-byte pixel (R and B), without any arithmetic. The buffers may be the same memory.</summary>
    internal static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination, SimdLevel level)
    {
        int length = source.Length;
        int i = ConvertSimd.SwapRedBlue(source, destination, level);
        for (; i < length; i += 4)
        {
            byte c0 = source[i];
            byte c2 = source[i + 2];
            byte c1 = source[i + 1];
            byte alpha = source[i + 3];
            destination[i] = c2;
            destination[i + 1] = c1;
            destination[i + 2] = c0;
            destination[i + 3] = alpha;
        }
    }

    // ------------------------------------------------------------------ gray

    /// <summary>Writes the gray of each straight pixel of a chunk, one byte per pixel (alpha is ignored).</summary>
    internal static void GrayFromRgba(ReadOnlySpan<byte> rgba, Span<byte> gray, int count, SimdLevel level)
    {
        int p = ConvertSimd.GrayFromRgba(rgba, gray, count, level);
        for (; p < count; p++)
        {
            gray[p] = (byte)Gray(rgba[4 * p], rgba[(4 * p) + 1], rgba[(4 * p) + 2]);
        }
    }

    /// <summary>Writes the gray and the alpha of each straight pixel of a chunk, two bytes per pixel.</summary>
    internal static void GrayAlphaFromRgba(ReadOnlySpan<byte> rgba, Span<byte> grayAlpha, int count, SimdLevel level)
    {
        int p = ConvertSimd.GrayAlphaFromRgba(rgba, grayAlpha, count, level);
        for (; p < count; p++)
        {
            grayAlpha[2 * p] = (byte)Gray(rgba[4 * p], rgba[(4 * p) + 1], rgba[(4 * p) + 2]);
            grayAlpha[(2 * p) + 1] = rgba[(4 * p) + 3];
        }
    }

    /// <summary>Replaces the colour samples of the straight pixels of a chunk with their gray, keeping the alpha.</summary>
    internal static void GrayReplaceRgba(Span<byte> rgba, int count, SimdLevel level)
    {
        int p = ConvertSimd.GrayReplaceRgba(rgba, count, level);
        for (; p < count; p++)
        {
            int index = 4 * p;
            byte gray = (byte)Gray(rgba[index], rgba[index + 1], rgba[index + 2]);
            rgba[index] = gray;
            rgba[index + 1] = gray;
            rgba[index + 2] = gray;
        }
    }

    /// <summary>Replaces the colour samples of the straight 16-bit pixels of a chunk with their gray, keeping the alpha.</summary>
    internal static void GrayReplaceWide(Span<ushort> wide, int count)
    {
        for (int p = 0; p < count; p++)
        {
            int index = 4 * p;
            ushort gray = (ushort)Gray(wide[index], wide[index + 1], wide[index + 2]);
            wide[index] = gray;
            wide[index + 1] = gray;
            wide[index + 2] = gray;
        }
    }

    // ------------------------------------------------------------------ 24-bit and 32-bit layouts

    /// <summary>Expands R, G, B bytes to R, G, B, 255.</summary>
    internal static void Rgb24ToRgba(ReadOnlySpan<byte> rgb, Span<byte> rgba, int count, SimdLevel level)
    {
        int p = ConvertSimd.Rgb24ToRgba(rgb, rgba, count, level);
        for (; p < count; p++)
        {
            rgba[4 * p] = rgb[3 * p];
            rgba[(4 * p) + 1] = rgb[(3 * p) + 1];
            rgba[(4 * p) + 2] = rgb[(3 * p) + 2];
            rgba[(4 * p) + 3] = 255;
        }
    }

    /// <summary>Drops the alpha of R, G, B, A bytes. The vector path writes 16 bytes per four pixels; the bytes past the pixels are overwritten by the next group, and the path stops where the buffer ends.</summary>
    internal static void RgbaToRgb24(ReadOnlySpan<byte> rgba, Span<byte> rgb, int count, SimdLevel level)
    {
        int p = ConvertSimd.RgbaToRgb24(rgba, rgb, count, level);
        for (; p < count; p++)
        {
            rgb[3 * p] = rgba[4 * p];
            rgb[(3 * p) + 1] = rgba[(4 * p) + 1];
            rgb[(3 * p) + 2] = rgba[(4 * p) + 2];
        }
    }

    // ------------------------------------------------------------------ 8 and 16 bits

    /// <summary>Scales bytes to 16 bits: v × 257.</summary>
    internal static void Widen(ReadOnlySpan<byte> source, Span<ushort> destination, int count, SimdLevel level)
    {
        int i = ConvertSimd.Widen(source, destination, count, level);
        for (; i < count; i++)
        {
            destination[i] = (ushort)(source[i] * 257);
        }
    }

    /// <summary>Reduces 16-bit samples to bytes: (v × 255 + 32,767) ÷ 65,535.</summary>
    internal static void Narrow(ReadOnlySpan<ushort> source, Span<byte> destination, int count, SimdLevel level)
    {
        int i = ConvertSimd.Narrow(source, destination, count, level);
        for (; i < count; i++)
        {
            destination[i] = (byte)To8(source[i]);
        }
    }

    // ------------------------------------------------------------------ flattening

    /// <summary>
    /// Composites straight pixels of a chunk onto a background with source-over in gamma-encoded sRGB (FR-IMG-584). An opaque background
    /// gives c = div255(c_s × a + c_b × (255 - a)) and an alpha of 255; a translucent one composites in premultiplied form and divides the
    /// result by its alpha.
    /// </summary>
    internal static void FlattenRgba(Span<byte> rgba, int count, byte backgroundRed, byte backgroundGreen, byte backgroundBlue, byte backgroundAlpha, SimdLevel level)
    {
        int p = 0;
        if (backgroundAlpha == 255)
        {
            p = ConvertSimd.FlattenOpaqueRgba(rgba, count, backgroundRed, backgroundGreen, backgroundBlue, level);
            for (; p < count; p++)
            {
                int index = 4 * p;
                int alpha = rgba[index + 3];
                int inverse = 255 - alpha;
                rgba[index] = (byte)Div255((rgba[index] * alpha) + (backgroundRed * inverse));
                rgba[index + 1] = (byte)Div255((rgba[index + 1] * alpha) + (backgroundGreen * inverse));
                rgba[index + 2] = (byte)Div255((rgba[index + 2] * alpha) + (backgroundBlue * inverse));
                rgba[index + 3] = 255;
            }

            return;
        }

        int premultipliedRed = Div255(backgroundRed * backgroundAlpha);
        int premultipliedGreen = Div255(backgroundGreen * backgroundAlpha);
        int premultipliedBlue = Div255(backgroundBlue * backgroundAlpha);
        for (; p < count; p++)
        {
            int index = 4 * p;
            int alpha = rgba[index + 3];
            int inverse = 255 - alpha;
            int resultAlpha = alpha + Div255(backgroundAlpha * inverse);
            rgba[index] = (byte)Unpremultiply(Div255(rgba[index] * alpha) + Div255(premultipliedRed * inverse), resultAlpha);
            rgba[index + 1] = (byte)Unpremultiply(Div255(rgba[index + 1] * alpha) + Div255(premultipliedGreen * inverse), resultAlpha);
            rgba[index + 2] = (byte)Unpremultiply(Div255(rgba[index + 2] * alpha) + Div255(premultipliedBlue * inverse), resultAlpha);
            rgba[index + 3] = (byte)resultAlpha;
        }
    }

    // ------------------------------------------------------------------ 16-bit rows in the byte order of the formats

    /// <summary>Copies 16-bit little-endian samples of a row to native-order words.</summary>
    internal static void LoadWords(ReadOnlySpan<byte> source, Span<ushort> destination, int count)
    {
        if (BitConverter.IsLittleEndian)
        {
            source.Slice(0, 2 * count).CopyTo(MemoryMarshal.AsBytes(destination));
            return;
        }

        for (int i = 0; i < count; i++)
        {
            destination[i] = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(2 * i));
        }
    }

    /// <summary>Copies native-order words to 16-bit little-endian samples of a row.</summary>
    internal static void StoreWords(ReadOnlySpan<ushort> source, Span<byte> destination, int count)
    {
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(source.Slice(0, count)).CopyTo(destination);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(2 * i), source[i]);
        }
    }
}
