// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Benchmarks.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the chart benchmarks once, so that they keep working (T17.28.01, T17.28.02, T17.29.02). With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the nightly workflow, it runs them at full
/// length and adds each result to that file; times are never asserted, because the load of the test machine is unknown.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void EveryBenchmark_RunsAndReportsItsResult()
    {
        bool isFull = s_output is not null;
        List<object> results = [ChartLayoutBenchmarks.Typical(isFull ? 200 : 1), ChartLayoutBenchmarks.Layout(runs: isFull ? 200 : 1), ChartAllocationBenchmarks.Snapshot(isFull ? 20 : 1), ChartDeckBenchmarks.Measure(isFull ? 50 : 2, isFull ? 3 : 1), ChartTraceBenchmarks.Measure(isFull ? 300 : 1)];
        results.Add(string.Create(CultureInfo.InvariantCulture, $"NFR-CHR-006 cached layout: {ChartLayoutCacheBenchmarks.Measure(isFull ? 100_000 : 10):0.000} µs (budget {ChartLayoutCacheBenchmarks.BudgetMicroseconds})"));

        // The charts with many points run once a night only.
        foreach (ChartBenchmarkCase chart in isFull ? Enum.GetValues<ChartBenchmarkCase>() : [ChartBenchmarkCase.Column3D])
        {
            results.Add(ChartFamilyBenchmarks.Measure(chart, isFull ? 20 : 1));
        }

        if (isFull)
        {
            results.Add(string.Create(CultureInfo.InvariantCulture, $"NFR-CHR-010 scatter: {ChartAllocationBenchmarks.BytesPerPoint():0.0} bytes per point"));
            results.Add(string.Create(CultureInfo.InvariantCulture, $"NFR-CHR-010 line: {ChartAllocationBenchmarks.BytesPerPoint(ChartBenchmarkCase.Line10K, 10_000):0.0} bytes per point"));
        }

        foreach (object result in results)
        {
            TestContext.WriteLine(result.ToString()!);
            if (s_output is not null)
            {
                File.AppendAllText(s_output, result + "\n");
            }
        }

        Assert.HasCount(isFull ? 16 : 7, results);
    }
}
