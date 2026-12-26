// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// The <see cref="Vector512"/> kernels of the span compositor (spec 25 section 6.4, NFR-RAS-009, RR-RAS-012, T25.17.01). They use only the
/// cross-platform <c>Vector512</c> operations, which run on every machine, and fast where the hardware has vectors of 512 bits.
/// </summary>
/// <remarks>
/// <para>
/// The steps and the integer arithmetic are those of the <see cref="Vector128"/> kernels, 16 pixels (64 bytes) at a time, so the bytes are the
/// same. What does not fill a whole vector goes through the kernels of 256 bits.
/// </para>
/// </remarks>
internal static partial class SpanKernels
{
    private const int Vector512Bytes = 64;

    /// <summary>Sets every pixel of <paramref name="destination"/> to one colour, sixteen pixels per store.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="packed">The colour as <see cref="Pack"/> makes it.</param>
    internal static void FillVector512(Span<byte> destination, uint packed)
    {
        int length = destination.Length & ~3;
        ref byte start = ref MemoryMarshal.GetReference(destination);
        Vector512<byte> pattern = Vector512.Create(packed).AsByte();
        int i = 0;
        for (; i <= length - Vector512Bytes; i += Vector512Bytes)
        {
            pattern.StoreUnsafe(ref start, (nuint)i);
        }

        FillVector256(destination[i..length], packed);
    }

    /// <summary>Composites one constant premultiplied colour source-over onto <paramref name="destination"/>.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="red">The premultiplied red of the source, coverage already applied.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
    internal static void SourceOverSolidVector512(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        int length = destination.Length & ~3;
        ref byte start = ref MemoryMarshal.GetReference(destination);
        var inverse = Vector512.Create((ushort)(255 - alpha));
        var color = Vector512.Create(Vector128.Create((ushort)red, green, blue, alpha, red, green, blue, alpha));
        int i = 0;
        for (; i <= length - Vector512Bytes; i += Vector512Bytes)
        {
            (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(Vector512.LoadUnsafe(ref start, (nuint)i));
            low = Saturate(Divide255(low * inverse) + color);
            high = Saturate(Divide255(high * inverse) + color);
            Vector512.Narrow(low, high).StoreUnsafe(ref start, (nuint)i);
        }

        if (i < length)
        {
            SourceOverSolidVector256(destination[i..length], red, green, blue, alpha);
        }
    }

    /// <summary>
    /// Composites a row of premultiplied colours source-over onto <paramref name="destination"/>, each source pixel first multiplied by
    /// a constant coverage.
    /// </summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="source">The source pixels; at least as many as <paramref name="destination"/> holds (the shorter length counts).</param>
    /// <param name="coverage">The 8-bit coverage of the run; 255 leaves the source as it is.</param>
    internal static void SourceOverRowVector512(Span<byte> destination, ReadOnlySpan<byte> source, byte coverage)
    {
        int length = Math.Min(destination.Length, source.Length) & ~3;
        ref byte destinationStart = ref MemoryMarshal.GetReference(destination);
        ref byte sourceStart = ref MemoryMarshal.GetReference(source);
        var coverageLanes = Vector512.Create((ushort)coverage);
        var alphaLanes = Vector512.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15, 19, 19, 19, 19, 23, 23, 23, 23, 27, 27, 27, 27, 31, 31, 31, 31);
        var full = Vector512.Create((ushort)255);
        bool applyCoverage = coverage != 255;
        int i = 0;
        for (; i <= length - Vector512Bytes; i += Vector512Bytes)
        {
            (Vector512<ushort> sourceLow, Vector512<ushort> sourceHigh) = Vector512.Widen(Vector512.LoadUnsafe(ref sourceStart, (nuint)i));
            (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(Vector512.LoadUnsafe(ref destinationStart, (nuint)i));
            if (applyCoverage)
            {
                sourceLow = Divide255(sourceLow * coverageLanes);
                sourceHigh = Divide255(sourceHigh * coverageLanes);
            }

            // The alpha of each pixel in all four of its lanes, then 255 − alpha.
            Vector512<ushort> inverseLow = full - Vector512.Shuffle(sourceLow, alphaLanes);
            Vector512<ushort> inverseHigh = full - Vector512.Shuffle(sourceHigh, alphaLanes);
            low = Saturate(Divide255(low * inverseLow) + sourceLow);
            high = Saturate(Divide255(high * inverseHigh) + sourceHigh);
            Vector512.Narrow(low, high).StoreUnsafe(ref destinationStart, (nuint)i);
        }

        if (i < length)
        {
            SourceOverRowVector256(destination[i..length], source[i..length], coverage);
        }
    }

    /// <summary>Multiplies values by a coverage: v = div255(v × coverage).</summary>
    /// <param name="values">The values, which receive the products.</param>
    /// <param name="coverage">The 8-bit coverage.</param>
    internal static void MultiplyVector512(Span<byte> values, byte coverage)
    {
        ref byte start = ref MemoryMarshal.GetReference(values);
        var factor = Vector512.Create((ushort)coverage);
        int i = 0;
        for (; i <= values.Length - Vector512Bytes; i += Vector512Bytes)
        {
            (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(Vector512.LoadUnsafe(ref start, (nuint)i));
            Vector512.Narrow(Divide255(low * factor), Divide255(high * factor)).StoreUnsafe(ref start, (nuint)i);
        }

        MultiplyVector256(values[i..], coverage);
    }

    /// <summary>Multiplies every channel of pixels by the value that a mask has for the pixel: d = div255(d × mask).</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="mask">The mask, one byte per pixel; at least as many as <paramref name="destination"/> has pixels (the shorter length counts).</param>
    internal static void MultiplyMaskVector512(Span<byte> destination, ReadOnlySpan<byte> mask)
    {
        int count = Math.Min(destination.Length / 4, mask.Length);
        ref byte start = ref MemoryMarshal.GetReference(destination);
        ref byte maskStart = ref MemoryMarshal.GetReference(mask);
        int i = 0;
        for (; i <= count - 16; i += 16)
        {
            var factors = Vector512.Create(
                Vector256.Create(RepeatMask(ref maskStart, i), RepeatMask(ref maskStart, i + 4)),
                Vector256.Create(RepeatMask(ref maskStart, i + 8), RepeatMask(ref maskStart, i + 12)));
            (Vector512<ushort> maskLow, Vector512<ushort> maskHigh) = Vector512.Widen(factors);
            (Vector512<ushort> low, Vector512<ushort> high) = Vector512.Widen(Vector512.LoadUnsafe(ref start, (nuint)(i * 4)));
            Vector512.Narrow(Divide255(low * maskLow), Divide255(high * maskHigh)).StoreUnsafe(ref start, (nuint)(i * 4));
        }

        MultiplyMaskVector256(destination[(i * 4)..(count * 4)], mask[i..count]);
    }

    // div255 in 16-bit lanes: (y + (y >> 8)) >> 8 with y = x + 128, for x up to 65,025.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> Divide255(Vector512<ushort> product)
    {
        Vector512<ushort> y = product + Vector512.Create((ushort)128);
        return Vector512.ShiftRightLogical(y + Vector512.ShiftRightLogical(y, 8), 8);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> Saturate(Vector512<ushort> value)
    {
        return Vector512.Min(value, Vector512.Create((ushort)255));
    }
}
