// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;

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
            _ = ReadCells(ChartBenchmarkDecks.ChartOf(presentation));
        });

        using Presentation large = ChartBenchmarkDecks.Create(1, 10, 10_000);
        Chart chart = ChartBenchmarkDecks.ChartOf(large);
        return (load, ChartBenchmarkDecks.Median(3, () => _ = chart.Data.Refresh()));
    }

    /// <summary>Loads the workbook of a chart with its first worksheet, whose cells are read when one is first used.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The range of the cells.</returns>
    public static CellRange? ReadCells(Chart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return chart.Data.GetWorkbook().Worksheets[0].UsedRange;
    }
}
