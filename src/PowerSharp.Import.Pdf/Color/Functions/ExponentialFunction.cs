// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>An exponential interpolation function, type 2 (ISO 32000-2 section 7.10.3): C0 + x^N (C1 - C0).</summary>
/// <param name="domain">The domain.</param>
/// <param name="range">The range, or <see langword="null"/>.</param>
/// <param name="start">C0.</param>
/// <param name="end">C1, with as many values.</param>
/// <param name="exponent">N.</param>
internal sealed class ExponentialFunction(double[] domain, double[]? range, double[] start, double[] end, double exponent) : PdfFunction(domain, range, start.Length)
{
    /// <inheritdoc />
    protected override bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        double factor = exponent == 1 ? inputs[0] : DeterministicMath.Pow(inputs[0], exponent);
        for (int i = 0; i < outputs.Length; i++)
        {
            outputs[i] = start[i] + (factor * (end[i] - start[i]));
        }

        return true;
    }
}
