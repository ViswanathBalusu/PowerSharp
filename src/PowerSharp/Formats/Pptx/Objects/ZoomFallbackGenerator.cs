// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// Writes the fallback of a zoom for applications that do not know zooms (spec 15 FR-MED-163, SR-MED-063): a picture that jumps to the target slide, or to the first slide of the target section. The fallback of
/// a summary zoom is a group with one such picture for each section, the structure of [MS-PPTX] section 2.2.15.
/// </summary>
internal sealed class ZoomFallbackGenerator : IFallbackGenerator
{
    private const string A = PptxNames.DrawingMl;

    private readonly IBlipWriteHost _images;

    /// <summary>Initializes the generator of one part.</summary>
    /// <param name="images">What creates the image relationships of the part.</param>
    public ZoomFallbackGenerator(IBlipWriteHost images)
    {
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
    }

    /// <inheritdoc/>
    public bool WriteFallback(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        switch (shape)
        {
            case SlideZoomFrame slide:
                WriteZoom(services, slide, slide.Target);
                return true;
            case SectionZoomFrame section:
                WriteZoom(services, section, section.Target.FirstSlide);
                return true;
            case SummaryZoomFrame summary:
                WriteSummary(services, summary);
                return true;
            default:
                return false;
        }
    }

    private void WriteZoom(ShapeWriteServices services, ZoomFrame zoom, Slide? target)
    {
        WritePicture(services, zoom, zoom.Image, target, zoom.FormatOrNull);
    }

