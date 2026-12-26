// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// The <see cref="Vector256"/> kernels of the span compositor (spec 25 section 6.4, NFR-RAS-009, RR-RAS-012, T25.17.01). They use only the
/// cross-platform <c>Vector256</c> operations, which run on every machine, and fast where the hardware has vectors of 256 bits.
/// </summary>
/// <remarks>
/// <para>
/// The steps and the integer arithmetic are those of the <see cref="Vector128"/> kernels, 8 pixels (32 bytes) at a time, so the bytes are the
/// same. What does not fill a whole vector goes through the kernels of 128 bits.
/// </para>
/// </remarks>
internal static partial class SpanKernels
{
    private const int Vector256Bytes = 32;

    /// <summary>Sets every pixel of <paramref name="destination"/> to one colour, eight pixels per store.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="packed">The colour as <see cref="Pack"/> makes it.</param>
    internal static void FillVector256(Span<byte> destination, uint packed)
    {
        int length = destination.Length & ~3;
        ref byte start = ref MemoryMarshal.GetReference(destination);
        Vector256<byte> pattern = Vector256.Create(packed).AsByte();
        int i = 0;
        for (; i <= length - Vector256Bytes; i += Vector256Bytes)
        {
            pattern.StoreUnsafe(ref start, (nuint)i);
        }

        FillVector128(destination[i..length], packed);
    }

    /// <summary>Composites one constant premultiplied colour source-over onto <paramref name="destination"/>.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="red">The premultiplied red of the source, coverage already applied.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
    internal static void SourceOverSolidVector256(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        int length = destination.Length & ~3;
        ref byte start = ref MemoryMarshal.GetReference(destination);
        var inverse = Vector256.Create((ushort)(255 - alpha));
        var color = Vector256.Create(Vector128.Create((ushort)red, green, blue, alpha, red, green, blue, alpha));
        int i = 0;
        for (; i <= length - Vector256Bytes; i += Vector256Bytes)
        {
            (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(Vector256.LoadUnsafe(ref start, (nuint)i));
            low = Saturate(Divide255(low * inverse) + color);
            high = Saturate(Divide255(high * inverse) + color);
            Vector256.Narrow(low, high).StoreUnsafe(ref start, (nuint)i);
        }

        if (i < length)
        {
            SourceOverSolidVector128(destination[i..length], red, green, blue, alpha);
        }
    }

    /// <summary>
    /// Composites a row of premultiplied colours source-over onto <paramref name="destination"/>, each source pixel first multiplied by
    /// a constant coverage.
    /// </summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="source">The source pixels; at least as many as <paramref name="destination"/> holds (the shorter length counts).</param>
    /// <param name="coverage">The 8-bit coverage of the run; 255 leaves the source as it is.</param>
    internal static void SourceOverRowVector256(Span<byte> destination, ReadOnlySpan<byte> source, byte coverage)
    {
        int length = Math.Min(destination.Length, source.Length) & ~3;
        ref byte destinationStart = ref MemoryMarshal.GetReference(destination);
        ref byte sourceStart = ref MemoryMarshal.GetReference(source);
        var coverageLanes = Vector256.Create((ushort)coverage);
        var alphaLanes = Vector256.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15);
        var full = Vector256.Create((ushort)255);
        bool applyCoverage = coverage != 255;
        int i = 0;
        for (; i <= length - Vector256Bytes; i += Vector256Bytes)
        {
            (Vector256<ushort> sourceLow, Vector256<ushort> sourceHigh) = Vector256.Widen(Vector256.LoadUnsafe(ref sourceStart, (nuint)i));
            (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(Vector256.LoadUnsafe(ref destinationStart, (nuint)i));
            if (applyCoverage)
            {
                sourceLow = Divide255(sourceLow * coverageLanes);
                sourceHigh = Divide255(sourceHigh * coverageLanes);
            }

            // The alpha of each pixel in all four of its lanes, then 255 − alpha.
            Vector256<ushort> inverseLow = full - Vector256.Shuffle(sourceLow, alphaLanes);
            Vector256<ushort> inverseHigh = full - Vector256.Shuffle(sourceHigh, alphaLanes);
            low = Saturate(Divide255(low * inverseLow) + sourceLow);
            high = Saturate(Divide255(high * inverseHigh) + sourceHigh);
            Vector256.Narrow(low, high).StoreUnsafe(ref destinationStart, (nuint)i);
        }

        if (i < length)
        {
            SourceOverRowVector128(destination[i..length], source[i..length], coverage);
        }
    }

    /// <summary>Multiplies values by a coverage: v = div255(v × coverage).</summary>
    /// <param name="values">The values, which receive the products.</param>
    /// <param name="coverage">The 8-bit coverage.</param>
    internal static void MultiplyVector256(Span<byte> values, byte coverage)
    {
        ref byte start = ref MemoryMarshal.GetReference(values);
        var factor = Vector256.Create((ushort)coverage);
        int i = 0;
        for (; i <= values.Length - Vector256Bytes; i += Vector256Bytes)
        {
            (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(Vector256.LoadUnsafe(ref start, (nuint)i));
            Vector256.Narrow(Divide255(low * factor), Divide255(high * factor)).StoreUnsafe(ref start, (nuint)i);
        }

        MultiplyVector128(values[i..], coverage);
    }

    /// <summary>Multiplies every channel of pixels by the value that a mask has for the pixel: d = div255(d × mask).</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="mask">The mask, one byte per pixel; at least as many as <paramref name="destination"/> has pixels (the shorter length counts).</param>
    internal static void MultiplyMaskVector256(Span<byte> destination, ReadOnlySpan<byte> mask)
    {
        int count = Math.Min(destination.Length / 4, mask.Length);
        ref byte start = ref MemoryMarshal.GetReference(destination);
        ref byte maskStart = ref MemoryMarshal.GetReference(mask);
        int i = 0;
        for (; i <= count - 8; i += 8)
        {
            var factors = Vector256.Create(RepeatMask(ref maskStart, i), RepeatMask(ref maskStart, i + 4));
            (Vector256<ushort> maskLow, Vector256<ushort> maskHigh) = Vector256.Widen(factors);
            (Vector256<ushort> low, Vector256<ushort> high) = Vector256.Widen(Vector256.LoadUnsafe(ref start, (nuint)(i * 4)));
            Vector256.Narrow(Divide255(low * maskLow), Divide255(high * maskHigh)).StoreUnsafe(ref start, (nuint)(i * 4));
        }

        MultiplyMaskVector128(destination[(i * 4)..(count * 4)], mask[i..count]);
    }

    // div255 in 16-bit lanes: (y + (y >> 8)) >> 8 with y = x + 128, for x up to 65,025.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> Divide255(Vector256<ushort> product)
    {
        Vector256<ushort> y = product + Vector256.Create((ushort)128);
        return Vector256.ShiftRightLogical(y + Vector256.ShiftRightLogical(y, 8), 8);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> Saturate(Vector256<ushort> value)
    {
        return Vector256.Min(value, Vector256.Create((ushort)255));
    }
}
