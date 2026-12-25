// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>A series that was bound.</summary>
/// <param name="Position">Its position among the plotted series.</param>
/// <param name="Name">Its name.</param>
public sealed record ChartBoundSeries(int Position, string Name);

/// <summary>What <see cref="ChartData.Bind(ChartDataBinding, System.Threading.CancellationToken)"/> did (FR-CHM-399). With a rejected cell, the chart was not changed.</summary>
/// <param name="CreatedSeries">The series that are new.</param>
/// <param name="UpdatedSeries">The series that were there.</param>
/// <param name="CoercedValues">The texts that were taken as numbers.</param>
/// <param name="RejectedCells">The cells that cannot be bound.</param>
/// <param name="DataRange">The range of the data afterwards, or <see langword="null"/> when the data is not in one range.</param>
public sealed record ChartBindingResult(
    IReadOnlyList<ChartBoundSeries> CreatedSeries,
    IReadOnlyList<ChartBoundSeries> UpdatedSeries,
    IReadOnlyList<ChartCoercedValue> CoercedValues,
    IReadOnlyList<ChartBindingRejection> RejectedCells,
    string? DataRange)
{
    /// <summary>Gets a value indicating whether the data was written.</summary>
    public bool IsApplied => RejectedCells.Count == 0;
}
