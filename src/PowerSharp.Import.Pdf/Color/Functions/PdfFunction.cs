// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>A function of a PDF file (ISO 32000-2 section 7.10, spec 31 FR-IMP-147): the inputs are clipped to the domain and the outputs to the range.</summary>
internal abstract class PdfFunction
{
    /// <summary>The most inputs or outputs: those of a DeviceN color.</summary>
    public const int MaxValues = PdfColorSpace.MaxComponents;

    private readonly double[] _domain;
    private readonly double[]? _range;

    /// <summary>Initializes a function.</summary>
    /// <param name="domain">Two numbers for each input.</param>
    /// <param name="range">Two numbers for each output, or <see langword="null"/>.</param>
    /// <param name="outputs">The number of outputs.</param>
    protected PdfFunction(double[] domain, double[]? range, int outputs)
    {
        ArgumentNullException.ThrowIfNull(domain);
        _domain = domain;
        _range = range;
        InputCount = domain.Length / 2;
        OutputCount = outputs;
    }

    /// <summary>Gets the number of inputs.</summary>
    public int InputCount { get; }

    /// <summary>Gets the number of outputs.</summary>
    public int OutputCount { get; }

    /// <summary>Gets the domain: the lowest and the highest value of each input.</summary>
    public IReadOnlyList<double> Domain => _domain;

    /// <summary>Evaluates the function.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="outputs">Receives the outputs.</param>
    /// <exception cref="ArgumentException">A span does not have the length of the inputs or outputs.</exception>
    public void Evaluate(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        if (inputs.Length != InputCount || outputs.Length != OutputCount)
        {
            throw new ArgumentException("The number of inputs or outputs is not that of the function.", nameof(inputs));
        }

        Span<double> clipped = stackalloc double[MaxValues];
        clipped = clipped[..InputCount];
        for (int i = 0; i < clipped.Length; i++)
        {
            clipped[i] = Clip(inputs[i], _domain[2 * i], _domain[(2 * i) + 1]);
        }

        if (!TryCompute(clipped, outputs))
        {
            // Spec 31 section 8.2: a function that exceeds a limit returns the minimum of its range.
            for (int i = 0; i < outputs.Length; i++)
            {
                outputs[i] = _range is null ? 0 : _range[2 * i];
            }

            return;
        }

        for (int i = 0; i < outputs.Length; i++)
        {
            double value = double.IsFinite(outputs[i]) ? outputs[i] : 0;
            outputs[i] = _range is null ? value : Clip(value, _range[2 * i], _range[(2 * i) + 1]);
        }
    }

    /// <summary>Maps a number from one interval to another (section 7.10.2).</summary>
    /// <param name="value">The number.</param>
    /// <param name="low">The start of the interval.</param>
    /// <param name="high">The end of the interval.</param>
    /// <param name="newLow">The start of the other interval.</param>
    /// <param name="newHigh">The end of the other interval.</param>
    /// <returns>The mapped number; the start of the other interval when the first one is empty.</returns>
    protected static double Interpolate(double value, double low, double high, double newLow, double newHigh)
    {
        return high == low ? newLow : newLow + ((value - low) * (newHigh - newLow) / (high - low));
    }

    /// <summary>Moves a number into an interval.</summary>
    /// <param name="value">The number.</param>
    /// <param name="low">The lowest value.</param>
    /// <param name="high">The highest value.</param>
    /// <returns>The number, or the end that is nearer.</returns>
    protected static double Clip(double value, double low, double high)
    {
        return value >= low ? Math.Min(value, high) : low;
    }

    /// <summary>Computes the outputs.</summary>
    /// <param name="inputs">The inputs, which are in the domain.</param>
    /// <param name="outputs">Receives the outputs before they are clipped.</param>
    /// <returns><see langword="false"/> when the function cannot be evaluated.</returns>
    protected abstract bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs);
}
