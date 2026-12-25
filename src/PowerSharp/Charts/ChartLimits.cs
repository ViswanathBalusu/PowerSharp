// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Charts;

/// <summary>The limits of spec 16 section 8.3 for edits. The readers check the same limits of a file, and do not read a chart that passes one.</summary>
internal static class ChartLimits
{
    /// <summary>Checks a chart after an edit; a limit that is passed throws, so that the edit is taken back.</summary>
    public static void Check(Chart chart)
    {
        ResourceLimits limits = Of(chart);
        int series = 0;
        long points = 0;
        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            foreach (ChartSeries item in group.SeriesList)
            {
                series++;
                Require(chart, LimitIds.MaxChartSeries, limits.MaxChartSeries, series);
                CheckText(chart, limits, item.Name.PlainText);
                int longest = 0;
                foreach (ChartValues values in ChartReferences.GetDimensions(item))
                {
                    Require(chart, LimitIds.MaxChartDimensionPoints, limits.MaxChartDimensionPoints, values.PointCount);
                    longest = Math.Max(longest, values.PointCount);
                }

                points += longest;
                Require(chart, LimitIds.MaxChartDataPoints, limits.MaxChartDataPoints, points);
                CheckLabels(chart, limits, item.Categories);
            }
        }
    }

    /// <summary>Checks the number of category levels before they are written.</summary>
    public static void CheckLevels(Chart chart, int levels)
    {
        Require(chart, LimitIds.MaxChartHierarchyLevels, Of(chart).MaxChartHierarchyLevels, levels);
    }

    /// <summary>Checks the number of user shapes before another one joins them.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="shapes">The number with the new ones, those in groups included.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for those of the presentation of the chart.</param>
    public static void CheckUserShapes(Chart chart, int shapes, ResourceLimits? limits = null)
    {
        Require(chart, LimitIds.MaxChartUserShapes, (limits ?? Of(chart)).MaxChartUserShapes, shapes);
    }

    private static void CheckLabels(Chart chart, ResourceLimits limits, ChartValues categories)
    {
        if (categories.IsNumeric)
        {
            return;
        }

        for (int level = 0; level < categories.LevelCount; level++)
        {
            for (int i = 0; i < categories.PointCount; i++)
            {
                CheckText(chart, limits, categories.GetValue(i, level).Text);
            }
        }
    }

    private static void CheckText(Chart chart, ResourceLimits limits, string? text)
    {
        if (text is not null)
        {
            Require(chart, LimitIds.MaxChartCacheTextLength, limits.MaxChartCacheTextLength, text.Length);
        }
    }

    /// <summary>Gets the limits of the presentation of a chart, or the defaults for a chart that is in none.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The limits.</returns>
    public static ResourceLimits Of(Chart chart)
    {
        return chart.Presentation?.Slides.Limits ?? ResourceLimits.Server;
    }

    private static void Require(Chart chart, LimitId id, long limit, long value)
    {
        if (value > limit)
        {
            chart.Data.Reporter.ThrowLimitExceeded(id, limit, value);
        }
    }
}
