// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics.Tensors;
using PowerSharp.Imaging.Processing.Simd;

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
/// <para>
/// The bulk float steps, the scaling of the distances and the normalization and rounding of the weights, run with
/// <see cref="TensorPrimitives"/> at every vector level (FR-IMG-582) and with a loop at <see cref="SimdLevel.Scalar"/>. They are
/// element-wise IEEE 754 divisions, multiplications and roundings, each exact to the last bit whatever the vector width, so both give
/// the same weights; the kernel values and their sum stay a scalar loop in source order, because a vector sum would add in another order.
/// </para>
/// </remarks>
internal sealed class ContributionTable
{
    /// <summary>The bits of the fractional part of a weight.</summary>
    internal const int WeightBits = 14;

    /// <summary>The fixed-point value of the weight 1, which every row of weights sums to.</summary>
    internal const int WeightOne = 1 << WeightBits;

    /// <summary>The taps of one group of <see cref="GetGroupWeights"/>.</summary>
    internal const int GroupTaps = 4;

    /// <summary>The 16-bit weights of one group of <see cref="GetGroupWeights"/>: each tap pair repeated four times.</summary>
    internal const int GroupWeightCount = 16;

    private readonly int[] _starts;
    private readonly int[] _offsets;
    private readonly int[] _weights;
    private GroupedWeights? _grouped;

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

        int window = 0;
        for (int i = 0; i < starts.Length; i++)
        {
            int count = offsets[i + 1] - offsets[i];
            maxCount = Math.Max(maxCount, count);
            first = Math.Min(first, starts[i]);
            end = Math.Max(end, starts[i] + count);
            identity &= count == 1 && starts[i] == i;

            // The end is the furthest end so far, which the rows are produced up to.
            window = Math.Max(window, end - starts[i]);
        }

        MaxCount = maxCount;
        WeightsFitInt16 = fits;
        Window = window;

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

