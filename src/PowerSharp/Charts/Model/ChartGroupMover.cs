// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>Moves series between groups. Groups and axes come and go with their series (FR-CHM-032, FR-CHM-047).</summary>
internal static class ChartGroupMover
{
    /// <summary>Moves a series to a group of a kind and axis group.</summary>
    /// <param name="series">The series.</param>
    /// <param name="prototype">A group as the series needs it, which is used when there is none to join.</param>
    /// <param name="type">The type that was asked for.</param>
    /// <param name="axisGroup">The axes.</param>
    public static void Move(ChartSeries series, ChartGroup prototype, ChartType type, AxisGroup axisGroup)
    {
        Chart chart = series.Chart;
        PlotArea plotArea = chart.PlotArea;
        ChartGroup source = series.Group;
        bool isAlone = source.SeriesList.Count == 1;
        List<ChartGroup> staying = [.. plotArea.GroupList.Where(group => !isAlone || !ReferenceEquals(group, source))];
        ChartCombinationRules.Require(chart, staying, prototype, type, axisGroup);
        ChartGroup? target = source.AxisGroup == axisGroup && ChartCombinationRules.CanJoin(source, prototype) ? source : FindTarget(staying, prototype, axisGroup);
        if (ReferenceEquals(target, source))
        {
            return;
        }

        target ??= Attach(plotArea, staying, prototype, axisGroup, isAlone && source.AxisGroup == axisGroup ? source : null);
        ChartSeriesAdapter.Adapt(series, target, null);
        _ = source.SeriesList.DetachItem(series);
        target.SeriesList.AttachLast(series);
        RemoveIfEmpty(plotArea, source);
    }

    /// <summary>Gets the group for a new series.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="type">The type of the series.</param>
    /// <param name="axisGroup">The axes.</param>
    /// <returns>The group, which is in the chart.</returns>
    public static ChartGroup FindOrCreate(Chart chart, ChartType type, AxisGroup axisGroup)
    {
        ChartGroup prototype = RequireSeriesPreset(type).CreateGroup();
        List<ChartGroup> existing = [.. chart.PlotArea.GroupList];
        ChartCombinationRules.Require(chart, existing, prototype, type, axisGroup);
        return FindTarget(existing, prototype, axisGroup) ?? Attach(chart.PlotArea, existing, prototype, axisGroup, null);
    }

    /// <summary>Gets the configuration of a type that a single series can have.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The configuration.</returns>
    /// <exception cref="ArgumentException">The type is one of whole charts.</exception>
    public static ChartPreset RequireSeriesPreset(ChartType type)
    {
        ModelProperty.ThrowIfUndefined(type, nameof(type));
        return ChartPresets.Find(type) is { HasVolume: false } preset ? preset : throw new ArgumentException("A series cannot have the type " + type + ".", nameof(type));
    }

    /// <summary>Removes a group that has no series any more, and the axes that no other group uses. Groups that are left on the secondary axes go to the primary ones.</summary>
    /// <param name="plotArea">The plot area.</param>
    /// <param name="group">The group.</param>
    public static void RemoveIfEmpty(PlotArea plotArea, ChartGroup group)
    {
        if (group.SeriesList.Count > 0)
        {
            return;
        }

        ImmutableArray<uint> own = group.AxisIds;
        bool wasPrimary = own.Length >= 2 && group.AxisGroup == AxisGroup.Primary;
        _ = plotArea.GroupList.DetachItem(group);
        List<ChartGroup> left = [.. plotArea.GroupList.Where(static other => other.AxisIds.Length >= 2)];
        if (wasPrimary && left.Count > 0 && !left.Any(other => other.AxisIds.Contains(own[0])) && left.All(other => HasSameKinds(plotArea, own, other.AxisIds)))
        {
            foreach (ChartGroup other in left)
            {
                other.AxisIds = [own[0], own[1]];
            }
        }

        RemoveUnusedAxes(plotArea);
    }

