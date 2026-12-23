// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>The times of one export of the benchmark deck.</summary>
/// <param name="Pages">The files written.</param>
/// <param name="Wall">The wall time of the export.</param>
/// <param name="SceneBuilding">The time of building the scenes, summed over the threads.</param>
/// <param name="Rasterization">The time of drawing them, summed over the threads.</param>
/// <param name="Bytes">The size of all files.</param>
public readonly record struct DeckThroughputResult(int Pages, TimeSpan Wall, TimeSpan SceneBuilding, TimeSpan Rasterization, long Bytes)
{
    /// <summary>Gets the pages per second of wall time.</summary>
    public double PagesPerSecond => Pages / Math.Max(Wall.TotalSeconds, double.Epsilon);

    /// <summary>Gets a value indicating whether a deck of the full size stayed within <see cref="DeckThroughputBenchmarks.BudgetMilliseconds"/>.</summary>
    public bool WithinBudget => Wall.TotalMilliseconds < DeckThroughputBenchmarks.BudgetMilliseconds;
}
