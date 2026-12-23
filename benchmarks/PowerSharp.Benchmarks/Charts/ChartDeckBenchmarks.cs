// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>The cost of a deck with a chart on each slide.</summary>
/// <param name="RenderMilliseconds">The time to draw all slides as PNG pictures.</param>
/// <param name="LayoutMilliseconds">The time to lay out all charts anew.</param>
public sealed record ChartDeckResult(double RenderMilliseconds, double LayoutMilliseconds)
{
    /// <summary>The largest share of the layout (NFR-CHR-011).</summary>
    public const double BudgetShare = 0.15;

    /// <summary>Gets the share of the layout in the time of the drawing.</summary>
    public double LayoutShare => RenderMilliseconds > 0 ? LayoutMilliseconds / RenderMilliseconds : 0;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"NFR-CHR-011 deck: {RenderMilliseconds:0.0} ms, of which chart layout {LayoutMilliseconds:0.0} ms, {LayoutShare:P1} (budget {BudgetShare:P0}), {(LayoutShare < BudgetShare ? "within" : "over")}");
    }
}

/// <summary>Measures the share of the chart layout in the drawing of a deck (T17.29.02, NFR-CHR-011).</summary>
public static class ChartDeckBenchmarks
{
    /// <summary>Draws a deck with the typical chart on each slide.</summary>
    /// <param name="slides">The number of slides; 50 in the budget.</param>
    /// <param name="runs">The number of counted runs; the fastest one counts.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A number is below 1.</exception>
    public static ChartDeckResult Measure(int slides = 50, int runs = 3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slides, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        using Presentation presentation = ChartBenchmarkDeck.Create(ChartBenchmarkCase.Typical, slides);
        double render = double.MaxValue;
        double layout = double.MaxValue;
        for (int run = 0; run <= runs; run++)
        {
            long start = Stopwatch.GetTimestamp();
            foreach (Slide slide in presentation.Slides)
            {
                _ = Draw(slide);
            }

            double rendered = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
            foreach (Slide slide in presentation.Slides)
            {
                _ = ChartBenchmarkDeck.Find(slide).GetActualLayout(ChartLayoutBenchmarks.FreshOptions());
            }

            double laidOut = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

            // The first run compiles the code.
            if (run > 0)
            {
                (render, layout) = (Math.Min(render, rendered), Math.Min(layout, laidOut));
            }
        }

        return new ChartDeckResult(render, layout);
    }

    private static int Draw(Slide slide)
    {
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 1280, Height = 720 });
        return image.Width;
    }
}
