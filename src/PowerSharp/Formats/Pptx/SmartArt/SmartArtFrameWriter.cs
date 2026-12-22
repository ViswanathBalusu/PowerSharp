// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Writes a diagram that no file has: its parts, with one number for all of them, the relationships of the page, and <c>dgm:relIds</c> (SR-SMA-003, SR-SMA-004, SR-SMA-120, SR-SMA-121, SR-SMA-124).</summary>
/// <param name="scope">The save.</param>
/// <param name="page">The relationships of the page that shows the diagram.</param>
/// <param name="parts">The parts of the save.</param>
/// <param name="images">Makes the image host of the relationships of a part.</param>
/// <param name="hyperlinks">Makes the hyperlink host of the relationships of a part.</param>
internal sealed class SmartArtFrameWriter(
    OperationScope scope,
    RelationshipCollection page,
    ClonedParts parts,
    Func<RelationshipCollection, IBlipWriteHost> images,
    Func<RelationshipCollection, IHyperlinkWriteHost> hyperlinks)
{
    // The four required parts in the order of dgm:relIds, and the drawing.
    private static readonly PartKind[] s_kinds = [PartKind.DiagramData, PartKind.DiagramLayout, PartKind.DiagramQuickStyle, PartKind.DiagramColors, PartKind.DiagramDrawing];

    /// <summary>Writes <c>a:graphicData</c>.</summary>
    /// <param name="services">The services of the page.</param>
    /// <param name="ids">The relationships of the page to the parts, or <see langword="null"/> for a write without relationships, such as a hash.</param>
    public static void WriteGraphicData(ShapeWriteServices services, DiagramRelationshipIds? ids)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Writer.StartElement("a", "graphicData");
        services.Writer.WriteAttribute("uri", GraphicDataUriTable.SmartArtUri);
        if (ids is { } found)
        {
            // PowerPoint declares the namespace on the element, too.
            XmlWriter writer = services.Writer.Writer;
            writer.WriteStartElement("dgm", "relIds", DataModelReader.Dgm);
            Write("dm", found.Data);
            Write("lo", found.Layout);
            Write("qs", found.QuickStyle);
            Write("cs", found.Colors);
            writer.WriteEndElement();

            void Write(string name, string? id)
            {
                writer.WriteAttributeString("r", name, PptxNames.Relationships, id);
            }
        }

        services.Writer.EndElement();
    }

    /// <summary>Writes the parts of a diagram.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="ids">The relationships of the page to the four required parts.</param>
    /// <param name="hasDrawing">Whether a drawing part was written.</param>
    /// <returns><see langword="false"/> when the diagram has no definitions, so that it cannot be written.</returns>
    public bool TryWrite(SmartArtDiagram diagram, out DiagramRelationshipIds ids, out bool hasDrawing)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ids = default;
        SmartArtDrawing? drawing = diagram.DrawingState == SmartArtDrawingState.Fresh ? diagram.Drawing : null;
        hasDrawing = drawing is not null;
        if (diagram.Definitions is not { Layout: { } layout, QuickStyle: { } quickStyle, Colors: { } colors })
        {
            return false;
        }

        ImmutableArray<PartName> names = parts.AllocateNames(s_kinds.AsSpan(0, hasDrawing ? 5 : 4));
        string[] relationships = new string[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            relationships[i] = page.AddInternal(PptxPartTable.Get(s_kinds[i]).RelationshipTypes[0], names[i]).Id;
        }

        SmartArtDrawingLink? link = hasDrawing ? new SmartArtDrawingLink(relationships[4], DataModelExtensions.MinimumVersion) : null;
        Add(names[0], PartKind.DiagramData, (writer, own) => DataModelWriter.Write(writer, diagram.Data, images(own), hyperlinks(own), link));
        Add(names[1], PartKind.DiagramLayout, (writer, _) => LayoutDefinitionWriter.Write(writer, layout));
        Add(names[2], PartKind.DiagramQuickStyle, (writer, _) => QuickStyleDefinitionWriter.Write(writer, quickStyle));
        Add(names[3], PartKind.DiagramColors, (writer, _) => ColorsDefinitionWriter.Write(writer, colors));
        if (drawing is not null)
        {
            Add(names[4], PartKind.DiagramDrawing, (writer, own) => DrawingPartWriter.Write(writer, drawing, [], images(own), hyperlinks(own)));
        }

        ids = new DiagramRelationshipIds(relationships[0], relationships[1], relationships[2], relationships[3]);
        return true;
    }

    private void Add(PartName name, PartKind kind, Action<PptxXmlWriter, RelationshipCollection> write)
    {
        parts.Add(name, kind, (output, own) => WritePart(scope, name, output, writer => write(writer, own)));
    }

    /// <summary>Writes the XML of one part.</summary>
    /// <param name="scope">The save.</param>
    /// <param name="name">The part.</param>
    /// <param name="output">The stream.</param>
    /// <param name="write">Writes the root element.</param>
    internal static void WritePart(OperationScope scope, PartName name, Stream output, Action<PptxXmlWriter> write)
    {
        using var writer = new PptxXmlWriter(output, scope, name.Value);
        write(writer);
        writer.Complete();
    }
}
