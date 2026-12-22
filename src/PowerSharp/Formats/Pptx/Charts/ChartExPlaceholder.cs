// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Charts.Resources;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the shape that stands for an extended chart when there is no picture of it (SR-CHM-014).</summary>
internal static class ChartExPlaceholder
{
    /// <summary>Gets the text of the shape.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The kind of the chart, with the title when one shows.</returns>
    public static string GetText(Chart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return ChartExPlaceholderText.Format(chart.PlotArea.GroupList.OfType<ExtendedChartGroup>().FirstOrDefault()?.Layout, chart.Title?.GetEffectiveText());
    }

    /// <summary>Writes the shape.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="frame">The frame, whose identity and transform the shape has.</param>
    public static void Write(ShapeWriteServices services, ChartFrame frame)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(frame);
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "sp");
        writer.StartElement("p", "nvSpPr");
        ChartExFallbackWriter.WriteIdentity(writer, frame);
        writer.StartElement("p", "cNvSpPr");
        writer.StartElement("a", "spLocks");
        writer.WriteBoolean("noTextEdit", true);
        writer.EndElement();
        writer.EndElement();
        ChartExFallbackWriter.WriteEmpty(writer, "p", "nvPr");
        writer.EndElement();
        ChartExFallbackWriter.WriteProperties(services, frame);
        writer.StartElement("p", "txBody");
        ChartExFallbackWriter.WriteEmpty(writer, "a", "bodyPr");
        ChartExFallbackWriter.WriteEmpty(writer, "a", "lstStyle");
        writer.StartElement("a", "p");
        writer.StartElement("a", "r");
        writer.StartElement("a", "t");
        writer.Writer.WriteString(OoxmlValues.EncodeXstring(GetText(frame.Chart)));
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();
    }
}
