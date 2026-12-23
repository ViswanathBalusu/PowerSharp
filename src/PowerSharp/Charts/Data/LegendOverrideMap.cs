// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>Keeps the overrides of legend entries with their series, trendline or point while series and points move (FR-CHM-046, spec 16 section 6.6).</summary>
internal sealed class LegendOverrideMap
{
    private readonly Chart _chart;
    private readonly List<Key>? _before;

    private LegendOverrideMap(Chart chart)
    {
        _chart = chart;
        _before = chart.Legend is { } legend && legend.OverrideList.All.Count > 0 ? GetKeys(chart, legend) : null;
    }

    /// <summary>Remembers what the overrides belong to. Call it before the change.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The map.</returns>
    public static LegendOverrideMap Capture(Chart chart)
    {
        return new LegendOverrideMap(chart);
    }

    /// <summary>Puts the overrides to the new places. One whose target is gone is dropped; one that had no target stays.</summary>
    /// <param name="movePoint">Gives the new index of a point, or <see langword="null"/> when it is gone.</param>
    public void Apply(Func<int, int?>? movePoint = null)
    {
        if (_before is null || _chart.Legend is not { } legend)
        {
            return;
        }

        List<Key> after = GetKeys(_chart, legend);
        legend.OverrideList.Rekey(
            index =>
            {
                if (index >= _before.Count)
                {
                    return index;
                }

                Key key = _before[(int)index];
                if (key.Point is { } point && movePoint is not null)
                {
                    if (movePoint(point) is not { } moved)
                    {
                        return null;
                    }

                    key = key with { Point = moved };
                }

                int found = after.IndexOf(key);
                return found < 0 ? null : found;
            },
            static (entry, index) => entry.LoadIndex((int)index));
    }

    private static List<Key> GetKeys(Chart chart, Legend legend)
    {
        List<Key> keys = [];
        int bands = 0;
        foreach (LegendItem item in LegendEntryEnumerator.GetEntries(chart, legend))
        {
            // The points of a chart with one series stay the entries when another series becomes the first one.
            int? series = item.Source == LegendItemSource.Point ? null : item.SeriesIndex;
            keys.Add(new Key(item.Source, series, item.PointIndex, item.TrendlineIndex, item.Source == LegendItemSource.SurfaceBand ? bands++ : 0));
        }

        return keys;
    }

    private readonly record struct Key(LegendItemSource Source, int? Series, int? Point, int? Trendline, int Band);
}
