// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes a chart part (<c>c:chartSpace</c> or <c>cx:chartSpace</c>) from its model (spec 16 section 5.14). The counterpart of <see cref="ChartPartReader"/>.</summary>
/// <remarks>
/// Each element has a writer of its own: <see cref="ChartSpaceWriter"/>, <see cref="ChartStyleBlockWriter"/>, <see cref="PlotAreaWriter"/>, <see cref="ChartGroupWriter"/>, <see cref="SeriesWriter"/>
/// and, for titles, legend, layout, text, data and axes, <see cref="ChartElementWriters"/>.
/// </remarks>
internal static class ChartPartWriter
{
    /// <summary>Writes the part.</summary>
    /// <param name="scope">The save.</param>
    /// <param name="part">The part.</param>
    /// <param name="output">The stream.</param>
    /// <param name="chart">The chart, which is classic.</param>
    /// <param name="images">Makes the image relationships of the part.</param>
    /// <param name="hyperlinks">Makes the hyperlink relationships of the part.</param>
    /// <param name="workbookRelationship">The relationship of the part to the workbook of the chart, or <see langword="null"/> when it has none.</param>
    /// <param name="mapRelationship">Gives the identifier to write for a relationship that kept content names, or <see langword="null"/> when they are those of the read.</param>
    /// <param name="newDrawingRelationship">The relationship to a drawing part (user shapes) that the chart did not have in the file, or <see langword="null"/>. That of the file is kept content.</param>
    /// <exception cref="FeatureNotSupportedException">The chart holds something that has no writer yet.</exception>
    public static void Write(
        OperationScope scope,
        PartName part,
        Stream output,
        Chart chart,
        IBlipWriteHost images,
        IHyperlinkWriteHost hyperlinks,
        string? workbookRelationship,
        Func<string, string?>? mapRelationship = null,
        string? newDrawingRelationship = null)
    {
        ArgumentNullException.ThrowIfNull(chart);
        using var writer = new PptxXmlWriter(output, scope, part.Value, omitsInheritedDeclarations: true);
        var xml = new ChartXmlWriter(writer, images, hyperlinks, mapRelationship, isExtended: chart.Kind == ChartKind.Extended);
        if (chart.Kind == ChartKind.Extended)
        {
            ChartEx.ChartExSpaceMapper.Write(xml, chart, workbookRelationship);
        }
        else
        {
            ChartSpaceWriter.Write(xml, chart, workbookRelationship, newDrawingRelationship);
        }

        writer.Complete();
    }
}
