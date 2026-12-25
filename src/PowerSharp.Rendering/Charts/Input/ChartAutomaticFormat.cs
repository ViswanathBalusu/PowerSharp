// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Turns the automatic formats of the model (spec 16 sections 6.1 and 6.2) into what the chart is drawn with. The colors, lines and symbols are those of
/// <see cref="AutomaticChartFormatting"/>, the same ones that <see cref="EffectiveChart"/> shows.
/// </summary>
internal static class ChartAutomaticFormat
{
    /// <summary>The size of a symbol that the file declares without a size.</summary>
    internal const int DefaultMarkerSize = AutomaticChartFormatting.DeclaredMarkerSize;

    /// <summary>Gets the declared formatting of an element.</summary>
    internal static ChartElementStyle Declared(ChartElementFormat format)
    {
        return format.IsDeclared ? new ChartElementStyle(format.Fill, format.Line, format.Effects) : ChartElementStyle.None;
    }

    /// <summary>Gets the automatic color of a series or point.</summary>
    /// <param name="chart">What the automatic formats of the chart depend on.</param>
    /// <param name="index">The index of the series, or of the point when the points vary.</param>
    internal static ColorSpec Color(ChartAppearance chart, int index)
    {
        return chart.DataColor(index);
    }

    /// <summary>Gets the automatic formatting of a series or point.</summary>
    internal static ChartElementStyle Series(ChartAppearance chart, bool isLine, int index)
    {
        ColorSpec color = Color(chart, index);
        return Create(isLine ? AutomaticChartFormatting.LineData(chart.Style, color, chart.Theme) : chart.Filled(color));
    }

    /// <summary>Gets the automatic formatting of a band of a surface.</summary>
    /// <param name="chart">What the automatic formats of the chart depend on.</param>
    /// <param name="band">The band, from the lowest one.</param>
    /// <param name="count">The number of bands.</param>
    internal static ChartElementStyle Band(ChartAppearance chart, int band, int count)
    {
        return Create(chart.Filled(AutomaticColorResolver.BandColor(chart, band, count)));
    }

    /// <summary>Gets the automatic symbol of a series, or of a point when the points vary.</summary>
    internal static PlottedMarker Marker(ChartAppearance chart, int index)
    {
        MarkerSymbol symbol = AutomaticChartFormatting.MarkerSymbolOf(index);
        ChartElementStyle style = Create(AutomaticChartFormatting.Marker(chart.Style, Color(chart, index), chart.Theme));

        // Lines have nothing to fill; a declared fill is drawn.
        return new PlottedMarker(symbol, DefaultMarkerSize, IsStroked(symbol) ? style with { Fill = null } : style);
    }

    /// <summary>Gets a value indicating whether a symbol is made of strokes, which have no automatic fill.</summary>
    internal static bool IsStroked(MarkerSymbol symbol)
    {
        return symbol is MarkerSymbol.X or MarkerSymbol.Star or MarkerSymbol.Plus;
    }

    /// <summary>Gets a marker with another symbol. Strokes take the color of a shape, and a shape that of the strokes.</summary>
    internal static PlottedMarker WithSymbol(PlottedMarker marker, MarkerSymbol symbol)
    {
        ArgumentNullException.ThrowIfNull(marker);
        ChartElementStyle style = marker.Style;
        if (IsStroked(symbol) != IsStroked(marker.Symbol))
        {
            style = !IsStroked(symbol) ? style with { Fill = style.Fill ?? style.Line?.Fill }
                : style.Line?.Fill is not (null or NoFill) || style.Fill is null or NoFill ? style with { Fill = null }
                : style with { Fill = null, Line = (style.Line ?? new LineProperties()) with { Fill = style.Fill } };
        }

        return marker with { Symbol = symbol, Style = style };
    }

    /// <summary>Gets the automatic formatting of an element that is not data.</summary>
    internal static ChartElementStyle Structure(ChartAppearance chart, ChartFormatRole role)
    {
        return Create(chart.Structure(role));
    }

    /// <summary>Gets the automatic formatting of the line of a Pareto chart.</summary>
    internal static ChartElementStyle ParetoLine(ChartAppearance chart)
    {
        return Create(chart.Pareto());
    }

    /// <summary>Makes the style of a kind of text: the formats that are given, the first one before the others, and the automatic one.</summary>
    /// <param name="chart">What the automatic formats of the chart depend on.</param>
    /// <param name="role">The kind of text.</param>
    /// <param name="formats">The declared formats.</param>
    internal static ChartTextStyle Text(ChartAppearance chart, ChartTextRole role, params ReadOnlySpan<ChartTextFormat?> formats)
    {
        return Text(chart, role, null, formats);
    }

    /// <summary>Makes the style of a kind of text whose automatic color is not the usual one.</summary>
    internal static ChartTextStyle Text(ChartAppearance chart, ChartTextRole role, ColorSpec? color, params ReadOnlySpan<ChartTextFormat?> formats)
    {
        return new ChartTextStyle(ChartTextDefaults.SizeOf(role, chart).ToPoints(), ChartTextDefaults.IsBold(role, chart), Fill.Solid(color ?? chart.TextColor(role)), formats);
    }

    /// <summary>Makes the style of the title of a chart, which is larger than the text that it inherits from the chart.</summary>
    internal static ChartTextStyle Title(ChartAppearance chart, ChartTextFormat? own, ChartTextFormat? space)
    {
        const ChartTextRole Role = ChartTextRole.ChartTitle;
        return new ChartTextStyle(ChartTextDefaults.SizeOf(Role, chart).ToPoints(), ChartTextDefaults.IsBold(Role, chart), Fill.Solid(chart.TextColor(Role)), ChartRenderParameters.Default.Layout.AutomaticTitleScale, own, space);
    }

    // A style of the theme becomes its effects.
    private static ChartElementStyle Create(AutomaticFormat automatic)
    {
        EffectiveShapeFormat format = ChartFormatResolver.Resolve(ChartInheritanceChains.Query(null, null, null, automatic));
        return new ChartElementStyle(
            automatic.Fill is null ? null : format.Fill.Value,
            automatic.Line is { Fill: not NoFill } line ? line : null,
            automatic.Effect is null || format.Effects.Value is EffectList { IsEmpty: true } ? null : format.Effects.Value);
    }
}
