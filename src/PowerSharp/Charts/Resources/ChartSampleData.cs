// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>The data of one series of a new chart.</summary>
/// <param name="Name">The name.</param>
/// <param name="Values">The values.</param>
/// <param name="Sizes">The sizes of bubbles, or <see langword="null"/>.</param>
internal sealed record ChartSampleSeries(string Name, IReadOnlyList<double?> Values, IReadOnlyList<double?>? Sizes = null);

/// <summary>The data that a new chart shows until it gets its own (spec 16 section 6.8). The values are made up for PowerSharp.</summary>
internal sealed record ChartSampleData(IReadOnlyList<ChartSampleSeries> Series)
{
    /// <summary>Gets the categories from the axis outwards, or <see langword="null"/>.</summary>
    public IReadOnlyList<IReadOnlyList<string?>>? Levels { get; init; }

    /// <summary>Gets the X values, or <see langword="null"/>.</summary>
    public IReadOnlyList<double>? XValues { get; init; }

    /// <summary>Gets the dates, or <see langword="null"/>.</summary>
    public IReadOnlyList<DateOnly>? Dates { get; init; }

    /// <summary>Gets the sample of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The sample.</returns>
    public static ChartSampleData Get(ChartType type)
    {
        ChartPreset preset = ChartPresets.Find(type) ?? throw new ArgumentException("There is no sample for the type " + type + ".", nameof(type));
        return preset switch
        {
            { Kind: ChartGroupKind.Scatter } => new([new("Y-Values", [2.1, 3.4, 2.8, 4.6])]) { XValues = [0.8, 1.7, 2.5, 3.2] },
            { Kind: ChartGroupKind.Bubble } => new([new("Y-Values", [2.4, 3.6, 1.5], [9, 5, 7])]) { XValues = [0.8, 1.9, 2.7] },
            { StockSeries: > 0 } => new(GetPrices(preset)) { Dates = [new(2026, 1, 5), new(2026, 1, 6), new(2026, 1, 7), new(2026, 1, 8), new(2026, 1, 9)] },
            _ when ChartKindCapabilities.IsPieFamily(preset.Kind) => new([new("Sales", [42, 27, 19, 12])]) { Levels = [["1st Qtr", "2nd Qtr", "3rd Qtr", "4th Qtr"]] },
            { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst } => new([new("Series 1", [18, 11, 24, 9, 15, 21])])
            {
                Levels =
                [
                    ["Leaf 1", "Leaf 2", "Leaf 3", "Leaf 4", "Leaf 5", "Leaf 6"],
                    ["Stem 1", null, "Stem 2", "Stem 3", null, "Stem 4"],
                    ["Branch 1", null, null, "Branch 2", null, null],
                ],
            },
            { Layout: ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto } => new([new("Series 1", [3, 7, 8, 11, 12, 12, 14, 15, 17, 18, 21, 26])]),
            { Layout: ExtendedChartLayout.BoxWhisker } => new([new("Series 1", [4, 7, 9, 12, 5, 8, 13, 15]), new("Series 2", [6, 9, 10, 16, 3, 7, 9, 14])])
            {
                Levels = [["Category 1", "Category 1", "Category 1", "Category 1", "Category 2", "Category 2", "Category 2", "Category 2"]],
            },
            { Layout: ExtendedChartLayout.Waterfall } => new([new("Series 1", [90, 25, 40, -35, 120, 30, -45])]) { Levels = [["Category 1", "Category 2", "Category 3", "Category 4", "Category 5", "Category 6", "Category 7"]] },
            { Layout: ExtendedChartLayout.Funnel } => new([new("Series 1", [480, 310, 190, 95, 40])]) { Levels = [["Stage 1", "Stage 2", "Stage 3", "Stage 4", "Stage 5"]] },
            { Layout: ExtendedChartLayout.RegionMap } => new([new("Series 1", [35, 60, 80, 20])]) { Levels = [["Australia", "Brazil", "Canada", "India"]] },
            _ => new([new("Series 1", [3.8, 2.6, 3.4, 4.7]), new("Series 2", [2.2, 4.3, 1.9, 3.1]), new("Series 3", [1.7, 2.4, 3.2, 5.1])])
            {
                Levels = [["Category 1", "Category 2", "Category 3", "Category 4"]],
            },
        };
    }

    /// <summary>Sets the categories of a chart.</summary>
    /// <param name="chart">The chart.</param>
    public void ApplyCategories(Chart chart)
    {
        if (Levels is { Count: 1 } single)
        {
            chart.Data.Categories.Set(single[0]);
        }
        else if (Levels is not null)
        {
            chart.Data.Categories.Set(Levels);
        }
        else if (Dates is not null)
        {
            chart.Data.Categories.SetDates(Dates);
        }
        else if (XValues is not null)
        {
            chart.Data.Categories.SetNumbers(XValues);
        }
    }

    private static List<ChartSampleSeries> GetPrices(ChartPreset preset)
    {
        List<ChartSampleSeries> series = [];
        if (preset.HasVolume)
        {
            series.Add(new("Volume", [70, 95, 60, 110, 85]));
        }

        if (preset.StockSeries == 4)
        {
            series.Add(new("Open", [44, 27, 38, 41, 47]));
        }

        series.Add(new("High", [56, 58, 53, 59, 61]));
        series.Add(new("Low", [13, 12, 14, 17, 20]));
        series.Add(new("Close", [31, 36, 40, 46, 42]));
        return series;
    }
}
