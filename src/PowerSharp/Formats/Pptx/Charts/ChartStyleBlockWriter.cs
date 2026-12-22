// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the style number of a chart in the block with the forms of Office 2007 and Office 2010 (SR-CHM-021). The counterpart of <see cref="ChartStyleBlockReader"/>.</summary>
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
        // A block that needs an unknown namespace was kept: it holds the element that the reader took, and gets the same element.
        if (children.WasRead("style") && !children.WasRead("c14:style") && chart.Preserved.Any(IsAroundStyle))
        {
            children.Text("style", chart.StyleToken ?? ChartValueFormatter.Format(chart.Style.Number));
            return;
        }

        children.Writer.Use("mc");
        children.Add("style", () => Write(children.Writer, chart));

        bool IsAroundStyle(PreservedPayload payload)
        {
            return payload is { Kind: PreservedKind.AlternateContent, Anchor.Kind: PreservedAnchorKind.BeforeChild } && payload.Anchor.ChildIndex == chart.ReadChildren.IndexOf("style");
        }
    }

    private static void Write(ChartXmlWriter writer, Chart chart)
    {
        KeptChartContent? kept = chart.KeptChildren.GetValueOrDefault("style");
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
