// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>What an extended chart cannot have (FR-CHM-220). Trendlines, error bars and what else depends on the kind of a group is in <see cref="ChartKindCapabilities"/>.</summary>
internal static class ExtendedChartRules
{
    /// <summary>Refuses a series of another type in a chart where one of them is extended.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="requested">The type of the new series.</param>
    /// <exception cref="ChartCombinationException">The types do not fit.</exception>
    public static void RequireSameLayout(Chart chart, ChartType requested)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ChartType? own = null;
        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            if (group is ExtendedChartGroup extended)
            {
                own = ChartTypeDeriver.GetType(extended.Layout);
            }
        }

        bool isExtended = ChartTypeDeriver.IsExtended(requested);
        if (chart.Kind == ChartKind.Extended ? own is not null && own != requested : isExtended && chart.PlotArea.GroupList.Count > 0)
        {
            ThrowNotCombinable(chart, requested);
        }
    }

    /// <summary>Refuses a secondary axis in an extended chart.</summary>
    /// <param name="series">The series that should get it.</param>
    /// <exception cref="ChartCombinationException">The chart is extended.</exception>
    public static void RequireSecondaryAxis(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.GroupOrNull is ExtendedChartGroup)
        {
            ThrowNotCombinable(series.Chart, series.Type);
        }
    }

    private static void ThrowNotCombinable(Chart chart, ChartType requested)
    {
        throw new ChartCombinationException(ChartCombinationRule.ExtendedNotCombinable, requested, chart.PlotArea.GroupList.Count > 0 ? chart.PlotArea.GroupList[0].Kind : null);
    }
}
