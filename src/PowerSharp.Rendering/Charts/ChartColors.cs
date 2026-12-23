// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>The color that tells a series or a point from the others.</summary>
/// <param name="Color">The color as the chart has it.</param>
/// <param name="IsLine">Whether a line shows it, else a fill.</param>
internal readonly record struct ChartKeyColor(ColorSpec Color, bool IsLine);

/// <summary>Reads the colors that a chart is drawn with (FR-CHR-171).</summary>
internal static class ChartColors
{
    /// <summary>Gets the color of a series, or <see langword="null"/> when it has not one color.</summary>
    internal static ChartKeyColor? GetKey(PlottedGroup group, PlottedSeries series)
    {
        return GetKey(group, series.Style, series.Marker);
    }

    /// <summary>Gets the color of a point.</summary>
    internal static ChartKeyColor? GetKey(PlottedGroup group, PlottedSeries series, int point)
    {
        (ChartElementStyle style, PlottedMarker? marker) = ChartFormatCache.Resolve(series, point);
        return GetKey(group, style, marker);
    }

    /// <summary>Gets the color of a fill, or <see langword="null"/> when it is not one color.</summary>
    internal static ColorSpec? GetSolid(Fill? fill)
    {
        return (fill as SolidFill)?.Color;
    }

    /// <summary>Returns whether lines or symbols show the series of a group, and no areas.</summary>
    internal static bool HasLines(PlottedGroup group)
    {
        return group.Kind is ChartGroupKind.Line or ChartGroupKind.Scatter or ChartGroupKind.Stock or ChartGroupKind.Radar;
    }

    /// <summary>Gets the series whose points have colors of their own because the colors vary by point; <see langword="null"/> when the series have the colors.</summary>
    internal static (PlottedGroup Group, PlottedSeries Series)? FindVaried(ChartRenderInput input)
    {
        IEnumerable<(PlottedGroup, PlottedSeries)> varied = input.Groups.SelectMany(static group => group.Series.Where(static series => !series.Palette.IsDefaultOrEmpty && series.PaletteIndexes.IsDefaultOrEmpty).Select(series => (group, series)));
        return varied.Cast<(PlottedGroup, PlottedSeries)?>().FirstOrDefault();
    }

    private static ChartKeyColor? GetKey(PlottedGroup group, ChartElementStyle style, PlottedMarker? marker)
    {
        ColorSpec? fill = GetSolid(style.Fill);
        ColorSpec? line = GetSolid(style.Line?.Fill);
        ColorSpec? symbol = marker is null ? null : GetSolid(marker.Style.Fill) ?? GetSolid(marker.Style.Line?.Fill);
        if (HasLines(group) || fill is null)
        {
            return line is not null ? new ChartKeyColor(line, IsLine: true) : symbol is not null ? new ChartKeyColor(symbol, IsLine: true) : fill is not null ? new ChartKeyColor(fill, IsLine: false) : null;
        }

        return new ChartKeyColor(fill, IsLine: false);
    }
}
