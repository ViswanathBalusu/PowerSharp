// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts;

/// <summary>The legend key before the text of a label (FR-CHR-085). Its measures are those of PowerPoint, in line heights and points.</summary>
/// <param name="Kind">The form.</param>
/// <param name="Style">The formatting.</param>
/// <param name="Marker">The symbol, or <see langword="null"/>.</param>
internal sealed record DataLabelKey(ChartLegendKeyKind Kind, ChartElementStyle Style, PlottedMarker? Marker)
{
    private const double Margin = 3.75;
    private const double Side = 0.45;

    private bool HasLineCell => Kind is ChartLegendKeyKind.Line or ChartLegendKeyKind.Marker;

    /// <summary>Gets the width that the key takes before the box of the text.</summary>
    /// <param name="lineHeight">The height of the first line.</param>
    internal double GetWidth(double lineHeight)
    {
        return ((HasLineCell ? 1.966 : 2 * Side) * lineHeight) + 3;
    }

    /// <summary>Gets the box of the key.</summary>
    /// <param name="left">The left edge of the key and the text.</param>
    /// <param name="middle">The middle of the box of the text.</param>
    /// <param name="lineHeight">The height of the first line.</param>
    internal ChartRect GetBounds(double left, double middle, double lineHeight)
    {
        double side = Side * lineHeight;
        double start = Kind == ChartLegendKeyKind.Line ? 0.1966 * lineHeight : side / 2;
        double width = Kind == ChartLegendKeyKind.Line ? 1.573 * lineHeight : side;
        return new ChartRect(left + start + Margin, middle - (side / 2), width, side);
    }

    /// <summary>Draws the key.</summary>
    internal void Draw(ChartScene scene, ChartRect bounds)
    {
        ArgumentNullException.ThrowIfNull(scene);
        LegendEmitter.DrawKey(scene, Kind, bounds, Style, Marker);
    }
}
