// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Equations;

namespace PowerSharp.Benchmarks.Equations;

/// <summary>Reading LaTeX against NFR-MTH-001, and writing LaTeX and MathML against NFR-MTH-004 (T19.23.01, TR-MTH-011).</summary>
public static class MathConversionBenchmarks
{
    /// <summary>The length of the long formula in the budget of NFR-MTH-001.</summary>
    public const int LongLength = 64 * 1024;

    /// <summary>Runs the benchmarks.</summary>
    /// <param name="runs">The number of counted runs of each.</param>
    /// <param name="repeat">How often one run converts the typical formula.</param>
    /// <param name="longLength">The length of the long formula; <see cref="LongLength"/> in the budget.</param>
    /// <returns>Reading the typical and the long formula, writing LaTeX, writing MathML.</returns>
    public static IReadOnlyList<BudgetResult> Measure(int runs = 30, int repeat = 200, int longLength = LongLength)
    {
        string text = MathBenchmarkFormulas.OfLength(longLength);
        MathContent typical = MathConverter.ParseLatex(MathBenchmarkFormulas.Typical, display: true);
        return
        [
            MathBenchmarkFormulas.Time("NFR-MTH-001 read LaTeX of 200 characters", runs, repeat, 0.05, static () => GC.KeepAlive(MathConverter.ParseLatex(MathBenchmarkFormulas.Typical, display: true))),
            MathBenchmarkFormulas.Time("NFR-MTH-001 read LaTeX of 64 KB", runs, 1, 20, () => GC.KeepAlive(MathConverter.ParseLatex(text, display: true))),
            MathBenchmarkFormulas.Time("NFR-MTH-004 write LaTeX", runs, repeat, 0.05, () => GC.KeepAlive(MathConverter.ToLatex(typical))),
            MathBenchmarkFormulas.Time("NFR-MTH-004 write MathML", runs, repeat, 0.05, () => GC.KeepAlive(MathConverter.ToMathML(typical))),
        ];
    }
}
