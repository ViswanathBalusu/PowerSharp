// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Times layout and emission of the large charts of spec 17 section 9.1 (T17.28.01, NFR-CHR-002 to NFR-CHR-004).</summary>
public static class ChartFamilyBenchmarks
{
    /// <summary>Times one chart.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The time and the allocation that the chart adds to its page.</returns>
    public static BudgetResult Measure(ChartBenchmarkCase chart, int runs = 20)
    {
        (string requirement, double budget) = chart switch
        {
            ChartBenchmarkCase.Typical => ("NFR-CHR-001", 2.0),
            ChartBenchmarkCase.Line10K => ("NFR-CHR-002", 8),
            ChartBenchmarkCase.Scatter100K => ("NFR-CHR-002", 60),
            ChartBenchmarkCase.Column3D => ("NFR-CHR-003", 6),
            ChartBenchmarkCase.Surface3D => ("NFR-CHR-003", 15),
            ChartBenchmarkCase.Histogram1M => ("NFR-CHR-004", 80),
            _ => ("NFR-CHR-004", 20),
        };
        return ChartLayoutBenchmarks.MeasurePage(requirement + " " + chart, chart, runs, budget, 0);
    }
}
