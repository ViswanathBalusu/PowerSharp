// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Saving a deck whose chart of 10 series of 1,000 points was edited (NFR-CHM-007).</summary>
public static class ChartWriteBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds of one edit and save.</returns>
    public static double Measure()
    {
        using Presentation presentation = ChartBenchmarkDecks.Create(1, 10, 1000);
        Chart chart = ChartBenchmarkDecks.ChartOf(presentation);
        double value = 0;
        return ChartBenchmarkDecks.Median(5, () =>
        {
            Edit(chart, ++value);
            _ = ChartBenchmarkDecks.Save(presentation);
        });
    }

    /// <summary>Gives the first series of a chart other values.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="value">The value of its 1,000 points.</param>
    public static void Edit(Chart chart, double value)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.Series[0].SetValues([.. Enumerable.Repeat((double?)value, 1000)]);
    }
}
