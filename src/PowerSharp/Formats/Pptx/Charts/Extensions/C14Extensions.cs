// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Charts.Extensions;

/// <summary>The extensions of Office 2010 (SR-CHM-081). <c>c14:pivotOptions</c> is preserved.</summary>
internal static class C14Extensions
{
    private const string Element = "c14:invertSolidFillFmt";
    private const string Properties = "c14:spPr";
    private const string Fill = "a:solidFill";

    private static readonly ChartSchema s_extension = new(Element);
    private static readonly ChartSchema s_element = new(Properties);

    private static readonly ChartSchema s_properties = new(
        "a:xfrm", "a:custGeom|a:prstGeom", Fill + "|a:noFill|a:gradFill|a:blipFill|a:pattFill|a:grpFill", "a:ln", "a:effectLst|a:effectDag", "a:scene3d", "a:sp3d", "a:extLst");

    /// <summary>Gets the row of the fill of negative values.</summary>
    public static ChartExtension InvertedFill { get; } = new(ChartExtensionUris.InvertedFill, "c14", ChartExNamespaces.C14, ["ser"], s_extension, Read, Write);

    private static bool Read(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name)
    {
        if (name != Element || owner is not ChartSeries series || content.GroupKind is not (ChartGroupKind.Bar or ChartGroupKind.Bar3D or ChartGroupKind.Bubble))
        {
            return false;
        }

        content.ReadInto(kept, child => child == Properties && ReadProperties(), isAlwaysKept: true);
        return true;

        bool ReadProperties()
        {
            content.ReadInto(kept, child => child == Fill && ReadFill(), isAlwaysKept: true);
            return true;
        }

        bool ReadFill()
        {
            series.InvertedFillColor = DrawingColorReader.ReadChoice(content.Reader, new PptxValueReader(content.Context, content.Reader));
            return true;
        }
    }

    // Without the switch for negative values the color has no effect, so a new one is not written then.
    private static void Write(ChartChildren children, ChartExtensionTarget target)
    {
        if (target.Owner is not ChartSeries series)
        {
            return;
        }

        ColorSpec? color = series.InvertedFillColor;
        bool hadFill = children.FindKept(Properties)?.WasRead(Fill) == true;
        if (color is null ? !children.WasRead(Element) || hadFill : !children.WasRead(Element) && !series.InvertIfNegative)
        {
            return;
        }

        children.Inline(Element, s_element, own => own.Inline(Properties, s_properties, properties =>
        {
            if (color is null)
            {
                return;
            }

            properties.Add(Fill, () =>
            {
                ChartXmlWriter writer = target.Writer;
                writer.Use("a");
                if (!writer.IsPlanning)
                {
                    writer.Start(Fill);
                    DrawingColorWriter.WriteChoice(writer.Xml, color);
                    writer.Xml.EndElement();
                }
            });
        }));
    }
}
