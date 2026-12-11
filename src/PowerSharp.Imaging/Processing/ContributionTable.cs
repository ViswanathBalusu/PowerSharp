// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// The contributors of every output sample of one axis of a resampling and their 14-bit fixed-point weights (spec 14 section 6.11.2,
/// FR-IMG-581).
/// </summary>
/// <remarks>
/// <para>
/// For output index i of <c>n_out</c> and source length <c>n_in</c>, with <c>s = n_out ÷ n_in</c>: the centre is
/// <c>c = (i + 0.5) ÷ s - 0.5</c>, the support <c>R = r × max(1, 1 ÷ s)</c>, the contributors are the source indices j from
/// <c>⌈c - R⌉</c> to <c>⌊c + R⌋</c>, clipped to <c>[0, n_in - 1]</c> (edge clamping), and the weight of j is
/// <c>k((j - c) × min(1, s))</c>, normalized to sum 1. The arithmetic is exact where it decides anything: with
/// <c>A = (2i + 1) n_in - n_out</c>, the scaled distance is <c>x = (2 n_out j - A) ÷ (2 max(n_in, n_out))</c>, a quotient of two
/// integers rounded once, and j contributes when <c>|2 n_out j - A| ≤ 2r × max(n_in, n_out)</c>, decided on integers.
/// </para>
/// <para>
/// The normalized weights are quantized to 14-bit fixed point, <c>round(w × 16,384)</c> with halves away from zero, and the rounding
/// residue is added to the largest quantized weight (the first of equal ones), so that every row of weights sums to exactly 16,384 and a
/// constant image stays constant. Zero weights at either end of a range are dropped. When the kernel weights of a range sum to zero or
/// less, which happens only for <see cref="ResampleFilter.Box"/> when both ends of the range lie exactly on the edge of the box, the
/// output takes the nearest source sample, <c>⌊(i + 0.5) × n_in ÷ n_out⌋</c>, alone. <see cref="ResampleFilter.Nearest"/> always does.
/// </para>
/// </remarks>
internal sealed class ContributionTable
{
    /// <summary>The bits of the fractional part of a weight.</summary>
    internal const int WeightBits = 14;

    /// <summary>The fixed-point value of the weight 1, which every row of weights sums to.</summary>
    internal const int WeightOne = 1 << WeightBits;

    private readonly int[] _starts;
    private readonly int[] _offsets;
    private readonly int[] _weights;
    private short[]? _shortWeights;

    private ContributionTable(int sourceLength, int[] starts, int[] offsets, int[] weights)
    {
        SourceLength = sourceLength;
        _starts = starts;
        _offsets = offsets;
        _weights = weights;
        int maxCount = 0;
        int first = int.MaxValue;
        int end = 0;
        bool identity = starts.Length == sourceLength;
        bool fits = true;
        foreach (int weight in weights)
        {
            fits &= weight is >= short.MinValue and <= short.MaxValue;
        }
        for (int i = 0; i < starts.Length; i++)
        {
            int count = offsets[i + 1] - offsets[i];
            maxCount = Math.Max(maxCount, count);
            first = Math.Min(first, starts[i]);
            end = Math.Max(end, starts[i] + count);
            identity &= count == 1 && starts[i] == i;
        }

        MaxCount = maxCount;
        WeightsFitInt16 = fits;

        FirstSource = first;
        EndSource = end;
        IsIdentity = identity;
    }

    /// <summary>Gets the number of source samples, <c>n_in</c>.</summary>
    internal int SourceLength { get; }

    /// <summary>Gets the number of output samples, <c>n_out</c>.</summary>
    internal int Length => _starts.Length;

    /// <summary>Gets the largest number of contributors of one output sample.</summary>
    internal int MaxCount { get; }

    /// <summary>Gets the first source index that contributes to any output sample.</summary>
    internal int FirstSource { get; }

    /// <summary>Gets one past the last source index that contributes to any output sample.</summary>
    internal int EndSource { get; }

    /// <summary>Gets a value that tells whether every weight fits in a signed 16-bit integer, which the multiply-add kernels of <see cref="Simd.ResampleSimd"/> need.</summary>
    internal bool WeightsFitInt16 { get; }

    /// <summary>Gets a value that tells whether every output sample is the source sample of the same index with the weight 1.</summary>
    internal bool IsIdentity { get; }

