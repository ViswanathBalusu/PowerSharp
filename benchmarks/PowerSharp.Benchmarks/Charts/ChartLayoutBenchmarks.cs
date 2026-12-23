// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Charts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Times the layout of a chart, and the layout with the drawing commands of its page (T17.28.01).</summary>
public static class ChartLayoutBenchmarks
{
    /// <summary>Lays out and emits the typical chart (NFR-CHR-001: under 2 ms; NFR-CHR-005: under 256 KB).</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Typical(int runs = 200)
    {
        return MeasurePage("NFR-CHR-001, NFR-CHR-005 typical chart", ChartBenchmarkCase.Typical, runs, 2, 256 * 1024);
    }

    /// <summary>Lays out a chart anew without its drawing commands.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result; there is no budget for the layout alone.</returns>
    public static BudgetResult Layout(ChartBenchmarkCase chart = ChartBenchmarkCase.Typical, int runs = 200)
    {
        using Presentation presentation = ChartBenchmarkDeck.Create(chart);
        ChartFrame frame = ChartBenchmarkDeck.Find(presentation.Slides[0]);
        (double time, long bytes) = BudgetResult.Best(runs, FreshOptions, options => frame.GetActualLayout(options));
        return new BudgetResult("layout of " + chart, time, bytes, 0, 0);
    }

    /// <summary>Builds the page of a chart, less the same page without it. The session is new for each run, so that nothing is kept from the run before.</summary>
    internal static BudgetResult MeasurePage(string name, ChartBenchmarkCase chart, int runs, double budget, long budgetBytes)
    {
        using var empty = Presentation.Create();
        while (empty.Slides.Count == 0)
        {
            _ = empty.Slides.Add(empty.Layouts[0]);
        }

        using Presentation presentation = ChartBenchmarkDeck.Create(chart);
        (double without, long bytesWithout) = Build(empty, runs);
        (double with, long bytesWith) = Build(presentation, runs);
        return new BudgetResult(name, Math.Max(0, with - without), Math.Max(0, bytesWith - bytesWithout), budget, budgetBytes);
    }

    // Options with parameters of their own have no layout that is kept.
    internal static ChartLayoutOptions FreshOptions()
    {
        return new ChartLayoutOptions { Parameters = ChartRenderParameters.Default with { } };
    }

    private static (double Milliseconds, long Bytes) Build(Presentation presentation, int runs)
    {
        PageRef page = FindPage(presentation);
        return BudgetResult.Best(runs, () => RenderSession.Create(presentation), session => session.BuildPage(page));
    }

    private static PageRef FindPage(Presentation presentation)
    {
        using var session = RenderSession.Create(presentation);
        return session.GetPages(PageSelection.AllSlides)[0];
    }
}
