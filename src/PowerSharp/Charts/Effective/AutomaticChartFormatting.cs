// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>The elements of a chart that have an automatic format of their own.</summary>
internal enum ChartFormatRole
{
    /// <summary>An element that draws nothing unless it declares it: titles, the legend and labels.</summary>
    None,
    ChartArea,
    PlotArea,
    Wall,
    Floor,

    /// <summary>An axis with categories or series.</summary>
    Axis,
    ValueAxis,
    MajorGridlines,
    MinorGridlines,
    UpBars,
    DownBars,

    /// <summary>High-low lines, drop lines, series lines, leader lines, error bars and trendlines.</summary>
    Lines,
    DataTable,
}

/// <summary>What the chart style gives an element: the level below everything that the file declares.</summary>
internal readonly record struct AutomaticFormat(Fill? Fill, LineProperties? Line, EffectStyle? Effect);

/// <summary>
/// The automatic formatting of PowerPoint (spec 16 section 6.2). Every constant is in the tables at the top; they were measured on charts that PowerPoint 16.0 build 20625 drew
/// (<c>docs/notes/chart-observations.md</c>). A new measurement changes a table and no code.
/// </summary>
internal static class AutomaticChartFormatting
{
    /// <summary>The size of a marker that declares a symbol and no size, in points.</summary>
    internal const int DeclaredMarkerSize = 5;

    private const int StylesPerRow = 8;
    private const int PaletteLength = 6;

    // The end of the ramp of a palette, in percent, and its distance from the color itself.
    private const int RampEnd = 30;
    private const int RampRange = 70;

    // The line of row 5: the color of the palette, darkened.
    private const int DarkLineShade = 50;

    // The size of an automatic marker is twice the width of the line plus this, in points, without the fraction.
    private const int MarkerSizeOffset = 3;
    private const int MinimumMarkerSize = 2;
    private const int MaximumMarkerSize = 72;

    // The lines of the elements of a file that Office 2007 wrote.
    private const int Office2007LineTint = 75;

    // The tints of tx1 of the grayscale column, and those of its dark row.
    private static readonly int[] s_grayscale = [88, 55, 78, 92, 70, 30];
    private static readonly int[] s_grayscaleOnDark = [5, 55, 78, 15, 70, 30];

    private static readonly SchemeColor[] s_accents =
        [SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3, SchemeColor.Accent4, SchemeColor.Accent5, SchemeColor.Accent6];

    // The entries of the format scheme that a row uses, its outline, and how much wider than the first theme line a series line is.
    private static readonly RowTreatment[] s_rows =
    [
        new(Fill: 1, Outline.None, Effect: 0, LineFactor: 3),
        new(Fill: 1, Outline.Background, Effect: 1, LineFactor: 5),
        new(Fill: 3, Outline.None, Effect: 2, LineFactor: 5),
        new(Fill: 3, Outline.None, Effect: 3, LineFactor: 7),
        new(Fill: 1, Outline.Dark, Effect: 0, LineFactor: 5),
        new(Fill: 3, Outline.None, Effect: 3, LineFactor: 5),
    ];

    private static readonly MarkerSymbol[] s_markers =
    [
        MarkerSymbol.Diamond, MarkerSymbol.Square, MarkerSymbol.Triangle, MarkerSymbol.X, MarkerSymbol.Star,
        MarkerSymbol.Circle, MarkerSymbol.Plus, MarkerSymbol.Dot, MarkerSymbol.Dash,
    ];

    private static readonly ColorSpec s_text = ColorSpec.FromScheme(SchemeColor.Text1);
    private static readonly ColorSpec s_background = ColorSpec.FromScheme(SchemeColor.Background1);
    private static readonly LineProperties s_noLine = new(fill: Fill.None);

    private enum Outline
    {
        None,
        Background,
        Dark,
    }

    /// <summary>Gets the fill of an inverted negative value: white, whatever the theme is.</summary>
    internal static ColorSpec InvertedFill { get; } = ColorSpec.FromSrgb(255, 255, 255);

    /// <summary>Gets the color of text: that of the background on the dark row.</summary>
    internal static ColorSpec TextColor(ChartStyle style)
    {
        return Row(style) == 6 ? s_background : s_text;
    }

