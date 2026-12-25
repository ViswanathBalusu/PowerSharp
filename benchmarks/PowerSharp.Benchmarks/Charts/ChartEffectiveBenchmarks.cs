// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Effective formatting of the series of a 20-series chart, and the memory of 1,000,000 numeric points (NFR-CHM-008, NFR-CHM-009).</summary>
public static class ChartEffectiveBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds of the effective formatting, and the bytes that a deck with 1,000,000 points holds.</returns>
    public static (double Milliseconds, long PointBytes) Measure()
    {
        using Presentation presentation = ChartBenchmarkDecks.Create(1, 20, 10);
        Chart chart = ChartBenchmarkDecks.ChartOf(presentation);
        double time = ChartBenchmarkDecks.Median(5, () =>
        {
            _ = chart.GetEffective().Series.Count;
        });
        long before = GC.GetTotalMemory(forceFullCollection: true);
        using Presentation large = ChartBenchmarkDecks.Create(1, 100, 10_000);
        long bytes = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(large);
        return (time, bytes);
    }
}
