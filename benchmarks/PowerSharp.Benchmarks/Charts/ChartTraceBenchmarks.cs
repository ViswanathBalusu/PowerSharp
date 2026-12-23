// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>What the trace costs a layout, and how long a readability score takes (T17.32.06, NFR-CHR-013: under 5 % and under 0.2 ms).</summary>
/// <param name="PlainMilliseconds">The median time of a layout without the trace.</param>
/// <param name="TraceShare">The median of what the trace adds to the layout right before it, as a share of that.</param>
/// <param name="ScoreMilliseconds">The mean time of a score.</param>
public sealed record ChartTraceResult(double PlainMilliseconds, double TraceShare, double ScoreMilliseconds)
{
    /// <summary>The largest share that the trace may add.</summary>
    public const double TraceBudget = 0.05;

    /// <summary>The longest time of a score in milliseconds.</summary>
    public const double ScoreBudget = 0.2;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"NFR-CHR-013 trace: {TraceShare:P1} of {PlainMilliseconds:0.00} ms (budget {TraceBudget:P0}); score: {ScoreMilliseconds:0.000} ms (budget {ScoreBudget})");
    }
}

/// <summary>Measures the trace and the score of the typical chart.</summary>
public static class ChartTraceBenchmarks
{
    /// <summary>Lays the chart out with and without the trace by turns, so that a change of the load meets both.</summary>
    /// <param name="runs">The number of counted runs of each.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="runs"/> is below 1.</exception>
    public static ChartTraceResult Measure(int runs = 200)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        using Presentation presentation = ChartBenchmarkDeck.Create(ChartBenchmarkCase.Typical);
        ChartFrame frame = ChartBenchmarkDeck.Find(presentation.Slides[0]);
        double Time(bool isTraced)
        {
            ChartLayoutOptions options = ChartLayoutBenchmarks.FreshOptions() with { IncludeTrace = isTraced };
            long start = Stopwatch.GetTimestamp();
            _ = frame.GetActualLayout(options);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        List<double> plain = [];
        List<double> added = [];
        for (int i = -Math.Min(runs, 50); i < runs; i++)
        {
            // Each comes first in every second run.
            bool isFirst = i % 2 == 0;
            double one = Time(isFirst);
            double other = Time(!isFirst);
            (double traced, double without) = isFirst ? (one, other) : (other, one);
            if (i >= 0)
            {
                plain.Add(without);
                added.Add((traced / without) - 1);
            }
        }

        ChartLayout layout = frame.GetActualLayout();
        for (int i = 0; i < runs; i++)
        {
            _ = ChartReadability.Evaluate(layout);
        }

        long begin = Stopwatch.GetTimestamp();
        for (int i = 0; i < runs; i++)
        {
            _ = ChartReadability.Evaluate(layout);
        }

        return new ChartTraceResult(Median(plain), Median(added), Stopwatch.GetElapsedTime(begin).TotalMilliseconds / runs);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }
}
