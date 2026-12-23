// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>
/// A sampled function, type 0 (ISO 32000-2 section 7.10.2): multilinear interpolation in a table of 1 to 32 bits for each sample. Cubic interpolation
/// (<c>/Order 3</c>) is a hint that the standard lets a reader ignore.
/// </summary>
internal sealed class SampledFunction : PdfFunction
{
    private readonly int[] _size;
    private readonly int _bits;
    private readonly double[] _encode;
    private readonly double[] _decode;
    private readonly ReadOnlyMemory<byte> _samples;

    /// <summary>Initializes a function.</summary>
    /// <param name="domain">The domain.</param>
    /// <param name="range">The range.</param>
    /// <param name="size">The number of samples for each input, at least 1.</param>
    /// <param name="bits">The bits of a sample: 1, 2, 4, 8, 12, 16, 24 or 32.</param>
    /// <param name="encode">Two numbers for each input, which map the domain to the table.</param>
    /// <param name="decode">Two numbers for each output, which map the samples to the range.</param>
    /// <param name="samples">The samples; the first input varies fastest, and missing ones are 0.</param>
    public SampledFunction(double[] domain, double[] range, int[] size, int bits, double[] encode, double[] decode, ReadOnlyMemory<byte> samples)
        : base(domain, range, (range ?? throw new ArgumentNullException(nameof(range))).Length / 2)
    {
        _size = size;
        _bits = bits;
        _encode = encode;
        _decode = decode;
        _samples = samples;
    }

    /// <summary>Tells whether a number of bits is allowed.</summary>
    /// <param name="bits">The bits of a sample.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsValidDepth(long bits)
    {
        return bits is 1 or 2 or 4 or 8 or 12 or 16 or 24 or 32;
    }

    /// <inheritdoc />
    protected override bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        Span<int> lower = stackalloc int[MaxValues];
        Span<double> fraction = stackalloc double[MaxValues];
        uint interpolated = 0;
        for (int i = 0; i < inputs.Length; i++)
        {
            double position = Interpolate(inputs[i], Domain[2 * i], Domain[(2 * i) + 1], _encode[2 * i], _encode[(2 * i) + 1]);
            position = Clip(position, 0, _size[i] - 1);
            lower[i] = (int)Math.Floor(position);
            fraction[i] = position - lower[i];
            if (fraction[i] > 0)
            {
                interpolated |= 1u << i;
            }
        }

        // The corners of the cell; inputs that hit a sample exactly do not double their number.
        outputs.Clear();
        double max = _bits == 32 ? uint.MaxValue : (1u << _bits) - 1;
        uint corner = 0;
        do
        {
            double weight = 1;
            long index = 0;
            long step = 1;
            for (int i = 0; i < inputs.Length; i++)
            {
                bool upper = (corner & (1u << i)) != 0;
                weight *= upper ? fraction[i] : 1 - fraction[i];
                index += step * (lower[i] + (upper ? 1 : 0));
                step *= _size[i];
            }

            for (int j = 0; j < outputs.Length; j++)
            {
                outputs[j] += weight * ReadSample((index * outputs.Length) + j);
            }

            corner = (corner - interpolated) & interpolated;
        }
        while (corner != 0);

        for (int j = 0; j < outputs.Length; j++)
        {
            outputs[j] = Interpolate(outputs[j], 0, max, _decode[2 * j], _decode[(2 * j) + 1]);
        }

        return true;
    }

    /// <summary>Tells how many corners a cell can have.</summary>
    /// <param name="size">The number of samples for each input.</param>
    /// <returns>Two for each input with more than one sample, multiplied.</returns>
    public static long CountCorners(ReadOnlySpan<int> size)
    {
        int free = 0;
        foreach (int samples in size)
        {
            free += samples > 1 ? 1 : 0;
        }

        return 1L << free;
    }

    private uint ReadSample(long index)
    {
        long bit = index * _bits;
        ReadOnlySpan<byte> data = _samples.Span;
        long first = bit >> 3;
        if (_bits < 8)
        {
            return first < data.Length ? ((uint)data[(int)first] >> (8 - _bits - (int)(bit & 7))) & ((1u << _bits) - 1) : 0;
        }

        // 12 bits may start in the middle of a byte.
        ulong value = 0;
        int end = (int)(bit & 7) + _bits;
        int count = (end + 7) / 8;
        for (int i = 0; i < count; i++)
        {
            value = (value << 8) | (first + i < data.Length ? data[(int)(first + i)] : 0u);
        }

        return (uint)((value >> ((8 * count) - end)) & (uint.MaxValue >> (32 - _bits)));
    }
}
