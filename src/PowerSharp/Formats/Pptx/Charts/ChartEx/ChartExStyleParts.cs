// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>
/// Adds the chart style part and the chart color style part that an extended chart lacks (SR-CHM-092). PowerPoint 16.0 build 20625 refuses to open a presentation with an extended chart that lacks one of the two, and a style part
/// that lacks one of the entries below. It takes the look of all that the chart does not declare from the style part, and data without a fill there is not drawn. The values are those of <see cref="ExtendedChartFormatting"/>, with which
/// PowerSharp draws such charts.
/// </summary>
internal static class ChartExStyleParts
{
    private const string Roots = " xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    private static readonly ImmutableArray<string> s_entries =
    [
        "axisTitle", "categoryAxis", "chartArea", "dataLabel", "dataLabelCallout", "dataPoint", "dataPoint3D", "dataPointLine", "dataPointMarker", "dataPointWireframe", "dataTable", "downBar", "dropLine", "errorBar", "floor",
        "gridlineMajor", "gridlineMinor", "hiLoLine", "leaderLine", "legend", "plotArea", "plotArea3D", "seriesAxis", "seriesLine", "title", "trendline", "trendlineLabel", "upBar", "valueAxis", "wall",
    ];

    private static readonly byte[] s_colors = Encoding.UTF8.GetBytes(WriteColors());

    /// <summary>Adds the parts that are missing. The style comes before the colors, and both come before the workbook (SR-CHM-006).</summary>
    /// <param name="own">The relationships of the chart part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="layout">The layout of the chart.</param>
    public static void AddMissing(RelationshipCollection own, ClonedParts parts, ExtendedChartLayout layout)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(parts);
        Add(PartKind.ChartStyle, ChartRelationshipTypes.ChartStyle, "application/vnd.ms-office.chartstyle+xml", () => Encoding.UTF8.GetBytes(WriteStyle(layout)));
        Add(PartKind.ChartColorStyle, ChartRelationshipTypes.ChartColorStyle, "application/vnd.ms-office.chartcolorstyle+xml", static () => s_colors);

        void Add(PartKind kind, string type, string contentType, Func<byte[]> getContent)
        {
            if (!own.Any(relationship => relationship.Type == type && relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && parts.Contains(target)))
            {
                _ = own.AddInternal(type, parts.Add(kind, contentType, "xml", getContent()));
            }
        }
    }

    private static string WriteStyle(ExtendedChartLayout layout)
    {
        (ExtendedChartFormatting.PointLine line, int width) = ExtendedChartFormatting.PointLineOf(layout);
        StringBuilder text = new StringBuilder(XmlDeclaration).Append("<cs:chartStyle").Append(Roots).Append(" id=\"1\">");
        foreach (string entry in s_entries)
        {
            bool isPoint = entry is "dataPoint" or "dataPoint3D" or "dataPointMarker";
            bool hasOwnLine = entry == "dataPointLine" || (isPoint && line == ExtendedChartFormatting.PointLine.Own);
            int share = entry is "dataLabel" or "dataLabelCallout" ? ExtendedChartFormatting.LabelShare : ExtendedChartFormatting.TextShare;
            _ = text.Append("<cs:").Append(entry).Append('>')
                .Append(hasOwnLine ? "<cs:lnRef idx=\"0\"><cs:styleClr val=\"auto\"/></cs:lnRef>" : "<cs:lnRef idx=\"0\"/>")
                .Append(isPoint ? "<cs:fillRef idx=\"1\"><cs:styleClr val=\"auto\"/></cs:fillRef>" : "<cs:fillRef idx=\"0\"/>")
                .Append("<cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\">").Append(TextColor(share)).Append("</cs:fontRef>")
                .Append(entry switch
                {
                    "dataPointLine" => Line(ExtendedChartFormatting.ParetoLine, "<a:schemeClr val=\"phClr\"/>", "rnd"),
                    "categoryAxis" or "seriesAxis" or "gridlineMajor" => Line(ExtendedChartFormatting.ThinLine, TextColor(ExtendedChartFormatting.GridShare)),

                    // Without a line of its own the axis gets the one of the categories.
                    "valueAxis" => "<cs:spPr><a:ln><a:noFill/></a:ln></cs:spPr>",
                    "seriesLine" or "leaderLine" => Line(ExtendedChartFormatting.ThinLine, TextColor(ExtendedChartFormatting.ConnectorShare)),
                    _ when isPoint && line == ExtendedChartFormatting.PointLine.Own => Line(width, "<a:schemeClr val=\"phClr\"/>"),
                    _ when isPoint && line == ExtendedChartFormatting.PointLine.Background => Line(width, "<a:schemeClr val=\"bg1\"/>"),
                    _ => string.Empty,
                })
                .Append(entry switch
                {
                    "title" => Size(ExtendedChartFormatting.TitleSize),
                    "axisTitle" => Size(ExtendedChartFormatting.AxisTitleSize),
                    "categoryAxis" or "seriesAxis" or "valueAxis" or "legend" or "dataLabel" or "dataLabelCallout" => Size(ExtendedChartFormatting.TextSize),
                    _ => string.Empty,
                })
                .Append("</cs:").Append(entry).Append('>');
        }

        return text.Append("</cs:chartStyle>").ToString();
    }

    private static string Line(int width, string color, string cap = "flat")
    {
        return string.Create(CultureInfo.InvariantCulture, $"<cs:spPr><a:ln w=\"{width}\" cap=\"{cap}\"><a:solidFill>{color}</a:solidFill><a:round/></a:ln></cs:spPr>");
    }

    private static string Size(int size)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<cs:defRPr sz=\"{size}\"/>");
    }

    private static string TextColor(int share)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<a:schemeClr val=\"tx1\"><a:lumMod val=\"{share}000\"/><a:lumOff val=\"{100 - share}000\"/></a:schemeClr>");
    }

    private static string WriteColors()
    {
        StringBuilder text = new StringBuilder(XmlDeclaration).Append("<cs:colorStyle").Append(Roots).Append(" meth=\"cycle\" id=\"10\">");
        for (char accent = '1'; accent <= '6'; accent++)
        {
            _ = text.Append("<a:schemeClr val=\"accent").Append(accent).Append("\"/>");
        }

        return text.Append("</cs:colorStyle>").ToString();
    }

    private const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
}
