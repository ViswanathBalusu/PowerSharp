// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Measures what charts allocate and how long a picture of one takes (T17.28.02, T17.29.01, NFR-CHR-005, NFR-CHR-007, NFR-CHR-010).</summary>
public static class ChartAllocationBenchmarks
{
    /// <summary>Gets the bytes that layout and emission allocate for each point of a large chart.</summary>
    /// <param name="chart">A chart with one series.</param>
    /// <param name="points">Its number of points.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The bytes for each point.</returns>
    public static double BytesPerPoint(ChartBenchmarkCase chart = ChartBenchmarkCase.Scatter100K, int points = 100_000, int runs = 5)
    {
        return ChartFamilyBenchmarks.Measure(chart, runs).Bytes / (double)points;
    }

    /// <summary>Makes a PNG picture of the typical chart with 1280 by 720 pixels (NFR-CHR-007: under 40 ms).</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Snapshot(int runs = 20)
    {
        using Presentation presentation = ChartBenchmarkDeck.Create(ChartBenchmarkCase.Typical);
        ChartFrame frame = ChartBenchmarkDeck.Find(presentation.Slides[0]);

        // The chart is 800 by 450 points large.
        var request = new ChartSnapshotRequest(ChartSnapshotFormat.Png, Dpi: 1280 / 800.0 * 72);
        var service = new ChartSnapshotService();
        (double time, long bytes) = BudgetResult.Best(runs, () => frame, target => service.Render(target, request));
        return new BudgetResult("NFR-CHR-007 picture of 1280 x 720", time, bytes, 40, 0);
    }
}