    /// <summary>Gets the color of a series or a point.</summary>
    /// <param name="style">The chart style.</param>
    /// <param name="index">The color index, from 0.</param>
    /// <param name="count">The number of color indices in use: the highest one plus one.</param>
    /// <returns>The color, with its variation as a transform.</returns>
    internal static ColorSpec DataColor(ChartStyle style, int index, int count)
    {
        count = Math.Max(count, index + 1);
        int column = Column(style);
        if (column > 2)
        {
            return Ramp(ColorSpec.FromScheme(s_accents[column - 3]), index, count);
        }

        int position = index % PaletteLength;
        ColorSpec color = column == 2
            ? ColorSpec.FromScheme(s_accents[position])
            : Tint(s_text, (Row(style) == 6 ? s_grayscaleOnDark : s_grayscale)[position]);
        return Ramp(color, index / PaletteLength, (count / PaletteLength) + 1);
    }

    /// <summary>Gets the format of a filled series or point: a bar, an area, a slice, a bubble, a band.</summary>
    internal static AutomaticFormat FilledData(ChartStyle style, ColorSpec color, EffectiveTheme? theme)
    {
        RowTreatment row = s_rows[Row(style) - 1];
        return new AutomaticFormat(ThemeFill(theme, row.Fill, color), DataOutline(style, row, color, theme), ThemeEffect(theme, row.Effect, color));
    }

    /// <summary>Gets the format of a series that is drawn as a line. Its ends are round, also when the line of the theme is flat.</summary>
    internal static AutomaticFormat LineData(ChartStyle style, ColorSpec color, EffectiveTheme? theme)
    {
        RowTreatment row = s_rows[Row(style) - 1];
        LineProperties line = ThemeLine(theme, color);
        return new AutomaticFormat(null, line with { Width = WidthOf(line) * row.LineFactor, Cap = LineCap.Round, Join = LineJoin.Round }, ThemeEffect(theme, row.Effect, color));
    }

    /// <summary>Gets the format of a marker.</summary>
    internal static AutomaticFormat Marker(ChartStyle style, ColorSpec color, EffectiveTheme? theme)
    {
        RowTreatment row = s_rows[Row(style) - 1];
        return new AutomaticFormat(ThemeFill(theme, row.Fill, color), ThemeLine(theme, color), ThemeEffect(theme, row.Effect, color));
    }

    /// <summary>Gets the format of a negative value that is inverted.</summary>
    internal static AutomaticFormat Inverted(ChartStyle style, ColorSpec color, ColorSpec? fill, EffectiveTheme? theme)
    {
        RowTreatment row = s_rows[Row(style) - 1];
        LineProperties line = row.Outline == Outline.Dark ? DataOutline(style, row, color, theme) : ThemeLine(theme, s_text);
        return new AutomaticFormat(new SolidFill(fill ?? InvertedFill), line, null);
    }

    /// <summary>Gets the symbol of a series without a marker of its own.</summary>
    internal static MarkerSymbol MarkerSymbolOf(int index)
    {
        return s_markers[index % s_markers.Length];
    }

    /// <summary>Gets the size of an automatic marker, in points.</summary>
    /// <param name="line">The width of the line of the series, declared or automatic.</param>
    internal static int MarkerSizeOf(Length line)
    {
        return (int)Math.Clamp((2 * line.ToPoints()) + MarkerSizeOffset, MinimumMarkerSize, MaximumMarkerSize);
    }

    /// <summary>Gets the format of an element that is not data.</summary>
    /// <param name="role">The element.</param>
    /// <param name="style">The chart style.</param>
    /// <param name="theme">The theme of the chart, or <see langword="null"/> outside a presentation.</param>
    /// <param name="hasOffice2007Look">Whether the lines are lighter, see <see cref="ChartAppearance.HasOffice2007Look"/>.</param>
    internal static AutomaticFormat Structure(ChartFormatRole role, ChartStyle style, EffectiveTheme? theme, bool hasOffice2007Look)
    {
        int row = Row(style);
        int column = Column(style);
        ColorSpec lines = hasOffice2007Look ? Tint(s_text, Office2007LineTint) : s_text;
        ColorSpec? accent = column > 2 ? ColorSpec.FromScheme(s_accents[column - 3]) : null;
        switch (role)
        {
            case ChartFormatRole.ChartArea:
                return row switch
                {
                    5 => new AutomaticFormat(new SolidFill(s_background), ThemeLine(theme, Tint(s_text, 75)), null),
                    6 => new AutomaticFormat(new SolidFill(s_text), s_noLine, null),
                    _ => default,
                };
            case ChartFormatRole.PlotArea or ChartFormatRole.Wall or ChartFormatRole.Floor:
                return row switch
                {
                    5 => new AutomaticFormat(new SolidFill(accent is null ? Tint(s_text, 20) : Tint(accent, 20)), null, null),
                    6 => new AutomaticFormat(new SolidFill(Tint(s_text, 95)), null, null),
                    _ => default,
                };
            case ChartFormatRole.Axis or ChartFormatRole.ValueAxis or ChartFormatRole.MajorGridlines:
                return new AutomaticFormat(null, ThemeLine(theme, row == 6 ? s_background : lines), null);
            case ChartFormatRole.MinorGridlines:
                return new AutomaticFormat(null, ThemeLine(theme, Tint(s_text, row == 6 ? 90 : 50)), null);
            case ChartFormatRole.DataTable:
                return new AutomaticFormat(null, ThemeLine(theme, row == 6 ? s_background : Tint(s_text, 75)), null);
            case ChartFormatRole.Lines:
                return new AutomaticFormat(null, ThemeLine(theme, row == 6 ? s_background : row == 5 && accent is not null ? Shade(s_text, 25) : s_text), null);
            case ChartFormatRole.UpBars or ChartFormatRole.DownBars:
                return UpDownBar(role == ChartFormatRole.UpBars, row, column, accent, theme);
            default:
                return default;
        }
    }

