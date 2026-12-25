// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>The summary of a chart of 10 series of 1,000 points, and the recommendation for its data (NFR-CHM-011).</summary>
public static class SummaryRecommendationBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds of the summary and of the recommendation.</returns>
    public static (double Summary, double Recommendation) Measure()
    {
        using Presentation presentation = ChartBenchmarkDecks.Create(1, 10, 1000);
        Chart chart = ChartBenchmarkDecks.ChartOf(presentation);
        return (
            ChartBenchmarkDecks.Median(5, () => _ = chart.CreateSummary()),
            ChartBenchmarkDecks.Median(5, () => _ = ChartRecommender.Recommend(ChartDataShape.FromChart(chart))));
    }
}
