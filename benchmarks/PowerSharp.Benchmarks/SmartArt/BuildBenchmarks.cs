// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.SmartArt;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>Times the presentation tree of a diagram against NFR-SMA-002 (T18.29.01): under 2 ms for 100 nodes with a built-in layout.</summary>
/// <remarks>Whether a node is hidden is known from the tree, which is built for the first question after a change; the measured time holds the index of the points as well.</remarks>
public static class BuildBenchmarks
{
    /// <summary>The number of nodes.</summary>
    public const int NodeCount = 100;

    /// <summary>The time budget in milliseconds.</summary>
    public const double BudgetMilliseconds = 2;

    /// <summary>Builds the tree of the current state of a diagram.</summary>
    /// <param name="diagram">A diagram that changed since the last build.</param>
    public static void Build(SmartArtDiagram diagram)
    {
        _ = diagram.Nodes[0].IsHidden;
    }

    /// <summary>Measures the build.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <param name="nodes">The number of nodes.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Measure(SmartArtLayout layout, int runs = 200, int nodes = NodeCount)
    {
        (Presentation presentation, SmartArtFrame frame) = SmartArtBenchmarkDeck.Create(layout, nodes);
        using Presentation owned = presentation;
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () =>
            {
                SmartArtBenchmarkDeck.Touch(frame.Diagram);
                return frame.Diagram;
            },
            Build);
        return new BudgetResult("NFR-SMA-002 build of " + layout, time, bytes, BudgetMilliseconds, 0);
    }
}
