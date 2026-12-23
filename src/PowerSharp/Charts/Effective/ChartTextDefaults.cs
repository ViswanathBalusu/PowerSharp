// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>The kinds of text in a chart that have defaults of their own (spec 16 section 6.3).</summary>
internal enum ChartTextRole
{
    /// <summary>The legend, labels, the data table and the text of the chart as a whole.</summary>
    Other,
    ChartTitle,

    /// <summary>The titles of axes and the labels of display units.</summary>
    AxisTitle,
}

/// <summary>The text properties that a chart gives to text without a declaration (spec 16 section 6.3), measured on PowerPoint 16.0 build 20625.</summary>
internal static class ChartTextDefaults
{
    internal static readonly Length Size = Length.FromPoints(10);

    // What Office 2007 gives the title of a chart, and rich text that has no defaults of its own.
    internal static readonly Length LargeSize = Length.FromPoints(18);

    // Rich text without a:defRPr takes nothing from the chart.
    private static readonly TextFont s_bareFont = new("Arial");

    /// <summary>Gets how much larger than the size of the chart space a title is.</summary>
    internal static Ratio TitleScale { get; } = Ratio.FromPercent(120);

    internal static ParagraphProperties Of(ChartTextRole role, ChartStyle style, bool isOffice2007)
    {
        var properties = new ParagraphProperties();
        RunProperties run = properties.DefaultRunProperties;
        run.Size = role == ChartTextRole.ChartTitle && isOffice2007 ? LargeSize : Size;
        run.Bold = role != ChartTextRole.Other;
        run.Latin = TextDefaults.Latin;
        run.EastAsian = TextDefaults.EastAsian;
        run.ComplexScript = TextDefaults.ComplexScript;
        run.Fill = new SolidFill(AutomaticChartFormatting.TextColor(style));
        return properties;
    }

    /// <summary>Gets the defaults of a paragraph of rich text that has no <c>a:defRPr</c>.</summary>
    internal static ParagraphProperties OfBareText(ChartStyle style)
    {
        var properties = new ParagraphProperties();
        RunProperties run = properties.DefaultRunProperties;
        run.Size = LargeSize;
        run.Bold = false;
        run.Latin = s_bareFont;
        run.Fill = new SolidFill(AutomaticChartFormatting.TextColor(style));
        return properties;
    }
}