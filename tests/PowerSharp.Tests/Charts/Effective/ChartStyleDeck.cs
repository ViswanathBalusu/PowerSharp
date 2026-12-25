// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>Charts on a slide whose theme has the accents and the line widths of the theme "Office" of 2013, for which PowerPoint gave the expected colors.</summary>
internal static class ChartStyleDeck
{
    public const string Theme = "<a:theme xmlns:a=\"" + RepairDeck.A + "\" name=\"T\"><a:themeElements><a:clrScheme name=\"C\"><a:dk1><a:srgbClr val=\"000000\"/></a:dk1><a:lt1><a:srgbClr val=\"FFFFFF\"/></a:lt1>"
        + "<a:dk2><a:srgbClr val=\"44546A\"/></a:dk2><a:lt2><a:srgbClr val=\"E7E6E6\"/></a:lt2><a:accent1><a:srgbClr val=\"4472C4\"/></a:accent1><a:accent2><a:srgbClr val=\"ED7D31\"/></a:accent2>"
        + "<a:accent3><a:srgbClr val=\"A5A5A5\"/></a:accent3><a:accent4><a:srgbClr val=\"FFC000\"/></a:accent4><a:accent5><a:srgbClr val=\"5B9BD5\"/></a:accent5><a:accent6><a:srgbClr val=\"70AD47\"/></a:accent6>"
        + "<a:hlink><a:srgbClr val=\"0563C1\"/></a:hlink><a:folHlink><a:srgbClr val=\"954F72\"/></a:folHlink></a:clrScheme>"
        + "<a:fontScheme name=\"F\"><a:majorFont><a:latin typeface=\"Major\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"Minor\"/><a:ea typeface=\"MinorEast\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>"
        + "<a:fmtScheme name=\"S\"><a:fillStyleLst>" + Phc + Phc + "<a:solidFill><a:schemeClr val=\"phClr\"><a:shade val=\"50000\"/></a:schemeClr></a:solidFill></a:fillStyleLst>"
        + "<a:lnStyleLst><a:ln w=\"6350\">" + Phc + "</a:ln><a:ln w=\"12700\">" + Phc + "</a:ln><a:ln w=\"19050\">" + Phc + "</a:ln></a:lnStyleLst>"
        + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst><a:outerShdw blurRad=\"57150\"><a:srgbClr val=\"000000\"/></a:outerShdw></a:effectLst></a:effectStyle></a:effectStyleLst>"
        + "<a:bgFillStyleLst>" + Phc + Phc + Phc + "</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";

    public const string Bars = "barChart";
    public const string Lines = "lineChart";

    private const string Phc = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";

    /// <summary>A chart with a number of series, each with the values 4, -2, 3.</summary>
    public static Chart Load(int series = 1, int style = 2, string group = Bars, bool vary = false, string space = "", string inSeries = "", string afterSeries = "", string inChart = "", string? appVersion = null)
    {
        const string Values = "<c:val><c:numLit><c:ptCount val=\"3\"/><c:pt idx=\"0\"><c:v>4</c:v></c:pt><c:pt idx=\"1\"><c:v>-2</c:v></c:pt><c:pt idx=\"2\"><c:v>3</c:v></c:pt></c:numLit></c:val>";
        string all = string.Concat(Enumerable.Range(0, series).Select(index => "<c:ser><c:idx val=\"" + index + "\"/><c:order val=\"" + index + "\"/>" + inSeries
            + (group == Bars && !inSeries.Contains("invertIfNegative", StringComparison.Ordinal) ? "<c:invertIfNegative val=\"0\"/>" : string.Empty) + afterSeries + Values + "</c:ser>"));
        bool hasAxes = !group.Contains("ie", StringComparison.Ordinal) && !group.StartsWith("dough", StringComparison.Ordinal);
        return Load("<c:style val=\"" + style + "\"/>", "<c:" + group + "><c:varyColors val=\"" + (vary ? 1 : 0) + "\"/>" + all + (hasAxes ? ChartDeck.AxisIds : string.Empty) + "</c:" + group + ">" + (hasAxes ? ChartDeck.Axes : string.Empty), inChart, space, appVersion);
    }

    public static Chart Load(string beforeChart, string plotArea, string inChart = "", string afterChart = "", string? appVersion = null)
    {
        return new ChartDeck
        {
            Theme = Theme,
            AppVersion = appVersion,
            Space = beforeChart + "<c:chart>" + inChart + "<c:plotArea>" + plotArea + "</c:plotArea></c:chart>" + afterChart,
        }.LoadChart();
    }

    /// <summary>The colors in the theme of the chart, as hexadecimal digits.</summary>
    public static string Hex(Chart chart, ColorSpec? color)
    {
        if (color is null)
        {
            return "none";
        }

        var value = Quantization.ToRgb24(chart.GetEffective().Theme!.Resolve(color));
        return string.Create(CultureInfo.InvariantCulture, $"{value.R:X2}{value.G:X2}{value.B:X2}");
    }

    public static string Hex(Chart chart, Fill fill)
    {
        return fill is SolidFill solid ? Hex(chart, solid.Color) : fill.GetType().Name;
    }
}
