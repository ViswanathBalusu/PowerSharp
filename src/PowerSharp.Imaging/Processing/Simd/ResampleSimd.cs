// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace PowerSharp.Imaging.Processing.Simd;

/// <summary>
/// The vector kernels of the separable resampling of <see cref="Resampler"/> (spec 14 section 6.11.2, FR-IMG-581, FR-IMG-582): the
/// horizontal pass of one row, and the vertical pass of one output row, which sums the weighted intermediate rows, rounds and clamps
/// without writing the sums to memory. They use 32-bit integer arithmetic only, so every <see cref="SimdLevel"/> gives the bytes of the
/// scalar loops of <see cref="Resampler"/> (TR-IMG-018): the sums are the same integers whatever the order of the additions (the same
/// wrap-around modulo 2^32), and the rounding, clamping and the lowering of a colour to the alpha are done lane by lane with the same
/// operations.
/// </summary>
/// <remarks>
/// The horizontal pass takes one output pixel at a time and widens the contributing pixels to four 32-bit lanes (R, G, B, A) each: one
/// pixel for 128-bit vectors, two for 256-bit and four for 512-bit, each multiplied by the broadcast weight of its tap; the lanes are
/// added up at the end of the pixel. The vertical pass keeps the accumulators of a block of 16 (or 32) samples in registers while it
/// runs over the taps.
/// </remarks>
internal static class ResampleSimd
{
    /// <summary>The fractional bits of the 16-bit intermediate (value × 128).</summary>
    internal const int IntermediateBits = 7;

    /// <summary>The largest 16-bit intermediate: 255 × 128.</summary>
    internal const int IntermediateMaximum = 255 << IntermediateBits;

    /// <summary>The shift of the horizontal pass: the weight bits (14) less the intermediate bits.</summary>
    internal const int HorizontalShift = ContributionTable.WeightBits - IntermediateBits;

    /// <summary>The shift of the vertical pass: the weight bits and the intermediate bits.</summary>
    internal const int VerticalShift = ContributionTable.WeightBits + IntermediateBits;

    /// <summary>
    /// The horizontal pass of one row: premultiplied <c>R, G, B, A</c> bytes to 16-bit intermediates (value × 128). Handles every output
    /// pixel of the table; <paramref name="level"/> must not be <see cref="SimdLevel.Scalar"/>. The caller has checked that the spans
    /// hold the pixels of the table.
    /// </summary>
    /// <remarks>
    /// With 256-bit or wider vectors on a machine with AVX2 and weights that fit 16 bits (every table of the filters of
    /// <see cref="ResampleFilter"/> does, see <see cref="ContributionTable.WeightsFitInt16"/>) the kernel multiplies and adds four taps
    /// with one <c>vpmaddwd</c> on 16-bit lanes (<see cref="HorizontalAvx2"/>); otherwise it multiplies 32-bit lanes. Both compute the
    /// same integer sums.
    /// </remarks>
    internal static void HorizontalRow(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table, SimdLevel level)
    {
        if (level >= SimdLevel.Vector256 && Avx2.IsSupported && table.WeightsFitInt16)
        {
            HorizontalAvx2(source, destination, table);
        }
        else if (level >= SimdLevel.Vector512)
        {
            Horizontal512(source, destination, table);
        }
        else if (level >= SimdLevel.Vector256)
        {
            Horizontal256(source, destination, table);
        }
        else
        {
            Horizontal128(source, destination, table);
        }
    }

    /// <summary>The horizontal pass with 128-bit vectors: one tap, one pixel in four 32-bit lanes, at a time.</summary>
    internal static void Horizontal128(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        int length = table.Length;
        for (int x = 0; x < length; x++)
        {
            ref byte first = ref Unsafe.Add(ref src, 4 * table.GetStart(x));
            ReadOnlySpan<int> weights = table.GetWeights(x);
            Vector128<int> sum = SingleTaps(ref first, weights, 0, Vector128<int>.Zero);
            Store(sum, ref dst, x);
        }
    }

