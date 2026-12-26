// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Rendering;
using PowerSharp.SmartArt;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>
/// Times the layout of a diagram with its text against NFR-SMA-003 (T18.29.01) on one thread: under 25 ms for 50 nodes, and under 150 ms for an organization chart of 500. The fonts are those of the computer.
/// </summary>
public static class LayoutBenchmarks
{
    /// <summary>The number of nodes of a diagram.</summary>
    public const int NodeCount = 50;

    /// <summary>The number of nodes of the organization chart.</summary>
    public const int ChartNodeCount = 500;

    /// <summary>The time budget of a diagram in milliseconds.</summary>
    public const double BudgetMilliseconds = 25;

    /// <summary>The time budget of the organization chart in milliseconds.</summary>
    public const double ChartBudgetMilliseconds = 150;

    /// <summary>Lays a diagram out. The service keeps nothing between two calls.</summary>
    /// <param name="frame">The frame of the diagram.</param>
    /// <param name="service">The layout service, or <see langword="null"/> for the one with the fonts of the computer.</param>
    /// <param name="trace">Whether to record the steps (FR-SMA-283).</param>
    /// <returns>The result.</returns>
    public static SmartArtLayoutResult Layout(SmartArtFrame frame, ISmartArtLayoutService? service = null, bool trace = false)
    {
        return (service ?? RenderingLayoutServices.Default.SmartArt!).Layout(frame, new SmartArtLayoutRequest { Trace = trace }, CancellationToken.None);
    }

    /// <summary>Measures the layout.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <param name="nodes">The number of nodes, or 0 for that of the budget.</param>
    /// <param name="service">The layout service, or <see langword="null"/> for the one with the fonts of the computer.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Measure(SmartArtLayout layout, int runs = 50, int nodes = 0, ISmartArtLayoutService? service = null)
    {
        bool isChart = layout == SmartArtLayout.OrganizationChart;
        (Presentation presentation, SmartArtFrame frame) = SmartArtBenchmarkDeck.Create(layout, nodes > 0 ? nodes : isChart ? ChartNodeCount : NodeCount);
        using Presentation owned = presentation;
        (double time, long bytes) = BudgetResult.Best(runs, () => frame, input => _ = Layout(input, service));
        return new BudgetResult("NFR-SMA-003 layout of " + layout, time, bytes, isChart ? ChartBudgetMilliseconds : BudgetMilliseconds, 0);
    }
}
