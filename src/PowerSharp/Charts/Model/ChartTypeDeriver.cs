// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Charts;

/// <summary>Derives the type of a series and of a chart from its elements (spec 16 section 6.4).</summary>
internal static class ChartTypeDeriver
{
    private static readonly EffectiveGroup<Chart, ChartType> s_charts = new("ChartType", Derive);
    private static readonly EffectiveGroup<ChartSeries, ChartType> s_series = new("ChartSeriesType", Derive);

    public static ChartType GetType(Chart chart)
    {
        return s_charts.Get(chart);
    }

    public static ChartType GetType(ChartSeries series)
    {
        return s_series.Get(series);
    }

    private static ChartType Derive(Chart chart)
    {
        IReadOnlyList<ChartSeries> series = chart.Series;
        if (series.Count == 0)
        {
            return ChartType.Unknown;
        }

        ChartType type = GetType(series[0]);
        bool isBar3DOnly = true;
        bool isMixed = false;
        foreach (ChartSeries item in series)
        {
            isBar3DOnly &= item.Group.Kind == ChartGroupKind.Bar3D;
            isMixed |= GetType(item) != type;
        }

        // Shapes that differ within a 3D bar group have no preset.
        return !isMixed ? type : isBar3DOnly && chart.PlotArea.Groups.Count == 1 ? ChartType.Unknown : ChartType.Combination;
    }

    private static ChartType Derive(ChartSeries series)
    {
        return series.GroupOrNull switch
        {
            BarChartGroup { Is3D: false } bar => GetVolumeStock(bar) ?? GetBar(bar),
            BarChartGroup bar => GetBar3D(bar, series.Shape ?? bar.Shape),
            LineChartGroup { Is3D: true } line => line.Grouping == LineGrouping.Standard ? ChartType.Line3D : ChartType.Unknown,
            LineChartGroup line => (HasMarkers(series) ? ChartType.LineWithMarkers : ChartType.Line) + (int)line.Grouping,
            AreaChartGroup area => (area.Is3D ? ChartType.Area3D : ChartType.Area) + (int)area.Grouping,
            PieChartGroup pie => series.Explosion > 0 ? pie.Is3D ? ChartType.ExplodedPie3D : ChartType.ExplodedPie : pie.Is3D ? ChartType.Pie3D : ChartType.Pie,
            DoughnutChartGroup => series.Explosion > 0 ? ChartType.ExplodedDoughnut : ChartType.Doughnut,
            OfPieChartGroup ofPie => ofPie.OfPieType == OfPieType.Pie ? ChartType.PieOfPie : ChartType.BarOfPie,
            RadarChartGroup radar => radar.Style == RadarStyle.Filled ? ChartType.FilledRadar : HasMarkers(series) ? ChartType.RadarWithMarkers : ChartType.Radar,
            ScatterChartGroup => GetScatter(series),
            StockChartGroup stock => GetVolumeStock(stock) ?? GetStock(stock),
            SurfaceChartGroup surface => surface.Is3D
                ? surface.Wireframe ? ChartType.WireframeSurface3D : ChartType.Surface3D
                : surface.Wireframe ? ChartType.WireframeContour : ChartType.Contour,
            BubbleChartGroup bubble => bubble.Bubble3D || series.Bubble3D ? ChartType.BubbleWith3D : ChartType.Bubble,
            ExtendedChartGroup extended => GetType(extended.Layout),
            _ => ChartType.Unknown,
        };
    }

    private static ChartType GetBar(BarChartGroup bar)
    {
        ChartType first = bar.Direction == BarDirection.Column ? ChartType.ClusteredColumn : ChartType.ClusteredBar;

        // A 2D group that says standard is drawn as clustered.
        return bar.Grouping == BarGrouping.Standard ? first : first + (int)bar.Grouping;
    }

