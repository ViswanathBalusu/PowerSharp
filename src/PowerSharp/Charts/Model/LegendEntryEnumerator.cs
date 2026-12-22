// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>Lists the entries of a legend with what they stand for (spec 16 section 6.6), so that overrides can follow their series, points and trendlines when those move.</summary>
internal static class LegendEntryEnumerator
{
    /// <summary>Lists the entries.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="legend">The legend whose overrides tell the deleted entries, or <see langword="null"/>.</param>
    /// <returns>The entries, without the bands of a surface.</returns>
    public static IReadOnlyList<LegendItem> GetEntries(Chart chart, Legend? legend)
    {
        ArgumentNullException.ThrowIfNull(chart);
        List<LegendItem> entries = [];
        IReadOnlyList<ChartSeries> series = chart.Series;
        if (series.Count == 0)
        {
            return entries;
        }

        ChartGroup first = series[0].Group;
        if (first is ExtendedChartGroup { Layout: ExtendedChartLayout.Waterfall })
        {
            Add(LegendItemSource.WaterfallIncrease, series[0], null, null, "Increase");
            Add(LegendItemSource.WaterfallDecrease, series[0], null, null, "Decrease");
            Add(LegendItemSource.WaterfallTotal, series[0], null, null, "Total");
        }
        else if (first is ExtendedChartGroup { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst })
        {
            if (chart.Data.Categories is { LevelCount: > 0 } categories)
            {
                foreach (CategoryGroup branch in categories.GetGroups(categories.LevelCount - 1))
                {
                    Add(LegendItemSource.Branch, series[0], branch.Start, null, branch.Label ?? string.Empty);
                }
            }
        }
        else if (first is ExtendedChartGroup { Layout: ExtendedChartLayout.RegionMap })
        {
            Add(LegendItemSource.ColorScale, series[0], null, null, string.Empty);
        }
        else if (first.Kind is ChartGroupKind.Surface or ChartGroupKind.Surface3D)
        {
            // The scale of the value axis gives the bands.
        }
        else if (IsPointBased(series))
        {
            int count = series[0].PointCount;
            for (int index = 0; index < count; index++)
            {
                string label = series[0].Categories.GetOrBlank(index).ToString();
                Add(LegendItemSource.Point, series[0], index, null, label.Length > 0 ? label : (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        else
        {
            foreach (ChartSeries item in series)
            {
                Add(LegendItemSource.Series, item, null, null, item.GetEffectiveName());
            }
        }

        foreach (ChartSeries item in series)
        {
            for (int index = 0; index < item.Trendlines.Count; index++)
            {
                Add(LegendItemSource.Trendline, item, null, index, item.Trendlines[index].GetEffectiveName());
            }
        }

        return entries.AsReadOnly();

        void Add(LegendItemSource source, ChartSeries item, int? point, int? trendline, string text)
        {
            int index = entries.Count;
            entries.Add(new LegendItem(index, source, item.Index, point, trendline, text, legend?.OverrideList.Find(index) is { IsDeleted: true }));
        }
    }

    // The points are listed when the only group is of the pie family, and when the only series has a color for each point.
    private static bool IsPointBased(IReadOnlyList<ChartSeries> series)
    {
        ChartGroup group = series[0].Group;
        if (group is ExtendedChartGroup)
        {
            return false;
        }

        if (series.Count == 1)
        {
            return IsPieFamily(group.Kind) || group.VariesColors;
        }

        foreach (ChartSeries item in series)
        {
            if (!ReferenceEquals(item.Group, group))
            {
                return false;
            }
        }

        return IsPieFamily(group.Kind);
    }

    private static bool IsPieFamily(ChartGroupKind kind)
    {
        return kind is ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie;
    }
}
