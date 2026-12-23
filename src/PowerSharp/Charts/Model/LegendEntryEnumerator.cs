// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>Lists the entries of a legend with what they stand for (spec 16 section 6.6), so that overrides can follow their series, points and trendlines when those move.</summary>
internal static class LegendEntryEnumerator
{
    /// <summary>Lists the entries.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="legend">The legend whose overrides tell the deleted entries, or <see langword="null"/>.</param>
    /// <param name="bands">The bands that the rendering computed for a surface, or <see langword="null"/> for those that the value axis declares.</param>
    /// <returns>The entries, without the bands of a surface.</returns>
    public static IReadOnlyList<LegendItem> GetEntries(Chart chart, Legend? legend, SurfaceBands? bands = null)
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
            AddBands(series[0], bands ?? FindDeclaredBands(first));
        }
        else if (IsPointBased(series))
        {
            // The longest series of a doughnut decides how many there are; the first one names them.
            int count = 0;
            foreach (ChartSeries item in series)
            {
                count = Math.Max(count, item.PointCount);
            }

            for (int index = 0; index < count; index++)
            {
                Add(LegendItemSource.Point, series[0], index, null, LegendEntryTexts.GetCategory(chart, series[0], index));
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

        void AddBands(ChartSeries item, SurfaceBands? scale)
        {
            if (scale is not { Count: > 0 } known)
            {
                return;
            }

            var code = NumberFormatCode.Parse(GetValueFormat(item));
            for (int index = 0; index < known.Count; index++)
            {
                Add(LegendItemSource.SurfaceBand, item, null, null, Text(known.GetBound(index)) + "-" + Text(known.GetBound(index + 1)));
            }

            string Text(double value)
            {
                return NumberFormatter.Format(value, code, LegendEntryTexts.ContextOf(chart)).Text;
            }
        }

        void Add(LegendItemSource source, ChartSeries item, int? point, int? trendline, string text)
        {
            int index = entries.Count;
            entries.Add(new LegendItem(index, source, item.Index, point, trendline, text, legend?.OverrideList.Find(index) is { IsDeleted: true }));
        }
    }

    /// <summary>Gets the bands of a surface whose value axis declares its scale.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The bands, or <see langword="null"/> when the scale is automatic in part, or logarithmic.</returns>
    public static SurfaceBands? FindDeclaredBands(ChartGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return FindValueAxis(group) is { MajorUnit: { } unit, Scaling: { Minimum: { } minimum, Maximum: { } maximum, LogBase: null } } ? new SurfaceBands(minimum, maximum, unit) : null;
    }

    private static ChartAxis? FindValueAxis(ChartGroup group)
    {
        foreach (ChartAxis axis in group.Axes)
        {
            if (axis.Kind == AxisKind.Value)
            {
                return axis;
            }
        }

        return null;
    }

    private static string GetValueFormat(ChartSeries series)
    {
        return FindValueAxis(series.Group)?.NumberFormat is { SourceLinked: false } format ? format.FormatCode : series.Values.FormatCode ?? "General";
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
            return ChartKindCapabilities.IsPieFamily(group.Kind) || (group.ChartOrNull is { } chart && AutomaticColorResolver.VariesByPoint(chart, group));
        }

        foreach (ChartSeries item in series)
        {
            if (!ReferenceEquals(item.Group, group))
            {
                return false;
            }
        }

        return ChartKindCapabilities.IsPieFamily(group.Kind);
    }
}

/// <summary>The bands of a surface: from the minimum of the value axis, one for each major unit (spec 17 section 6.9.10).</summary>
/// <param name="Minimum">The minimum of the axis.</param>
/// <param name="Maximum">The maximum of the axis.</param>
/// <param name="MajorUnit">The major unit.</param>
/// <param name="IsLogarithmic">Whether the unit is the factor between two bands of a logarithmic axis.</param>
internal readonly record struct SurfaceBands(double Minimum, double Maximum, double MajorUnit, bool IsLogarithmic = false)
{
    // A legend with more entries shows nothing, and a file can ask for any number.
    private const int MaxCount = 1000;

    /// <summary>Gets the number of bands, or 0 when the scale has none or too many.</summary>
    public int Count
    {
        get
        {
            // A last band that is only the rounding of the division is none.
            double count = Math.Ceiling((IsLogarithmic ? DeterministicMath.Log(Maximum / Minimum) / DeterministicMath.Log(MajorUnit) : (Maximum - Minimum) / MajorUnit) - 1e-9);
            return count is > 0 and <= MaxCount ? (int)count : 0;
        }
    }

    /// <summary>Gets where a band starts, which is where the one before it ends.</summary>
    /// <param name="index">The index of the band.</param>
    /// <returns>The value.</returns>
    public double GetBound(int index)
    {
        return index >= Count ? Maximum : IsLogarithmic ? Minimum * DeterministicMath.Pow(MajorUnit, index) : Minimum + (index * MajorUnit);
    }
}
