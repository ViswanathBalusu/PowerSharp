// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// The <see cref="Vector128"/> kernels of the span compositor (spec 25 section 6.4, FR-RAS-046, RR-RAS-012, T25.11.02). They use only the
/// cross-platform <c>Vector128</c> operations, so browser-wasm maps them to PackedSimd, and no <c>X86</c> or <c>Arm</c> intrinsic.
/// </summary>
/// <remarks>
/// <para>
/// Four pixels (16 bytes) are processed per step: the bytes are widened to two vectors of eight 16-bit lanes, the products are formed
/// in 16-bit lanes (at most 255 × 255), div255 is (y + (y &gt;&gt; 8)) &gt;&gt; 8 with y = x + 128 (at most 65,407, so no lane overflows),
/// the sum is saturated at 255 and the lanes are narrowed back to bytes. This is the integer arithmetic of the scalar kernels lane for
/// lane, so the bytes are the same. The pixels after the last whole vector go through the scalar kernels.
/// </para>
/// </remarks>
internal static partial class SpanKernels
{
    private const int VectorBytes = 16;

    /// <summary>Sets every pixel of <paramref name="destination"/> to one colour, four pixels per store.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="packed">The colour as <see cref="Pack"/> makes it.</param>
    internal static void FillVector128(Span<byte> destination, uint packed)
    {
        int length = destination.Length & ~3;
        ref byte start = ref MemoryMarshal.GetReference(destination);
        Vector128<byte> pattern = Vector128.Create(packed).AsByte();
        int i = 0;
        for (; i <= length - VectorBytes; i += VectorBytes)
        {
            pattern.StoreUnsafe(ref start, (nuint)i);
        }

        for (; i < length; i += 4)
        {
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref start, i), packed);
        }
    }

    /// <summary>Composites one constant premultiplied colour source-over onto <paramref name="destination"/>.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="red">The premultiplied red of the source, coverage already applied.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
    internal static void SourceOverSolidVector128(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        int length = destination.Length & ~3;
        ref byte start = ref MemoryMarshal.GetReference(destination);
        var inverse = Vector128.Create((ushort)(255 - alpha));
        var color = Vector128.Create((ushort)red, green, blue, alpha, red, green, blue, alpha);
        int i = 0;
        for (; i <= length - VectorBytes; i += VectorBytes)
        {
            (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref start, (nuint)i));
            low = Saturate(Divide255(low * inverse) + color);
            high = Saturate(Divide255(high * inverse) + color);
            Vector128.Narrow(low, high).StoreUnsafe(ref start, (nuint)i);
        }

        if (i < length)
        {
            SourceOverSolidScalar(destination[i..length], red, green, blue, alpha);
        }
    }

    /// <summary>
    /// Composites a row of premultiplied colours source-over onto <paramref name="destination"/>, each source pixel first multiplied by
    /// a constant coverage.
    /// </summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="source">The source pixels; at least as many as <paramref name="destination"/> holds (the shorter length counts).</param>
    /// <param name="coverage">The 8-bit coverage of the run; 255 leaves the source as it is.</param>
    internal static void SourceOverRowVector128(Span<byte> destination, ReadOnlySpan<byte> source, byte coverage)
    {
        int length = Math.Min(destination.Length, source.Length) & ~3;
        ref byte destinationStart = ref MemoryMarshal.GetReference(destination);
        ref byte sourceStart = ref MemoryMarshal.GetReference(source);
        var coverageLanes = Vector128.Create((ushort)coverage);
        var alphaLanes = Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7);
        var full = Vector128.Create((ushort)255);
        bool applyCoverage = coverage != 255;
        int i = 0;
        for (; i <= length - VectorBytes; i += VectorBytes)
        {
            (Vector128<ushort> sourceLow, Vector128<ushort> sourceHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref sourceStart, (nuint)i));
            (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref destinationStart, (nuint)i));
            if (applyCoverage)
            {
                sourceLow = Divide255(sourceLow * coverageLanes);
                sourceHigh = Divide255(sourceHigh * coverageLanes);
            }

            // The alpha of each pixel in all four of its lanes, then 255 − alpha.
            Vector128<ushort> inverseLow = full - Vector128.Shuffle(sourceLow, alphaLanes);
            Vector128<ushort> inverseHigh = full - Vector128.Shuffle(sourceHigh, alphaLanes);
            low = Saturate(Divide255(low * inverseLow) + sourceLow);
            high = Saturate(Divide255(high * inverseHigh) + sourceHigh);
            Vector128.Narrow(low, high).StoreUnsafe(ref destinationStart, (nuint)i);
        }

        if (i < length)
        {
            SourceOverRowScalar(destination[i..length], source[i..length], coverage);
        }
    }

    // div255 in 16-bit lanes: (y + (y >> 8)) >> 8 with y = x + 128, for x up to 65,025.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Divide255(Vector128<ushort> product)
    {
        Vector128<ushort> y = product + Vector128.Create((ushort)128);
        return Vector128.ShiftRightLogical(y + Vector128.ShiftRightLogical(y, 8), 8);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Saturate(Vector128<ushort> value)
    {
        return Vector128.Min(value, Vector128.Create((ushort)255));
    }
}
