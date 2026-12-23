// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Puts the entries of the model in the order in which PowerPoint draws them (T17.09.01, FR-CHR-070, FR-CHR-071, FR-CHR-073), as measured: entries of series
/// stand by chart group, and a group whose series lie above each other reads from the top. Texts and indices stay those of the model.
/// </summary>
internal static class LegendItemOrdering
{
    /// <summary>Orders the entries and leaves out the deleted ones.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="items">The entries of the model.</param>
    /// <param name="isVertical">Whether the entries stand one below the other.</param>
    /// <returns>The entries that are drawn.</returns>
    internal static IReadOnlyList<LegendItem> Order(Chart chart, IReadOnlyList<LegendItem> items, bool isVertical)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(items);
        ILookup<int?, LegendItem> series = items.Where(static item => item.Source == LegendItemSource.Series).ToLookup(static item => item.SeriesIndex);
        List<LegendItem> ordered = [];
        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            IEnumerable<LegendItem> own = group.Series.OrderBy(static item => item.Order).SelectMany(item => series[item.Index]);
            ordered.AddRange(IsReversed(group, isVertical) ? own.Reverse() : own);
        }

        // Trendlines, points and the entries of other kinds stay where they are.
        IEnumerable<LegendItem> bands = items.Where(static item => item.Source == LegendItemSource.SurfaceBand);
        ordered.AddRange(isVertical ? bands.Reverse() : bands);
        ordered.AddRange(items.Where(static item => item.Source is not (LegendItemSource.Series or LegendItemSource.SurfaceBand)));

        // Two series with one index are in the lookup of both.
        return [.. ordered.DistinctBy(static item => item.EntryIndex).Where(static item => !item.IsDeleted)];
    }

    // Bars that lie beside each other start at the bottom, whatever the place of the legend is, unless the categories go down.
    private static bool IsReversed(ChartGroup group, bool isVertical)
    {
        if (group is BarChartGroup { Direction: BarDirection.Bar } bars)
        {
            return bars.Grouping is not (BarGrouping.Stacked or BarGrouping.PercentStacked)
                && !group.Axes.Any(static axis => axis.Kind is AxisKind.Category or AxisKind.Date && axis.Scaling.Orientation == AxisOrientation.MaxMin);
        }

        ChartGroupDescriptor descriptor = group.Descriptor;
        return isVertical && (descriptor.BarGrouping is BarGrouping.Stacked or BarGrouping.PercentStacked || descriptor.LineGrouping is LineGrouping.Stacked or LineGrouping.PercentStacked);
    }
}
