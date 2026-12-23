// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Chart decks with style parts written by hand from [MS-ODRAWXML].</summary>
internal static class StyleDecks
{
    public const string Namespaces = "xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    public const string StyleRelationship = "http://schemas.microsoft.com/office/2011/relationships/chartStyle";

    public const string ColorsRelationship = "http://schemas.microsoft.com/office/2011/relationships/chartColorStyle";

    public const string Style = "<cs:chartStyle " + Namespaces + " id=\"201\">"
        + "<cs:axisTitle><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"><a:lumMod val=\"65000\"/></a:schemeClr></cs:fontRef><cs:defRPr sz=\"1330\" b=\"1\"/><cs:bodyPr rot=\"-60000000\" vert=\"horz\"/></cs:axisTitle>"
        + "<cs:dataPoint mods=\"allowNoFillOverride allowNoLineOverride\"><cs:lnRef idx=\"0\"/><cs:lineWidthScale>1.5</cs:lineWidthScale><cs:fillRef idx=\"1\" mods=\"ignoreCSTransforms\"><cs:styleClr val=\"auto\"><a:shade val=\"50000\"/></cs:styleClr></cs:fillRef><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"major\"/><cs:spPr><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></cs:spPr></cs:dataPoint>"
        + "<cs:dataPointMarkerLayout symbol=\"diamond\" size=\"7\"/>"
        + "<cs:wall><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"none\"><cs:styleClr val=\"3\"/></cs:fontRef></cs:wall>"
        + "</cs:chartStyle>";

    public const string Colors = "<cs:colorStyle " + Namespaces + " meth=\"withinLinear\" id=\"16\"><a:schemeClr val=\"accent1\"/><a:srgbClr val=\"FF0000\"/><cs:variation/><cs:variation><a:lumMod val=\"60000\"/><a:lumOff val=\"40000\"/></cs:variation></cs:colorStyle>";

    public static ChartDeck With(string? style, string? colors)
    {
        return new ChartDeck
        {
            More = (builder, slide, chart) =>
            {
                if (style is not null)
                {
                    _ = builder.AddPart("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", Encoding.UTF8.GetBytes(style));
                    _ = chart.AddRelationship(StyleRelationship, "style1.xml", id: "rId1");
                }

                if (colors is not null)
                {
                    _ = builder.AddPart("/ppt/charts/colors1.xml", "application/vnd.ms-office.chartcolorstyle+xml", Encoding.UTF8.GetBytes(colors));
                    _ = chart.AddRelationship(ColorsRelationship, "colors1.xml", id: "rId2");
                }
            },
        };
    }
}
