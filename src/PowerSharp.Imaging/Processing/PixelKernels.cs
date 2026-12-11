// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// The integer kernels of the pixel conversions (spec 14 section 6.11.1, FR-IMG-580, FR-IMG-582): the scalar formulas, and
/// <see cref="Vector128"/> versions of the hot ones that give the same bytes. Every kernel that has a vector path takes
/// <c>allowVector</c>; passing <see langword="false"/> forces the scalar path, which the equivalence tests use (TR-IMG-018).
/// </summary>
/// <remarks>
/// <para>
/// A chunk of pixels is held either as straight-alpha <c>R, G, B, A</c> bytes (the 8-bit pivot) or as straight-alpha <c>R, G, B, A</c>
/// 16-bit samples in native byte order (the 16-bit pivot). All arithmetic is integer, so the results do not depend on the machine.
/// The only floating-point step is the division of the vector path of the unpremultiplication, whose operands are integers below 2^17:
/// IEEE division is correctly rounded, the quotient of such integers is either exact or further than 1 ÷ 2^17 (relative) from the next
/// integer, so truncating it gives the integer quotient.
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
    internal static void PremultiplyRgba(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, bool allowVector)
    {
        int length = source.Length;
        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(source);
            ref byte dst = ref MemoryMarshal.GetReference(destination);
            for (; i <= length - 16; i += 16)
            {
                var pixels = Vector128.LoadUnsafe(ref src, (nuint)i);
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels);
                var result = Vector128.Narrow(PremultiplyWords(low), PremultiplyWords(high));
                if (swapRedBlue)
                {
                    result = Vector128.Shuffle(result, SwapRedBlueIndices);
                }

                result.StoreUnsafe(ref dst, (nuint)i);
            }
        }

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
    internal static void UnpremultiplyRgba(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, bool allowVector)
    {
        int length = source.Length;
        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(source);
            ref byte dst = ref MemoryMarshal.GetReference(destination);
            for (; i <= length - 16; i += 16)
            {
                var pixels = Vector128.LoadUnsafe(ref src, (nuint)i);
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels);
                (Vector128<uint> p0, Vector128<uint> p1) = Vector128.Widen(low);
                (Vector128<uint> p2, Vector128<uint> p3) = Vector128.Widen(high);
                var narrowLow = Vector128.Narrow(UnpremultiplyPixel(p0.AsInt32()).AsUInt32(), UnpremultiplyPixel(p1.AsInt32()).AsUInt32());
                var narrowHigh = Vector128.Narrow(UnpremultiplyPixel(p2.AsInt32()).AsUInt32(), UnpremultiplyPixel(p3.AsInt32()).AsUInt32());
                var result = Vector128.Narrow(narrowLow, narrowHigh);
                if (swapRedBlue)
                {
                    result = Vector128.Shuffle(result, SwapRedBlueIndices);
                }

                result.StoreUnsafe(ref dst, (nuint)i);
            }
        }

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
    internal static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination, bool allowVector)
    {
        int length = source.Length;
        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(source);
            ref byte dst = ref MemoryMarshal.GetReference(destination);
            for (; i <= length - 16; i += 16)
            {
                var result = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)i), SwapRedBlueIndices);
                result.StoreUnsafe(ref dst, (nuint)i);
            }
        }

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
    internal static void GrayFromRgba(ReadOnlySpan<byte> rgba, Span<byte> gray, int count, bool allowVector)
    {
        int p = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(rgba);
            ref byte dst = ref MemoryMarshal.GetReference(gray);
            for (; p + 4 <= count; p += 4)
            {
                Vector128<byte> grays = GrayBytes(Vector128.LoadUnsafe(ref src, (nuint)(p * 4)));
                var packed = Vector128.Shuffle(grays, Vector128.Create((byte)0, 4, 8, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, p), packed.AsUInt32().ToScalar());
            }
        }

        for (; p < count; p++)
        {
            gray[p] = (byte)Gray(rgba[4 * p], rgba[(4 * p) + 1], rgba[(4 * p) + 2]);
        }
    }

    /// <summary>Writes the gray and the alpha of each straight pixel of a chunk, two bytes per pixel.</summary>
    internal static void GrayAlphaFromRgba(ReadOnlySpan<byte> rgba, Span<byte> grayAlpha, int count, bool allowVector)
    {
        int p = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(rgba);
            ref byte dst = ref MemoryMarshal.GetReference(grayAlpha);
            for (; p + 4 <= count; p += 4)
            {
                var pixels = Vector128.LoadUnsafe(ref src, (nuint)(p * 4));
                var grays = Vector128.Shuffle(GrayBytes(pixels), Vector128.Create((byte)0, 255, 4, 255, 8, 255, 12, 255, 0, 0, 0, 0, 0, 0, 0, 0));
                var alphas = Vector128.Shuffle(pixels, Vector128.Create((byte)255, 3, 255, 7, 255, 11, 255, 15, 0, 0, 0, 0, 0, 0, 0, 0));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 2 * p), (grays | alphas).AsUInt64().ToScalar());
            }
        }

        for (; p < count; p++)
        {
            grayAlpha[2 * p] = (byte)Gray(rgba[4 * p], rgba[(4 * p) + 1], rgba[(4 * p) + 2]);
            grayAlpha[(2 * p) + 1] = rgba[(4 * p) + 3];
        }
    }

    /// <summary>Replaces the colour samples of the straight pixels of a chunk with their gray, keeping the alpha.</summary>
    internal static void GrayReplaceRgba(Span<byte> rgba, int count, bool allowVector)
    {
        int p = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte data = ref MemoryMarshal.GetReference(rgba);
            Vector128<byte> alphaMask = Vector128.Create(0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF).AsByte();
            for (; p + 4 <= count; p += 4)
            {
                var pixels = Vector128.LoadUnsafe(ref data, (nuint)(p * 4));
                var result = Vector128.ConditionalSelect(alphaMask, pixels, GrayBytes(pixels));
                result.StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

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
    internal static void Rgb24ToRgba(ReadOnlySpan<byte> rgb, Span<byte> rgba, int count, bool allowVector)
    {
        int p = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(rgb);
            ref byte dst = ref MemoryMarshal.GetReference(rgba);
            var indices = Vector128.Create((byte)0, 1, 2, 255, 3, 4, 5, 255, 6, 7, 8, 255, 9, 10, 11, 255);
            Vector128<byte> opaque = Vector128.Create(0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF).AsByte();
            for (; p + 4 <= count && (p * 3) + 16 <= rgb.Length; p += 4)
            {
                Vector128<byte> result = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(p * 3)), indices) | opaque;
                result.StoreUnsafe(ref dst, (nuint)(p * 4));
            }
        }

        for (; p < count; p++)
        {
            rgba[4 * p] = rgb[3 * p];
            rgba[(4 * p) + 1] = rgb[(3 * p) + 1];
            rgba[(4 * p) + 2] = rgb[(3 * p) + 2];
            rgba[(4 * p) + 3] = 255;
        }
    }

    /// <summary>Drops the alpha of R, G, B, A bytes. The vector path writes 16 bytes per four pixels; the bytes past the pixels are overwritten by the next group, and the path stops where the buffer ends.</summary>
    internal static void RgbaToRgb24(ReadOnlySpan<byte> rgba, Span<byte> rgb, int count, bool allowVector)
    {
        int p = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(rgba);
            ref byte dst = ref MemoryMarshal.GetReference(rgb);
            var indices = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 255, 255, 255, 255);
            for (; p + 4 <= count && (p * 3) + 16 <= rgb.Length; p += 4)
            {
                var result = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(p * 4)), indices);
                result.StoreUnsafe(ref dst, (nuint)(p * 3));
            }
        }

        for (; p < count; p++)
        {
            rgb[3 * p] = rgba[4 * p];
            rgb[(3 * p) + 1] = rgba[(4 * p) + 1];
            rgb[(3 * p) + 2] = rgba[(4 * p) + 2];
        }
    }

    // ------------------------------------------------------------------ 8 and 16 bits

    /// <summary>Scales bytes to 16 bits: v × 257.</summary>
    internal static void Widen(ReadOnlySpan<byte> source, Span<ushort> destination, int count, bool allowVector)
    {
        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref byte src = ref MemoryMarshal.GetReference(source);
            ref ushort dst = ref MemoryMarshal.GetReference(destination);
            for (; i <= count - 16; i += 16)
            {
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)i));
                ((low << 8) | low).StoreUnsafe(ref dst, (nuint)i);
                ((high << 8) | high).StoreUnsafe(ref dst, (nuint)(i + 8));
            }
        }

        for (; i < count; i++)
        {
            destination[i] = (ushort)(source[i] * 257);
        }
    }

    /// <summary>Reduces 16-bit samples to bytes: (v × 255 + 32,767) ÷ 65,535.</summary>
    internal static void Narrow(ReadOnlySpan<ushort> source, Span<byte> destination, int count, bool allowVector)
    {
        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref ushort src = ref MemoryMarshal.GetReference(source);
            ref byte dst = ref MemoryMarshal.GetReference(destination);
            for (; i <= count - 16; i += 16)
            {
                (Vector128<uint> a, Vector128<uint> b) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)i));
                (Vector128<uint> c, Vector128<uint> d) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)(i + 8)));
                var low = Vector128.Narrow(NarrowLanes(a), NarrowLanes(b));
                var high = Vector128.Narrow(NarrowLanes(c), NarrowLanes(d));
                Vector128.Narrow(low, high).StoreUnsafe(ref dst, (nuint)i);
            }
        }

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
    internal static void FlattenRgba(Span<byte> rgba, int count, byte backgroundRed, byte backgroundGreen, byte backgroundBlue, byte backgroundAlpha, bool allowVector)
    {
        int p = 0;
        if (backgroundAlpha == 255)
        {
            if (allowVector && Vector128.IsHardwareAccelerated)
            {
                ref byte data = ref MemoryMarshal.GetReference(rgba);
                var background = Vector128.Create(backgroundRed, backgroundGreen, backgroundBlue, 0, backgroundRed, backgroundGreen, backgroundBlue, (ushort)0);
                for (; p + 4 <= count; p += 4)
                {
                    (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref data, (nuint)(p * 4)));
                    var result = Vector128.Narrow(FlattenWords(low, background), FlattenWords(high, background));
                    result.StoreUnsafe(ref data, (nuint)(p * 4));
                }
            }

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

    // ------------------------------------------------------------------ vector helpers

    private static Vector128<byte> SwapRedBlueIndices => Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);

    private static Vector128<ushort> AlphaLaneWords => Vector128.Create(0, 0, 0, 0xFFFF, 0, 0, 0, 0xFFFF).AsUInt16();

    /// <summary>div255 on 16-bit lanes; the largest intermediate value is 65,407.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Div255Words(Vector128<ushort> value)
    {
        Vector128<ushort> biased = value + Vector128.Create((ushort)128);
        return (biased + (biased >> 8)) >> 8;
    }

    /// <summary>Premultiplies two pixels held in the lanes of 16-bit words; the alpha lanes are multiplied by 255, which div255 gives back unchanged.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> PremultiplyWords(Vector128<ushort> pixels)
    {
        var alpha = Vector128.Shuffle(pixels, Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7));
        var factor = Vector128.ConditionalSelect(AlphaLaneWords, Vector128.Create((ushort)255), alpha);
        return Div255Words(pixels * factor);
    }

    /// <summary>Unpremultiplies one pixel held in the four lanes of 32-bit integers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> UnpremultiplyPixel(Vector128<int> pixel)
    {
        var alpha = Vector128.Shuffle(pixel, Vector128.Create(3, 3, 3, 3));
        Vector128<int> numerator = ((pixel << 8) - pixel) + (alpha >> 1);
        var quotient = Vector128.ConvertToInt32(Vector128.ConvertToSingle(numerator) / Vector128.ConvertToSingle(alpha));
        quotient = Vector128.Min(quotient, Vector128.Create(255));
        quotient = Vector128.AndNot(quotient, Vector128.Equals(alpha, Vector128<int>.Zero));
        return Vector128.ConditionalSelect(Vector128.Create(0, 0, 0, -1), pixel, quotient);
    }

    /// <summary>
    /// The gray of four pixels as bytes, with the gray of each pixel in all four of its bytes: the products of the three coefficients are
    /// added across the lanes of a pixel, the rounding term is added and the sum is shifted (the sum is at most 65,408).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> GrayBytes(Vector128<byte> pixels)
    {
        (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels);
        return Vector128.Narrow(GrayWords(low), GrayWords(high));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> GrayWords(Vector128<ushort> pixels)
    {
        Vector128<ushort> products = pixels * Vector128.Create((ushort)77, 150, 29, 0, 77, 150, 29, 0);
        Vector128<ushort> sums = products + Vector128.Shuffle(products, Vector128.Create((ushort)1, 0, 3, 2, 5, 4, 7, 6));
        sums += Vector128.Shuffle(sums, Vector128.Create((ushort)2, 3, 0, 1, 6, 7, 4, 5));
        return (sums + Vector128.Create((ushort)128)) >> 8;
    }

    /// <summary>The opaque-background composite of two pixels in 16-bit lanes; the alpha lane becomes 255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> FlattenWords(Vector128<ushort> pixels, Vector128<ushort> background)
    {
        var alpha = Vector128.Shuffle(pixels, Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7));
        Vector128<ushort> inverse = Vector128.Create((ushort)255) - alpha;
        Vector128<ushort> blended = Div255Words((pixels * alpha) + (background * inverse));
        return Vector128.ConditionalSelect(AlphaLaneWords, Vector128.Create((ushort)255), blended);
    }

    /// <summary>(v + 128) ÷ 257 for four 16-bit values held in 32-bit lanes, which equals (v × 255 + 32,767) ÷ 65,535; the division by 65,535 is (t + (t >> 16) + 1) >> 16.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> NarrowLanes(Vector128<uint> value)
    {
        Vector128<uint> shifted = value + Vector128.Create(128u);
        Vector128<uint> product = (shifted << 8) - shifted;
        return (product + (product >> 16) + Vector128<uint>.One) >> 16;
    }
}
