// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// The <c>p:pic</c> inside <c>p:oleObj</c> and <c>p:control</c>, which shows the object where it does not run (spec 15 sections 5.2 and 5.3, SR-MED-023, SR-MED-040). It is not a shape of the slide: its
/// identifier is 0 or that of the object, and its frame repeats the frame of the object.
/// </summary>
/// <param name="Fill">The picture.</param>
/// <param name="Title">The title.</param>
/// <param name="Transform">The frame.</param>
/// <param name="Details">What the reader of the picture kept beside it.</param>
internal sealed record PreviewPicture(PictureFill? Fill, string? Title, DeclaredTransform? Transform, FillReadDetails? Details)
{
    private const string A = PptxNames.DrawingMl;
    private const string P = PptxNames.PresentationMl;

    /// <summary>Reads a <c>p:pic</c>.</summary>
    /// <param name="context">The context of the read.</param>
    /// <param name="reader">The reader, on the start tag.</param>
    /// <param name="images">What resolves the image.</param>
    /// <returns>The picture.</returns>
    public static PreviewPicture Read(PptxReadContext context, PptxPartReader reader, IBlipReadHost images)
    {
        var read = new PreviewPicture(null, null, null, null);
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case "nvPicPr":
                    ForEachChild(reader, child =>
                    {
                        if (child == "cNvPr" && reader.GetAttribute("title") is { } title)
                        {
                            read = read with { Title = OoxmlValues.DecodeXstring(title).Value };
                        }

                        return false;
                    });
                    return true;
                case "blipFill" when read.Fill is null:
                    var details = new FillReadDetails.Builder { Host = images };
                    PictureFill fill = BlipReader.ReadBlipFillCore(context, reader, new PptxValueReader(context, reader), images, details);
                    read = read with { Fill = fill, Details = details.Build() };
                    return true;
                case "spPr":
                    ForEachChild(reader, child =>
                    {
                        if (child != "xfrm" || read.Transform is not null)
                        {
                            return false;
                        }

                        read = read with { Transform = TransformReader.ReadTransform(context, reader).Transform };
                        return true;
                    });
                    return true;
                default:
                    return false;
            }
        });
        return read;
    }

    /// <summary>Calls a function on the start tag of every child of the element that the reader is on, and skips the children that the function does not read.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="read">Reads the child with the local name it gets, or returns <see langword="false"/> without reading.</param>
    public static void ForEachChild(PptxPartReader reader, Func<string, bool> read)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI is not (P or A) || !read(reader.LocalName))
            {
                _ = reader.ReadRawElement(out _);
            }
        }
    }

    /// <summary>Gets the picture of an <c>p:oleObj</c> or <c>p:control</c>, or adds an empty one behind its other children but an extension list.</summary>
    /// <param name="owner">The element.</param>
    /// <returns>The <c>p:pic</c>.</returns>
    public static XElement GetOrAdd(XElement owner)
    {
        XNamespace p = P;
        XNamespace a = A;
        if (owner.Element(p + "pic") is { } existing)
        {
            return existing;
        }

        var created = new XElement(
            p + "pic",
            new XElement(p + "nvPicPr", new XElement(p + "cNvPr", new XAttribute("id", "0"), new XAttribute("name", string.Empty)), new XElement(p + "cNvPicPr"), new XElement(p + "nvPr")),
            new XElement(p + "blipFill"),
            new XElement(p + "spPr", new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst"))));
        if (owner.Element(p + "extLst") is { } extensions)
        {
            extensions.AddBeforeSelf(created);
        }
        else
        {
            owner.Add(created);
        }

        return created;
    }

    /// <summary>Sets the image of a picture.</summary>
    /// <param name="picture">The <c>p:pic</c>.</param>
    /// <param name="part">The writer of the part.</param>
    /// <param name="fill">The image.</param>
    /// <param name="images">The images of the part.</param>
    /// <param name="details">What the read kept beside the image.</param>
    public static void SetFill(XElement picture, PptxXmlWriter part, PictureFill fill, IBlipWriteHost images, FillReadDetails? details)
    {
        XNamespace p = P;
        if (picture.Element(p + "blipFill") is not { } target)
        {
            target = new XElement(p + "blipFill");
            if (picture.Element(p + "nvPicPr") is { } properties)
            {
                properties.AddAfterSelf(target);
            }
            else
            {
                picture.AddFirst(target);
            }
        }

        GraphicDataXml.SetPictureFill(part, target, fill, images, details);
    }

    /// <summary>Sets the title of a picture.</summary>
    /// <param name="picture">The <c>p:pic</c>.</param>
    /// <param name="title">The title, or <see langword="null"/> to remove it.</param>
    public static void SetTitle(XElement picture, string? title)
    {
        XNamespace p = P;
        picture.Element(p + "nvPicPr")?.Element(p + "cNvPr")?.SetAttributeValue("title", title is null ? null : OoxmlValues.EncodeXstring(title));
    }

    /// <summary>Sets the frame of a picture.</summary>
    /// <param name="picture">The <c>p:pic</c>.</param>
    /// <param name="transform">The frame; what it does not state stays.</param>
    public static void SetTransform(XElement picture, DeclaredTransform transform)
    {
        XNamespace a = A;
        XNamespace p = P;
        if (picture.Element(p + "spPr") is not { } properties)
        {
            properties = new XElement(p + "spPr");
            (picture.Element(p + "blipFill") ?? picture.Elements().LastOrDefault())?.AddAfterSelf(properties);
        }

        if (properties.Element(a + "xfrm") is not { } frame)
        {
            frame = new XElement(a + "xfrm");
            properties.AddFirst(frame);
        }

        if (transform.Extent is { } extent)
        {
            Set("ext", "cx", extent.Width.Emu, "cy", extent.Height.Emu);
        }

        if (transform.Offset is { } offset)
        {
            Set("off", "x", offset.X.Emu, "y", offset.Y.Emu);
        }

        if (transform.Rotation is { } rotation)
        {
            frame.SetAttributeValue("rot", rotation.Units == 0 ? null : Format(rotation.Units));
        }

        if (transform.FlipHorizontal is { } flipHorizontal)
        {
            frame.SetAttributeValue("flipH", flipHorizontal ? "1" : null);
        }

        if (transform.FlipVertical is { } flipVertical)
        {
            frame.SetAttributeValue("flipV", flipVertical ? "1" : null);
        }

        void Set(string name, string first, long firstValue, string second, long secondValue)
        {
            if (frame.Element(a + name) is not { } element)
            {
                element = new XElement(a + name);
                if (name == "off")
                {
                    frame.AddFirst(element);
                }
                else
                {
                    frame.Add(element);
                }
            }

            element.SetAttributeValue(first, Format(firstValue));
            element.SetAttributeValue(second, Format(secondValue));
        }
    }

    private static string Format(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
