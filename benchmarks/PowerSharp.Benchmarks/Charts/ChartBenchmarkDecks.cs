// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>The decks and the clock of the chart benchmarks (spec 16 section 9).</summary>
public static class ChartBenchmarkDecks
{
    /// <summary>A deck with charts of the given size.</summary>
    /// <param name="charts">The charts.</param>
    /// <param name="series">The series of each.</param>
    /// <param name="points">The points of each series.</param>
    /// <returns>The deck.</returns>
    public static Presentation Create(int charts, int series, int points)
    {
        var presentation = Presentation.Create();
        var bounds = new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(600), Length.FromPoints(400));
        var data = new NewChartData(
            [.. Enumerable.Range(1, points).Select(static i => "c" + i.ToString(CultureInfo.InvariantCulture))],
            [.. Enumerable.Range(1, series).Select(s => new NewChartSeries("s" + s.ToString(CultureInfo.InvariantCulture), [.. Enumerable.Range(1, points).Select(i => (double?)((i * s) % 97))]))]);
        for (int i = 0; i < charts; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            _ = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds, data);
        }

        return presentation;
    }

    /// <summary>The first chart of a slide.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="slide">The index of the slide.</param>
    /// <returns>The chart.</returns>
    public static Chart ChartOf(Presentation presentation, int slide = 0)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return presentation.Slides[slide].Shapes.Descendants().OfType<ChartFrame>().First().Chart;
    }

    /// <summary>The bytes of a saved deck.</summary>
    /// <param name="presentation">The deck.</param>
    /// <returns>The package.</returns>
    public static byte[] Save(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    /// <summary>The median time of an action after one warm-up, in milliseconds.</summary>
    /// <param name="iterations">The measured iterations.</param>
    /// <param name="action">The action.</param>
    /// <returns>The median.</returns>
    public static double Median(int iterations, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        action();
        double[] times = new double[iterations];
        for (int i = 0; i < iterations; i++)
        {
            var clock = Stopwatch.StartNew();
            action();
            times[i] = clock.Elapsed.TotalMilliseconds;
        }

        Array.Sort(times);
        return times[iterations / 2];
    }
}
