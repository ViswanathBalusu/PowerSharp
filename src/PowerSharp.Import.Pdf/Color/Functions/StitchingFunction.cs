// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>A stitching function, type 3 (ISO 32000-2 section 7.10.4): one function for each part of the domain.</summary>
/// <param name="domain">The domain.</param>
/// <param name="range">The range, or <see langword="null"/>.</param>
/// <param name="functions">The functions, which have one input and equally many outputs.</param>
/// <param name="bounds">The ends of the parts, except of the last one, in ascending order.</param>
/// <param name="encode">Two numbers for each function, which map its part to its domain.</param>
internal sealed class StitchingFunction(double[] domain, double[]? range, PdfFunction[] functions, double[] bounds, double[] encode)
    : PdfFunction(domain, range, functions[0].OutputCount)
{
    /// <inheritdoc />
    protected override bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        // The parts are closed on the left; the last one is closed on both sides.
        double value = inputs[0];
        int low = 0;
        int high = bounds.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (value < bounds[middle])
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        double start = low == 0 ? Domain[0] : bounds[low - 1];
        double end = low == bounds.Length ? Domain[1] : bounds[low];
        double mapped = Interpolate(value, start, end, encode[2 * low], encode[(2 * low) + 1]);
        functions[low].Evaluate([mapped], outputs);
        return true;
    }
}