    /// <summary>Builds the table of a filter for one axis.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="sourceLength">The number of source samples; at least 1.</param>
    /// <param name="destinationLength">The number of output samples; at least 1.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A length is below 1, the filter is not a defined value, or the table would have more weights than an array holds.</exception>
    internal static ContributionTable Create(ResampleFilter filter, int sourceLength, int destinationLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sourceLength, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(destinationLength, 1);
        int doubledRadius = ResampleKernels.GetDoubledRadius(filter);
        int[] starts = new int[destinationLength];
        int[] offsets = new int[destinationLength + 1];
        if (doubledRadius == 0)
        {
            int[] single = new int[destinationLength];
            for (int i = 0; i < destinationLength; i++)
            {
                starts[i] = NearestSource(i, sourceLength, destinationLength);
                offsets[i + 1] = i + 1;
                single[i] = WeightOne;
            }

            return new ContributionTable(sourceLength, starts, offsets, single);
        }

        // First pass: the clipped ranges, which bound the weights to store.
        Int128 step = 2 * (Int128)destinationLength;
        Int128 reach = (Int128)doubledRadius * Math.Max(sourceLength, destinationLength);
        long total = 0;
        int maxCount = 0;
        for (int i = 0; i < destinationLength; i++)
        {
            Int128 centre = Centre(i, sourceLength, destinationLength);
            int low = (int)Int128.Max(CeilingDivide(centre - reach, step), 0);
            int high = (int)Int128.Min(FloorDivide(centre + reach, step), sourceLength - 1);
            int count = high - low + 1;
            starts[i] = low;
            offsets[i + 1] = count;
            total += count;
            maxCount = Math.Max(maxCount, count);
        }

        if (total > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationLength), destinationLength, "The resampling has more weights than an array holds.");
        }

        // Second pass: the weights of each range, normalized, quantized and trimmed.
        int[] weights = new int[total];
        double[] raw = new double[maxCount];
        double divisor = 2.0 * Math.Max(sourceLength, destinationLength);
        int written = 0;
        for (int i = 0; i < destinationLength; i++)
        {
            int low = starts[i];
            int count = offsets[i + 1];
            Int128 centre = Centre(i, sourceLength, destinationLength);
            double sum = 0.0;
            for (int k = 0; k < count; k++)
            {
                long numerator = (long)((step * (low + k)) - centre);
                double weight = ResampleKernels.Evaluate(filter, numerator / divisor);
                raw[k] = weight;
                sum += weight;
            }

            offsets[i] = written;
            if (!(sum > 0.0))
            {
                starts[i] = NearestSource(i, sourceLength, destinationLength);
                weights[written++] = WeightOne;
                continue;
            }

            Span<int> quantized = weights.AsSpan(written, count);
            int quantizedSum = 0;
            int largest = 0;
            for (int k = 0; k < count; k++)
            {
                int value = (int)Math.Round(raw[k] / sum * WeightOne, MidpointRounding.AwayFromZero);
                quantized[k] = value;
                quantizedSum += value;
                if (value > quantized[largest])
                {
                    largest = k;
                }
            }

            quantized[largest] += WeightOne - quantizedSum;
            int first = 0;
            while (quantized[first] == 0)
            {
                first++;
            }

            int last = count - 1;
            while (quantized[last] == 0)
            {
                last--;
            }

            if (first > 0)
            {
                quantized.Slice(first, last - first + 1).CopyTo(quantized);
            }

            starts[i] = low + first;
            written += last - first + 1;
        }

        offsets[destinationLength] = written;
        return new ContributionTable(sourceLength, starts, offsets, weights);
    }

    /// <summary>Gets the first contributor of an output sample.</summary>
    internal int GetStart(int index)
    {
        return _starts[index];
    }

    /// <summary>Gets the weights of the contributors of an output sample, the first for <see cref="GetStart"/>.</summary>
    internal ReadOnlySpan<int> GetWeights(int index)
    {
        int offset = _offsets[index];
        return _weights.AsSpan(offset, _offsets[index + 1] - offset);
    }

    /// <summary>Gets the weights of all output samples as 16-bit integers, at the offsets of <see cref="Offsets"/>; only when <see cref="WeightsFitInt16"/>.</summary>
    /// <exception cref="InvalidOperationException">A weight does not fit in 16 bits.</exception>
    internal ReadOnlySpan<short> GetShortWeights()
    {
        short[]? shorts = _shortWeights;
        if (shorts is null)
        {
            if (!WeightsFitInt16)
            {
                throw new InvalidOperationException("A weight does not fit in 16 bits.");
            }

            shorts = new short[_weights.Length];
            for (int i = 0; i < shorts.Length; i++)
            {
                shorts[i] = (short)_weights[i];
            }

            _shortWeights = shorts;
        }

        return shorts;
    }

    /// <summary>Gets the first contributor of every output sample, what <see cref="GetStart"/> returns, for kernels that walk the table without a call per sample.</summary>
    internal ReadOnlySpan<int> Starts => _starts;

    /// <summary>Gets the index of the first weight of every output sample in the weights, and one past the last weight at the end: <see cref="Length"/> + 1 entries, which are also the offsets in <see cref="GetShortWeights"/>.</summary>
    internal ReadOnlySpan<int> Offsets => _offsets;

    /// <summary>The source index under the centre of an output sample: ⌊(2i + 1) n_in ÷ (2 n_out)⌋, which is below n_in.</summary>
    internal static int NearestSource(int index, int sourceLength, int destinationLength)
    {
        return (int)((((2 * (long)index) + 1) * sourceLength) / (2 * (long)destinationLength));
    }

    /// <summary>A = (2i + 1) n_in - n_out, which is the centre c times 2 n_out.</summary>
    private static Int128 Centre(int index, int sourceLength, int destinationLength)
    {
        return ((((Int128)index * 2) + 1) * sourceLength) - destinationLength;
    }

    private static Int128 FloorDivide(Int128 value, Int128 divisor)
    {
        Int128 quotient = value / divisor;
        return (value % divisor != 0 && value < 0) ? quotient - 1 : quotient;
    }

    private static Int128 CeilingDivide(Int128 value, Int128 divisor)
    {
        Int128 quotient = value / divisor;
        return (value % divisor != 0 && value > 0) ? quotient + 1 : quotient;
    }
}
