// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace PowerSharp.Imaging.Processing.Simd;

/// <summary>
/// The vector kernels of the separable resampling of <see cref="Resampler"/> (spec 14 section 6.11.2, FR-IMG-581, FR-IMG-582): the
/// horizontal pass of one row, and the vertical pass of one output row, which sums the weighted intermediate rows, rounds and clamps
/// without writing the sums to memory. They use integer arithmetic only, so every <see cref="SimdLevel"/> gives the bytes of the scalar
/// loops of <see cref="Resampler"/> (TR-IMG-018): the sums are the same integers whatever the order of the additions (the same
/// wrap-around modulo 2^32), and the rounding, clamping and the lowering of a colour to the alpha are done lane by lane with the same
/// results.
/// </summary>
/// <remarks>
/// <para>
/// <b>Multiply-add kernels.</b> On x86 the kernels multiply 16-bit samples by 16-bit weights and add the products of two taps in one
/// 32-bit lane with <c>pmaddwd</c>: <see cref="HorizontalAvx2"/> and <see cref="HorizontalSsse3"/> on the grouped weights of
/// <see cref="ContributionTable.GetGroupWeights"/>, <see cref="VerticalAvx2"/> and <see cref="VerticalSse2"/> on pairs of rows. The
/// samples are at most 255 (horizontal) and 32,640 (vertical, the largest intermediate), and the weights fit 16 bits, so every product
/// and every pair sum is exact in 32 bits; the vertical kernels saturate the shifted sums to 16 and then 8 bits, which is the clamp to
/// 0..255 because a shifted 32-bit sum is within ±1,024.
/// </para>
/// <para>
/// <b>Arm kernels.</b> <see cref="HorizontalNeon"/> and <see cref="VerticalNeon"/> multiply 16-bit samples by 16-bit weights and add the products to 32-bit lanes with <c>smlal</c>,
/// under the same conditions.
/// </para>
/// <para>
/// <b>Portable kernels.</b> Elsewhere, and for tables whose weights do not fit 16 bits, the kernels widen the samples to 32-bit lanes and
/// multiply them by broadcast weights with <see cref="Vector128"/>, <see cref="Vector256"/> or <see cref="Vector512"/>. The equivalence
/// tests call every kernel by name, so the portable ones are checked on x86 too.
/// </para>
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
    /// The multiply-add kernels need the grouped weights (<see cref="ContributionTable.HasGroups"/>, which every table of a source of at
    /// least the padded tap count has); <see cref="HorizontalAvx2"/> serves 256-bit and wider levels on a machine with AVX2,
    /// <see cref="HorizontalSsse3"/> the 128-bit level on a machine with SSSE3. The others use the portable kernel of their width.
    /// </remarks>
    internal static void HorizontalRow(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table, SimdLevel level)
    {
        if (level >= SimdLevel.Vector256 && Avx2.IsSupported && table.HasGroups)
        {
            HorizontalAvx2(source, destination, table);
        }
        else if (level == SimdLevel.Vector128 && Ssse3.IsSupported && table.HasGroups)
        {
            HorizontalSsse3(source, destination, table);
        }
        else if (level == SimdLevel.Vector128 && AdvSimd.Arm64.IsSupported && table.HasGroups)
        {
            HorizontalNeon(source, destination, table);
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
    /// The horizontal pass with AVX2 <c>vpmaddwd</c> on the grouped weights (<see cref="ContributionTable.GetGroupWeights"/>), four output
    /// pixels in step. For each group of four taps the 16 bytes of its four pixels are loaded into both 128-bit halves, and one byte
    /// shuffle spreads them to 16-bit words so that each 32-bit lane of the lower half pairs one sample of the first two pixels
    /// (<c>R0 R1, G0 G1, B0 B1, A0 A1</c>) and the upper half the same of the last two; the multiply-add with the weights of the group
    /// (<c>w0 w1</c> four times, then <c>w2 w3</c>) gives the sums of two taps per lane. The halves of four pixels are then added, rounded,
    /// saturated and stored together. The table must have the grouped layout (<see cref="ContributionTable.HasGroups"/>) and the machine
    /// AVX2.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void HorizontalAvx2(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        ref short weights = ref MemoryMarshal.GetReference(table.GetGroupWeights());
        ReadOnlySpan<int> starts = table.GroupStarts;
        int count = table.GroupCount;
        int span = count * ContributionTable.GroupWeightCount;
        int length = table.Length;
        var spread = Vector256.Create(
            (byte)0, 0x80, 4, 0x80, 1, 0x80, 5, 0x80, 2, 0x80, 6, 0x80, 3, 0x80, 7, 0x80,
            8, 0x80, 12, 0x80, 9, 0x80, 13, 0x80, 10, 0x80, 14, 0x80, 11, 0x80, 15, 0x80);
        var shifted = Vector256.Create(
            (byte)8, 0x80, 12, 0x80, 9, 0x80, 13, 0x80, 10, 0x80, 14, 0x80, 11, 0x80, 15, 0x80,
            0, 0x80, 4, 0x80, 1, 0x80, 5, 0x80, 2, 0x80, 6, 0x80, 3, 0x80, 7, 0x80);
        var bias = Vector256.Create(1 << (HorizontalShift - 1));
        var maximum = Vector256.Create((ushort)IntermediateMaximum);
        (int interiorStart, int interiorEnd) = table.GroupInterior;
        int x = 0;
        for (; x < interiorStart; x++)
        {
            Store(GroupTaps(ref src, ref weights, starts[x], x * span, count, spread), ref dst, x);
        }

        // Inside, one unaligned 256-bit load 8 bytes before the four pixels of a group puts its first two pixels in the upper half of
        // the lower lane and its last two in the lower half of the upper lane, so the shuffle needs no broadcast; the bytes it reads on
        // either side are source pixels (ContributionTable.GroupInterior).
        for (; x <= interiorEnd - 4; x += 4)
        {
            ref byte p0 = ref Unsafe.Subtract(ref Unsafe.Add(ref src, 4 * starts[x]), 8);
            ref byte p1 = ref Unsafe.Subtract(ref Unsafe.Add(ref src, 4 * starts[x + 1]), 8);
            ref byte p2 = ref Unsafe.Subtract(ref Unsafe.Add(ref src, 4 * starts[x + 2]), 8);
            ref byte p3 = ref Unsafe.Subtract(ref Unsafe.Add(ref src, 4 * starts[x + 3]), 8);
            ref short w0 = ref Unsafe.Add(ref weights, x * span);
            ref short w1 = ref Unsafe.Add(ref w0, span);
            ref short w2 = ref Unsafe.Add(ref w1, span);
            ref short w3 = ref Unsafe.Add(ref w2, span);
            Vector256<int> a = Vector256<int>.Zero;
            Vector256<int> b = Vector256<int>.Zero;
            Vector256<int> c = Vector256<int>.Zero;
            Vector256<int> d = Vector256<int>.Zero;
            for (int g = 0; g < count; g++)
            {
                nuint pixel = (nuint)(16 * g);
                nuint weight = (nuint)(ContributionTable.GroupWeightCount * g);
                a += Avx2.MultiplyAddAdjacent(Avx2.Shuffle(Vector256.LoadUnsafe(ref p0, pixel), shifted).AsInt16(), Vector256.LoadUnsafe(ref w0, weight));
                b += Avx2.MultiplyAddAdjacent(Avx2.Shuffle(Vector256.LoadUnsafe(ref p1, pixel), shifted).AsInt16(), Vector256.LoadUnsafe(ref w1, weight));
                c += Avx2.MultiplyAddAdjacent(Avx2.Shuffle(Vector256.LoadUnsafe(ref p2, pixel), shifted).AsInt16(), Vector256.LoadUnsafe(ref w2, weight));
                d += Avx2.MultiplyAddAdjacent(Avx2.Shuffle(Vector256.LoadUnsafe(ref p3, pixel), shifted).AsInt16(), Vector256.LoadUnsafe(ref w3, weight));
            }

            // [a | b] and [c | d], each the sum of the two halves of its pixel, rounded and shifted.
            Vector256<int> ab = Avx2.Permute2x128(a, b, 0x20) + Avx2.Permute2x128(a, b, 0x31);
            Vector256<int> cd = Avx2.Permute2x128(c, d, 0x20) + Avx2.Permute2x128(c, d, 0x31);
            ab = Avx2.ShiftRightArithmetic(ab + bias, HorizontalShift);
            cd = Avx2.ShiftRightArithmetic(cd + bias, HorizontalShift);

            // Saturating to 0..65,535 then the minimum is the clamp to 0..32,640; the pack interleaves [a c | b d] by halves.
            Vector256<ushort> packed = Avx2.Min(Avx2.PackUnsignedSaturate(ab, cd), maximum);
            Avx2.Permute4x64(packed.AsUInt64(), 0b11_01_10_00).AsUInt16().StoreUnsafe(ref dst, (nuint)(4 * x));
        }

        for (; x < length; x++)
        {
            Store(GroupTaps(ref src, ref weights, starts[x], x * span, count, spread), ref dst, x);
        }
    }

    /// <summary>
    /// The horizontal pass with SSSE3 <c>pshufb</c> and SSE2 <c>pmaddwd</c> on the grouped weights: for each group the 16 bytes of its four
    /// pixels are spread twice, the first two pixels and the last two, and multiplied and added with the two halves of the weights of the
    /// group. The table must have the grouped layout and the machine SSSE3.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void HorizontalSsse3(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        ref short weights = ref MemoryMarshal.GetReference(table.GetGroupWeights());
        ReadOnlySpan<int> starts = table.GroupStarts;
        int count = table.GroupCount;
        int span = count * ContributionTable.GroupWeightCount;
        int length = table.Length;
        var low = Vector128.Create((byte)0, 0x80, 4, 0x80, 1, 0x80, 5, 0x80, 2, 0x80, 6, 0x80, 3, 0x80, 7, 0x80);
        var high = Vector128.Create((byte)8, 0x80, 12, 0x80, 9, 0x80, 13, 0x80, 10, 0x80, 14, 0x80, 11, 0x80, 15, 0x80);
        for (int x = 0; x < length; x++)
        {
            ref byte pixels = ref Unsafe.Add(ref src, 4 * starts[x]);
            ref short factors = ref Unsafe.Add(ref weights, x * span);
            Vector128<int> even = Vector128<int>.Zero;
            Vector128<int> odd = Vector128<int>.Zero;
            for (int g = 0; g < count; g++)
            {
                var four = Vector128.LoadUnsafe(ref pixels, (nuint)(16 * g));
                nuint weight = (nuint)(ContributionTable.GroupWeightCount * g);
                even += Sse2.MultiplyAddAdjacent(Ssse3.Shuffle(four, low).AsInt16(), Vector128.LoadUnsafe(ref factors, weight));
                odd += Sse2.MultiplyAddAdjacent(Ssse3.Shuffle(four, high).AsInt16(), Vector128.LoadUnsafe(ref factors, weight + 8));
            }

            Store(even + odd, ref dst, x);
        }
    }

    /// <summary>
    /// The horizontal pass with the Arm instructions <c>uxtl</c> and <c>smlal</c> on the grouped weights, two output pixels in step: the 16 bytes of the four pixels of a group are
    /// widened to 16 bits, and each pixel is multiplied by its weight, a lane of the weights of the group (0 and 1, 8 and 9 of the sixteen), and added to the four sums. The table must
    /// have the grouped layout and the machine the instructions.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void HorizontalNeon(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref ushort dst = ref MemoryMarshal.GetReference(destination);
        ref short weights = ref MemoryMarshal.GetReference(table.GetGroupWeights());
        ReadOnlySpan<int> starts = table.GroupStarts;
        int count = table.GroupCount;
        int span = count * ContributionTable.GroupWeightCount;
        int length = table.Length;
        var maximum = Vector128.Create((ushort)IntermediateMaximum);
        int x = 0;
        for (; x <= length - 2; x += 2)
        {
            Vector128<int> a = NeonTaps(ref Unsafe.Add(ref src, 4 * starts[x]), ref Unsafe.Add(ref weights, x * span), count);
            Vector128<int> b = NeonTaps(ref Unsafe.Add(ref src, 4 * starts[x + 1]), ref Unsafe.Add(ref weights, (x + 1) * span), count);

            // Rounded, shifted and saturated to 0..65,535; then the minimum is the clamp to 0..32,640.
            Vector64<ushort> low = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUnsignedLower(a, HorizontalShift);
            Vector128<ushort> pair = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUnsignedUpper(low, b, HorizontalShift);
            AdvSimd.Min(pair, maximum).StoreUnsafe(ref dst, (nuint)(4 * x));
        }

        if (x < length)
        {
            Store(NeonTaps(ref Unsafe.Add(ref src, 4 * starts[x]), ref Unsafe.Add(ref weights, x * span), count), ref dst, x);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> NeonTaps(ref byte pixels, ref short weights, int count)
    {
        Vector128<int> even = Vector128<int>.Zero;
        Vector128<int> odd = Vector128<int>.Zero;
        for (int g = 0; g < count; g++)
        {
            var four = Vector128.LoadUnsafe(ref pixels, (nuint)(16 * g));
            Vector128<short> low = AdvSimd.ZeroExtendWideningLower(four.GetLower()).AsInt16();
            Vector128<short> high = AdvSimd.ZeroExtendWideningUpper(four).AsInt16();
            var first = Vector64.LoadUnsafe(ref weights, (nuint)(ContributionTable.GroupWeightCount * g));
            var second = Vector64.LoadUnsafe(ref weights, (nuint)((ContributionTable.GroupWeightCount * g) + 8));
            even = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(even, low.GetLower(), first, 0);
            odd = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(odd, low, first, 1);
            even = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(even, high.GetLower(), second, 0);
            odd = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(odd, high, second, 1);
        }

        return even + odd;
    }

    /// <summary>
    /// The sums of one output pixel over its groups, with the 16 bytes of each group in both halves of a vector, spread to the 16-bit
    /// pairs of its first two pixels (lower half) and its last two (upper half); the halves are added.
    /// </summary>
    private static Vector128<int> GroupTaps(ref byte source, ref short weights, int start, int offset, int count, Vector256<byte> spread)
    {
        ref byte pixels = ref Unsafe.Add(ref source, 4 * start);
        ref short factors = ref Unsafe.Add(ref weights, offset);
        Vector256<int> sum = Vector256<int>.Zero;
        for (int g = 0; g < count; g++)
        {
            Vector256<short> samples = Avx2.Shuffle(Vector256.Create(Vector128.LoadUnsafe(ref pixels, (nuint)(16 * g))), spread).AsInt16();
            sum += Avx2.MultiplyAddAdjacent(samples, Vector256.LoadUnsafe(ref factors, (nuint)(ContributionTable.GroupWeightCount * g)));
        }

        return sum.GetLower() + sum.GetUpper();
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
        Unsafe.WriteUnaligned(ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref destination, 4 * x)), Intermediates(sum));
    }

    /// <summary>The four intermediates <c>(Σ + 64) >> 7</c> clamped to 0..32,640, packed in memory order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Intermediates(Vector128<int> sum)
    {
        var bias = Vector128.Create(1 << (HorizontalShift - 1));
        var maximum = Vector128.Create(IntermediateMaximum);
        var value = Vector128.Min(Vector128.Max((sum + bias) >> HorizontalShift, Vector128<int>.Zero), maximum);
        return Vector128.Narrow(value, value).AsUInt64().ToScalar();
    }

    /// <summary>
    /// The vertical pass of one output row: <c>Σ w × v</c> over the taps, each the weight and the intermediate row that starts at the
    /// sample <c>rows[k]</c> of the buffer, rounded to 8 bits as <c>(Σ + 2^20) >> 21</c> clamped to 0..255, then each colour sample lowered
    /// to the alpha of its pixel. Converts whole groups of 16 samples (32 for the wider kernels) and returns the number of samples
    /// converted.
    /// </summary>
    /// <param name="buffer">The intermediate rows, each at most <see cref="IntermediateMaximum"/>; the caller has checked that every row holds <paramref name="length"/> samples from its start.</param>
    /// <param name="rows">The start of the row of each tap in the buffer, in samples.</param>
    /// <param name="weights">The weights of the taps; at least one, as many as <paramref name="rows"/>.</param>
    /// <param name="destination">Receives the bytes; at least <paramref name="length"/> long.</param>
    /// <param name="length">The samples of the row, four per pixel.</param>
    /// <param name="level">The widest vector width to use.</param>
    /// <returns>The number of samples converted, a multiple of 16, which the caller continues from.</returns>
    /// <remarks>
    /// With weights that fit 16 bits, the 256-bit and wider levels use <see cref="VerticalAvx2"/> on a machine with AVX2 and the 128-bit
    /// level <see cref="VerticalSse2"/> on a machine with SSE2; the others use <see cref="VerticalPortable"/>.
    /// </remarks>
    internal static int VerticalRow(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<byte> destination, int length, SimdLevel level)
    {
        if (level >= SimdLevel.Vector128 && FitInt16(weights))
        {
            if (level >= SimdLevel.Vector256 && Avx2.IsSupported)
            {
                return VerticalAvx2(buffer, rows, weights, destination, length);
            }

            if (level == SimdLevel.Vector128 && Sse2.IsSupported)
            {
                return VerticalSse2(buffer, rows, weights, destination, length);
            }

            if (level == SimdLevel.Vector128 && AdvSimd.Arm64.IsSupported)
            {
                return VerticalNeon(buffer, rows, weights, destination, length);
            }
        }

        return VerticalPortable(buffer, rows, weights, destination, length, level);
    }

    /// <summary>The vertical pass with the portable vectors of a level: each sample widened to a 32-bit lane and multiplied by the broadcast weight of its tap.</summary>
    /// <inheritdoc cref="VerticalRow" path="/param"/>
    /// <inheritdoc cref="VerticalRow" path="/returns"/>
    internal static int VerticalPortable(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<byte> destination, int length, SimdLevel level)
    {
        ref ushort start = ref MemoryMarshal.GetReference(buffer);
        ref int row = ref MemoryMarshal.GetReference(rows);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        int taps = weights.Length;
        int i = 0;
        if (level >= SimdLevel.Vector512)
        {
            var bias = Vector512.Create(1 << (VerticalShift - 1));
            Vector256<byte> alphaIndices = AlphaIndices256;
            for (; i <= length - 32; i += 32)
            {
                Vector512<int> a = Vector512<int>.Zero;
                Vector512<int> b = Vector512<int>.Zero;
                for (int k = 0; k < taps; k++)
                {
                    (Vector512<uint> low, Vector512<uint> high) = Vector512.Widen(Vector512.LoadUnsafe(ref start, (nuint)(Unsafe.Add(ref row, k) + i)));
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
                for (int k = 0; k < taps; k++)
                {
                    (Vector256<uint> low, Vector256<uint> high) = Vector256.Widen(Vector256.LoadUnsafe(ref start, (nuint)(Unsafe.Add(ref row, k) + i)));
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
                for (int k = 0; k < taps; k++)
                {
                    nuint at = (nuint)(Unsafe.Add(ref row, k) + i);
                    (Vector128<uint> p0, Vector128<uint> p1) = Vector128.Widen(Vector128.LoadUnsafe(ref start, at));
                    (Vector128<uint> p2, Vector128<uint> p3) = Vector128.Widen(Vector128.LoadUnsafe(ref start, at + 8));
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

    /// <summary>
    /// The vertical pass with AVX2 <c>vpmaddwd</c>, 32 samples at a time and then 16: the 16-bit samples of two taps are interleaved
    /// (<c>vpunpcklwd</c>, <c>vpunpckhwd</c>) and multiplied and added with the pair of their weights, so each 32-bit lane takes two
    /// taps at once. The rounded sums are saturated to 16 and then 8 bits, which undoes the interleaving within each 128-bit half, and
    /// a permutation of 64-bit quarters puts the halves in order. An odd last tap pairs with its own row and the weight 0. The weights
    /// must fit 16 bits, the samples must not exceed <see cref="IntermediateMaximum"/>, and the machine must have AVX2.
    /// </summary>
    /// <inheritdoc cref="VerticalRow" path="/param"/>
    /// <inheritdoc cref="VerticalRow" path="/returns"/>
    internal static int VerticalAvx2(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<byte> destination, int length)
    {
        int pairs = (weights.Length + 1) / 2;
        int[]? rented = pairs <= StackPairs ? null : ArrayPool<int>.Shared.Rent(PairStride * pairs);
        try
        {
            Span<int> plan = rented ?? stackalloc int[PairStride * StackPairs];
            PlanPairs(rows, weights, plan);
            return VerticalPairsAvx2(buffer, plan, pairs, destination, length);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// The vertical pass with SSE2 <c>pmaddwd</c>, 16 samples at a time: the samples of two taps are interleaved and multiplied and
    /// added with the pair of their weights, the rounded sums saturated to 16 and then 8 bits, which restores the order. The weights must
    /// fit 16 bits, the samples must not exceed <see cref="IntermediateMaximum"/>, and the machine must have SSE2.
    /// </summary>
    /// <inheritdoc cref="VerticalRow" path="/param"/>
    /// <inheritdoc cref="VerticalRow" path="/returns"/>
    internal static int VerticalSse2(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<byte> destination, int length)
    {
        int pairs = (weights.Length + 1) / 2;
        int[]? rented = pairs <= StackPairs ? null : ArrayPool<int>.Shared.Rent(PairStride * pairs);
        try
        {
            Span<int> plan = rented ?? stackalloc int[PairStride * StackPairs];
            PlanPairs(rows, weights, plan);
            return VerticalPairsSse2(buffer, plan, pairs, destination, length);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// The vertical pass with the Arm instruction <c>smlal</c>, 16 samples at a time: every tap multiplies its 16-bit samples by its weight and adds the products to the 32-bit sums. The
    /// rounded sums are saturated to 16 and then 8 bits. The weights must fit 16 bits, the samples must not exceed <see cref="IntermediateMaximum"/>, and the machine must have the
    /// instructions.
    /// </summary>
    /// <inheritdoc cref="VerticalRow" path="/param"/>
    /// <inheritdoc cref="VerticalRow" path="/returns"/>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static int VerticalNeon(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<byte> destination, int length)
    {
        ref ushort start = ref MemoryMarshal.GetReference(buffer);
        ref int row = ref MemoryMarshal.GetReference(rows);
        ref int weight = ref MemoryMarshal.GetReference(weights);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        int taps = weights.Length;
        var bias = Vector128.Create(1 << (VerticalShift - 1));
        Vector128<byte> alphaIndices = AlphaIndices128;
        int i = 0;
        for (; i <= length - 16; i += 16)
        {
            Vector128<int> a = bias;
            Vector128<int> b = bias;
            Vector128<int> c = bias;
            Vector128<int> d = bias;
            for (int k = 0; k < taps; k++)
            {
                ref ushort samples = ref Unsafe.Add(ref start, Unsafe.Add(ref row, k) + i);
                Vector128<short> first = Vector128.LoadUnsafe(ref samples).AsInt16();
                Vector128<short> second = Vector128.LoadUnsafe(ref samples, 8).AsInt16();
                var factor = Vector128.Create((short)Unsafe.Add(ref weight, k));
                a = AdvSimd.MultiplyWideningLowerAndAdd(a, first.GetLower(), factor.GetLower());
                b = AdvSimd.MultiplyWideningUpperAndAdd(b, first, factor);
                c = AdvSimd.MultiplyWideningLowerAndAdd(c, second.GetLower(), factor.GetLower());
                d = AdvSimd.MultiplyWideningUpperAndAdd(d, second, factor);
            }

            // The shifted sums are within 16 bits, so that taking the upper halves of the lanes and shifting by the other five bits is exact.
            Vector128<short> low = AdvSimd.ShiftRightArithmetic(AdvSimd.Arm64.UnzipOdd(a.AsInt16(), b.AsInt16()), VerticalShift - 16);
            Vector128<short> high = AdvSimd.ShiftRightArithmetic(AdvSimd.Arm64.UnzipOdd(c.AsInt16(), d.AsInt16()), VerticalShift - 16);
            Vector128<byte> bytes = AdvSimd.ExtractNarrowingSaturateUnsignedUpper(AdvSimd.ExtractNarrowingSaturateUnsignedLower(low), high);
            AdvSimd.Min(bytes, AdvSimd.Arm64.VectorTableLookup(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
        }

        return i;
    }

    /// <summary>The tap pairs that fit on the stack; more are rented.</summary>
    private const int StackPairs = 32;

    /// <summary>The integers per pair of <see cref="PlanPairs"/>.</summary>
    private const int PairStride = 3;

    /// <summary>
    /// Lists the taps in pairs: the start of the first row, the start of the second (the first again, for an odd last tap) and the two
    /// 16-bit weights in one integer (the first in the low half, 0 for the missing tap).
    /// </summary>
    private static void PlanPairs(ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<int> plan)
    {
        for (int k = 0, p = 0; k < weights.Length; k += 2, p += PairStride)
        {
            bool paired = k + 1 < weights.Length;
            plan[p] = rows[k];
            plan[p + 1] = paired ? rows[k + 1] : rows[k];
            plan[p + 2] = (weights[k] & 0xFFFF) | ((paired ? weights[k + 1] : 0) << 16);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int VerticalPairsAvx2(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> plan, int pairs, Span<byte> destination, int length)
    {
        ref ushort start = ref MemoryMarshal.GetReference(buffer);
        ref int steps = ref MemoryMarshal.GetReference(plan);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        var bias = Vector256.Create(1 << (VerticalShift - 1));
        var alphaIndices = Vector256.Create(AlphaIndices128);
        int i = 0;
        for (; i <= length - 32; i += 32)
        {
            Vector256<int> a = Vector256<int>.Zero;
            Vector256<int> b = Vector256<int>.Zero;
            Vector256<int> c = Vector256<int>.Zero;
            Vector256<int> d = Vector256<int>.Zero;
            ref int step = ref steps;
            for (int p = 0; p < pairs; p++, step = ref Unsafe.Add(ref step, PairStride))
            {
                ref ushort first = ref Unsafe.Add(ref start, step + i);
                ref ushort second = ref Unsafe.Add(ref start, Unsafe.Add(ref step, 1) + i);
                Vector256<short> pair = Vector256.Create(Unsafe.Add(ref step, 2)).AsInt16();
                Vector256<short> first0 = Vector256.LoadUnsafe(ref first).AsInt16();
                Vector256<short> second0 = Vector256.LoadUnsafe(ref second).AsInt16();
                Vector256<short> first1 = Vector256.LoadUnsafe(ref first, 16).AsInt16();
                Vector256<short> second1 = Vector256.LoadUnsafe(ref second, 16).AsInt16();
                a += Avx2.MultiplyAddAdjacent(Avx2.UnpackLow(first0, second0), pair);
                b += Avx2.MultiplyAddAdjacent(Avx2.UnpackHigh(first0, second0), pair);
                c += Avx2.MultiplyAddAdjacent(Avx2.UnpackLow(first1, second1), pair);
                d += Avx2.MultiplyAddAdjacent(Avx2.UnpackHigh(first1, second1), pair);
            }

            Vector256<short> low = Avx2.PackSignedSaturate(Avx2.ShiftRightArithmetic(a + bias, VerticalShift), Avx2.ShiftRightArithmetic(b + bias, VerticalShift));
            Vector256<short> high = Avx2.PackSignedSaturate(Avx2.ShiftRightArithmetic(c + bias, VerticalShift), Avx2.ShiftRightArithmetic(d + bias, VerticalShift));
            Vector256<byte> bytes = Avx2.Permute4x64(Avx2.PackUnsignedSaturate(low, high).AsUInt64(), 0b11_01_10_00).AsByte();
            Avx2.Min(bytes, Avx2.Shuffle(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
        }

        if (i <= length - 16)
        {
            Vector256<int> a = Vector256<int>.Zero;
            Vector256<int> b = Vector256<int>.Zero;
            ref int step = ref steps;
            for (int p = 0; p < pairs; p++, step = ref Unsafe.Add(ref step, PairStride))
            {
                Vector256<short> pair = Vector256.Create(Unsafe.Add(ref step, 2)).AsInt16();
                Vector256<short> first = Vector256.LoadUnsafe(ref Unsafe.Add(ref start, step + i)).AsInt16();
                Vector256<short> second = Vector256.LoadUnsafe(ref Unsafe.Add(ref start, Unsafe.Add(ref step, 1) + i)).AsInt16();
                a += Avx2.MultiplyAddAdjacent(Avx2.UnpackLow(first, second), pair);
                b += Avx2.MultiplyAddAdjacent(Avx2.UnpackHigh(first, second), pair);
            }

            Vector256<short> words = Avx2.PackSignedSaturate(Avx2.ShiftRightArithmetic(a + bias, VerticalShift), Avx2.ShiftRightArithmetic(b + bias, VerticalShift));
            Vector128<byte> bytes = Avx2.Permute4x64(Avx2.PackUnsignedSaturate(words, words).AsUInt64(), 0b11_01_10_00).AsByte().GetLower();
            Sse2.Min(bytes, Ssse3.Shuffle(bytes, AlphaIndices128)).StoreUnsafe(ref dst, (nuint)i);
            i += 16;
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int VerticalPairsSse2(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> plan, int pairs, Span<byte> destination, int length)
    {
        ref ushort start = ref MemoryMarshal.GetReference(buffer);
        ref int steps = ref MemoryMarshal.GetReference(plan);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        var bias = Vector128.Create(1 << (VerticalShift - 1));
        Vector128<byte> alphaIndices = AlphaIndices128;
        int i = 0;
        for (; i <= length - 16; i += 16)
        {
            Vector128<int> a = Vector128<int>.Zero;
            Vector128<int> b = Vector128<int>.Zero;
            Vector128<int> c = Vector128<int>.Zero;
            Vector128<int> d = Vector128<int>.Zero;
            ref int step = ref steps;
            for (int p = 0; p < pairs; p++, step = ref Unsafe.Add(ref step, PairStride))
            {
                ref ushort first = ref Unsafe.Add(ref start, step + i);
                ref ushort second = ref Unsafe.Add(ref start, Unsafe.Add(ref step, 1) + i);
                Vector128<short> pair = Vector128.Create(Unsafe.Add(ref step, 2)).AsInt16();
                Vector128<short> first0 = Vector128.LoadUnsafe(ref first).AsInt16();
                Vector128<short> second0 = Vector128.LoadUnsafe(ref second).AsInt16();
                Vector128<short> first1 = Vector128.LoadUnsafe(ref first, 8).AsInt16();
                Vector128<short> second1 = Vector128.LoadUnsafe(ref second, 8).AsInt16();
                a += Sse2.MultiplyAddAdjacent(Sse2.UnpackLow(first0, second0), pair);
                b += Sse2.MultiplyAddAdjacent(Sse2.UnpackHigh(first0, second0), pair);
                c += Sse2.MultiplyAddAdjacent(Sse2.UnpackLow(first1, second1), pair);
                d += Sse2.MultiplyAddAdjacent(Sse2.UnpackHigh(first1, second1), pair);
            }

            Vector128<short> low = Sse2.PackSignedSaturate(Sse2.ShiftRightArithmetic(a + bias, VerticalShift), Sse2.ShiftRightArithmetic(b + bias, VerticalShift));
            Vector128<short> high = Sse2.PackSignedSaturate(Sse2.ShiftRightArithmetic(c + bias, VerticalShift), Sse2.ShiftRightArithmetic(d + bias, VerticalShift));
            Vector128<byte> bytes = Sse2.PackUnsignedSaturate(low, high);
            Sse2.Min(bytes, Vector128.Shuffle(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
        }

        return i;
    }

    /// <summary>Tells whether every weight fits a signed 16-bit integer, which the multiply-add kernels need.</summary>
    internal static bool FitInt16(ReadOnlySpan<int> weights)
    {
        foreach (int weight in weights)
        {
            if (weight is < short.MinValue or > short.MaxValue)
            {
                return false;
            }
        }

        return true;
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
