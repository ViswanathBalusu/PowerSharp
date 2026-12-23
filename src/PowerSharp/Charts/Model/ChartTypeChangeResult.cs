// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>How a chart changes its type.</summary>
public sealed record ChartTypeChangeOptions
{
    /// <summary>Gets a value indicating whether the explicit formats of series and points stay. Otherwise they become automatic.</summary>
    public bool KeepFormatting { get; init; } = true;
}

/// <summary>Something that a chart lost because its new type does not support it.</summary>
/// <param name="SeriesIndex">The <see cref="ChartSeries.Index"/> of the series, or <see langword="null"/> for the chart.</param>
/// <param name="Property">The name of the property, such as <c>Trendlines</c>.</param>
public readonly record struct DroppedChartProperty(int? SeriesIndex, string Property);

/// <summary>What a change of the type of a chart did (FR-CHM-232).</summary>
/// <param name="Previous">The type before.</param>
/// <param name="Current">The type now.</param>
/// <param name="Dropped">What the new type does not support and the chart lost.</param>
public sealed record ChartTypeChangeResult(ChartType Previous, ChartType Current, IReadOnlyList<DroppedChartProperty> Dropped);
