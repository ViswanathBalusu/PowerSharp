// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Loading a deck whose chart has 10 series of 1,000 points, and reading the chart (NFR-CHM-001, NFR-CHM-002).</summary>
public static class ChartLoadBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds and allocated bytes of one load.</returns>
    public static (double Milliseconds, long Bytes) Measure()
    {
        using Presentation source = ChartBenchmarkDecks.Create(1, 10, 1000);
        byte[] package = ChartBenchmarkDecks.Save(source);
        double time = ChartBenchmarkDecks.Median(5, () => Load(package));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Load(package);
        return (time, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void Load(byte[] package)
    {
        using var presentation = Presentation.Load(new MemoryStream(package));
        _ = ChartBenchmarkDecks.ChartOf(presentation).Series.Count;
    }
}
