// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>How the values of a series go from the first to the last (spec 16 section 6.16).</summary>
public enum TrendDirection
{
    /// <summary>Fewer than two values.</summary>
    None = 0,

    /// <summary>The last is above the first and at least 60% of the steps rise.</summary>
    Increasing = 1,

    /// <summary>The last is below the first and at least 60% of the steps fall.</summary>
    Decreasing = 2,

    /// <summary>Anything else.</summary>
    Mixed = 3,

    /// <summary>All values are equal.</summary>
    Flat = 4,
}

/// <summary>A description of a chart in words and numbers, made from the chart alone.</summary>
/// <param name="TypePhrase">The type, such as "clustered column chart".</param>
/// <param name="Title">The title, else the first axis title, else <see langword="null"/>.</param>
/// <param name="Axes">The axes that are not deleted.</param>
/// <param name="Series">The series.</param>
/// <param name="Table">The values as texts.</param>
/// <param name="AltText">A candidate for the alternative text.</param>
/// <param name="Truncated">Whether series or categories are left out.</param>
public sealed record ChartSummary(
    string TypePhrase,
    string? Title,
    IReadOnlyList<AxisSummary> Axes,
    IReadOnlyList<SeriesSummary> Series,
    ChartSummaryTable Table,
    string AltText,
    bool Truncated);

/// <summary>An axis.</summary>
/// <param name="Role">What it is for.</param>
/// <param name="Title">Its title.</param>
/// <param name="Minimum">The bound the chart declares.</param>
/// <param name="Maximum">The bound the chart declares.</param>
public sealed record AxisSummary(AxisRole Role, string? Title, double? Minimum, double? Maximum);

/// <summary>The figures of one series. Blanks and errors do not count.</summary>
/// <param name="Name">The name.</param>
/// <param name="Count">The number of values.</param>
/// <param name="Minimum">The smallest.</param>
/// <param name="Maximum">The largest.</param>
/// <param name="Sum">The sum.</param>
/// <param name="MinimumCategory">The category of the smallest.</param>
/// <param name="MaximumCategory">The category of the largest.</param>
/// <param name="Trend">The trend.</param>
public sealed record SeriesSummary(
    string Name,
    int Count,
    double? Minimum,
    double? Maximum,
    double? Sum,
    string? MinimumCategory,
    string? MaximumCategory,
    TrendDirection Trend)
{
    /// <summary>Gets the first value.</summary>
    public double? FirstValue { get; init; }

    /// <summary>Gets the category of the first value.</summary>
    public string? FirstCategory { get; init; }

    /// <summary>Gets the last value.</summary>
    public double? LastValue { get; init; }

    /// <summary>Gets the category of the last value.</summary>
    public string? LastCategory { get; init; }
}

/// <summary>The values of a chart as texts.</summary>
/// <param name="Header">An empty cell and the categories.</param>
/// <param name="Rows">A row per series: its name and its values.</param>
public sealed record ChartSummaryTable(IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows);
