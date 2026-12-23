// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the round-trip records of masters and layouts: the theme, the color map, the text styles with nine levels and the layout (FR-PPT-316, FR-PPT-320).
/// </summary>
/// <remarks>
/// A payload is a small Open Packaging package with the part and relationship names that PowerPoint 16.0 uses (measured), or for the color map one XML element. The binary records say
/// the same as far as the format can, so a reader that skips these records loses only what the format lacks.
/// </remarks>
internal static class RoundTripWriter
{
    private const string RelationshipBase = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string ContentTypeBase = "application/vnd.openxmlformats-officedocument.presentationml.";

    /// <summary>Writes the <c>RoundTripTheme12Atom</c> of a theme.</summary>
    /// <param name="writer">The writer, in the master.</param>
    /// <param name="theme">The theme.</param>
    internal static void WriteTheme(RecordWriter writer, Theme theme)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(theme);
        using var content = new MemoryStream();
        ThemeFile.Save(theme, content);
        Write(writer, RecordType.RoundTripTheme12Atom, content);
    }

    /// <summary>Writes the <c>RoundTripColorMapping12Atom</c> of a master.</summary>
    /// <param name="writer">The writer, in the master.</param>
    /// <param name="map">The color map.</param>
    /// <param name="scope">The operation.</param>
    internal static void WriteColorMap(RecordWriter writer, ColorMap map, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(map);
        using var content = new MemoryStream();
        using (var xml = new PptxXmlWriter(content, scope, "clrMap"))
        {
            xml.StartRoot("clrMap", new NamespaceOrder("a", ThemeXml.DrawingMlNamespace));
            ColorMapMapper.WriteAttributes(xml, map);
            xml.EndElement();
            xml.Complete();
        }

        Write(writer, RecordType.RoundTripColorMapping12Atom, content);
    }

    /// <summary>Writes the text styles of a slide master or notes master with all nine levels.</summary>
    /// <param name="writer">The writer, in the master.</param>
    /// <param name="type"><see cref="RecordType.RoundTripOArtTextStyles12Atom"/> or <see cref="RecordType.RoundTripNotesMasterTextStyles12Atom"/>.</param>
    /// <param name="styles">The styles; those of a notes master have the notes style in the place of the body style.</param>
    /// <param name="context">The save.</param>
    internal static void WriteTextStyles(RecordWriter writer, RecordType type, MasterTextStyles styles, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(styles);
        WritePart(writer, type, "slideMaster", context, (output, name, hyperlinks, images) =>
        {
            using var xml = new PptxXmlWriter(output, context.Scope, name);
            var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
            namespaces.Use("a", ThemeXml.DrawingMlNamespace);
            namespaces.Use("r", OoxmlNamespaces.RelationshipsTransitional);
            MasterTextStylesMapper.Write(xml, styles, null, hyperlinks, images, namespaces);
            xml.Complete();
        });
    }

    /// <summary>Writes the <c>RoundTripContentMasterInfo12Atom</c> of a layout without the shapes that the drawing of the content master has.</summary>
    /// <param name="writer">The writer, in the content master.</param>
    /// <param name="page">The layout.</param>
    /// <param name="context">The save.</param>
    internal static void WriteLayout(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        WritePart(
            writer,
            RecordType.RoundTripContentMasterInfo12Atom,
            "slideLayout",
            context,
            (output, name, hyperlinks, images) =>
            {
                var shapes = new PageShapeWriters(images, hyperlinks);
                ShapeChildWriter? next = shapes.Seams.Element;
                shapes.Seams.Element = (services, shape) =>
                    (ReferenceEquals(shape.Parent, page.Page.Shapes) && PlaceholderDrawing.IsDrawnInContentMaster(shape)) || next?.Invoke(services, shape) == true;
                var options = new PageWriteOptions { BlipHost = images, HyperlinkHost = hyperlinks, ShapeTree = shapes.ShapeTree };
                SlideLayoutPartMapper.Write((SlideLayout)page.Page, output, context.Scope, name, options);
            },
            (ushort)Math.Min(page.LayoutNumber, RecordHeader.MaxInstance));
    }

    private static void WritePart(
        RecordWriter writer,
        RecordType type,
        string kind,
        PptWriteContext context,
        Action<Stream, string, RelationshipHyperlinkHost, RelationshipBlipWriteHost> write,
        ushort instance = 0)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        using var package = OpcPackage.Create();
        var name = PartName.Parse("/drs/" + kind + "s/" + kind + "1.xml");
        OpcPart part = package.AddPart(name, ContentTypeBase + kind + "+xml");
        var pictures = new ImagePartWriter(context.Presentation, new PartNameAllocator(), ImageDeduplication.Full, context.Scope.Diagnostics);
        RelationshipBlipWriteHost images = pictures.CreateHost(part.Relationships);
        using (Stream output = part.OpenWrite())
        {
            write(output, name.Value, new RelationshipHyperlinkHost(part.Relationships), images);
        }

        foreach (PartPlanEntry entry in pictures.Entries)
        {
            if (pictures.TryGetContent(entry.Part.Name, out IBlobSource? source))
            {
                using Stream output = package.AddPart(entry.Part.Name, entry.Part.ContentType).OpenWrite();
                using Stream input = source.OpenRead();
                input.CopyTo(output);
            }
        }

        _ = package.Relationships.AddInternal(RelationshipBase + kind, name, "rId1");
        using var content = new MemoryStream();

        // The package reports progress of its own, which must not count as progress of the save.
        using (OperationScope nested = context.Scope.BeginNested())
        {
            package.Save(content, new PackageWriteOptions(), null, nested);
        }

        Write(writer, type, content, instance);
    }

    private static void Write(RecordWriter writer, RecordType type, MemoryStream content, ushort instance = 0)
    {
        writer.WriteAtom((ushort)type, content.GetBuffer().AsSpan(0, (int)content.Length), instance: instance);
    }
}