    /// <summary>The horizontal pass with 256-bit vectors: two taps at a time in eight 32-bit lanes.</summary>
    internal static void Horizontal256(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        int length = table.Length;
        for (int x = 0; x < length; x++)
        {
            ref byte first = ref Unsafe.Add(ref src, 4 * table.GetStart(x));
            ReadOnlySpan<int> weights = table.GetWeights(x);
            Vector128<int> sum = Vector128<int>.Zero;
            int k = 0;
            if (weights.Length >= 2)
            {
                Vector256<int> wide = Vector256<int>.Zero;
                for (; k + 2 <= weights.Length; k += 2)
                {
                    Vector128<byte> pixels = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref first, 4 * k))).AsByte();
                    Vector256<int> samples = Vector256.WidenLower(Vector256.WidenLower(pixels.ToVector256Unsafe())).AsInt32();
                    var factors = Vector256.Create(Vector128.Create(weights[k]), Vector128.Create(weights[k + 1]));
                    wide += samples * factors;
                }

                sum = wide.GetLower() + wide.GetUpper();
            }

            Store(SingleTaps(ref first, weights, k, sum), ref dst, x);
        }
    }

    /// <summary>The horizontal pass with 512-bit vectors: four taps at a time in sixteen 32-bit lanes.</summary>
    internal static void Horizontal512(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        int length = table.Length;
        for (int x = 0; x < length; x++)
        {
            ref byte first = ref Unsafe.Add(ref src, 4 * table.GetStart(x));
            ReadOnlySpan<int> weights = table.GetWeights(x);
            Vector128<int> sum = Vector128<int>.Zero;
            int k = 0;
            if (weights.Length >= 4)
            {
                Vector512<int> wide = Vector512<int>.Zero;
                for (; k + 4 <= weights.Length; k += 4)
                {
                    var pixels = Vector128.LoadUnsafe(ref first, (nuint)(4 * k));
                    Vector512<int> samples = Vector512.WidenLower(Vector512.WidenLower(pixels.ToVector256Unsafe().ToVector512Unsafe())).AsInt32();
                    var factors = Vector512.Create(
                        Vector256.Create(Vector128.Create(weights[k]), Vector128.Create(weights[k + 1])),
                        Vector256.Create(Vector128.Create(weights[k + 2]), Vector128.Create(weights[k + 3])));
                    wide += samples * factors;
                }

                Vector256<int> half = wide.GetLower() + wide.GetUpper();
                sum = half.GetLower() + half.GetUpper();
            }

            if (k + 2 <= weights.Length)
            {
                Vector256<int> wide = Vector256<int>.Zero;
                for (; k + 2 <= weights.Length; k += 2)
                {
                    Vector128<byte> pixels = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref first, 4 * k))).AsByte();
                    Vector256<int> samples = Vector256.WidenLower(Vector256.WidenLower(pixels.ToVector256Unsafe())).AsInt32();
                    var factors = Vector256.Create(Vector128.Create(weights[k]), Vector128.Create(weights[k + 1]));
                    wide += samples * factors;
                }

                sum += wide.GetLower() + wide.GetUpper();
            }

            Store(SingleTaps(ref first, weights, k, sum), ref dst, x);
        }
    }

    /// <summary>
    /// The horizontal pass with <c>vpmaddwd</c>: four taps per step. The 16 bytes of four pixels are widened to 16-bit words and
    /// regrouped so that each 32-bit lane of a 128-bit half pairs one colour sample of two neighbouring pixels (R0 R1, G0 G1, B0 B1,
    /// A0 A1; the second half takes the pixels two and three); the weights of the taps are paired alike, and the multiply-add gives the
    /// 32-bit sums of two taps per lane. The weights must fit 16 bits (<see cref="ContributionTable.WeightsFitInt16"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void HorizontalAvx2(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        ref short shorts = ref MemoryMarshal.GetReference(table.GetShortWeights());
        var regroup = Vector256.Create((byte)0, 1, 8, 9, 2, 3, 10, 11, 4, 5, 12, 13, 6, 7, 14, 15, 0, 1, 8, 9, 2, 3, 10, 11, 4, 5, 12, 13, 6, 7, 14, 15);
        var pairs = Vector256.Create((byte)0, 1, 2, 3, 0, 1, 2, 3, 0, 1, 2, 3, 0, 1, 2, 3, 4, 5, 6, 7, 4, 5, 6, 7, 4, 5, 6, 7, 4, 5, 6, 7);
        ref int starts = ref MemoryMarshal.GetReference(table.Starts);
        ref int offsets = ref MemoryMarshal.GetReference(table.Offsets);
        int length = table.Length;
        for (int x = 0; x < length; x++)
        {
            ref byte first = ref Unsafe.Add(ref src, 4 * Unsafe.Add(ref starts, x));
            int offset = Unsafe.Add(ref offsets, x);
            int count = Unsafe.Add(ref offsets, x + 1) - offset;
            ref short weight = ref Unsafe.Add(ref shorts, offset);
            Vector256<int> wide = Vector256<int>.Zero;
            int k = 0;
            for (; k + 4 <= count; k += 4)
            {
                Vector256<short> pixels = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref first, (nuint)(4 * k)));
                Vector256<short> grouped = Avx2.Shuffle(pixels.AsByte(), regroup).AsInt16();
                Vector256<short> factors = Avx2.Shuffle(Vector256.Create(Unsafe.ReadUnaligned<ulong>(ref Unsafe.As<short, byte>(ref Unsafe.Add(ref weight, k)))).AsByte(), pairs).AsInt16();
                wide += Avx2.MultiplyAddAdjacent(grouped, factors);
            }

            Vector128<int> sum = wide.GetLower() + wide.GetUpper();
            for (; k < count; k++)
            {
                Vector128<byte> pixel = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, 4 * k))).AsByte();
                sum += Vector128.WidenLower(Vector128.WidenLower(pixel)).AsInt32() * Vector128.Create((int)Unsafe.Add(ref weight, k));
            }

            Store(sum, ref dst, x);
        }
    }
    /// <summary>Adds the taps from <paramref name="k"/> on, one pixel at a time, to a sum.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> SingleTaps(ref byte first, ReadOnlySpan<int> weights, int k, Vector128<int> sum)
    {
        for (; k < weights.Length; k++)
        {
            Vector128<byte> pixel = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, 4 * k))).AsByte();
            Vector128<int> samples = Vector128.WidenLower(Vector128.WidenLower(pixel)).AsInt32();
            sum += samples * Vector128.Create(weights[k]);
        }

        return sum;
    }

    /// <summary>Rounds, clamps and stores the four 32-bit sums of the output pixel <paramref name="x"/> as four 16-bit intermediates.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(Vector128<int> sum, ref ushort destination, int x)
    {
        var bias = Vector128.Create(1 << (HorizontalShift - 1));
        var maximum = Vector128.Create(IntermediateMaximum);
        var value = Vector128.Min(Vector128.Max((sum + bias) >> HorizontalShift, Vector128<int>.Zero), maximum);
        ulong packed = Vector128.Narrow(value, value).AsUInt64().ToScalar();
        Unsafe.WriteUnaligned(ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref destination, 4 * x)), packed);
    }
    /// <summary>
    /// The vertical pass of one output row: <c>Σ w × v</c> over the taps, each the weight and the intermediate row <c>firstRow + k</c>,
    /// rounded to 8 bits as <c>(Σ + 2^20) >> 21</c> clamped to 0..255, then each colour sample lowered to the alpha of its pixel.
    /// Converts whole groups of 16 samples (32 with 512-bit vectors) and returns the number of samples converted.
    /// </summary>
    /// <param name="buffer">The intermediate rows, <paramref name="stride"/> samples apart; the caller has checked that they hold every row of every tap up to <paramref name="length"/> samples.</param>
    /// <param name="stride">The distance in samples between two rows.</param>
    /// <param name="firstRow">The index of the row of the first tap in the buffer.</param>
    /// <param name="weights">The weights of the taps; at least one.</param>
    /// <param name="destination">Receives the bytes; at least <paramref name="length"/> long.</param>
    /// <param name="length">The samples of the row, four per pixel.</param>
    /// <param name="level">The widest vector width to use.</param>
    /// <returns>The number of samples converted, a multiple of 16, which the caller continues from.</returns>
    internal static int VerticalRow(ReadOnlySpan<ushort> buffer, int stride, int firstRow, ReadOnlySpan<int> weights, Span<byte> destination, int length, SimdLevel level)
    {
        ref ushort rows = ref Unsafe.Add(ref MemoryMarshal.GetReference(buffer), (nint)firstRow * stride);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        int i = 0;
        if (level >= SimdLevel.Vector512)
        {
            var bias = Vector512.Create(1 << (VerticalShift - 1));
            Vector256<byte> alphaIndices = AlphaIndices256;
            for (; i <= length - 32; i += 32)
            {
                Vector512<int> a = Vector512<int>.Zero;
                Vector512<int> b = Vector512<int>.Zero;
                for (int k = 0; k < weights.Length; k++)
                {
                    (Vector512<uint> low, Vector512<uint> high) = Vector512.Widen(Vector512.LoadUnsafe(ref rows, (nuint)((nint)k * stride) + (nuint)i));
                    var factor = Vector512.Create(weights[k]);
                    a += low.AsInt32() * factor;
                    b += high.AsInt32() * factor;
                }

                var narrow = Vector512.Narrow(Round(a + bias), Round(b + bias));
                Vector256<byte> bytes = Vector512.Narrow(narrow, narrow).GetLower();
                Vector256.Min(bytes, Vector256.Shuffle(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector256)
        {
            var bias = Vector256.Create(1 << (VerticalShift - 1));
            Vector128<byte> alphaIndices = AlphaIndices128;
            for (; i <= length - 16; i += 16)
            {
                Vector256<int> a = Vector256<int>.Zero;
                Vector256<int> b = Vector256<int>.Zero;
                for (int k = 0; k < weights.Length; k++)
                {
                    (Vector256<uint> low, Vector256<uint> high) = Vector256.Widen(Vector256.LoadUnsafe(ref rows, (nuint)((nint)k * stride) + (nuint)i));
                    var factor = Vector256.Create(weights[k]);
                    a += low.AsInt32() * factor;
                    b += high.AsInt32() * factor;
                }

                var narrow = Vector256.Narrow(Round(a + bias), Round(b + bias));
                Vector128<byte> bytes = Vector256.Narrow(narrow, narrow).GetLower();
                Vector128.Min(bytes, Vector128.Shuffle(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            var bias = Vector128.Create(1 << (VerticalShift - 1));
            Vector128<byte> alphaIndices = AlphaIndices128;
            for (; i <= length - 16; i += 16)
            {
                Vector128<int> a = Vector128<int>.Zero;
                Vector128<int> b = Vector128<int>.Zero;
                Vector128<int> c = Vector128<int>.Zero;
                Vector128<int> d = Vector128<int>.Zero;
                for (int k = 0; k < weights.Length; k++)
                {
                    nuint at = (nuint)((nint)k * stride) + (nuint)i;
                    (Vector128<uint> p0, Vector128<uint> p1) = Vector128.Widen(Vector128.LoadUnsafe(ref rows, at));
                    (Vector128<uint> p2, Vector128<uint> p3) = Vector128.Widen(Vector128.LoadUnsafe(ref rows, at + 8));
                    var factor = Vector128.Create(weights[k]);
                    a += p0.AsInt32() * factor;
                    b += p1.AsInt32() * factor;
                    c += p2.AsInt32() * factor;
                    d += p3.AsInt32() * factor;
                }

                var bytes = Vector128.Narrow(Vector128.Narrow(Round(a + bias), Round(b + bias)), Vector128.Narrow(Round(c + bias), Round(d + bias)));
                Vector128.Min(bytes, Vector128.Shuffle(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        return i;
    }

    /// <summary>The indices that copy the alpha byte of each pixel to the four bytes of the pixel, for 16 bytes.</summary>
    private static Vector128<byte> AlphaIndices128 => Vector128.Create((byte)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15);

    private static Vector256<byte> AlphaIndices256 => Vector256.Create(AlphaIndices128, AlphaIndices128 + Vector128.Create((byte)16));

    /// <summary>The shifted sums clamped to 0..255, as unsigned lanes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Round(Vector128<int> biased)
    {
        return Vector128.Min(Vector128.Max(biased >> VerticalShift, Vector128<int>.Zero), Vector128.Create(255)).AsUInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> Round(Vector256<int> biased)
    {
        return Vector256.Min(Vector256.Max(biased >> VerticalShift, Vector256<int>.Zero), Vector256.Create(255)).AsUInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<uint> Round(Vector512<int> biased)
    {
        return Vector512.Min(Vector512.Max(biased >> VerticalShift, Vector512<int>.Zero), Vector512.Create(255)).AsUInt32();
    }
}
