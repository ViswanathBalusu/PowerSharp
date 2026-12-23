// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>The layouts of a series of an extended chart (<c>cx:series@layoutId</c>).</summary>
public enum ExtendedSeriesLayout
{
    /// <summary>The columns of a histogram or a Pareto chart (<c>clusteredColumn</c>).</summary>
    ClusteredColumn = 0,

    /// <summary>The line of a Pareto chart (<c>paretoLine</c>).</summary>
    ParetoLine = 1,

    /// <summary>A box-and-whisker chart (<c>boxWhisker</c>).</summary>
    BoxWhisker = 2,

    /// <summary>A funnel (<c>funnel</c>).</summary>
    Funnel = 3,

    /// <summary>A map (<c>regionMap</c>).</summary>
    RegionMap = 4,

    /// <summary>A sunburst (<c>sunburst</c>).</summary>
    Sunburst = 5,

    /// <summary>A treemap (<c>treemap</c>).</summary>
    Treemap = 6,

    /// <summary>A waterfall (<c>waterfall</c>).</summary>
    Waterfall = 7,
}

/// <summary>The settings that a series of an extended chart has for its layout (<c>cx:layoutPr</c>). <see cref="ChartSeries.Extended"/> gives them.</summary>
[ModelHierarchy]
public abstract class ExtendedSeriesSettings : ChartElement
{
    private protected ExtendedSeriesSettings()
    {
    }

    /// <summary>Gets the layout of the series.</summary>
    public abstract ExtendedSeriesLayout Layout { get; }

    /// <summary>Gets the series, or <see langword="null"/> while the settings are detached.</summary>
    internal ChartSeries? SeriesOrNull => FindAncestor<ChartSeries>();

    internal override string DiagnosticName => Layout + " settings";

    /// <summary>Creates the settings of a new series.</summary>
    /// <param name="layout">The layout of the chart.</param>
    /// <returns>The detached settings.</returns>
    internal static ExtendedSeriesSettings Create(ExtendedChartLayout layout)
    {
        return layout switch
        {
            ExtendedChartLayout.Treemap => new TreemapSettings(),
            ExtendedChartLayout.Sunburst => new SunburstSettings(),
            ExtendedChartLayout.Histogram => new HistogramBinning(),
            ExtendedChartLayout.Pareto => new ParetoSettings(),
            ExtendedChartLayout.BoxWhisker => new BoxWhiskerSettings(),
            ExtendedChartLayout.Waterfall => new WaterfallSettings(),
            ExtendedChartLayout.Funnel => new FunnelSettings(),
            ExtendedChartLayout.RegionMap => new RegionMapSettings(),
            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "The value is not a member of ExtendedChartLayout."),
        };
    }
}
