// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>Finds the color index of series and points, and with it their automatic color (spec 16 section 6.2, FR-CHM-048, FR-CHM-095).</summary>
internal static class AutomaticColorResolver
{
    /// <summary>Counts the color indices in use in a chart: the highest one plus one, over all groups, because the variations spread over them.</summary>
    internal static int CountColors(Chart chart)
    {
        int count = 0;
        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            bool isVaried = VariesByPoint(chart, group);
            foreach (ChartSeries series in group.SeriesList)
            {
                if (!series.IsFiltered)
                {
                    count = Math.Max(count, isVaried ? CountPoints(group, series) : SeriesColorIndex(series) == int.MaxValue ? int.MaxValue : SeriesColorIndex(series) + 1);
                }
            }
        }

        return count;
    }

    /// <summary>Tells whether each point has a color of its own: in the pie family, and in a chart with one series, unless the file turns it off.</summary>
    internal static bool VariesByPoint(Chart chart, ChartGroup group)
    {
        switch (group.Kind)
        {
            case ChartGroupKind.Extended:
                return group is ExtendedChartGroup { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst or ExtendedChartLayout.Waterfall }
                    or ExtendedChartGroup { Layout: ExtendedChartLayout.Funnel, VaryColors: true };
            case ChartGroupKind.Area or ChartGroupKind.Area3D or ChartGroupKind.Surface or ChartGroupKind.Surface3D or ChartGroupKind.Stock:
                return false;
            case ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie:
                return group.VariesColors;
            default:
                return group.VariesColors && IsOnlySeries(chart) && group is not RadarChartGroup { Style: RadarStyle.Filled };
        }
    }

    /// <summary>Gets the color of a series.</summary>
    internal static ColorSpec SeriesColor(ChartAppearance appearance, ChartSeries series)
    {
        return AutomaticChartFormatting.DataColor(appearance.Style, SeriesColorIndex(series), appearance.ColorCount);
    }

    /// <summary>Gets the color of a point. The point after the last one of a pie of pie is the one that stands for the second plot.</summary>
    internal static ColorSpec PointColor(ChartAppearance appearance, ChartSeries series, int point)
    {
        if (appearance.Chart is not { } chart || series.GroupOrNull is not { } group || !VariesByPoint(chart, group))
        {
            return SeriesColor(appearance, series);
        }

        int index = group is ExtendedChartGroup extended ? ExtendedPointIndex(extended, series, point) : point;
        return AutomaticChartFormatting.DataColor(appearance.Style, index, appearance.ColorCount);
    }

    /// <summary>Gets the color of a band of a surface.</summary>
    /// <param name="appearance">The appearance of the chart.</param>
    /// <param name="band">The band, from the lowest one.</param>
    /// <param name="count">The number of bands, which the scale of the value axis gives.</param>
    internal static ColorSpec BandColor(ChartAppearance appearance, int band, int count)
    {
        return AutomaticChartFormatting.DataColor(appearance.Style, band, count);
    }

    /// <summary>Gets the color of a level of a hierarchy: that of its branch, lighter with each level of a sunburst.</summary>
    internal static ColorSpec LevelColor(ExtendedChartLayout layout, ColorSpec branch, int depth)
    {
        for (int i = 0; i < depth && layout == ExtendedChartLayout.Sunburst; i++)
        {
            branch = branch.AddTransform(ColorTransform.LuminanceModulation(Ratio.FromPercent(80))).AddTransform(ColorTransform.LuminanceOffset(Ratio.FromPercent(20)));
        }

        return branch;
    }

    /// <summary>Tells whether a group draws its series as lines, whose automatic color is that of the line.</summary>
    internal static bool IsDrawnAsLines(ChartGroup? group)
    {
        return group is LineChartGroup { Is3D: false } or ScatterChartGroup or StockChartGroup or RadarChartGroup { Style: not RadarStyle.Filled };
    }

    /// <summary>Tells whether a point is a negative value that its series inverts.</summary>
    internal static bool IsInverted(ChartSeries series, int point)
    {
        bool isInverted = series.PointFormatList.Find(point)?.InvertIfNegative ?? series.InvertIfNegative;
        return isInverted && series.GroupOrNull is BarChartGroup or BubbleChartGroup && (series.GroupOrNull is BubbleChartGroup ? series.BubbleSizes : series.Values)?.GetOrBlank(point) is { Kind: ChartValueKind.Number, Number: < 0 };
    }

    private static int SeriesColorIndex(ChartSeries series)
    {
        return series.GroupOrNull is ExtendedChartGroup { Layout: ExtendedChartLayout.Histogram or ExtendedChartLayout.Funnel } ? 0 : series.Index;
    }

    private static int CountPoints(ChartGroup group, ChartSeries series)
    {
        if (group is ExtendedChartGroup { Layout: ExtendedChartLayout.Waterfall })
        {
            return 3;
        }

        return group is ExtendedChartGroup { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst }
            ? Branches(series).Length
            : series.PointCount + (group.Kind == ChartGroupKind.OfPie ? 1 : 0);
    }

    private static int ExtendedPointIndex(ExtendedChartGroup group, ChartSeries series, int point)
    {
        if (group.Layout == ExtendedChartLayout.Waterfall)
        {
            // Increase, decrease, total.
            return series.Subtotals.Contains(point) ? 2 : series.Values.GetOrBlank(point) is { Kind: ChartValueKind.Number, Number: < 0 } ? 1 : 0;
        }

        if (group.Layout is not (ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst))
        {
            return point;
        }

        int branch = Array.BinarySearch(Branches(series), point);
        return Math.Max(branch >= 0 ? branch : ~branch - 1, 0);
    }

    // The first points of the branches at the top of the hierarchy.
    private static int[] Branches(ChartSeries series)
    {
        ChartValueContent content = series.Categories.Content;
        if (content.LevelCount == 0)
        {
            return [];
        }

        List<int> starts = [];
        foreach (int start in content.GetGroupStarts(content.LevelCount - 1))
        {
            if (starts.Count == 0 || starts[^1] != start)
            {
                starts.Add(start);
            }
        }

        return [.. starts];
    }

    private static bool IsOnlySeries(Chart chart)
    {
        IReadOnlyList<ChartSeries> series = chart.Series;
        return series.Count == 1;
    }
}