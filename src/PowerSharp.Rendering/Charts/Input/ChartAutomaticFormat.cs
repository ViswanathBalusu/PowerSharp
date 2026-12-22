// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The formatting of chart elements that declare none, after the tables of spec 16 sections 6.1 and 6.2. It stands in for the resolver of effective chart
/// formats (S16.16), which replaces this class: only <see cref="ChartRenderInputBuilder"/> uses it, and nothing after it knows where a value comes from.
/// </summary>
internal static class ChartAutomaticFormat
{
    /// <summary>The size of a symbol that the file declares without a size.</summary>
    internal const int DefaultMarkerSize = 5;

    private static readonly Length s_seriesLine = Length.FromPoints(2.25);
    private static readonly Length s_thinLine = Length.FromPoints(0.75);
    private static readonly Length s_markerLine = Length.FromPoints(0.5);
    private static readonly MarkerSymbol[] s_symbols =
    [
        MarkerSymbol.Diamond, MarkerSymbol.Square, MarkerSymbol.Triangle, MarkerSymbol.X, MarkerSymbol.Star,
        MarkerSymbol.Circle, MarkerSymbol.Plus, MarkerSymbol.Dot, MarkerSymbol.Dash,
    ];

    // The luminance of the colors beyond the sixth: modulation and offset in percent.
    private static readonly (int Modulation, int Offset)[] s_variations = [(100, 0), (60, 0), (80, 20), (80, 0), (60, 40), (50, 0), (70, 30), (70, 0), (50, 50)];

    /// <summary>Gets the declared formatting of an element.</summary>
    internal static ChartElementStyle Declared(ChartElementFormat format)
    {
        return format.IsDeclared ? new ChartElementStyle(format.Fill, format.Line, format.Effects) : ChartElementStyle.None;
    }

    /// <summary>Gets the automatic color of a series or point.</summary>
    /// <param name="style">The style of the chart.</param>
    /// <param name="index">The index of the series, or of the point when the points vary.</param>
    /// <param name="count">The number of indices in use, over which the shades of one color are spread.</param>
    internal static ColorSpec Color(ChartStyle style, int index, int count)
    {
        int column = (style.Number - 1) % 8;
        if (column == 1)
        {
            (int modulation, int offset) = s_variations[index / 6 % s_variations.Length];
            return Vary(ColorSpec.FromScheme(Accent(index % 6)), modulation / 100.0, offset / 100.0);
        }

        var color = ColorSpec.FromScheme(column == 0 ? SchemeColor.Text1 : Accent(column - 2));
        double shade = count > 1 ? -0.5 + ((double)Math.Min(index, count - 1) / (count - 1)) : 0;
        return shade < 0 ? Vary(color, 1 + shade, 0) : Vary(color, 1 - shade, shade);
    }

    /// <summary>Gets the automatic formatting of a series or point.</summary>
    internal static ChartElementStyle Series(ChartStyle style, bool isLine, int index, int count)
    {
        ColorSpec color = Color(style, index, count);
        int row = (style.Number - 1) / 8;
        if (isLine)
        {
            return new ChartElementStyle(null, new LineProperties(row == 5 ? Length.FromPoints(1.5) : s_seriesLine, LineCap.Round, fill: Fill.Solid(color), join: LineJoin.Round));
        }

        return new ChartElementStyle(Fill.Solid(color), row == 1 ? new LineProperties(s_thinLine, fill: Fill.Solid(Vary(color, 0.5, 0))) : null);
    }

    /// <summary>Gets the automatic symbol of a series.</summary>
    internal static PlottedMarker Marker(ChartStyle style, int index, int count)
    {
        Fill fill = Fill.Solid(Color(style, index, count));
        return new PlottedMarker(s_symbols[index % s_symbols.Length], DefaultMarkerSize, new ChartElementStyle(fill, new LineProperties(s_markerLine, fill: fill)));
    }

    /// <summary>Gets the size of the symbols of a series that says nothing about them: it grows with the line, as measured in PowerPoint.</summary>
    internal static int MarkerSize(double lineWidth)
    {
        return Math.Clamp((int)(3 + (2 * lineWidth)), 2, 72);
    }

    /// <summary>Gets a value indicating whether a symbol is made of strokes, which have no automatic fill.</summary>
    internal static bool IsStroked(MarkerSymbol symbol)
    {
        return symbol is MarkerSymbol.X or MarkerSymbol.Star or MarkerSymbol.Plus;
    }

    /// <summary>Gets the automatic lines of the data table and the axes.</summary>
    internal static ChartElementStyle Lines()
    {
        return new ChartElementStyle(null, new LineProperties(s_thinLine, fill: Fill.Solid(Vary(ColorSpec.FromScheme(SchemeColor.Text1), 0.25, 0.75))));
    }

    /// <summary>Gets the color of text without one.</summary>
    internal static Fill Text(ChartStyle style)
    {
        return Fill.Solid(ColorSpec.FromScheme(IsDark(style) ? SchemeColor.Background1 : SchemeColor.Text1));
    }

    /// <summary>Gets the automatic chart area: PowerPoint shows the slide through it, except for the dark styles.</summary>
    internal static ChartElementStyle ChartArea(ChartStyle style)
    {
        return IsDark(style) ? new ChartElementStyle(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Text1))) : ChartElementStyle.None;
    }

    private static bool IsDark(ChartStyle style)
    {
        return style.Number > 40;
    }

    private static SchemeColor Accent(int index)
    {
        return index switch
        {
            0 => SchemeColor.Accent1,
            1 => SchemeColor.Accent2,
            2 => SchemeColor.Accent3,
            3 => SchemeColor.Accent4,
            4 => SchemeColor.Accent5,
            _ => SchemeColor.Accent6,
        };
    }

    private static ColorSpec Vary(ColorSpec color, double modulation, double offset)
    {
        if (modulation < 1)
        {
            color = color.AddTransform(ColorTransform.LuminanceModulation(Ratio.FromFraction(modulation)));
        }

        return offset > 0 ? color.AddTransform(ColorTransform.LuminanceOffset(Ratio.FromFraction(offset))) : color;
    }
}
