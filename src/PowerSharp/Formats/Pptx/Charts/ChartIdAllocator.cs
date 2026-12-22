// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Gives new series and axes their numbers (SR-CHM-134).</summary>
internal static class ChartIdAllocator
{
    /// <summary>Gets the index of a new series: the smallest one that no series of the chart has.</summary>
    /// <param name="plotArea">The plot area.</param>
    /// <returns>The index.</returns>
    public static int GetSeriesIndex(PlotArea plotArea)
    {
        var used = Series(plotArea).Select(static series => series.Index).ToHashSet();
        int index = 0;
        while (used.Contains(index))
        {
            index++;
        }

        return index;
    }

    /// <summary>Gets the plot order of a new series: behind every other one of the chart.</summary>
    /// <param name="plotArea">The plot area.</param>
    /// <returns>The order.</returns>
    public static int GetSeriesOrder(PlotArea plotArea)
    {
        // The largest order of a file can be the largest integer; the new series then shares it, and lies behind by its place.
        int largest = Series(plotArea).Select(static series => series.Order).DefaultIfEmpty(-1).Max();
        return largest == int.MaxValue ? largest : largest + 1;
    }

    /// <summary>Gets the ID of a new axis: the largest one of the chart plus one, or 1 for the first axis.</summary>
    /// <param name="plotArea">The plot area.</param>
    /// <returns>The ID.</returns>
    public static uint GetAxisId(PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(plotArea);
        HashSet<uint> used = [.. plotArea.AxisList.Select(static axis => axis.Id), .. plotArea.GroupList.SelectMany(static group => group.AxisIds)];
        uint id = used.Count == 0 ? 0 : used.Max();
        if (id < uint.MaxValue)
        {
            return id + 1;
        }

        // No larger one is left: the smallest one that is free.
        id = 1;
        while (used.Contains(id))
        {
            id++;
        }

        return id;
    }

    private static IEnumerable<ChartSeries> Series(PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(plotArea);
        return plotArea.GroupList.SelectMany(static group => group.SeriesList);
    }
}
