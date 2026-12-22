// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts.Resources;

/// <summary>The text of the shape that stands for an extended chart. It is written into files, so it does not depend on the culture.</summary>
internal static class ChartExPlaceholderText
{
    /// <summary>Gets the text.</summary>
    /// <param name="layout">The layout, or <see langword="null"/> when it is not known.</param>
    /// <param name="title">The title that shows, or <see langword="null"/>.</param>
    /// <returns>For example <c>Treemap chart: Sales by region</c>.</returns>
    public static string Format(ExtendedChartLayout? layout, string? title)
    {
        string kind = layout switch
        {
            ExtendedChartLayout.Treemap => "Treemap chart",
            ExtendedChartLayout.Sunburst => "Sunburst chart",
            ExtendedChartLayout.Histogram => "Histogram chart",
            ExtendedChartLayout.Pareto => "Pareto chart",
            ExtendedChartLayout.BoxWhisker => "Box and Whisker chart",
            ExtendedChartLayout.Waterfall => "Waterfall chart",
            ExtendedChartLayout.Funnel => "Funnel chart",
            ExtendedChartLayout.RegionMap => "Map chart",
            _ => "Chart",
        };
        return string.IsNullOrEmpty(title) ? kind : kind + ": " + title;
    }
}
