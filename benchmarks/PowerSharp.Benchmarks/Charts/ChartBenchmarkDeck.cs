// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>The charts of the performance requirements of spec 17 section 9.1.</summary>
public enum ChartBenchmarkCase
{
    /// <summary>A clustered column chart with 4 series of 12 categories, a title, a legend and labels of the values: the typical chart (NFR-CHR-001).</summary>
    Typical = 0,

    /// <summary>A line of 10,000 points (NFR-CHR-002).</summary>
    Line10K = 1,

    /// <summary>A scatter chart of 100,000 points (NFR-CHR-002).</summary>
    Scatter100K = 2,

    /// <summary>A 3D column chart of 10 series with 10 categories (NFR-CHR-003).</summary>
    Column3D = 3,

    /// <summary>A 3D surface of 50 series with 50 categories (NFR-CHR-003).</summary>
    Surface3D = 4,

    /// <summary>A treemap of 10,000 leaves (NFR-CHR-004).</summary>
    Treemap10K = 5,

    /// <summary>A sunburst of 10,000 leaves (NFR-CHR-004).</summary>
    Sunburst10K = 6,

    /// <summary>A histogram of 1,000,000 values (NFR-CHR-004).</summary>
    Histogram1M = 7,
}

/// <summary>Builds the decks of the chart benchmarks with the public API. The numbers come from a fixed generator, so that every run measures the same charts.</summary>
public static class ChartBenchmarkDeck
{
    /// <summary>Builds a deck with one chart of 800 by 450 points on each slide.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="slides">The number of slides.</param>
    /// <returns>The deck; the caller disposes of it.</returns>
    public static Presentation Create(ChartBenchmarkCase chart, int slides = 1)
    {
        var presentation = Presentation.Create();
        while (presentation.Slides.Count < slides)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        for (int i = 0; i < slides; i++)
        {
            _ = Add(presentation.Slides[i], chart, seed: i);
        }

        return presentation;
    }

    /// <summary>Gets the first chart of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The frame.</returns>
    public static ChartFrame Find(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return slide.Shapes.Shapes.OfType<ChartFrame>().First();
    }

    private static ChartFrame Add(Slide slide, ChartBenchmarkCase chart, int seed)
    {
        (ChartType type, NewChartData data) = CreateData(chart, seed);
        var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(800), Length.FromPoints(450));
        ChartFrame frame = slide.Shapes.Shapes.AddChart(type, bounds, data);
        if (chart == ChartBenchmarkCase.Typical)
        {
            _ = frame.Chart.SetTitle("Sales by region");
            _ = frame.Chart.ShowLegend(LegendPosition.Bottom);
            frame.Chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        }

        return frame;
    }

    private static (ChartType Type, NewChartData Data) CreateData(ChartBenchmarkCase chart, int seed)
    {
        var numbers = new NumberGenerator((uint)seed + 1);
        return chart switch
        {
            ChartBenchmarkCase.Typical => (ChartType.ClusteredColumn, Table(4, 12)),
            ChartBenchmarkCase.Line10K => (ChartType.Line, Table(1, 10_000)),
            ChartBenchmarkCase.Scatter100K => (ChartType.ScatterWithMarkers, new NewChartData([Series(0, 100_000)]) { XValues = [.. Enumerable.Range(0, 100_000).Select(_ => numbers.Next())] }),
            ChartBenchmarkCase.Column3D => (ChartType.Column3D, Table(10, 10)),
            ChartBenchmarkCase.Surface3D => (ChartType.Surface3D, Table(50, 50)),
            ChartBenchmarkCase.Treemap10K => (ChartType.Treemap, Tree()),
            ChartBenchmarkCase.Sunburst10K => (ChartType.Sunburst, Tree()),
            _ => (ChartType.Histogram, new NewChartData([Series(0, 1_000_000)])),
        };

        NewChartData Table(int series, int points)
        {
            return new NewChartData(Names("Item ", points), [.. Enumerable.Range(0, series).Select(index => Series(index, points))]);
        }

        NewChartSeries Series(int index, int points)
        {
            return new NewChartSeries("Series " + (index + 1).ToString(CultureInfo.InvariantCulture), [.. Enumerable.Range(0, points).Select(_ => (double?)numbers.Next())]);
        }

        // Ten branches with ten stems of a hundred leaves each.
        NewChartData Tree()
        {
            const int Leaves = 10_000;
            string?[] stems = new string?[Leaves];
            string?[] branches = new string?[Leaves];
            for (int i = 0; i < Leaves; i += 100)
            {
                stems[i] = "Stem " + (i / 100).ToString(CultureInfo.InvariantCulture);
                branches[i] = i % 1000 == 0 ? "Branch " + (i / 1000).ToString(CultureInfo.InvariantCulture) : null;
            }

            return new NewChartData([Series(0, Leaves)]) { Levels = [Names("Leaf ", Leaves), stems, branches] };
        }
    }

    private static string?[] Names(string prefix, int count)
    {
        return [.. Enumerable.Range(1, count).Select(i => prefix + i.ToString(CultureInfo.InvariantCulture))];
    }

    // A xorshift generator, so that the numbers do not depend on the System.Random of the runtime.
    private sealed class NumberGenerator(uint seed)
    {
        private ulong _state = 0x9E3779B97F4A7C15UL ^ seed;

        internal double Next()
        {
            _state ^= _state << 13;
            _state ^= _state >> 7;
            _state ^= _state << 17;
            return 1 + (_state % 100_000 / 1000.0);
        }
    }
}
