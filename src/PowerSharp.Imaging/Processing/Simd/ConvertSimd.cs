// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Imaging.Processing.Simd;

/// <summary>
/// The vector kernels of the pixel conversions of <see cref="PixelKernels"/> (spec 14 section 6.11.1, FR-IMG-580, FR-IMG-582): the same
/// integer formulas as the scalar code, on <see cref="Vector128"/>, <see cref="Vector256"/> and <see cref="Vector512"/>. Every kernel
/// takes the <see cref="SimdLevel"/> it may use and handles the part of its row that whole vectors of the widest allowed width and then
/// of the narrower ones cover, and returns how many elements it converted; the caller finishes the rest with its scalar loop. A kernel
/// never reads or writes past the end of the spans it is given. The results are the bytes of the scalar formulas on every level
/// (TR-IMG-018).
/// </summary>
/// <remarks>
/// The only floating-point step is the division of the unpremultiplication, whose operands are integers below 2^17: IEEE division is
/// correctly rounded, the quotient of such integers is either exact or further than 1 ÷ 2^17 (relative) from the next integer, so
/// truncating it gives the integer quotient. A vector holds the pixels as 8-bit samples <c>R, G, B, A</c> in memory order; wider vectors
/// do the same operations on more pixels, with shuffles that stay within each 128-bit lane.
/// </remarks>
internal static class ConvertSimd
{
    // ------------------------------------------------------------------ premultiplication

