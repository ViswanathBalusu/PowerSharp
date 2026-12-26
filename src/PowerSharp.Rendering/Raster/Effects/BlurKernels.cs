// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The loops of the Gaussian blur over 16-bit samples (spec 25 FR-RAS-231, FR-RAS-046, T25.14.05). The scalar form of each is its
/// definition; the <see cref="Vector128"/> form does the same integer arithmetic in 32-bit lanes, eight samples per step, and gives the same
/// samples. The samples after the last whole step go through the scalar form.
/// </summary>
internal static class BlurKernels
{
    private const int Step = 8;

    /// <summary>Applies the weights of a kernel: output[i] = (<paramref name="start"/> + Σ weights[t] × samples[i + t × stride]) >> 16.</summary>
    /// <param name="kernels">The kernels to use.</param>
    /// <param name="output">Receives the samples.</param>
    /// <param name="samples">The samples under the first weight and, a stride apart, those under the others.</param>
    /// <param name="stride">The distance in samples between the inputs of two weights: a pixel for a row and a row for a column.</param>
    /// <param name="weights">The weights, none of them negative.</param>
    /// <param name="start">What the sums start with: a half, and the part of the weights whose samples are not there. A sum stays below 2^32.</param>
    internal static void Convolve(SimdKernelSet kernels, Span<ushort> output, ReadOnlySpan<ushort> samples, int stride, ReadOnlySpan<int> weights, uint start)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stride);
        if (weights.Length > 0 && ((long)stride * (weights.Length - 1)) + output.Length > samples.Length)
        {
            throw new ArgumentException("There are fewer samples than the weights need.", nameof(samples));
        }

        ref ushort from = ref MemoryMarshal.GetReference(samples);
        ref ushort to = ref MemoryMarshal.GetReference(output);
        int i = 0;
        if (kernels != SimdKernelSet.Scalar)
        {
            var first = Vector128.Create(start);
            for (; i <= output.Length - Step; i += Step)
            {
                Vector128<uint> low = first;
                Vector128<uint> high = first;
                nuint at = (nuint)i;
                for (int t = 0; t < weights.Length; t++)
                {
                    var weight = Vector128.Create((uint)weights[t]);
                    (Vector128<uint> a, Vector128<uint> b) = Vector128.Widen(Vector128.LoadUnsafe(ref from, at));
                    low += a * weight;
                    high += b * weight;
                    at += (nuint)stride;
                }

                Vector128.Narrow(low >>> 16, high >>> 16).StoreUnsafe(ref to, (nuint)i);
            }
        }

        for (; i < output.Length; i++)
        {
            uint sum = start;
            int at = i;
            for (int t = 0; t < weights.Length; t++)
            {
                sum += (uint)weights[t] * samples[at];
                at += stride;
            }

            output[i] = (ushort)(sum >> 16);
        }
    }

    /// <summary>One sample of the next level from five of this one: (a + 4b + 6c + 4d + e + 8) >> 4.</summary>
    internal static void Halve(SimdKernelSet kernels, Span<ushort> output, ReadOnlySpan<ushort> a, ReadOnlySpan<ushort> b, ReadOnlySpan<ushort> c, ReadOnlySpan<ushort> d, ReadOnlySpan<ushort> e)
    {
        int length = output.Length;
        a = a[..length];
        b = b[..length];
        c = c[..length];
        d = d[..length];
        e = e[..length];
        int i = 0;
        if (kernels != SimdKernelSet.Scalar)
        {
            var half = Vector128.Create(8u);
            for (; i <= length - Step; i += Step)
            {
                (Vector128<uint> a0, Vector128<uint> a1) = Load(a, i);
                (Vector128<uint> b0, Vector128<uint> b1) = Load(b, i);
                (Vector128<uint> c0, Vector128<uint> c1) = Load(c, i);
                (Vector128<uint> d0, Vector128<uint> d1) = Load(d, i);
                (Vector128<uint> e0, Vector128<uint> e1) = Load(e, i);

                // 4b + 4d + 6c = 4(b + c + d) + 2c.
                Vector128<uint> low = a0 + e0 + ((b0 + c0 + d0) << 2) + (c0 << 1) + half;
                Vector128<uint> high = a1 + e1 + ((b1 + c1 + d1) << 2) + (c1 << 1) + half;
                Store(output, i, low >>> 4, high >>> 4);
            }
        }

        for (; i < length; i++)
        {
            output[i] = (ushort)((a[i] + e[i] + (4u * ((uint)b[i] + d[i])) + (6u * c[i]) + 8u) >> 4);
        }
    }

    /// <summary>The sample of the level below that lies on a sample of this one: (a + 6b + c + 4) >> 3.</summary>
    internal static void DoubleEven(SimdKernelSet kernels, Span<ushort> output, ReadOnlySpan<ushort> a, ReadOnlySpan<ushort> b, ReadOnlySpan<ushort> c)
    {
        int length = output.Length;
        a = a[..length];
        b = b[..length];
        c = c[..length];
        int i = 0;
        if (kernels != SimdKernelSet.Scalar)
        {
            var half = Vector128.Create(4u);
            for (; i <= length - Step; i += Step)
            {
                (Vector128<uint> a0, Vector128<uint> a1) = Load(a, i);
                (Vector128<uint> b0, Vector128<uint> b1) = Load(b, i);
                (Vector128<uint> c0, Vector128<uint> c1) = Load(c, i);
                Vector128<uint> low = a0 + c0 + (b0 << 2) + (b0 << 1) + half;
                Vector128<uint> high = a1 + c1 + (b1 << 2) + (b1 << 1) + half;
                Store(output, i, low >>> 3, high >>> 3);
            }
        }

        for (; i < length; i++)
        {
            output[i] = (ushort)((a[i] + (6u * b[i]) + c[i] + 4u) >> 3);
        }
    }

    /// <summary>The sample of the level below that lies between two samples of this one: (a + b + 1) >> 1.</summary>
    internal static void DoubleOdd(SimdKernelSet kernels, Span<ushort> output, ReadOnlySpan<ushort> a, ReadOnlySpan<ushort> b)
    {
        int length = output.Length;
        a = a[..length];
        b = b[..length];
        int i = 0;
        if (kernels != SimdKernelSet.Scalar)
        {
            for (; i <= length - Step; i += Step)
            {
                // The mean rounded up without a 17th bit: (a or b) − ((a xor b) >> 1).
                var x = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(a), (nuint)i);
                var y = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(b), (nuint)i);
                ((x | y) - ((x ^ y) >>> 1)).StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)i);
            }
        }

        for (; i < length; i++)
        {
            output[i] = (ushort)(((uint)a[i] + b[i] + 1u) >> 1);
        }
    }

    /// <summary>Widens 8-bit samples: v × 257 (<see cref="Surface16.Widen"/>).</summary>
    internal static void Widen(SimdKernelSet kernels, Span<ushort> output, ReadOnlySpan<byte> samples)
    {
        int length = output.Length;
        samples = samples[..length];
        int i = 0;
        if (kernels != SimdKernelSet.Scalar)
        {
            for (; i <= length - (2 * Step); i += 2 * Step)
            {
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(samples), (nuint)i));
                ref ushort to = ref MemoryMarshal.GetReference(output);
                (low | (low << 8)).StoreUnsafe(ref to, (nuint)i);
                (high | (high << 8)).StoreUnsafe(ref to, (nuint)(i + Step));
            }
        }

        for (; i < length; i++)
        {
            output[i] = Surface16.Widen(samples[i]);
        }
    }

    /// <summary>Narrows 16-bit samples to 8 bits (<see cref="Surface16.Narrow"/>).</summary>
    internal static void Narrow(SimdKernelSet kernels, Span<byte> output, ReadOnlySpan<ushort> samples)
    {
        int length = output.Length;
        samples = samples[..length];
        int i = 0;
        if (kernels != SimdKernelSet.Scalar)
        {
            for (; i <= length - (2 * Step); i += 2 * Step)
            {
                Vector128<ushort> low = Narrow(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(samples), (nuint)i));
                Vector128<ushort> high = Narrow(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(samples), (nuint)(i + Step)));
                Vector128.Narrow(low, high).StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)i);
            }
        }

        for (; i < length; i++)
        {
            output[i] = Surface16.Narrow(samples[i]);
        }
    }

    // (w × 255 + 32,767) ÷ 65,535. The quotient of x by 2^16 − 1 is (x + (x >> 16) + 1) >> 16 for every x that occurs here.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Narrow(Vector128<ushort> samples)
    {
        (Vector128<uint> low, Vector128<uint> high) = Vector128.Widen(samples);
        return Vector128.Narrow(Quotient(low), Quotient(high));

        static Vector128<uint> Quotient(Vector128<uint> w)
        {
            Vector128<uint> x = (w << 8) - w + Vector128.Create(32_767u);
            return (x + (x >>> 16) + Vector128<uint>.One) >>> 16;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<uint> Low, Vector128<uint> High) Load(ReadOnlySpan<ushort> samples, int index)
    {
        Debug.Assert(index <= samples.Length - Step, "A whole vector is left.");
        return Vector128.Widen(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(samples), (nuint)index));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(Span<ushort> output, int index, Vector128<uint> low, Vector128<uint> high)
    {
        Debug.Assert(index <= output.Length - Step, "A whole vector is left.");
        Vector128.Narrow(low, high).StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)index);
    }
}
