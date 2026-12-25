// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>The DeckView at Content level of 50 charts (NFR-CHM-010).</summary>
public static class ChartDeckViewBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds.</returns>
    public static double Measure()
    {
        using Presentation presentation = ChartBenchmarkDecks.Create(50, 3, 4);
        return ChartBenchmarkDecks.Median(5, () => _ = presentation.Describe(new DescribeOptions(DetailLevel.Content)));
    }
}