    /// <summary>c' = div255(c × a) for 8-bit straight pixels, the alpha unchanged, optionally exchanging the first and third sample. Returns the bytes converted (a multiple of 16).</summary>
    internal static int PremultiplyRgba(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, SimdLevel level)
    {
        int length = source.Length;
        int i = 0;
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        if (level >= SimdLevel.Vector512)
        {
            Vector512<byte> swap = Swap512;
            for (; i <= length - 64; i += 64)
            {
                var pixels = Vector512.LoadUnsafe(ref src, (nuint)i);
                if ((pixels | Color512) == Vector512<byte>.AllBitsSet)
                {
                    (swapRedBlue ? Vector512.Shuffle(pixels, swap) : pixels).StoreUnsafe(ref dst, (nuint)i);
                    continue;
                }

                (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(pixels);
                var result = Vector512.Narrow(PremultiplyWords(low), PremultiplyWords(high));
                (swapRedBlue ? Vector512.Shuffle(result, swap) : result).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            Vector256<byte> swap = Swap256;
            for (; i <= length - 32; i += 32)
            {
                var pixels = Vector256.LoadUnsafe(ref src, (nuint)i);
                if ((pixels | Color256) == Vector256<byte>.AllBitsSet)
                {
                    (swapRedBlue ? Vector256.Shuffle(pixels, swap) : pixels).StoreUnsafe(ref dst, (nuint)i);
                    continue;
                }

                (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(pixels);
                var result = Vector256.Narrow(PremultiplyWords(low), PremultiplyWords(high));
                (swapRedBlue ? Vector256.Shuffle(result, swap) : result).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            Vector128<byte> swap = Swap128;
            for (; i <= length - 16; i += 16)
            {
                var pixels = Vector128.LoadUnsafe(ref src, (nuint)i);
                if ((pixels | Color128) == Vector128<byte>.AllBitsSet)
                {
                    (swapRedBlue ? Vector128.Shuffle(pixels, swap) : pixels).StoreUnsafe(ref dst, (nuint)i);
                    continue;
                }

                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels);
                var result = Vector128.Narrow(PremultiplyWords(low), PremultiplyWords(high));
                (swapRedBlue ? Vector128.Shuffle(result, swap) : result).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        return i;
    }

    /// <summary>c = 0 when a = 0, else min(255, (c' × 255 + a ÷ 2) ÷ a) for 8-bit premultiplied pixels, the alpha unchanged, optionally exchanging the first and third sample. Returns the bytes converted (a multiple of 16).</summary>
    internal static int UnpremultiplyRgba(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, SimdLevel level)
    {
        int length = source.Length;
        int i = 0;
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        if (level >= SimdLevel.Vector512)
        {
            Vector512<byte> swap = Swap512;
            for (; i <= length - 64; i += 64)
            {
                var pixels = Vector512.LoadUnsafe(ref src, (nuint)i);
                if ((pixels | Color512) == Vector512<byte>.AllBitsSet)
                {
                    (swapRedBlue ? Vector512.Shuffle(pixels, swap) : pixels).StoreUnsafe(ref dst, (nuint)i);
                    continue;
                }

                (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(pixels);
                (Vector512<uint> p0, Vector512<uint> p1) = Vector512.Widen(low);
                (Vector512<uint> p2, Vector512<uint> p3) = Vector512.Widen(high);
                var narrowLow = Vector512.Narrow(UnpremultiplyPixels(p0.AsInt32()).AsUInt32(), UnpremultiplyPixels(p1.AsInt32()).AsUInt32());
                var narrowHigh = Vector512.Narrow(UnpremultiplyPixels(p2.AsInt32()).AsUInt32(), UnpremultiplyPixels(p3.AsInt32()).AsUInt32());
                var result = Vector512.Narrow(narrowLow, narrowHigh);
                (swapRedBlue ? Vector512.Shuffle(result, swap) : result).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            Vector256<byte> swap = Swap256;
            for (; i <= length - 32; i += 32)
            {
                var pixels = Vector256.LoadUnsafe(ref src, (nuint)i);
                if ((pixels | Color256) == Vector256<byte>.AllBitsSet)
                {
                    (swapRedBlue ? Vector256.Shuffle(pixels, swap) : pixels).StoreUnsafe(ref dst, (nuint)i);
                    continue;
                }

                (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(pixels);
                (Vector256<uint> p0, Vector256<uint> p1) = Vector256.Widen(low);
                (Vector256<uint> p2, Vector256<uint> p3) = Vector256.Widen(high);
                var narrowLow = Vector256.Narrow(UnpremultiplyPixels(p0.AsInt32()).AsUInt32(), UnpremultiplyPixels(p1.AsInt32()).AsUInt32());
                var narrowHigh = Vector256.Narrow(UnpremultiplyPixels(p2.AsInt32()).AsUInt32(), UnpremultiplyPixels(p3.AsInt32()).AsUInt32());
                var result = Vector256.Narrow(narrowLow, narrowHigh);
                (swapRedBlue ? Vector256.Shuffle(result, swap) : result).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            Vector128<byte> swap = Swap128;
            for (; i <= length - 16; i += 16)
            {
                var pixels = Vector128.LoadUnsafe(ref src, (nuint)i);
                if ((pixels | Color128) == Vector128<byte>.AllBitsSet)
                {
                    (swapRedBlue ? Vector128.Shuffle(pixels, swap) : pixels).StoreUnsafe(ref dst, (nuint)i);
                    continue;
                }

                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels);
                (Vector128<uint> p0, Vector128<uint> p1) = Vector128.Widen(low);
                (Vector128<uint> p2, Vector128<uint> p3) = Vector128.Widen(high);
                var narrowLow = Vector128.Narrow(UnpremultiplyPixels(p0.AsInt32()).AsUInt32(), UnpremultiplyPixels(p1.AsInt32()).AsUInt32());
                var narrowHigh = Vector128.Narrow(UnpremultiplyPixels(p2.AsInt32()).AsUInt32(), UnpremultiplyPixels(p3.AsInt32()).AsUInt32());
                var result = Vector128.Narrow(narrowLow, narrowHigh);
                (swapRedBlue ? Vector128.Shuffle(result, swap) : result).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        return i;
    }

    /// <summary>Exchanges the first and third sample of every four-byte pixel. Returns the bytes converted (a multiple of 16).</summary>
    internal static int SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination, SimdLevel level)
    {
        int length = source.Length;
        int i = 0;
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        if (level >= SimdLevel.Vector512)
        {
            Vector512<byte> swap = Swap512;
            for (; i <= length - 64; i += 64)
            {
                Vector512.Shuffle(Vector512.LoadUnsafe(ref src, (nuint)i), swap).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            Vector256<byte> swap = Swap256;
            for (; i <= length - 32; i += 32)
            {
                Vector256.Shuffle(Vector256.LoadUnsafe(ref src, (nuint)i), swap).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            Vector128<byte> swap = Swap128;
            for (; i <= length - 16; i += 16)
            {
                Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)i), swap).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        return i;
    }

    // ------------------------------------------------------------------ gray

    /// <summary>Writes the gray of each straight pixel, one byte per pixel (alpha is ignored). Returns the pixels converted (a multiple of 4).</summary>
    internal static int GrayFromRgba(ReadOnlySpan<byte> rgba, Span<byte> gray, int count, SimdLevel level)
    {
        int p = 0;
        ref byte src = ref MemoryMarshal.GetReference(rgba);
        ref byte dst = ref MemoryMarshal.GetReference(gray);
        if (level >= SimdLevel.Vector512)
        {
            for (; p + 16 <= count; p += 16)
            {
                Vector512<uint> grays = GrayBytes(Vector512.LoadUnsafe(ref src, (nuint)(p * 4))).AsUInt32() & Vector512.Create(0xFFu);
                var words = Vector512.Narrow(grays, grays);
                Vector512.Narrow(words, words).GetLower().GetLower().StoreUnsafe(ref dst, (nuint)p);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            for (; p + 8 <= count; p += 8)
            {
                Vector256<uint> grays = GrayBytes(Vector256.LoadUnsafe(ref src, (nuint)(p * 4))).AsUInt32() & Vector256.Create(0xFFu);
                var words = Vector256.Narrow(grays, grays);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, p), Vector256.Narrow(words, words).AsUInt64().ToScalar());
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            var pack = Vector128.Create((byte)0, 4, 8, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            for (; p + 4 <= count; p += 4)
            {
                var packed = Vector128.Shuffle(GrayBytes(Vector128.LoadUnsafe(ref src, (nuint)(p * 4))), pack);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, p), packed.AsUInt32().ToScalar());
            }
        }

        return p;
    }

    /// <summary>Writes the gray and the alpha of each straight pixel, two bytes per pixel. Returns the pixels converted (a multiple of 4).</summary>
    internal static int GrayAlphaFromRgba(ReadOnlySpan<byte> rgba, Span<byte> grayAlpha, int count, SimdLevel level)
    {
        int p = 0;
        ref byte src = ref MemoryMarshal.GetReference(rgba);
        ref byte dst = ref MemoryMarshal.GetReference(grayAlpha);
        if (level >= SimdLevel.Vector512)
        {
            for (; p + 16 <= count; p += 16)
            {
                var pixels = Vector512.LoadUnsafe(ref src, (nuint)(p * 4));
                Vector512<uint> words = (GrayBytes(pixels).AsUInt32() & Vector512.Create(0xFFu)) | ((pixels.AsUInt32() >> 24) << 8);
                Vector512.Narrow(words, words).GetLower().StoreUnsafe(ref Unsafe.As<byte, ushort>(ref Unsafe.Add(ref dst, 2 * p)));
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            for (; p + 8 <= count; p += 8)
            {
                var pixels = Vector256.LoadUnsafe(ref src, (nuint)(p * 4));
                Vector256<uint> words = (GrayBytes(pixels).AsUInt32() & Vector256.Create(0xFFu)) | ((pixels.AsUInt32() >> 24) << 8);
                Vector256.Narrow(words, words).GetLower().StoreUnsafe(ref Unsafe.As<byte, ushort>(ref Unsafe.Add(ref dst, 2 * p)));
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; p + 4 <= count; p += 4)
            {
                var pixels = Vector128.LoadUnsafe(ref src, (nuint)(p * 4));
                Vector128<uint> words = (GrayBytes(pixels).AsUInt32() & Vector128.Create(0xFFu)) | ((pixels.AsUInt32() >> 24) << 8);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 2 * p), Vector128.Narrow(words, words).AsUInt64().ToScalar());
            }
        }

        return p;
    }

    /// <summary>Replaces the colour samples of the straight pixels with their gray, keeping the alpha. Returns the pixels converted (a multiple of 4).</summary>
    internal static int GrayReplaceRgba(Span<byte> rgba, int count, SimdLevel level)
    {
        int p = 0;
        ref byte data = ref MemoryMarshal.GetReference(rgba);
        if (level >= SimdLevel.Vector512)
        {
            Vector512<byte> alphaMask = Vector512.Create(0xFF000000u).AsByte();
            for (; p + 16 <= count; p += 16)
            {
                var pixels = Vector512.LoadUnsafe(ref data, (nuint)(p * 4));
                Vector512.ConditionalSelect(alphaMask, pixels, GrayBytes(pixels)).StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            Vector256<byte> alphaMask = Vector256.Create(0xFF000000u).AsByte();
            for (; p + 8 <= count; p += 8)
            {
                var pixels = Vector256.LoadUnsafe(ref data, (nuint)(p * 4));
                Vector256.ConditionalSelect(alphaMask, pixels, GrayBytes(pixels)).StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            Vector128<byte> alphaMask = Vector128.Create(0xFF000000u).AsByte();
            for (; p + 4 <= count; p += 4)
            {
                var pixels = Vector128.LoadUnsafe(ref data, (nuint)(p * 4));
                Vector128.ConditionalSelect(alphaMask, pixels, GrayBytes(pixels)).StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

        return p;
    }

    // ------------------------------------------------------------------ 24-bit and 32-bit layouts

    /// <summary>Expands R, G, B bytes to R, G, B, 255. Returns the pixels converted (a multiple of 4); stops where a 16-byte load would pass the end of the source.</summary>
    internal static int Rgb24ToRgba(ReadOnlySpan<byte> rgb, Span<byte> rgba, int count, SimdLevel level)
    {
        int p = 0;
        ref byte src = ref MemoryMarshal.GetReference(rgb);
        ref byte dst = ref MemoryMarshal.GetReference(rgba);
        var indices = Vector128.Create((byte)0, 1, 2, 255, 3, 4, 5, 255, 6, 7, 8, 255, 9, 10, 11, 255);
        if (level >= SimdLevel.Vector512)
        {
            Vector512<byte> opaque = Vector512.Create(0xFF000000u).AsByte();
            for (; p + 16 <= count && (p * 3) + 36 + 16 <= rgb.Length; p += 16)
            {
                nuint at = (nuint)(p * 3);
                Vector512<byte> result = Vector512.Create(
                    Vector256.Create(Vector128.Shuffle(Vector128.LoadUnsafe(ref src, at), indices), Vector128.Shuffle(Vector128.LoadUnsafe(ref src, at + 12), indices)),
                    Vector256.Create(Vector128.Shuffle(Vector128.LoadUnsafe(ref src, at + 24), indices), Vector128.Shuffle(Vector128.LoadUnsafe(ref src, at + 36), indices))) | opaque;
                result.StoreUnsafe(ref dst, (nuint)(p * 4));
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            Vector256<byte> opaque = Vector256.Create(0xFF000000u).AsByte();
            for (; p + 8 <= count && (p * 3) + 12 + 16 <= rgb.Length; p += 8)
            {
                nuint at = (nuint)(p * 3);
                Vector256<byte> result = Vector256.Create(
                    Vector128.Shuffle(Vector128.LoadUnsafe(ref src, at), indices),
                    Vector128.Shuffle(Vector128.LoadUnsafe(ref src, at + 12), indices)) | opaque;
                result.StoreUnsafe(ref dst, (nuint)(p * 4));
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            Vector128<byte> opaque = Vector128.Create(0xFF000000u).AsByte();
            for (; p + 4 <= count && (p * 3) + 16 <= rgb.Length; p += 4)
            {
                Vector128<byte> result = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(p * 3)), indices) | opaque;
                result.StoreUnsafe(ref dst, (nuint)(p * 4));
            }
        }

        return p;
    }

    /// <summary>
    /// Drops the alpha of R, G, B, A bytes. A vector store writes 16 bytes per four pixels, the last four of them past the pixels; the
    /// next store overwrites them, and a store that would pass the end of the buffer is not made. Returns the pixels converted (a multiple of 4).
    /// </summary>
    internal static int RgbaToRgb24(ReadOnlySpan<byte> rgba, Span<byte> rgb, int count, SimdLevel level)
    {
        int p = 0;
        ref byte src = ref MemoryMarshal.GetReference(rgba);
        ref byte dst = ref MemoryMarshal.GetReference(rgb);
        var indices = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 255, 255, 255, 255);
        if (level >= SimdLevel.Vector512)
        {
            for (; p + 16 <= count && (p * 3) + 36 + 16 <= rgb.Length; p += 16)
            {
                var pixels = Vector512.LoadUnsafe(ref src, (nuint)(p * 4));
                nuint at = (nuint)(p * 3);
                Vector128.Shuffle(pixels.GetLower().GetLower(), indices).StoreUnsafe(ref dst, at);
                Vector128.Shuffle(pixels.GetLower().GetUpper(), indices).StoreUnsafe(ref dst, at + 12);
                Vector128.Shuffle(pixels.GetUpper().GetLower(), indices).StoreUnsafe(ref dst, at + 24);
                Vector128.Shuffle(pixels.GetUpper().GetUpper(), indices).StoreUnsafe(ref dst, at + 36);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            for (; p + 8 <= count && (p * 3) + 12 + 16 <= rgb.Length; p += 8)
            {
                var pixels = Vector256.LoadUnsafe(ref src, (nuint)(p * 4));
                nuint at = (nuint)(p * 3);
                Vector128.Shuffle(pixels.GetLower(), indices).StoreUnsafe(ref dst, at);
                Vector128.Shuffle(pixels.GetUpper(), indices).StoreUnsafe(ref dst, at + 12);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; p + 4 <= count && (p * 3) + 16 <= rgb.Length; p += 4)
            {
                var result = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(p * 4)), indices);
                result.StoreUnsafe(ref dst, (nuint)(p * 3));
            }
        }

        return p;
    }

    // ------------------------------------------------------------------ 8 and 16 bits

    /// <summary>Scales bytes to 16 bits: v × 257. Returns the samples converted (a multiple of 16).</summary>
    internal static int Widen(ReadOnlySpan<byte> source, Span<ushort> destination, int count, SimdLevel level)
    {
        int i = 0;
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        if (level >= SimdLevel.Vector512)
        {
            for (; i <= count - 64; i += 64)
            {
                (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(Vector512.LoadUnsafe(ref src, (nuint)i));
                ((low << 8) | low).StoreUnsafe(ref dst, (nuint)i);
                ((high << 8) | high).StoreUnsafe(ref dst, (nuint)(i + 32));
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            for (; i <= count - 32; i += 32)
            {
                (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(Vector256.LoadUnsafe(ref src, (nuint)i));
                ((low << 8) | low).StoreUnsafe(ref dst, (nuint)i);
                ((high << 8) | high).StoreUnsafe(ref dst, (nuint)(i + 16));
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; i <= count - 16; i += 16)
            {
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)i));
                ((low << 8) | low).StoreUnsafe(ref dst, (nuint)i);
                ((high << 8) | high).StoreUnsafe(ref dst, (nuint)(i + 8));
            }
        }

        return i;
    }

    /// <summary>Reduces 16-bit samples to bytes: (v × 255 + 32,767) ÷ 65,535. Returns the samples converted (a multiple of 16).</summary>
    internal static int Narrow(ReadOnlySpan<ushort> source, Span<byte> destination, int count, SimdLevel level)
    {
        int i = 0;
        ref ushort src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        if (level >= SimdLevel.Vector512)
        {
            for (; i <= count - 64; i += 64)
            {
                (Vector512<uint> a, Vector512<uint> b) = Vector512.Widen(Vector512.LoadUnsafe(ref src, (nuint)i));
                (Vector512<uint> c, Vector512<uint> d) = Vector512.Widen(Vector512.LoadUnsafe(ref src, (nuint)(i + 32)));
                var low = Vector512.Narrow(NarrowLanes(a), NarrowLanes(b));
                var high = Vector512.Narrow(NarrowLanes(c), NarrowLanes(d));
                Vector512.Narrow(low, high).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            for (; i <= count - 32; i += 32)
            {
                (Vector256<uint> a, Vector256<uint> b) = Vector256.Widen(Vector256.LoadUnsafe(ref src, (nuint)i));
                (Vector256<uint> c, Vector256<uint> d) = Vector256.Widen(Vector256.LoadUnsafe(ref src, (nuint)(i + 16)));
                var low = Vector256.Narrow(NarrowLanes(a), NarrowLanes(b));
                var high = Vector256.Narrow(NarrowLanes(c), NarrowLanes(d));
                Vector256.Narrow(low, high).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; i <= count - 16; i += 16)
            {
                (Vector128<uint> a, Vector128<uint> b) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)i));
                (Vector128<uint> c, Vector128<uint> d) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)(i + 8)));
                var low = Vector128.Narrow(NarrowLanes(a), NarrowLanes(b));
                var high = Vector128.Narrow(NarrowLanes(c), NarrowLanes(d));
                Vector128.Narrow(low, high).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        return i;
    }

    // ------------------------------------------------------------------ flattening

    /// <summary>
    /// Composites straight pixels onto an opaque background: c = div255(c_s × a + c_b × (255 - a)) and an alpha of 255. Returns the pixels
    /// converted (a multiple of 4).
    /// </summary>
    internal static int FlattenOpaqueRgba(Span<byte> rgba, int count, byte backgroundRed, byte backgroundGreen, byte backgroundBlue, SimdLevel level)
    {
        int p = 0;
        ref byte data = ref MemoryMarshal.GetReference(rgba);
        var background128 = Vector128.Create(backgroundRed, backgroundGreen, backgroundBlue, 0, backgroundRed, backgroundGreen, backgroundBlue, (ushort)0);
        if (level >= SimdLevel.Vector512)
        {
            var background = Vector512.Create(Vector256.Create(background128, background128), Vector256.Create(background128, background128));
            for (; p + 16 <= count; p += 16)
            {
                (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(Vector512.LoadUnsafe(ref data, (nuint)(p * 4)));
                Vector512.Narrow(FlattenWords(low, background), FlattenWords(high, background)).StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            var background = Vector256.Create(background128, background128);
            for (; p + 8 <= count; p += 8)
            {
                (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(Vector256.LoadUnsafe(ref data, (nuint)(p * 4)));
                Vector256.Narrow(FlattenWords(low, background), FlattenWords(high, background)).StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; p + 4 <= count; p += 4)
            {
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref data, (nuint)(p * 4)));
                Vector128.Narrow(FlattenWords(low, background128), FlattenWords(high, background128)).StoreUnsafe(ref data, (nuint)(p * 4));
            }
        }

        return p;
    }

    // ------------------------------------------------------------------ constants

    // The color samples of the pixels, all bits set. An opaque pixel is the same with and without its alpha multiplied in, and most pixels of slides and pictures are opaque.
    private static Vector128<byte> Color128 => Vector128.Create(255, 255, 255, 0, 255, 255, 255, 0, 255, 255, 255, 0, 255, 255, 255, (byte)0);

    private static Vector256<byte> Color256 => Vector256.Create(Color128);

    private static Vector512<byte> Color512 => Vector512.Create(Color256);

    private static Vector128<byte> Swap128 => Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);

    private static Vector256<byte> Swap256 => Vector256.Create(Swap128, Swap128 + Vector128.Create((byte)16));

    private static Vector512<byte> Swap512 => Vector512.Create(Swap256, Swap256 + Vector256.Create((byte)32));

    /// <summary>The words of each pixel's alpha lane, for the 16-bit lanes of two (128-bit), four (256-bit) or eight (512-bit) pixels.</summary>
    private static Vector128<ushort> AlphaLaneWords128 => Vector128.Create(0, 0, 0, 0xFFFF, 0, 0, 0, 0xFFFF).AsUInt16();

    /// <summary>The indices that copy the alpha word of each pixel to the four words of the pixel.</summary>
    private static Vector128<ushort> AlphaIndices128 => Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7);

    private static Vector256<ushort> AlphaIndices256 => Vector256.Create(AlphaIndices128, AlphaIndices128 + Vector128.Create((ushort)8));

    private static Vector512<ushort> AlphaIndices512 => Vector512.Create(AlphaIndices256, AlphaIndices256 + Vector256.Create((ushort)16));

    // ------------------------------------------------------------------ the formulas on lanes

    /// <summary>div255 on 16-bit lanes; the largest intermediate value is 65,407.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Div255Words(Vector128<ushort> value)
    {
        Vector128<ushort> biased = value + Vector128.Create((ushort)128);
        return (biased + (biased >> 8)) >> 8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> Div255Words(Vector256<ushort> value)
    {
        Vector256<ushort> biased = value + Vector256.Create((ushort)128);
        return (biased + (biased >> 8)) >> 8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> Div255Words(Vector512<ushort> value)
    {
        Vector512<ushort> biased = value + Vector512.Create((ushort)128);
        return (biased + (biased >> 8)) >> 8;
    }

    /// <summary>Premultiplies the pixels held in the lanes of 16-bit words; the alpha lanes are multiplied by 255, which div255 gives back unchanged.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> PremultiplyWords(Vector128<ushort> pixels)
    {
        var alpha = Vector128.Shuffle(pixels, AlphaIndices128);
        var factor = Vector128.ConditionalSelect(AlphaLaneWords128, Vector128.Create((ushort)255), alpha);
        return Div255Words(pixels * factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> PremultiplyWords(Vector256<ushort> pixels)
    {
        var alpha = Vector256.Shuffle(pixels, AlphaIndices256);
        var factor = Vector256.ConditionalSelect(Vector256.Create(AlphaLaneWords128, AlphaLaneWords128), Vector256.Create((ushort)255), alpha);
        return Div255Words(pixels * factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> PremultiplyWords(Vector512<ushort> pixels)
    {
        var alpha = Vector512.Shuffle(pixels, AlphaIndices512);
        var lanes256 = Vector256.Create(AlphaLaneWords128, AlphaLaneWords128);
        var factor = Vector512.ConditionalSelect(Vector512.Create(lanes256, lanes256), Vector512.Create((ushort)255), alpha);
        return Div255Words(pixels * factor);
    }

    /// <summary>The opaque-background composite of the pixels in 16-bit lanes; the alpha lane becomes 255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> FlattenWords(Vector128<ushort> pixels, Vector128<ushort> background)
    {
        var alpha = Vector128.Shuffle(pixels, AlphaIndices128);
        Vector128<ushort> inverse = Vector128.Create((ushort)255) - alpha;
        Vector128<ushort> blended = Div255Words((pixels * alpha) + (background * inverse));
        return Vector128.ConditionalSelect(AlphaLaneWords128, Vector128.Create((ushort)255), blended);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> FlattenWords(Vector256<ushort> pixels, Vector256<ushort> background)
    {
        var alpha = Vector256.Shuffle(pixels, AlphaIndices256);
        Vector256<ushort> inverse = Vector256.Create((ushort)255) - alpha;
        Vector256<ushort> blended = Div255Words((pixels * alpha) + (background * inverse));
        return Vector256.ConditionalSelect(Vector256.Create(AlphaLaneWords128, AlphaLaneWords128), Vector256.Create((ushort)255), blended);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> FlattenWords(Vector512<ushort> pixels, Vector512<ushort> background)
    {
        var alpha = Vector512.Shuffle(pixels, AlphaIndices512);
        Vector512<ushort> inverse = Vector512.Create((ushort)255) - alpha;
        Vector512<ushort> blended = Div255Words((pixels * alpha) + (background * inverse));
        var lanes256 = Vector256.Create(AlphaLaneWords128, AlphaLaneWords128);
        return Vector512.ConditionalSelect(Vector512.Create(lanes256, lanes256), Vector512.Create((ushort)255), blended);
    }

    /// <summary>Unpremultiplies the pixels held in the 32-bit lanes (one pixel per four lanes).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> UnpremultiplyPixels(Vector128<int> pixels)
    {
        var alpha = Vector128.Shuffle(pixels, Vector128.Create(3, 3, 3, 3));
        Vector128<int> numerator = ((pixels << 8) - pixels) + (alpha >> 1);
        var quotient = Vector128.ConvertToInt32(Vector128.ConvertToSingle(numerator) / Vector128.ConvertToSingle(alpha));
        quotient = Vector128.Min(quotient, Vector128.Create(255));
        quotient = Vector128.AndNot(quotient, Vector128.Equals(alpha, Vector128<int>.Zero));
        return Vector128.ConditionalSelect(Vector128.Create(0, 0, 0, -1), pixels, quotient);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> UnpremultiplyPixels(Vector256<int> pixels)
    {
        var alpha = Vector256.Shuffle(pixels, Vector256.Create(3, 3, 3, 3, 7, 7, 7, 7));
        Vector256<int> numerator = ((pixels << 8) - pixels) + (alpha >> 1);
        var quotient = Vector256.ConvertToInt32(Vector256.ConvertToSingle(numerator) / Vector256.ConvertToSingle(alpha));
        quotient = Vector256.Min(quotient, Vector256.Create(255));
        quotient = Vector256.AndNot(quotient, Vector256.Equals(alpha, Vector256<int>.Zero));
        return Vector256.ConditionalSelect(Vector256.Create(0, 0, 0, -1, 0, 0, 0, -1), pixels, quotient);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<int> UnpremultiplyPixels(Vector512<int> pixels)
    {
        var alpha = Vector512.Shuffle(pixels, Vector512.Create(3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15));
        Vector512<int> numerator = ((pixels << 8) - pixels) + (alpha >> 1);
        var quotient = Vector512.ConvertToInt32(Vector512.ConvertToSingle(numerator) / Vector512.ConvertToSingle(alpha));
        quotient = Vector512.Min(quotient, Vector512.Create(255));
        quotient = Vector512.AndNot(quotient, Vector512.Equals(alpha, Vector512<int>.Zero));
        return Vector512.ConditionalSelect(Vector512.Create(0, 0, 0, -1, 0, 0, 0, -1, 0, 0, 0, -1, 0, 0, 0, -1), pixels, quotient);
    }

    /// <summary>
    /// The gray of the pixels as bytes, with the gray of each pixel in all four of its bytes: the products of the three coefficients are
    /// added across the lanes of a pixel, the rounding term is added and the sum is shifted (the sum is at most 65,408).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> GrayBytes(Vector128<byte> pixels)
    {
        (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels);
        return Vector128.Narrow(GrayWords(low), GrayWords(high));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> GrayBytes(Vector256<byte> pixels)
    {
        (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(pixels);
        return Vector256.Narrow(GrayWords(low), GrayWords(high));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<byte> GrayBytes(Vector512<byte> pixels)
    {
        (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(pixels);
        return Vector512.Narrow(GrayWords(low), GrayWords(high));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> GrayWords(Vector128<ushort> pixels)
    {
        Vector128<ushort> products = pixels * Vector128.Create((ushort)77, 150, 29, 0, 77, 150, 29, 0);
        Vector128<ushort> sums = products + Vector128.Shuffle(products, Vector128.Create((ushort)1, 0, 3, 2, 5, 4, 7, 6));
        sums += Vector128.Shuffle(sums, Vector128.Create((ushort)2, 3, 0, 1, 6, 7, 4, 5));
        return (sums + Vector128.Create((ushort)128)) >> 8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> GrayWords(Vector256<ushort> pixels)
    {
        var coefficients = Vector128.Create((ushort)77, 150, 29, 0, 77, 150, 29, 0);
        var neighbour = Vector128.Create((ushort)1, 0, 3, 2, 5, 4, 7, 6);
        var opposite = Vector128.Create((ushort)2, 3, 0, 1, 6, 7, 4, 5);
        var step = Vector128.Create((ushort)8);
        Vector256<ushort> products = pixels * Vector256.Create(coefficients, coefficients);
        Vector256<ushort> sums = products + Vector256.Shuffle(products, Vector256.Create(neighbour, neighbour + step));
        sums += Vector256.Shuffle(sums, Vector256.Create(opposite, opposite + step));
        return (sums + Vector256.Create((ushort)128)) >> 8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> GrayWords(Vector512<ushort> pixels)
    {
        var coefficients = Vector128.Create((ushort)77, 150, 29, 0, 77, 150, 29, 0);
        var neighbour = Vector128.Create((ushort)1, 0, 3, 2, 5, 4, 7, 6);
        var opposite = Vector128.Create((ushort)2, 3, 0, 1, 6, 7, 4, 5);
        var step = Vector128.Create((ushort)8);
        var neighbour256 = Vector256.Create(neighbour, neighbour + step);
        var opposite256 = Vector256.Create(opposite, opposite + step);
        var step256 = Vector256.Create((ushort)16);
        var coefficients256 = Vector256.Create(coefficients, coefficients);
        Vector512<ushort> products = pixels * Vector512.Create(coefficients256, coefficients256);
        Vector512<ushort> sums = products + Vector512.Shuffle(products, Vector512.Create(neighbour256, neighbour256 + step256));
        sums += Vector512.Shuffle(sums, Vector512.Create(opposite256, opposite256 + step256));
        return (sums + Vector512.Create((ushort)128)) >> 8;
    }

    /// <summary>(v + 128) ÷ 257 for 16-bit values held in 32-bit lanes, which equals (v × 255 + 32,767) ÷ 65,535; the division by 65,535 is (t + (t >> 16) + 1) >> 16.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> NarrowLanes(Vector128<uint> value)
    {
        Vector128<uint> shifted = value + Vector128.Create(128u);
        Vector128<uint> product = (shifted << 8) - shifted;
        return (product + (product >> 16) + Vector128<uint>.One) >> 16;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> NarrowLanes(Vector256<uint> value)
    {
        Vector256<uint> shifted = value + Vector256.Create(128u);
        Vector256<uint> product = (shifted << 8) - shifted;
        return (product + (product >> 16) + Vector256<uint>.One) >> 16;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<uint> NarrowLanes(Vector512<uint> value)
    {
        Vector512<uint> shifted = value + Vector512.Create(128u);
        Vector512<uint> product = (shifted << 8) - shifted;
        return (product + (product >> 16) + Vector512<uint>.One) >> 16;
    }
}
