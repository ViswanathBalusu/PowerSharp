// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>Tells what the chart types have and allow (FR-CHM-380 to FR-CHM-382).</summary>
public static class ChartTypes
{
    private static readonly ChartTypeTraits[] s_traits = [.. Enum.GetValues<ChartType>().Select(Create)];

    /// <summary>Gets every type: the 81 presets, <see cref="ChartType.Combination"/> and <see cref="ChartType.Unknown"/>.</summary>
    public static IReadOnlyList<ChartType> All { get; } = Array.AsReadOnly(Enum.GetValues<ChartType>());

    /// <summary>Gets the traits of a type. The call allocates nothing.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The traits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a type.</exception>
    public static ChartTypeTraits GetTraits(ChartType type)
    {
        return (uint)type < (uint)s_traits.Length ? s_traits[(int)type] : throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not a member of ChartType.");
    }

    /// <summary>Tells whether a series of a type can be added to a chart (FR-CHM-246). The chart is not changed.</summary>
    /// <param name="existing">The chart.</param>
    /// <param name="requested">The type of the series.</param>
    /// <param name="axisGroup">The axes that the series is to be on.</param>
    /// <returns><see langword="true"/> when the combination is allowed; <see langword="false"/> also for <see cref="ChartType.Combination"/> and <see cref="ChartType.Unknown"/>, which are no types of a series.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requested"/> or <paramref name="axisGroup"/> is not a member of its enumeration.</exception>
    public static bool CanCombine(Chart existing, ChartType requested, AxisGroup axisGroup = AxisGroup.Primary)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ModelProperty.ThrowIfUndefined(requested, nameof(requested));
        ModelProperty.ThrowIfUndefined(axisGroup, nameof(axisGroup));
        return ChartPresets.Find(requested) is { HasVolume: false } preset && ChartCombinationRules.Find([.. existing.PlotArea.GroupList], preset.CreateGroup(), axisGroup) is null;
    }

    private static ChartTypeTraits Create(ChartType type)
    {
        if (ChartPresets.Find(type) is not { } preset)
        {
            return new ChartTypeTraits(
                type, ChartFamily.Combination, default, false, false, false, false, true, true, false, false, false, false, false, false, false, false, false, type == ChartType.Combination, false, false,
                type == ChartType.Combination ? 2 : 0, int.MaxValue, []);
        }

        ChartGroupKind kind = preset.Kind;
        bool isStacked = preset.BarGrouping is BarGrouping.Stacked or BarGrouping.PercentStacked || preset.LineGrouping is LineGrouping.Stacked or LineGrouping.PercentStacked;
        ChartSeriesFeatures features = ChartKindCapabilities.GetFeatures(kind, isStacked);
        ImmutableArray<DataLabelPosition> positions = ChartKindCapabilities.GetLabelPositions(kind, isStacked);
        bool isXy = kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        bool isHierarchy = preset.Layout is ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst;
        (int minimum, int maximum) = GetSeriesLimits(preset);
        return new ChartTypeTraits(
            type,
            GetFamily(preset),
            kind,
            kind is ChartGroupKind.Bar3D or ChartGroupKind.Line3D or ChartGroupKind.Area3D or ChartGroupKind.Pie3D or ChartGroupKind.Surface3D,
            isStacked,
            preset.BarGrouping == BarGrouping.PercentStacked || preset.LineGrouping == LineGrouping.PercentStacked,
            preset.Direction == BarDirection.Bar || preset.Layout == ExtendedChartLayout.Funnel,
            preset.HasAxes,
            !isXy && preset.Layout is not (ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto),
            isXy,
            isXy,
            kind == ChartGroupKind.Bubble,
            isHierarchy,
            features.HasFlag(ChartSeriesFeatures.Trendlines),
            features.HasFlag(ChartSeriesFeatures.ErrorBarsX),
            features.HasFlag(ChartSeriesFeatures.ErrorBarsY),
            features.HasFlag(ChartSeriesFeatures.Marker),
            features.HasFlag(ChartSeriesFeatures.DataTable),
            features.HasFlag(ChartSeriesFeatures.SecondaryAxis),
            !positions.IsEmpty,
            kind == ChartGroupKind.Extended,
            minimum,
            maximum,
            positions);
    }

    private static (int Minimum, int Maximum) GetSeriesLimits(ChartPreset preset)
    {
        return preset switch
        {
            { StockSeries: > 0 } => (preset.StockSeries + (preset.HasVolume ? 1 : 0), preset.StockSeries + (preset.HasVolume ? 1 : 0)),
            { Kind: ChartGroupKind.Surface or ChartGroupKind.Surface3D } => (2, int.MaxValue),
            { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst or ExtendedChartLayout.Waterfall or ExtendedChartLayout.Funnel or ExtendedChartLayout.RegionMap } => (1, 1),
            { Kind: ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.OfPie } => (1, 1),
            _ => (1, int.MaxValue),
        };
    }

    private static ChartFamily GetFamily(ChartPreset preset)
    {
        return preset.Kind switch
        {
            ChartGroupKind.Bar or ChartGroupKind.Bar3D => preset.Direction == BarDirection.Bar ? ChartFamily.Bar : ChartFamily.Column,
            ChartGroupKind.Line or ChartGroupKind.Line3D => ChartFamily.Line,
            ChartGroupKind.Area or ChartGroupKind.Area3D => ChartFamily.Area,
            ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.OfPie => ChartFamily.Pie,
            ChartGroupKind.Doughnut => ChartFamily.Doughnut,
            ChartGroupKind.Radar => ChartFamily.Radar,
            ChartGroupKind.Scatter => ChartFamily.Scatter,
            ChartGroupKind.Stock => ChartFamily.Stock,
            ChartGroupKind.Surface or ChartGroupKind.Surface3D => ChartFamily.Surface,
            ChartGroupKind.Bubble => ChartFamily.Bubble,
            _ => preset.Layout switch
            {
                ExtendedChartLayout.Treemap => ChartFamily.Treemap,
                ExtendedChartLayout.Sunburst => ChartFamily.Sunburst,
                ExtendedChartLayout.Histogram => ChartFamily.Histogram,
                ExtendedChartLayout.Pareto => ChartFamily.Pareto,
                ExtendedChartLayout.BoxWhisker => ChartFamily.BoxWhisker,
                ExtendedChartLayout.Waterfall => ChartFamily.Waterfall,
                ExtendedChartLayout.Funnel => ChartFamily.Funnel,
                _ => ChartFamily.RegionMap,
            },
        };
    }
}
