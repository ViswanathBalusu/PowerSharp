// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Finds the renderer of a chart kind (T17.01.02, FR-CHR-005, FR-CHR-006). Every kind is listed here once, without reflection.</summary>
internal static class ChartFamilyTable
{
    private static readonly HistogramFamilyRenderer s_histogram = new();
    private static readonly ParetoFamilyRenderer s_pareto = new();

    // In the order of ChartGroupKind, without Extended.
    private static readonly IChartFamilyRenderer[] s_kinds =
    [
        new BarFamilyRenderer(), new Bar3DFamilyRenderer(), new LineFamilyRenderer(), new Line3DFamilyRenderer(), new AreaFamilyRenderer(), new Area3DFamilyRenderer(),
        new PieFamilyRenderer(), new Pie3DFamilyRenderer(), new DoughnutFamilyRenderer(), new OfPieFamilyRenderer(), new RadarFamilyRenderer(), new ScatterFamilyRenderer(),
        new StockFamilyRenderer(), new ContourFamilyRenderer(), new Surface3DFamilyRenderer(), new BubbleFamilyRenderer(),
    ];

    // In the order of ExtendedChartLayout.
    private static readonly IChartFamilyRenderer[] s_layouts =
    [
        new TreemapFamilyRenderer(), new SunburstFamilyRenderer(), s_histogram, s_pareto,
        new BoxWhiskerFamilyRenderer(), new WaterfallFamilyRenderer(), new FunnelFamilyRenderer(), new RegionMapFamilyRenderer(),
    ];

    /// <summary>Gets the renderer of a group, or <see langword="null"/> when its kind is unknown (PS1705).</summary>
    internal static IChartFamilyRenderer? Find(ChartGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group is ExtendedChartGroup extended ? Find(extended.Layout) : Find(group.Kind);
    }

    /// <summary>Gets the renderer of a kind; <see cref="ChartGroupKind.Extended"/> has none, as its layout decides.</summary>
    internal static IChartFamilyRenderer? Find(ChartGroupKind kind)
    {
        return (int)kind >= 0 && (int)kind < s_kinds.Length ? s_kinds[(int)kind] : null;
    }

    internal static IChartFamilyRenderer? Find(ExtendedChartLayout layout)
    {
        return (int)layout >= 0 && (int)layout < s_layouts.Length ? s_layouts[(int)layout] : null;
    }

    /// <summary>Gets the renderer of a layout by its name in the file (<c>cx:series/@layoutId</c>).</summary>
    internal static IChartFamilyRenderer? Find(string layoutId)
    {
        return layoutId switch
        {
            "treemap" => Find(ExtendedChartLayout.Treemap),
            "sunburst" => Find(ExtendedChartLayout.Sunburst),
            "clusteredColumn" => s_histogram,
            "paretoLine" => s_pareto,
            "boxWhisker" => Find(ExtendedChartLayout.BoxWhisker),
            "waterfall" => Find(ExtendedChartLayout.Waterfall),
            "funnel" => Find(ExtendedChartLayout.Funnel),
            "regionMap" => Find(ExtendedChartLayout.RegionMap),
            _ => null,
        };
    }
}
