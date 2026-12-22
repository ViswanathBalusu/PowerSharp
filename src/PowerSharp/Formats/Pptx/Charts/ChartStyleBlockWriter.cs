// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the style number of a chart (SR-CHM-021): a new chart gets the block with the forms of Office 2007 and Office 2010, a chart that was read keeps the forms that it had. The counterpart of <see cref="ChartStyleBlockReader"/>.</summary>
internal static class ChartStyleBlockWriter
{
    private const string C14 = "c14";

    // The number of an Office 2010 style is that of Office 2007 plus 100.
    private const int Office2010Offset = 100;

    /// <summary>Adds the block.</summary>
    /// <param name="children">The children of <c>c:chartSpace</c>.</param>
    /// <param name="chart">The chart.</param>
    public static void Add(ChartChildren children, Chart chart)
    {
        // PowerPoint formats a chart without the form of Office 2010 differently (title size, colors of the axis lines),
        // so a chart that was read without it does not get it.
        if (!chart.ReadChildren.IsDefaultOrEmpty && !children.WasRead("c14:style"))
        {
            if (children.WasRead("style") || chart.Style != ChartStyle.Default)
            {
                children.Text("style", chart.StyleToken ?? ChartValueFormatter.Format(chart.Style.Number));
            }

            return;
        }

        children.Writer.Use("mc");
        children.Add("style", () => Write(children.Writer, chart));
    }

    private static void Write(ChartXmlWriter writer, Chart chart)
    {
        KeptChartContent? kept = chart.KeptChildren.GetValueOrDefault("style") ?? chart.KeptChildren.GetValueOrDefault("c14:style");
        string fallback = chart.StyleToken ?? ChartValueFormatter.Format(chart.Style.Number);
        if (writer.IsPlanning)
        {
            writer.WriteLeaf("style", fallback, kept);
            return;
        }

        XmlWriter xml = writer.Xml.Writer;
        xml.WriteStartElement("mc", PptxNames.AlternateContent, PptxNames.MarkupCompatibility);
        xml.WriteStartElement("mc", "Choice", PptxNames.MarkupCompatibility);
        xml.WriteAttributeString("Requires", C14);
        xml.WriteAttributeString("xmlns", C14, XNamespace.Xmlns.NamespaceName, ChartExNamespaces.C14);
        xml.WriteStartElement(C14, "style", ChartExNamespaces.C14);
        xml.WriteAttributeString("val", chart.StyleToken ?? ChartValueFormatter.Format(chart.Style.Number + Office2010Offset));
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("mc", "Fallback", PptxNames.MarkupCompatibility);
        writer.WriteLeaf("style", fallback, kept);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
