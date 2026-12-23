// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

namespace PowerSharp.Charts;

/// <summary>
/// The chart style and color style parts of new charts (FR-CHM-203), authored for PowerSharp from the automatic formatting of spec 16 section 6.2: data takes the color of its series,
/// lines and axes are light forms of the text color, and the colors cycle through the accents with the variations of the colorful palette.
/// </summary>
internal static class DefaultChartStyleParts
{
    private const string Roots = " xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";

    private static readonly ImmutableArray<string> s_entries =
    [
        "axisTitle", "categoryAxis", "chartArea", "dataLabel", "dataLabelCallout", "dataPoint", "dataPoint3D", "dataPointLine", "dataPointMarker", "dataPointWireframe", "dataTable", "downBar", "dropLine", "errorBar", "floor",
        "gridlineMajor", "gridlineMinor", "hiLoLine", "leaderLine", "legend", "plotArea", "plotArea3D", "seriesAxis", "seriesLine", "title", "trendline", "trendlineLabel", "upBar", "valueAxis", "wall",
    ];

    private static readonly byte[] s_style = Encoding.UTF8.GetBytes(WriteStyle());
    private static readonly byte[] s_colors = Encoding.UTF8.GetBytes(WriteColors());

    public static byte[] Style => s_style;

    public static byte[] Colors => s_colors;

    private static string WriteStyle()
    {
        StringBuilder text = new StringBuilder(Declaration).Append("<cs:chartStyle").Append(Roots).Append(" id=\"1\">");
        foreach (string entry in s_entries)
        {
            // Data takes the color of its series or point; areas and lines of 2D data take it as fill or as line.
            bool isFilled = entry is "dataPoint" or "dataPoint3D" or "dataPointMarker";
            bool isStroked = entry is "dataPointLine" or "dataPointWireframe" or "trendline";
            string automatic = "<cs:styleClr val=\"auto\"/>";
            _ = text.Append("<cs:").Append(entry).Append('>')
                .Append(isStroked ? "<cs:lnRef idx=\"1\">" + automatic + "</cs:lnRef>" : "<cs:lnRef idx=\"0\"/>")
                .Append(isFilled ? "<cs:fillRef idx=\"1\">" + automatic + "</cs:fillRef>" : "<cs:fillRef idx=\"0\"/>")
                .Append("<cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></cs:fontRef>");
            string? shape = entry switch
            {
                "dataPoint" or "dataPoint3D" or "dataPointMarker" => "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>",
                "dataPointLine" or "trendline" => "<a:ln w=\"28575\" cap=\"rnd\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:round/></a:ln>",
                "categoryAxis" or "valueAxis" or "seriesAxis" => Line(25000, 75000),
                "gridlineMajor" or "gridlineMinor" => Line(15000, 85000),
                "dropLine" or "hiLoLine" or "leaderLine" or "seriesLine" or "errorBar" => Line(75000, 25000),
                "upBar" => "<a:solidFill><a:schemeClr val=\"bg1\"/></a:solidFill>",
                "downBar" => "<a:solidFill><a:schemeClr val=\"tx1\"><a:lumMod val=\"65000\"/><a:lumOff val=\"35000\"/></a:schemeClr></a:solidFill>",
                _ => null,
            };
            if (shape is not null)
            {
                _ = text.Append("<cs:spPr>").Append(shape).Append("</cs:spPr>");
            }

            _ = text.Append("</cs:").Append(entry).Append('>');
            if (entry == "dataPointMarker")
            {
                _ = text.Append("<cs:dataPointMarkerLayout symbol=\"circle\" size=\"5\"/>");
            }
        }

        return text.Append("</cs:chartStyle>").ToString();

        static string Line(int modulation, int offset)
        {
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"tx1\"><a:lumMod val=\"{modulation}\"/><a:lumOff val=\"{offset}\"/></a:schemeClr></a:solidFill></a:ln>");
        }
    }

    private static string WriteColors()
    {
        StringBuilder text = new StringBuilder(Declaration).Append("<cs:colorStyle").Append(Roots).Append(" meth=\"cycle\" id=\"10\">");
        foreach (int accent in Enumerable.Range(1, 6))
        {
            _ = text.Append(System.Globalization.CultureInfo.InvariantCulture, $"<a:schemeClr val=\"accent{accent}\"/>");
        }

        // The variations of the later cycles of the colorful palette: luminance modulation and offset, in thousandths of a percent.
        (int Modulation, int Offset)[] variations = [(0, 0), (60000, 0), (80000, 20000), (80000, 0), (60000, 40000), (50000, 0), (70000, 30000), (70000, 0), (50000, 50000)];
        foreach ((int modulation, int offset) in variations)
        {
            _ = text.Append("<cs:variation>");
            if (modulation != 0)
            {
                _ = text.Append(System.Globalization.CultureInfo.InvariantCulture, $"<a:lumMod val=\"{modulation}\"/>");
            }

            if (offset != 0)
            {
                _ = text.Append(System.Globalization.CultureInfo.InvariantCulture, $"<a:lumOff val=\"{offset}\"/>");
            }

            _ = text.Append("</cs:variation>");
        }

        return text.Append("</cs:colorStyle>").ToString();
    }
}
