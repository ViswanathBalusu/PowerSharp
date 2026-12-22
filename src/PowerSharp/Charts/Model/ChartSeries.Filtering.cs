// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

public sealed partial class ChartSeries
{
    /// <summary>
    /// Hides the series behind a filter, or shows it again. A hidden series stays in the file and in <see cref="ChartGroup.FilteredSeries"/>, but it is not drawn, has no entry in the legend
    /// and is not in <see cref="Chart.Series"/>. It keeps its <see cref="Order"/> and takes its old place when it is shown again.
    /// </summary>
    /// <param name="isFiltered">Whether the series is hidden.</param>
    /// <exception cref="InvalidOperationException">The chart is an extended one of the layout Pareto, whose line needs its columns.</exception>
    public void SetFiltered(bool isFiltered)
    {
        if (isFiltered == _isFiltered)
        {
            return;
        }

        if (isFiltered && GroupOrNull is ExtendedChartGroup { Layout: ExtendedChartLayout.Pareto })
        {
            throw new InvalidOperationException("The columns of a Pareto chart cannot be hidden, because its line shows their sums.");
        }

        SetIsFiltered(isFiltered);
    }
}
