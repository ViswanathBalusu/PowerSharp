// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>What the automatic formatting of a chart depends on, cached until the presentation changes.</summary>
internal sealed class ChartAppearance
{
    private static readonly EffectiveGroup<Chart, ChartAppearance> s_group = new("ChartAppearance", static chart => new ChartAppearance(chart));
    private static readonly ChartAppearance s_none = new(null);

    private ChartAppearance(Chart? chart)
    {
        Chart = chart;
        if (chart is not null)
        {
            Style = chart.Style;
            ColorCount = AutomaticColorResolver.CountColors(chart);
            Theme = EffectiveThemeComposer.Compose(chart);
            IsOffice2007 = chart.IsOffice2007;
        }
    }

    internal Chart? Chart { get; }

    internal ChartStyle Style { get; }

    /// <summary>Gets the number of color indices in use.</summary>
    internal int ColorCount { get; }

    /// <summary>Gets the theme of the page with the overrides of the chart, or <see langword="null"/> outside a presentation.</summary>
    internal EffectiveTheme? Theme { get; }

    internal bool IsOffice2007 { get; }

    internal static ChartAppearance Of(Chart? chart)
    {
        return chart is null ? s_none : s_group.Get(chart);
    }
}