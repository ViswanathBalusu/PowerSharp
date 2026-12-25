// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Loading a workbook of 10,000 cells and refreshing the caches of 100,000 points (NFR-CHM-003, NFR-CHM-005).</summary>
public static class WorkbookBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds of the load and of the refresh.</returns>
    public static (double Load, double Refresh) Measure()
    {
        using Presentation small = ChartBenchmarkDecks.Create(1, 9, 1000);
        byte[] package = ChartBenchmarkDecks.Save(small);
        double load = ChartBenchmarkDecks.Median(5, () =>
        {
            using var presentation = Presentation.Load(new MemoryStream(package));
            _ = ChartBenchmarkDecks.ChartOf(presentation).Data.GetWorkbook();
        });

        using Presentation large = ChartBenchmarkDecks.Create(1, 10, 10_000);
        Chart chart = ChartBenchmarkDecks.ChartOf(large);
        return (load, ChartBenchmarkDecks.Median(3, () => _ = chart.Data.Refresh()));
    }
}
