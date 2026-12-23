// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>
/// The look of an extended chart (spec 16 section 6.2). PowerPoint 16.0 build 20625 takes all of it from the chart style part, and draws no data at all when that part gives data no fill. The style part that PowerSharp adds
/// (<see cref="Formats.Pptx.Charts.ChartEx.ChartExStyleParts"/>) and the drawing of PowerSharp both take their values from here. Sizes, lines and colors are those that PowerPoint was seen to draw with this part.
/// </summary>
internal static class ExtendedChartFormatting
{
    /// <summary>The size of text, in hundredths of a point.</summary>
    internal const int TextSize = 1197;

    /// <summary>The size of the title of an axis, in hundredths of a point.</summary>
    internal const int AxisTitleSize = 1330;

    /// <summary>The size of the title of the chart, in hundredths of a point.</summary>
    internal const int TitleSize = 1862;

    /// <summary>The width of axes, gridlines and connectors, in EMU.</summary>
    internal const int ThinLine = 9_525;

    /// <summary>The width of the line of a Pareto chart, in EMU.</summary>
    internal const int ParetoLine = 28_575;

    /// <summary>The share of the text color in text and in data labels, in percent; white has the rest.</summary>
    internal const int TextShare = 65;
    internal const int LabelShare = 75;

    /// <summary>The share of the text color in the axis and the gridlines, and in the connectors, in percent.</summary>
    internal const int GridShare = 15;
    internal const int ConnectorShare = 35;

    // PowerPoint draws the line of a point in the color of the point with this part of its luminance.
    private const int OwnLineLuminance = 80;

    private const int HundredthsPerPoint = 100;

    private static readonly SchemeColor[] s_accents = [SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3, SchemeColor.Accent4, SchemeColor.Accent5, SchemeColor.Accent6];

    /// <summary>What the line around a point is.</summary>
    internal enum PointLine
    {
        None,

        /// <summary>A line in the color of the background, which parts the shapes that touch.</summary>
        Background,

        /// <summary>A darker line in the color of the point.</summary>
        Own,
    }

    /// <summary>Gets the line around the points of a layout, and its width in EMU.</summary>
    internal static (PointLine Line, int Width) PointLineOf(ExtendedChartLayout layout)
    {
        return layout switch
        {
            ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst => (PointLine.Background, 2 * ThinLine),
            ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto or ExtendedChartLayout.RegionMap => (PointLine.Background, ThinLine),

            // The whiskers, the median and the mean have this line.
            ExtendedChartLayout.BoxWhisker => (PointLine.Own, ThinLine),
            _ => (PointLine.None, 0),
        };
    }

    /// <summary>Gets the color of data: the accents of the theme again and again, which is what the color style part of PowerSharp says.</summary>
    internal static ColorSpec DataColor(int index)
    {
        return ColorSpec.FromScheme(s_accents[index % s_accents.Length]);
    }

    /// <summary>Gets the format of the data.</summary>
    internal static AutomaticFormat Data(ExtendedChartLayout layout, ColorSpec color, EffectiveTheme? theme)
    {
        (PointLine line, int width) = PointLineOf(layout);
        Fill fill = (theme is null ? null : StyleReferenceResolution.Fill(theme, new StyleMatrixReference(1, color))) ?? new SolidFill(color);
        return new AutomaticFormat(fill, line switch
        {
            PointLine.Background => Line(width, ColorSpec.FromScheme(SchemeColor.Background1)),
            PointLine.Own => Line(width, OwnLineColor(color)),
            _ => new LineProperties(fill: Fill.None),
        }, null);
    }

    /// <summary>Gets the color of a line in the color of its point.</summary>
    internal static ColorSpec OwnLineColor(ColorSpec color)
    {
        return color.AddTransform(ColorTransform.LuminanceModulation(Ratio.FromPercent(OwnLineLuminance)));
    }

    /// <summary>Gets the format of the line of a Pareto chart.</summary>
    internal static AutomaticFormat Pareto(ColorSpec color)
    {
        return new AutomaticFormat(null, Line(ParetoLine, color) with { Cap = LineCap.Round, Join = LineJoin.Round }, null);
    }

    /// <summary>Gets the format of an element that is not data. The value axis has no line.</summary>
    internal static AutomaticFormat Structure(ChartFormatRole role)
    {
        return role switch
        {
            ChartFormatRole.Axis or ChartFormatRole.MajorGridlines => new AutomaticFormat(null, Line(ThinLine, Text(GridShare)), null),
            ChartFormatRole.Lines => new AutomaticFormat(null, Line(ThinLine, Text(ConnectorShare)), null),
            _ => default,
        };
    }

    /// <summary>Gets the size of a kind of text.</summary>
    internal static Length SizeOf(ChartTextRole role)
    {
        return Length.FromPoints((double)(role switch { ChartTextRole.ChartTitle => TitleSize, ChartTextRole.AxisTitle => AxisTitleSize, _ => TextSize }) / HundredthsPerPoint);
    }

    /// <summary>Gets the color of a kind of text.</summary>
    internal static ColorSpec ColorOf(ChartTextRole role)
    {
        return Text(role == ChartTextRole.DataLabel ? LabelShare : TextShare);
    }

    private static ColorSpec Text(int share)
    {
        return ColorSpec.FromScheme(SchemeColor.Text1).AddTransform(ColorTransform.LuminanceModulation(Ratio.FromPercent(share))).AddTransform(ColorTransform.LuminanceOffset(Ratio.FromPercent(100 - share)));
    }

    private static LineProperties Line(int width, ColorSpec color)
    {
        return new LineProperties(new Length(width), fill: new SolidFill(color));
    }
}