    /// <summary>
    /// Gets the number of consecutive source samples that a pass over the output samples in order must keep: the largest distance from
    /// the first contributor of an output sample to the furthest end of a range of it or of an earlier sample. A ring of this many rows
    /// holds every row that an output row needs, when the rows are produced in order up to the furthest end seen.
    /// </summary>
    internal int Window { get; }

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
        return Create(filter, sourceLength, destinationLength, SimdLevels.Best);
    }

    /// <summary>Builds the table of a filter for one axis, with the float steps of one level: a loop at <see cref="SimdLevel.Scalar"/>, <see cref="TensorPrimitives"/> otherwise.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="sourceLength">The number of source samples; at least 1.</param>
    /// <param name="destinationLength">The number of output samples; at least 1.</param>
    /// <param name="level">The level; the weights are the same at every level (TR-IMG-018).</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A length is below 1, the filter is not a defined value, or the table would have more weights than an array holds.</exception>
    internal static ContributionTable Create(ResampleFilter filter, int sourceLength, int destinationLength, SimdLevel level)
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
            Span<double> values = raw.AsSpan(0, count);
            for (int k = 0; k < count; k++)
            {
                values[k] = (long)((step * (low + k)) - centre);
            }

            // The scaled distances x = numerator ÷ divisor, then the kernel values and their sum in source order.
            Divide(values, divisor, level);
            double sum = 0.0;
            for (int k = 0; k < count; k++)
            {
                double weight = ResampleKernels.Evaluate(filter, values[k]);
                values[k] = weight;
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
            Quantize(values, sum, quantized, level);
            int quantizedSum = 0;
            int largest = 0;
            for (int k = 0; k < count; k++)
            {
                int value = quantized[k];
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

    /// <summary>
    /// Gets a value that tells whether the table has the grouped 16-bit layout of <see cref="GetGroupWeights"/>: every weight fits in
    /// 16 bits and <see cref="GroupCount"/> groups of four taps fit in the source.
    /// </summary>
    internal bool HasGroups => Grouped is not null;

    /// <summary>
    /// Gets the number of groups of four taps of every output sample in <see cref="GetGroupWeights"/>: <see cref="MaxCount"/> rounded up
    /// to groups; 0 without the grouped layout.
    /// </summary>
    internal int GroupCount => Grouped?.Count ?? 0;

    /// <summary>
    /// Gets the output samples <c>[Start, End)</c> whose groups have two source samples to spare on both sides: from the sample after the
    /// last one whose groups begin within the first two source samples, up to the first later one whose groups end within the last two.
    /// A kernel may read the eight bytes before and after the groups of these samples (see <see cref="Simd.ResampleSimd.HorizontalAvx2"/>).
    /// <c>(0, 0)</c> without the grouped layout.
    /// </summary>
    internal (int Start, int End) GroupInterior => Grouped is { } grouped ? (grouped.InteriorStart, grouped.InteriorEnd) : (0, 0);

    /// <summary>
    /// Gets the weights of all output samples as groups of four taps for the multiply-add kernels of <see cref="Simd.ResampleSimd"/>:
    /// <see cref="GroupCount"/> groups per output sample, one after the other, each sixteen 16-bit values, the first two taps of the
    /// group four times as pairs (<c>w0, w1, w0, w1, …</c>), then the last two (<c>w2, w3, …</c>). The first tap of the groups of output
    /// sample i is the source sample <see cref="GroupStarts"/>[i]. Every output sample has the same number of groups, so that the kernels
    /// can run several samples in step: a range shorter than the groups is padded with zero weights after its end, and moved back with
    /// zero weights before its start where the end would pass the last source sample, so that every tap of every group is a source
    /// sample. Only when <see cref="HasGroups"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The table has no grouped layout.</exception>
    internal ReadOnlySpan<short> GetGroupWeights()
    {
        return (Grouped ?? throw new InvalidOperationException("The table has no grouped 16-bit weights.")).Weights;
    }

    /// <summary>Gets the first source sample of the groups of every output sample (see <see cref="GetGroupWeights"/>).</summary>
    internal ReadOnlySpan<int> GroupStarts => Grouped is { } grouped ? grouped.Starts : default;

    /// <summary>Gets the first contributor of every output sample, what <see cref="GetStart"/> returns, for kernels that walk the table without a call per sample.</summary>
    internal ReadOnlySpan<int> Starts => _starts;

    /// <summary>Gets the index of the first weight of every output sample in the weights, and one past the last weight at the end: <see cref="Length"/> + 1 entries.</summary>
    internal ReadOnlySpan<int> Offsets => _offsets;

    /// <summary>Gets the weights of all output samples, those of output sample i at <see cref="Offsets"/>[i] to <see cref="Offsets"/>[i + 1] - 1.</summary>
    internal ReadOnlySpan<int> Weights => _weights;

    /// <summary>The grouped layout, built on first use; <see langword="null"/> when the table cannot have one.</summary>
    private GroupedWeights? Grouped
    {
        get
        {
            GroupedWeights? grouped = _grouped;
            if (grouped is null && WeightsFitInt16)
            {
                grouped = GroupedWeights.TryCreate(this);
                _grouped = grouped;
            }

            return grouped;
        }
    }

    /// <summary>
    /// Divides values by a divisor in place: <see cref="TensorPrimitives.Divide{T}(ReadOnlySpan{T}, T, Span{T})"/>, or a loop at
    /// <see cref="SimdLevel.Scalar"/>. IEEE division is correctly rounded, so both give the same bits.
    /// </summary>
    internal static void Divide(Span<double> values, double divisor, SimdLevel level)
    {
        if (level == SimdLevel.Scalar)
        {
            for (int k = 0; k < values.Length; k++)
            {
                values[k] /= divisor;
            }

            return;
        }

        TensorPrimitives.Divide(values, divisor, values);
    }

    /// <summary>
    /// Normalizes and quantizes kernel values: <c>round(v ÷ sum × 16,384)</c> with halves away from zero, as 32-bit integers (saturated,
    /// like the conversion of C#). <see cref="TensorPrimitives"/> runs the division, the multiplication, the rounding and the conversion
    /// on whole vectors; the loop at <see cref="SimdLevel.Scalar"/> does the same operations one value at a time. The values are
    /// overwritten.
    /// </summary>
    internal static void Quantize(Span<double> values, double sum, Span<int> quantized, SimdLevel level)
    {
        if (level == SimdLevel.Scalar)
        {
            for (int k = 0; k < values.Length; k++)
            {
                quantized[k] = (int)Math.Round(values[k] / sum * WeightOne, MidpointRounding.AwayFromZero);
            }

            return;
        }

        TensorPrimitives.Divide(values, sum, values);
        TensorPrimitives.Multiply(values, WeightOne, values);
        TensorPrimitives.Round(values, MidpointRounding.AwayFromZero, values);
        TensorPrimitives.ConvertToInteger<double, int>(values, quantized);
    }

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

    /// <summary>The layout of <see cref="GetGroupWeights"/>.</summary>
    private sealed class GroupedWeights
    {
        private GroupedWeights(int count, int[] starts, short[] weights, int interiorStart, int interiorEnd)
        {
            Count = count;
            Starts = starts;
            Weights = weights;
            InteriorStart = interiorStart;
            InteriorEnd = interiorEnd;
        }

        internal int Count { get; }

        internal int InteriorStart { get; }

        internal int InteriorEnd { get; }

        internal int[] Starts { get; }

        internal short[] Weights { get; }

        /// <summary>Builds the layout, or gives <see langword="null"/> when the groups do not fit in the source or the weights do not fit an array.</summary>
        internal static GroupedWeights? TryCreate(ContributionTable table)
        {
            int count = (table.MaxCount + GroupTaps - 1) / GroupTaps;
            int padded = count * GroupTaps;
            int length = table.Length;
            if (padded > table.SourceLength || (long)length * count * GroupWeightCount > Array.MaxLength)
            {
                return null;
            }

            int[] starts = new int[length];
            short[] weights = new short[length * count * GroupWeightCount];
            for (int i = 0; i < length; i++)
            {
                // Padded after the range, or moved back so that the padded range ends at the last source sample; it still covers
                // the range, because the range ends there or before and is no longer than the padded one.
                int start = table._starts[i];
                starts[i] = Math.Min(start, table.SourceLength - padded);
                ReadOnlySpan<int> taps = table.GetWeights(i);
                int lead = start - starts[i];
                Span<short> target = weights.AsSpan(i * count * GroupWeightCount, count * GroupWeightCount);
                for (int k = 0; k < taps.Length; k++)
                {
                    // Tap t of a group: pair t / 2 of its half, element t % 2 of each of the four pairs.
                    int tap = lead + k;
                    int within = tap % GroupTaps;
                    int at = (tap / GroupTaps * GroupWeightCount) + (within / 2 * 8) + (within % 2);
                    for (int copy = 0; copy < 4; copy++)
                    {
                        target[at + (2 * copy)] = (short)taps[k];
                    }
                }
            }

            // The interior: after the last sample whose groups begin within two source samples of the first, up to the first later one
            // whose groups end within two of the last. Both are scans, because trimmed ranges need not begin in order.
            int interiorStart = 0;
            for (int i = 0; i < length; i++)
            {
                if (starts[i] < 2)
                {
                    interiorStart = i + 1;
                }
            }

            int interiorEnd = interiorStart;
            while (interiorEnd < length && starts[interiorEnd] + padded + 2 <= table.SourceLength)
            {
                interiorEnd++;
            }

            return new GroupedWeights(count, starts, weights, interiorStart, interiorEnd);
        }
    }
}
