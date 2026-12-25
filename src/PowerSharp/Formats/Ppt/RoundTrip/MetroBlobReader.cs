// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>What the DrawingML of a shape says.</summary>
/// <param name="Shape">The shape, in no tree, or <see langword="null"/> for a background or a package without a shape.</param>
/// <param name="Background">The background, or <see langword="null"/>.</param>
/// <param name="Overhang">How far the binary shape reaches over the shape, or <see langword="null"/> when both have one frame.</param>
internal sealed record MetroContent(Shape? Shape, SlideBackground? Background, MetroOverhang? Overhang = null);

/// <summary>
/// How far the picture of a shape reaches over its frame, as parts of the width and height, positive to the right and down: the <c>preciseEffectOffsets</c> of the
/// <c>downRev</c> part, which PowerPoint writes when an effect needs a picture that is larger than the shape.
/// </summary>
/// <param name="Left">The offset of the left side.</param>
/// <param name="Top">The offset of the top side.</param>
/// <param name="Right">The offset of the right side.</param>
/// <param name="Bottom">The offset of the bottom side.</param>
internal readonly record struct MetroOverhang(double Left, double Top, double Right, double Bottom);

/// <summary>
/// Reads the <c>metroBlob</c> of a shape (FR-PPT-291): the package in which PowerPoint 2007 and later keep the DrawingML of a shape that the binary format cannot
/// describe, which other programs show as the binary shape next to it.
/// </summary>
/// <remarks>
/// <para>
/// The root of the part is the element that the shape has in the shape tree of a slide, <c>p:background</c> on the background shape, or <c>p:E2oFrame</c> for a graphic
/// frame. So the element is put into the shape tree of a page and read as one, with the readers and limits of PPTX files.
/// </para>
/// <para>A package that names no shape, only which older version can show the shape, says nothing about it.</para>
/// </remarks>
internal static class MetroBlobReader
{
    private const string PresentationMl = PptxNames.PresentationMl;
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>Reads a package.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="content">The bytes of the package.</param>
    /// <param name="offset">The offset of the shape, for diagnostics.</param>
    /// <returns>The content, or <see langword="null"/> after PS2212.</returns>
    internal static MetroContent? Read(RoundTripPayloads payloads, Presentation presentation, ReadOnlyMemory<byte> content, long offset)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(presentation);
        return payloads.Read(offset, "metroBlob", () =>
        {
            RoundTripPackage package = payloads.Open(content);
            if ((package.Find("shapeXml") ?? package.Find("graphicFrameDoc")) is not { } part)
            {
                return new MetroContent(null, null);
            }

            using MemoryStream? page = WritePage(payloads, part);
            if (page is null)
            {
                return null;
            }

            MetroContent? result = null;
            package.ReadPart(part, (options, shapes) =>
            {
                var layout = new SlideLayout(presentation);
                using PptxPartReader reader = payloads.Context.OpenStream(page, part.Name.Value);
                _ = CommonSlideDataMapper.Read(payloads.Context, reader, layout, PageSchema.Layout, static _ => { }, options);
                shapes.Complete(layout);
                if (layout.Shapes.Shapes.Count == 0)
                {
                    result = new MetroContent(null, layout.Background);
                    return;
                }

                Shape shape = layout.Shapes.Shapes[0];
                ReadLateParts(layout.Shapes.Shapes);
                _ = layout.Shapes.Shapes.Remove(shape);
                result = new MetroContent(shape, null, ReadOverhang(payloads, package));
            });
            return result;
        });
    }

    private static MetroOverhang? ReadOverhang(RoundTripPayloads payloads, RoundTripPackage package)
    {
        if (package.Find("downRev") is not { } part)
        {
            return null;
        }

        using Stream source = part.Part.OpenRead();
        using XmlReader reader = payloads.Context.OpenUninterpreted(source, part.Name.Value, length: part.Part.Length);
        Span<double> sides = stackalloc double[4];
        bool isFound = false;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || !string.Equals(reader.NamespaceURI, DrawingMl, StringComparison.Ordinal))
            {
                continue;
            }

            int side = reader.LocalName switch
            {
                "l" => 0,
                "t" => 1,
                "r" => 2,
                "b" => 3,
                _ => -1,
            };
            if (side >= 0
                && long.TryParse(reader.GetAttribute("n"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long numerator)
                && long.TryParse(reader.GetAttribute("d"), NumberStyles.None, CultureInfo.InvariantCulture, out long denominator)
                && denominator > 0)
            {
                sides[side] = (double)numerator / denominator;
                isFound = true;
            }
        }

        return isFound ? new MetroOverhang(sides[0], sides[1], sides[2], sides[3]) : null;
    }

    /// <summary>Reads now what the reader of PPTX files leaves until somebody asks for it, because the package is gone then, and marks what its writer writes only for shapes of a file.</summary>
    /// <param name="shapes">The shapes.</param>
    internal static void ReadLateParts(ShapeCollection shapes)
    {
        foreach (Shape shape in ShapeCollection.ListSubtrees(shapes))
        {
            shape.HasReadRotation = shape.DeclaredTransform is { } transform && (transform.Rotation is not null || transform.FlipHorizontal is not null || transform.FlipVertical is not null);
            switch (shape)
            {
                case SmartArtFrame frame:
                    _ = frame.Diagram.Definitions?.Detach();
                    _ = frame.Diagram.Drawing;
                    break;
                case Model3DFrame frame:
                    _ = frame.Model;
                    break;
                case InkShape ink:
                    ink.LeavePart();
                    break;
                case ChartFrame frame:
                    frame.Chart.Data.DetachWorkbookSource();
                    break;
                default:
                    break;
            }
        }
    }

    // Writes a page with the element in it. The copy goes through the reader that forbids document types and counts depth and size.
    private static MemoryStream? WritePage(RoundTripPayloads payloads, PartGraphNode part)
    {
        using Stream source = part.Part.OpenRead();
        using XmlReader reader = payloads.Context.OpenUninterpreted(source, part.Name.Value, length: part.Part.Length);
        if (reader.MoveToContent() != XmlNodeType.Element || !string.Equals(reader.NamespaceURI, PresentationMl, StringComparison.Ordinal))
        {
            return null;
        }

        string? name = reader.LocalName switch
        {
            "background" => "bg",
            "E2oFrame" => "graphicFrame",
            "sp" or "pic" or "cxnSp" or "grpSp" or "graphicFrame" or "contentPart" => reader.LocalName,
            _ => null,
        };
        if (name is null)
        {
            return null;
        }

        var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { CloseOutput = false }))
        {
            writer.WriteStartElement("p", "sldLayout", PresentationMl);
            writer.WriteAttributeString("xmlns", "a", null, DrawingMl);
            writer.WriteStartElement("p", "cSld", PresentationMl);
            bool isBackground = name == "bg";
            if (isBackground)
            {
                Copy(reader, writer, name);
            }

            writer.WriteStartElement("p", "spTree", PresentationMl);
            writer.WriteStartElement("p", "nvGrpSpPr", PresentationMl);
            writer.WriteStartElement("p", "cNvPr", PresentationMl);
            writer.WriteAttributeString("id", "1");
            writer.WriteAttributeString("name", string.Empty);
            writer.WriteEndElement();
            writer.WriteElementString("p", "cNvGrpSpPr", PresentationMl, null);
            writer.WriteElementString("p", "nvPr", PresentationMl, null);
            writer.WriteEndElement();
            writer.WriteElementString("p", "grpSpPr", PresentationMl, null);
            if (!isBackground)
            {
                Copy(reader, writer, name);
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        output.Position = 0;
        return output;
    }

    private static void Copy(XmlReader reader, XmlWriter writer, string name)
    {
        writer.WriteStartElement("p", name, PresentationMl);
        writer.WriteAttributes(reader, false);
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            _ = reader.Read();
            while (reader.Depth > depth)
            {
                writer.WriteNode(reader, false);
            }
        }

        writer.WriteEndElement();
    }
}
