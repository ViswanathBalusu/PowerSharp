// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>What the automatic formatting of a chart depends on, cached until the presentation changes.</summary>
internal sealed class ChartAppearance
{
    private static readonly EffectiveGroup<Chart, ChartAppearance> s_group = new("ChartAppearance", static chart => new ChartAppearance(chart));
    private static readonly ChartAppearance s_none = new(null);

    // What the style parts of an extended chart say, when the file has them.
    private readonly ExtendedStyleLook? _look;
    private readonly ChartColorStylePart? _colors;

    private ChartAppearance(Chart? chart)
    {
        Chart = chart;
        if (chart is not null)
        {
            Style = chart.Style;
            ColorCount = AutomaticColorResolver.CountColors(chart);
            Theme = EffectiveThemeComposer.Compose(chart);
            HasOffice2007Look = chart.IsOffice2007 || chart.HasOffice2010Style;
            if (chart.Kind == ChartKind.Extended)
            {
                Layout = LayoutOf(chart);
                _look = chart.StylePart is { } part ? new ExtendedStyleLook(part, Layout.Value, Theme) : null;
                _colors = chart.ColorStylePart is { Colors.Count: > 0 } colors ? colors : null;
            }
        }
    }

    internal Chart? Chart { get; }

    internal ChartStyle Style { get; }

    /// <summary>Gets the number of color indices in use.</summary>
    internal int ColorCount { get; }

    /// <summary>Gets the theme of the page with the overrides of the chart, or <see langword="null"/> outside a presentation.</summary>
    internal EffectiveTheme? Theme { get; }

    /// <summary>Gets a value indicating whether the title is larger and the lines are lighter, as in a file of Office 2007 (measured: also in every chart with <c>c14:style</c>, whatever wrote it).</summary>
    internal bool HasOffice2007Look { get; }

    /// <summary>Gets the layout of an extended chart, whose look does not come from <see cref="Style"/>, or <see langword="null"/> for a classic one.</summary>
    internal ExtendedChartLayout? Layout { get; }

    internal static ChartAppearance Of(Chart? chart)
    {
        return chart is null ? s_none : s_group.Get(chart);
    }

    /// <summary>Gets the layout that the look of an extended chart follows: that of its first group.</summary>
    internal static ExtendedChartLayout LayoutOf(Chart chart)
    {
        return chart.PlotArea.GroupList.OfType<ExtendedChartGroup>().FirstOrDefault()?.Layout ?? ExtendedChartLayout.Histogram;
    }

    /// <summary>Gets the automatic color of data. Those of an extended chart are the ones of its color style part, or without one the six accents again and again.</summary>
    /// <param name="index">The color index, from 0.</param>
    internal ColorSpec DataColor(int index)
    {
        return Layout is null ? AutomaticChartFormatting.DataColor(Style, index, ColorCount) : _colors is not null ? ExtendedStyleLook.DataColor(_colors, index) : ExtendedChartFormatting.DataColor(index);
    }

    /// <summary>Gets the automatic format of a filled series or point.</summary>
    internal AutomaticFormat Filled(ColorSpec color)
    {
        return Layout is { } layout ? _look?.Data(color) ?? ExtendedChartFormatting.Data(layout, color, Theme) : AutomaticChartFormatting.FilledData(Style, color, Theme);
    }

    /// <summary>Gets the automatic format of the line of a Pareto chart.</summary>
    internal AutomaticFormat Pareto()
    {
        ColorSpec color = AutomaticColorResolver.ParetoLineColor(this);
        return _look?.Pareto(color) ?? ExtendedChartFormatting.Pareto(color);
    }

    /// <summary>Gets the size of a kind of text in an extended chart.</summary>
    internal Length ExtendedTextSize(ChartTextRole role)
    {
        return _look?.SizeOf(role) ?? ExtendedChartFormatting.SizeOf(role);
    }

    /// <summary>Gets the automatic format of an element that is not data.</summary>
    internal AutomaticFormat Structure(ChartFormatRole role)
    {
        return Layout is null ? AutomaticChartFormatting.Structure(role, Style, Theme, HasOffice2007Look) : _look?.Structure(role) ?? ExtendedChartFormatting.Structure(role);
    }

    /// <summary>Gets the automatic color of a kind of text.</summary>
    internal ColorSpec TextColor(ChartTextRole role)
    {
        return Layout is null ? AutomaticChartFormatting.TextColor(Style) : _look?.ColorOf(role) ?? ExtendedChartFormatting.ColorOf(role);
    }
}
