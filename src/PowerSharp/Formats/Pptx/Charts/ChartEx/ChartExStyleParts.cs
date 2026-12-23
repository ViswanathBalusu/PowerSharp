// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>
/// Adds the chart style part and the chart color style part that an extended chart lacks (SR-CHM-092). PowerPoint 16.0 build 20625 refuses to open a presentation with an extended chart that lacks one of the two, and a style part
/// that lacks one of the entries below. The parts say nothing that changes the look of the chart: each entry has no line, fill or effect of the theme.
/// </summary>
internal static class ChartExStyleParts
{
    private const string Roots = " xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    private static readonly ImmutableArray<string> s_entries =
    [
        "axisTitle", "categoryAxis", "chartArea", "dataLabel", "dataLabelCallout", "dataPoint", "dataPoint3D", "dataPointLine", "dataPointMarker", "dataPointWireframe", "dataTable", "downBar", "dropLine", "errorBar", "floor",
        "gridlineMajor", "gridlineMinor", "hiLoLine", "leaderLine", "legend", "plotArea", "plotArea3D", "seriesAxis", "seriesLine", "title", "trendline", "trendlineLabel", "upBar", "valueAxis", "wall",
    ];

    private static readonly byte[] s_style = Encoding.UTF8.GetBytes(WriteStyle());
    private static readonly byte[] s_colors = Encoding.UTF8.GetBytes(WriteColors());

    /// <summary>Adds the parts that are missing. The style comes before the colors, and both come before the workbook (SR-CHM-006).</summary>
    /// <param name="own">The relationships of the chart part.</param>
    /// <param name="parts">The parts of the save.</param>
    public static void AddMissing(RelationshipCollection own, ClonedParts parts)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(parts);
        Add(PartKind.ChartStyle, ChartRelationshipTypes.ChartStyle, "application/vnd.ms-office.chartstyle+xml", s_style);
        Add(PartKind.ChartColorStyle, ChartRelationshipTypes.ChartColorStyle, "application/vnd.ms-office.chartcolorstyle+xml", s_colors);

        void Add(PartKind kind, string type, string contentType, byte[] content)
        {
            if (!own.Any(relationship => relationship.Type == type && relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && parts.Contains(target)))
            {
                _ = own.AddInternal(type, parts.Add(kind, contentType, "xml", content));
            }
        }
    }

    private static string WriteStyle()
    {
        StringBuilder text = new StringBuilder(XmlDeclaration).Append("<cs:chartStyle").Append(Roots).Append(" id=\"1\">");
        foreach (string entry in s_entries)
        {
            _ = text.Append("<cs:").Append(entry).Append("><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\"/></cs:").Append(entry).Append('>');
        }

        return text.Append("</cs:chartStyle>").ToString();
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
