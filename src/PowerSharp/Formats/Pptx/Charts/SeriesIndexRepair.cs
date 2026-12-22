// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Gives every series of a chart an index and an order of its own (SR-CHM-035, FR-CHM-041): the first series that has a value keeps it. A later one gets the smallest index that no series has, or the largest order plus one, in
/// the order of the file.
/// </summary>
internal static class SeriesIndexRepair
{
    /// <summary>Repairs the series of a plot area that was read, with PS1603 for each change.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="plotArea">The plot area.</param>
    public static void Repair(ChartReadContext content, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plotArea);
        ChartSeries[] all = [.. plotArea.GroupList.SelectMany(static group => group.SeriesList)];
        var declared = new HashSet<int>(all.Select(static series => series.Index)) { SeriesReader.Missing };
        long largest = all.Length == 0 ? 0 : all.Max(static series => (long)series.Order);
        var indices = new HashSet<int> { SeriesReader.Missing };
        var orders = new HashSet<int> { SeriesReader.Missing };
        int next = 0;
        for (int i = 0; i < all.Length; i++)
        {
            ChartSeries series = all[i];
            if (!indices.Add(series.Index))
            {
                while (!declared.Add(next))
                {
                    next++;
                }

                series.SetIndex(next);
                _ = indices.Add(next);
                Report(content, i, "c:idx");
            }

            if (!orders.Add(series.Order))
            {
                // Past the largest number the smallest free one is as good.
                largest = largest < int.MaxValue ? largest + 1 : FindFree(orders);
                series.Order = (int)largest;
                _ = orders.Add(series.Order);
                Report(content, i, "c:order");
            }
        }
    }

    private static int FindFree(HashSet<int> orders)
    {
        int free = 0;
        while (orders.Contains(free))
        {
            free++;
        }

        return free;
    }

    private static void Report(ChartReadContext content, int position, string element)
    {
        content.Report(ChartDiagnostics.DuplicateSeriesIndex, string.Create(CultureInfo.InvariantCulture, $"{PlotAreaReader.Path}/*/c:ser[{position + 1}]/{element}"));
    }
}
