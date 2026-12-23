// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Measures how long the second question for the layout of an unchanged chart takes (T17.22.04, NFR-CHR-006: under 5 µs).</summary>
public static class ChartLayoutCacheBenchmarks
{
    /// <summary>The budget in microseconds.</summary>
    public const double BudgetMicroseconds = 5;

    /// <summary>Times the question.</summary>
    /// <param name="iterations">The number of questions.</param>
    /// <returns>The mean time in microseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="iterations"/> is below 1.</exception>
    /// <exception cref="InvalidOperationException">The layout was computed again.</exception>
    public static double Measure(int iterations = 100_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        using Presentation presentation = ChartBenchmarkDeck.Create(ChartBenchmarkCase.Typical);
        ChartFrame frame = ChartBenchmarkDeck.Find(presentation.Slides[0]);
        ChartLayout first = frame.GetActualLayout();
        ChartLayout last = first;
        for (int i = 0; i < Math.Min(iterations, 1000); i++)
        {
            last = frame.GetActualLayout();
        }

        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++)
        {
            last = frame.GetActualLayout();
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        return ReferenceEquals(first, last) ? elapsed.TotalMicroseconds / iterations : throw new InvalidOperationException("The layout was computed again.");
    }
}