    public static void RemoveUnusedAxes(PlotArea plotArea)
    {
        foreach (ChartAxis axis in plotArea.AxisList.ToArray())
        {
            if (!plotArea.GroupList.Any(group => group.AxisIds.Contains(axis.Id)))
            {
                _ = plotArea.AxisList.DetachItem(axis);
            }
        }
    }

    private static ChartGroup? FindTarget(List<ChartGroup> groups, ChartGroup prototype, AxisGroup axisGroup)
    {
        return groups.FirstOrDefault(group => group.AxisGroup == axisGroup && ChartCombinationRules.CanJoin(group, prototype));
    }

    // The first group with axes in the list has the primary ones, so a primary group goes before the secondary ones.
    private static ChartGroup Attach(PlotArea plotArea, List<ChartGroup> staying, ChartGroup group, AxisGroup axisGroup, ChartGroup? replaced)
    {
        ChartGroup? beside = staying.FirstOrDefault(other => other.AxisGroup == axisGroup && other.AxisIds.Length >= 2);
        ChartGroup? secondary = staying.FirstOrDefault(static other => other.AxisGroup == AxisGroup.Secondary);
        var preset = new ChartPreset(ChartType.Unknown, group.Kind)
        {
            Direction = (group as BarChartGroup)?.Direction,
            BarGrouping = (group as BarChartGroup)?.Grouping,
            LineGrouping = (group as LineChartGroup)?.Grouping ?? (group as AreaChartGroup)?.Grouping,
            Layout = (group as ExtendedChartGroup)?.Layout,
        };
        if (!preset.HasAxes)
        {
            group.AxisIds = [];
        }
        else if (beside is not null)
        {
            group.AxisIds = [.. beside.AxisIds.Take(2)];
        }
        else if (axisGroup == AxisGroup.Secondary)
        {
            group.AxisIds = SecondaryAxisBuilder.Create(plotArea, group);
        }
        else
        {
            group.AxisIds = Reuse(plotArea, replaced?.AxisIds ?? [], preset) ?? ChartPresets.AddAxes(plotArea, preset);
        }

        int index = axisGroup == AxisGroup.Primary && secondary is not null ? plotArea.GroupList.IndexOf(secondary) : plotArea.GroupList.Count;
        plotArea.GroupList.AttachAt(index, group);
        return group;
    }

    /// <summary>Lets a group take over the axes of another one, which keep their formats.</summary>
    /// <param name="plotArea">The plot area.</param>
    /// <param name="ids">The IDs of the axes.</param>
    /// <param name="preset">The configuration of the group.</param>
    /// <returns>The IDs for the group, or <see langword="null"/> when the axes are not of the kinds that it needs.</returns>
    public static ImmutableArray<uint>? Reuse(PlotArea plotArea, ImmutableArray<uint> ids, ChartPreset preset)
    {
        if (ids.Length < 2 || plotArea.FindAxis(ids[0]) is not { } category || plotArea.FindAxis(ids[1]) is not { } value)
        {
            return null;
        }

        if (value.Kind is AxisKind.Category or AxisKind.Date)
        {
            (category, value) = (value, category);
        }

        if (value.Kind != AxisKind.Value || category.Kind == AxisKind.Value != preset.IsXy || category.Kind == AxisKind.Series)
        {
            return null;
        }

        ChartPresets.SetSides(category, value, preset);
        return preset.HasSeriesAxis
            ? [category.Id, value.Id, ids.Length > 2 && plotArea.FindAxis(ids[2]) is not null ? ids[2] : ChartPresets.AddSeriesAxis(plotArea, category.Id)]
            : [category.Id, value.Id];
    }

    private static bool HasSameKinds(PlotArea plotArea, ImmutableArray<uint> one, ImmutableArray<uint> other)
    {
        for (int index = 0; index < 2; index++)
        {
            if (plotArea.FindAxis(one[index]) is not { } left || plotArea.FindAxis(other[index]) is not { } right || left.Kind == AxisKind.Value != (right.Kind == AxisKind.Value))
            {
                return false;
            }
        }

        return true;
    }
}
