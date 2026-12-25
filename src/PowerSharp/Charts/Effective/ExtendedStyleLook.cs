// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>
/// The look of an extended chart whose file has style parts, from which PowerPoint takes it (spec 16 section 6.2). A classic chart does not consult its parts, and an extended one without them looks as
/// <see cref="ExtendedChartFormatting"/> says.
/// </summary>
/// <param name="style">The style part.</param>
/// <param name="layout">The layout of the chart.</param>
/// <param name="theme">The theme, or <see langword="null"/>.</param>
internal sealed class ExtendedStyleLook(ChartStylePart style, ExtendedChartLayout layout, EffectiveTheme? theme)
{
    // Measured with entries that say nothing: text has this size, and the lines of boxes and of a Pareto chart are thin and have the color of text.
    private static readonly Length s_size = Length.FromPoints(8);
    private static readonly LineProperties s_line = new(new Length(ExtendedChartFormatting.ThinLine), fill: new SolidFill(ColorSpec.FromScheme(SchemeColor.Text1)));

    /// <summary>Gets a color of the color style part. After the last color they start again, each time with the next variation.</summary>
    /// <param name="colors">The part.</param>
    /// <param name="index">The color index, from 0.</param>
    internal static ColorSpec DataColor(ChartColorStylePart colors, int index)
    {
        ColorSpec color = colors.Colors[index % colors.Colors.Count];
        return colors.Variations.Count == 0 || colors.Variations[index / colors.Colors.Count % colors.Variations.Count] is not { Transforms.Count: > 0 } variation
            ? color
            : color.WithTransforms(color.Transforms.Concat(variation.Transforms));
    }

    /// <summary>Gets the format of the data.</summary>
    internal AutomaticFormat Data(ColorSpec color)
    {
        bool isBox = ExtendedChartFormatting.PointLineOf(layout).Line == ExtendedChartFormatting.PointLine.Own;
        AutomaticFormat format = Get(ChartStyleElement.DataPoint, color, isBox ? ExtendedChartFormatting.OwnLineColor(color) : color);
        return isBox ? format with { Line = format.Line ?? s_line } : format;
    }

    /// <summary>Gets the format of the line of a Pareto chart.</summary>
    internal AutomaticFormat Pareto(ColorSpec color)
    {
        AutomaticFormat format = Get(ChartStyleElement.DataPointLine, color, color);
        return format with { Fill = null, Line = format.Line ?? s_line };
    }

    /// <summary>Gets the format of an element that is not data.</summary>
    internal AutomaticFormat Structure(ChartFormatRole role)
    {
        ChartStyleElement? element = role switch
        {
            // PowerPoint does not draw the chart area of the style part, only the one that the chart itself declares (measured).
            ChartFormatRole.PlotArea => ChartStyleElement.PlotArea,
            ChartFormatRole.Axis => ChartStyleElement.CategoryAxis,
            ChartFormatRole.ValueAxis => ChartStyleElement.ValueAxis,
            ChartFormatRole.MajorGridlines => ChartStyleElement.GridlineMajor,
            ChartFormatRole.MinorGridlines => ChartStyleElement.GridlineMinor,
            ChartFormatRole.Lines => ChartStyleElement.SeriesLine,
            _ => null,
        };
        return element is { } known ? Get(known, null, null) : default;
    }

    /// <summary>Gets the size of a kind of text.</summary>
    internal Length SizeOf(ChartTextRole role)
    {
        return style.Get(ElementOf(role))?.DefaultRun?.Size ?? s_size;
    }

    /// <summary>Gets the color of a kind of text.</summary>
    internal ColorSpec ColorOf(ChartTextRole role)
    {
        ChartStyleEntry? entry = style.Get(ElementOf(role));
        return (entry?.DefaultRun?.Fill as SolidFill)?.Color ?? entry?.FontRef?.Color ?? ColorSpec.FromScheme(SchemeColor.Text1);
    }

    private static ChartStyleElement ElementOf(ChartTextRole role)
    {
        return role switch
        {
            ChartTextRole.ChartTitle => ChartStyleElement.Title,
            ChartTextRole.AxisTitle => ChartStyleElement.AxisTitle,
            ChartTextRole.DataLabel => ChartStyleElement.DataLabel,
            _ => ChartStyleElement.CategoryAxis,
        };
    }

    private AutomaticFormat Get(ChartStyleElement element, ColorSpec? fillColor, ColorSpec? lineColor)
    {
        if (style.Get(element) is not { } entry)
        {
            return default;
        }

        StyleMatrixReference? fillRef = Bind(entry.FillRef, entry.FillStyleColor, fillColor);
        StyleMatrixReference? lineRef = Bind(entry.LineRef, entry.LineStyleColor, lineColor);
        Fill? fill = entry.ShapeProperties?.Fill is { } declared ? PlaceholderColorBinding.Bind(declared, fillRef?.Color ?? fillColor)
            : fillRef is { Index: > 0 } filled ? (theme is null ? null : StyleReferenceResolution.Fill(theme, filled)) ?? (filled.Color is { } plain ? new SolidFill(plain) : null)
            : null;
        LineProperties? line = entry.ShapeProperties?.Line is { } own ? PlaceholderColorBinding.Bind(own, lineRef?.Color ?? lineColor)
            : lineRef is { Index: > 0 } lined && theme is not null ? StyleReferenceResolution.Line(theme, lined)
            : null;
        return new AutomaticFormat(fill, line, null);
    }

    // The automatic color of a reference is that of the series or point.
    private static StyleMatrixReference? Bind(StyleMatrixReference? reference, ChartStyleColor? automatic, ColorSpec? color)
    {
        return reference is not { } known || automatic is null || color is null
            ? reference
            : new StyleMatrixReference(known.Index, automatic.Transforms.Count == 0 ? color : color.WithTransforms(color.Transforms.Concat(automatic.Transforms)));
    }
}