    /// <summary>Writes a picture that stands for a frame.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="zoom">The frame, whose identity and transform the picture gets.</param>
    /// <param name="image">The picture.</param>
    /// <param name="target">The slide to jump to, or <see langword="null"/>.</param>
    /// <param name="format">The fill and the line, or <see langword="null"/>.</param>
    internal void WritePicture(ShapeWriteServices services, GraphicFrame zoom, PictureFill? image, Slide? target, ShapeFormat? format)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "pic");
        writer.StartElement("p", "nvPicPr");
        WriteNonVisual(services, zoom.Id, zoom.Name, zoom.AltText, zoom.AltTextTitle, zoom.IsHidden, target);
        WriteEmpty(writer, "p", "cNvPicPr");
        WriteEmpty(writer, "p", "nvPr");
        writer.EndElement();
        WritePictureFill(services, image);
        writer.StartElement("p", "spPr");
        if (zoom.DeclaredTransform is { } transform)
        {
            TransformWriter.Write(services, "a", "xfrm", zoom, transform);
        }

        WriteRectangle(writer);
        if (format is not null)
        {
            _ = FillWriter.Write(writer, format.Fill, _images);
            _ = LineWriter.Write(writer, format.Line, blipHost: _images);
        }

        writer.EndElement();
        writer.EndElement();
    }

    private void WriteSummary(ShapeWriteServices services, SummaryZoomFrame summary)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "grpSp");
        writer.StartElement("p", "nvGrpSpPr");
        WriteNonVisual(services, summary.Id, summary.Name, summary.AltText, summary.AltTextTitle, summary.IsHidden, target: null);
        WriteEmpty(writer, "p", "cNvGrpSpPr");
        WriteEmpty(writer, "p", "nvPr");
        writer.EndElement();
        writer.StartElement("p", "grpSpPr");
        Point2D offset = summary.DeclaredTransform?.Offset ?? default;
        Size2D extent = summary.DeclaredTransform?.Extent ?? default;
        writer.StartElement("a", "xfrm");
        WritePoint(writer, "off", offset);
        WriteSize(writer, "ext", extent);

        // The bounds of the items are inside the frame.
        WritePoint(writer, "chOff", default);
        WriteSize(writer, "chExt", extent);
        writer.EndElement();
        writer.EndElement();
        uint id = FirstFreeId(summary);
        foreach (SummaryZoomItem item in summary.Items)
        {
            writer.StartElement("p", "pic");
            writer.StartElement("p", "nvPicPr");
            WriteNonVisual(services, id++, item.Title ?? item.Target.Name, item.Description, title: null, isHidden: false, item.Target.FirstSlide);
            WriteEmpty(writer, "p", "cNvPicPr");
            WriteEmpty(writer, "p", "nvPr");
            writer.EndElement();
            WritePictureFill(services, item.Image);
            writer.StartElement("p", "spPr");
            writer.StartElement("a", "xfrm");
            WritePoint(writer, "off", item.Bounds.Location);
            WriteSize(writer, "ext", item.Bounds.Size);
            writer.EndElement();
            WriteRectangle(writer);
            if (item.FormatOrNull is { } format)
            {
                _ = FillWriter.Write(writer, format.Fill, _images);
                _ = LineWriter.Write(writer, format.Line, blipHost: _images);
            }

            writer.EndElement();
            writer.EndElement();
        }

        writer.EndElement();
    }

    // The pictures of the group are no shapes of the model, so their identifiers follow the highest one of the slide, those of an earlier summary zoom first.
    private static uint FirstFreeId(SummaryZoomFrame summary)
    {
        uint highest = summary.Id;
        uint before = 0;
        bool isBefore = true;
        foreach (Shape shape in summary.Tree?.Descendants() ?? [])
        {
            highest = Math.Max(highest, shape.Id);
            isBefore &= !ReferenceEquals(shape, summary);
            if (isBefore && shape is SummaryZoomFrame other)
            {
                before += (uint)other.Items.Count;
            }
        }

        return highest + before + 1;
    }

    private static void WriteNonVisual(ShapeWriteServices services, uint id, string name, string? description, string? title, bool isHidden, Slide? target)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "cNvPr");
        writer.WriteInt64("id", id);
        writer.WriteAttribute("name", OoxmlValues.EncodeXstring(name));
        if (description is not null)
        {
            writer.WriteAttribute("descr", OoxmlValues.EncodeXstring(description));
        }

        if (title is not null)
        {
            writer.WriteAttribute("title", OoxmlValues.EncodeXstring(title));
        }

        if (isHidden)
        {
            writer.WriteBoolean("hidden", true);
        }

        // A target that was removed has no slide to jump to.
        if (target?.Presentation is not null && services.Seams.Hyperlinks?.AddSlideRelationship(target) is { } relationship)
        {
            writer.StartElement("a", "hlinkClick");
            writer.Writer.WriteAttributeString("id", OoxmlNamespaces.RelationshipsTransitional, relationship);
            writer.WriteAttribute("action", "ppaction://hlinksldjump");
            writer.EndElement();
        }

        writer.EndElement();
    }

    private void WritePictureFill(ShapeWriteServices services, PictureFill? image)
    {
        var fill = new XElement(XName.Get("blipFill", PptxNames.PresentationMl), new XAttribute(XNamespace.Xmlns + "p", PptxNames.PresentationMl), new XAttribute(XNamespace.Xmlns + "a", A));
        GraphicDataXml.SetPictureFill(services.Writer, fill, image, _images, details: null);
        GraphicDataXml.Write(services, fill);
    }

    private static void WriteRectangle(PptxXmlWriter writer)
    {
        writer.StartElement("a", "prstGeom");
        writer.WriteAttribute("prst", "rect");
        WriteEmpty(writer, "a", "avLst");
        writer.EndElement();
    }

    private static void WritePoint(PptxXmlWriter writer, string name, Point2D point)
    {
        writer.StartElement("a", name);
        writer.WriteInt64("x", point.X.Emu);
        writer.WriteInt64("y", point.Y.Emu);
        writer.EndElement();
    }

    private static void WriteSize(PptxXmlWriter writer, string name, Size2D size)
    {
        writer.StartElement("a", name);
        writer.WriteInt64("cx", size.Width.Emu);
        writer.WriteInt64("cy", size.Height.Emu);
        writer.EndElement();
    }

    private static void WriteEmpty(PptxXmlWriter writer, string prefix, string name)
    {
        writer.StartElement(prefix, name);
        writer.EndElement();
    }
}
