// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>What a summary of a chart holds.</summary>
public sealed record ChartSummaryOptions
{
    /// <summary>Gets the largest number of series that are described.</summary>
    public int MaxSeries { get; init; } = 10;

    /// <summary>Gets the largest number of categories of the data table.</summary>
    public int MaxCategories { get; init; } = 50;

    /// <summary>Gets the largest length of the alternative text.</summary>
    public int MaxAltTextLength { get; init; } = 250;

    /// <summary>Gets templates of further languages, or replacements of the built in one; the first of the language of the chart is used.</summary>
    public IReadOnlyList<ChartSummaryTemplate> Templates { get; init; } = [];
}
