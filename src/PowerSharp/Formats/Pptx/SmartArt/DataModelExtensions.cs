// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>The extensions of <c>dgm:dataModel</c>. The link to the drawing is the one that PowerSharp reads (SR-SMA-030, [MS-ODRAWXML]).</summary>
internal static class DataModelExtensions
{
    /// <summary>The namespace of the drawing part, which is also the URI of the extension.</summary>
    internal const string Dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";

    /// <summary>The version that <c>dsp:dataModelExt@minVer</c> names (SR-SMA-122).</summary>
    internal const string MinimumVersion = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    private const string ElementName = "dataModelExt";

    /// <summary>Gets the handler of the extension list; every other extension stays as it is.</summary>
    internal static ExtensionListHandler Handler { get; } = new(new PptxExtensionTable(
        [
            new PptxExtensionRow(
                [new PptxExtensionParent(DataModelReader.Dgm, "dataModel")],
                Dsp,
                "dsp:" + ElementName,
                Dsp,
                PptxExtensionStatus.Confirmed,
                "[MS-ODRAWXML] dataModelExt",
                [18],
                Read,
                Write,
                static owner => ((Owner)owner).Link is not null),
        ]));

    // The reader is on a:ext.
    private static void Read(PptxReadContext context, PptxPartReader reader, object owner)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read() && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.LocalName, ElementName, StringComparison.Ordinal)
                && string.Equals(reader.NamespaceURI, Dsp, StringComparison.Ordinal)
                && ((SmartArtDataModel)owner).DrawingLink is null)
            {
                ((SmartArtDataModel)owner).DrawingLink = new SmartArtDrawingLink(reader.GetAttribute("relId"), reader.GetAttribute("minVer"));
            }
        }
    }

    private static void Write(PptxXmlWriter writer, object owner)
    {
        SmartArtDrawingLink link = ((Owner)owner).Link!;
        writer.StartElement("dsp", ElementName);
        if (link.RelationshipId is { } id)
        {
            writer.WriteAttribute("relId", id);
        }

        if (link.MinimumVersion is { } version)
        {
            writer.WriteAttribute("minVer", version);
        }

        writer.EndElement();
    }

    /// <summary>What the write of the list gets for its owner. The link belongs to the save, which decides whether there is a drawing and what the page calls it.</summary>
    /// <param name="Link">The link, or <see langword="null"/> without a drawing.</param>
    internal sealed record Owner(SmartArtDrawingLink? Link);
}
