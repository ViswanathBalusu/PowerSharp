// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>The data of one series of a new chart.</summary>
/// <param name="Name">The name.</param>
/// <param name="Values">The values: the Y values of scatter and bubble series, the sizes of a treemap or sunburst, the numbers that color a region map. <see langword="null"/> is a blank.</param>
/// <param name="Sizes">The sizes of the bubbles of a bubble chart, or <see langword="null"/>.</param>
public sealed record NewChartSeries(string Name, IReadOnlyList<double?> Values, IReadOnlyList<double?>? Sizes = null);

/// <summary>The data of a new chart, for <see cref="Shapes.ShapeCollection.AddChart(ChartType, Primitives.Geometry.Rect2D, NewChartData?)"/>. At most one of <see cref="Levels"/>, <see cref="Dates"/> and <see cref="XValues"/> is set.</summary>
/// <param name="Series">The series.</param>
public sealed record NewChartData(IReadOnlyList<NewChartSeries> Series)
{
    /// <summary>Initializes data with one level of categories.</summary>
    /// <param name="categories">The categories.</param>
    /// <param name="series">The series.</param>
    public NewChartData(IReadOnlyList<string?> categories, IReadOnlyList<NewChartSeries> series)
        : this(series)
    {
        ArgumentNullException.ThrowIfNull(categories);
        Levels = [categories];
    }

    /// <summary>
    /// Gets the categories from the axis outwards, or <see langword="null"/>. The leaves of a treemap or sunburst and the smallest regions of a map are the first level. A label of a further level stands at the first
    /// category of its group, the others are <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string?>>? Levels { get; init; }

    /// <summary>Gets the X values of a scatter or bubble chart, or <see langword="null"/>.</summary>
    public IReadOnlyList<double>? XValues { get; init; }

    /// <summary>Gets dates as categories, or <see langword="null"/>.</summary>
    public IReadOnlyList<DateOnly>? Dates { get; init; }

    /// <summary>Sets the categories of a chart.</summary>
    /// <param name="chart">The chart.</param>
    internal void ApplyCategories(Chart chart)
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
}