    private static AutomaticFormat UpDownBar(bool isUp, int row, int column, ColorSpec? accent, EffectiveTheme? theme)
    {
        ColorSpec color = (column, isUp) switch
        {
            (1, true) => Tint(s_text, 25),
            (1, false) => Tint(s_text, 85),
            (2, true) => Tint(s_text, 5),
            (2, false) => Tint(s_text, 95),
            (_, true) => Tint(accent!, 25),
            _ => Shade(accent!, 25),
        };
        if (row == 5 && isUp)
        {
            color = s_background;
        }
        else if (row == 6 && column == 2)
        {
            color = isUp ? s_background : s_text;
        }

        RowTreatment treatment = s_rows[row - 1];
        LineProperties line = row switch
        {
            1 or 2 => ThemeLine(theme, s_text),
            5 => ThemeLine(theme, accent is null ? s_text : Shade(accent, 25)),
            _ => s_noLine,
        };
        return new AutomaticFormat(ThemeFill(theme, treatment.Fill, color), line, ThemeEffect(theme, treatment.Effect, color));
    }

    private static int Column(ChartStyle style)
    {
        return ((style.Number - 1) % StylesPerRow) + 1;
    }

    private static int Row(ChartStyle style)
    {
        return ((style.Number - 1) / StylesPerRow) + 1;
    }

    // The colors run from a dark one over the color itself, in the middle, to a light one.
    private static ColorSpec Ramp(ColorSpec color, int index, int count)
    {
        long middle = 2 * (index + 1L);
        long end = count + 1L;
        if (middle == end)
        {
            return color;
        }

        return middle < end
            ? Shade(color, (int)(((RampEnd * end) + (RampRange * middle)) / end))
            : Tint(color, (int)(((RampEnd * end) + (RampRange * 2L * (count - index)) + end - 1) / end));
    }

    private static LineProperties DataOutline(ChartStyle style, RowTreatment row, ColorSpec color, EffectiveTheme? theme)
    {
        int column = Column(style);
        return row.Outline switch
        {
            Outline.Background => ThemeLine(theme, s_background),

            // The palettes with one color take that color, not its variation.
            Outline.Dark => ThemeLine(theme, Shade(column switch
            {
                1 => s_text,
                2 => color,
                _ => ColorSpec.FromScheme(s_accents[column - 3]),
            }, DarkLineShade)),
            _ => s_noLine,
        };
    }

    private static ColorSpec Tint(ColorSpec color, int percent)
    {
        return color.AddTransform(ColorTransform.Tint(Ratio.FromPercent(percent)));
    }

    private static ColorSpec Shade(ColorSpec color, int percent)
    {
        return color.AddTransform(ColorTransform.Shade(Ratio.FromPercent(percent)));
    }

    private static Fill ThemeFill(EffectiveTheme? theme, int entry, ColorSpec color)
    {
        return (theme is null ? null : StyleReferenceResolution.Fill(theme, new StyleMatrixReference(entry, color))) ?? new SolidFill(color);
    }

    // The first line of the theme.
    private static LineProperties ThemeLine(EffectiveTheme? theme, ColorSpec color)
    {
        return (theme is null ? null : StyleReferenceResolution.Line(theme, new StyleMatrixReference(1, color)))
            ?? new LineProperties(width: LineDefaults.Width, fill: new SolidFill(color));
    }

    private static EffectStyle? ThemeEffect(EffectiveTheme? theme, int entry, ColorSpec color)
    {
        return theme is null || entry == 0 ? null : StyleReferenceResolution.Effect(theme, new StyleMatrixReference(entry, color));
    }

    private static Length WidthOf(LineProperties line)
    {
        return line.Width ?? LineDefaults.Width;
    }

    private readonly record struct RowTreatment(int Fill, Outline Outline, int Effect, int LineFactor);
}