    private static ChartType GetBar3D(BarChartGroup bar, BarShape shape)
    {
        bool isColumn = bar.Direction == BarDirection.Column;
        if (!isColumn && bar.Grouping == BarGrouping.Standard)
        {
            return ChartType.Unknown;
        }

        ChartType first = shape switch
        {
            BarShape.Cylinder => isColumn ? ChartType.ClusteredCylinder : ChartType.ClusteredHorizontalCylinder,
            BarShape.Cone or BarShape.ConeToMax => isColumn ? ChartType.ClusteredCone : ChartType.ClusteredHorizontalCone,
            BarShape.Pyramid or BarShape.PyramidToMax => isColumn ? ChartType.ClusteredPyramid : ChartType.ClusteredHorizontalPyramid,
            _ => isColumn ? ChartType.ClusteredColumn3D : ChartType.ClusteredBar3D,
        };
        return first + (int)bar.Grouping;
    }

    private static ChartType GetScatter(ChartSeries series)
    {
        bool hasMarkers = HasMarkers(series);
        bool hasLines = series.Format.Line is not { Fill: NoFill };
        return (hasLines, hasMarkers, series.Smooth) switch
        {
            (false, true, _) => ChartType.ScatterWithMarkers,
            (true, true, false) => ChartType.ScatterWithStraightLinesAndMarkers,
            (true, false, false) => ChartType.ScatterWithStraightLines,
            (true, true, true) => ChartType.ScatterWithSmoothLinesAndMarkers,
            (true, false, true) => ChartType.ScatterWithSmoothLines,
            _ => ChartType.Unknown,
        };
    }

    private static ChartType GetStock(StockChartGroup stock)
    {
        return stock.Series.Count switch
        {
            3 => ChartType.HighLowClose,
            4 => ChartType.OpenHighLowClose,
            _ => ChartType.Unknown,
        };
    }

    // One clustered column group for the volume and one stock group are one type.
    private static ChartType? GetVolumeStock(ChartGroup group)
    {
        if (group.Parent is not PlotArea { Groups: [var first, var second] })
        {
            return null;
        }

        StockChartGroup? stock = first as StockChartGroup ?? second as StockChartGroup;
        BarChartGroup? volume = first as BarChartGroup ?? second as BarChartGroup;
        return stock is null || volume is not { Is3D: false, Direction: BarDirection.Column, Grouping: BarGrouping.Clustered }
            ? null
            : GetStock(stock) switch
            {
                ChartType.HighLowClose => ChartType.VolumeHighLowClose,
                ChartType.OpenHighLowClose => ChartType.VolumeOpenHighLowClose,
                _ => null,
            };
    }

    // The flags of the groups do not decide whether markers are drawn (measured, docs/notes/chart-observations.md).
    private static bool HasMarkers(ChartSeries series)
    {
        return series.Marker is not { Symbol: MarkerSymbol.None };
    }

    /// <summary>Gets the type of an extended chart.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The type.</returns>
    public static ChartType GetType(ExtendedChartLayout layout)
    {
        return layout switch
        {
            ExtendedChartLayout.Treemap => ChartType.Treemap,
            ExtendedChartLayout.Sunburst => ChartType.Sunburst,
            ExtendedChartLayout.Histogram => ChartType.Histogram,
            ExtendedChartLayout.Pareto => ChartType.Pareto,
            ExtendedChartLayout.BoxWhisker => ChartType.BoxAndWhisker,
            ExtendedChartLayout.Waterfall => ChartType.Waterfall,
            ExtendedChartLayout.Funnel => ChartType.Funnel,
            ExtendedChartLayout.RegionMap => ChartType.RegionMap,
            _ => ChartType.Unknown,
        };
    }

    /// <summary>Tells whether a type is one of the extended charts.</summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> for those of [MS-ODRAWXML].</returns>
    public static bool IsExtended(ChartType type)
    {
        return type is ChartType.Treemap or ChartType.Sunburst or ChartType.Histogram or ChartType.Pareto or ChartType.BoxAndWhisker or ChartType.Waterfall or ChartType.Funnel or ChartType.RegionMap;
    }
}
