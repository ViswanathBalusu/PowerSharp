// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What is drawn for a graphic frame that nobody renders (FR-SCN-237): the picture of <c>mc:Fallback</c>, else nothing.
/// The shapes of a SmartArt diagram are the matter of <see cref="SmartArtSceneBuilder"/>.
/// </summary>
internal static class FrameFallbackChain
{
    private const string McNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Draws the first fallback that the frame has; <see langword="false"/> when it has none.</summary>
    /// <param name="element">The frame.</param>
    /// <param name="equations">The text with equations that the picture stands for, or <see langword="null"/>.</param>
    internal static bool TryDraw(ElementContext element, TextBody? equations = null)
    {
        if (ReadFallbackPicture(element) is { } picture)
        {
            bool isTagged = equations is not null && MathStructureTags.BeginPicture(element, equations);
            DrawPicture(element, picture);
            if (isTagged)
            {
                element.Builder.EndTag();
            }

            return true;
        }

        return false;
    }

    /// <summary>Draws a picture in the box of a frame, or the placeholder of a missing image.</summary>
    internal static void DrawPicture(ElementContext element, PictureFill picture)
    {
        PictureFill fill = picture.Mode is null ? picture with { Mode = new StretchMode(null) } : picture;
        PageBuildState page = element.Page;
        bool isDrawn = true;
        using (page.Builder.Transform(element.Transform))
        {
            foreach (ShapePath path in element.Outline.Paths.Where(static path => path.Fill != PathFillMode.None && !path.Path.IsEmpty))
            {
                var area = new FillArea(fill, path.Path, element.Size, page.Colors.Theme, element.Ref)
                {
                    FillRule = ShapeOutline.FillRule,
                    Shape = element.Shape,
                    Mode = path.Fill,
                    ToPage = element.Transform,
                };
                isDrawn &= PictureFillEmitter.TryDraw(page, fill, area);
            }
        }

        if (!isDrawn)
        {
            MissingImageEmitter.Report(page, fill.Blip, element.Ref);
            MissingImageEmitter.Emit(element);
        }
    }

    // The first picture of the mc:Fallback branch of the block that the frame was read from.
    private static PictureFill? ReadFallbackPicture(ElementContext element)
    {
        if (element.Shape.AlternateContent is not { IsFallbackSelected: false, Block: { Text: { } text } block })
        {
            return null;
        }

        var names = new NameTable();
        var namespaces = new XmlNamespaceManager(names);
        foreach (PreservedNamespace declaration in block.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns"))
            {
                namespaces.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
            }
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, NameTable = names };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings, new XmlParserContext(names, namespaces, null, XmlSpace.None));
            if (!reader.ReadToFollowing("Fallback", McNamespace))
            {
                return null;
            }

            using XmlReader fallback = reader.ReadSubtree();
            while (fallback.Read())
            {
                if (fallback.NodeType == XmlNodeType.Element && fallback.LocalName == "blip" && RelationshipOf(fallback) is { } id)
                {
                    return ImageOf(element, id) is { } image ? new PictureFill(image, mode: new StretchMode(ReadFillRect(fallback))) : null;
                }
            }
        }
        catch (XmlException)
        {
            // A block that cannot be read has no picture.
        }

        return null;
    }

    // The picture of a text with equations reaches beyond the box of its shape by negative offsets.
    private static RelativeRect? ReadFillRect(XmlReader blip)
    {
        while (blip.Read() && !(blip.NodeType == XmlNodeType.EndElement && blip.LocalName == "blipFill"))
        {
            if (blip.NodeType == XmlNodeType.Element && blip.LocalName == "fillRect")
            {
                return new RelativeRect(SideOf(blip, "l"), SideOf(blip, "t"), SideOf(blip, "r"), SideOf(blip, "b"));
            }
        }

        return null;
    }

    // ST_Percentage: thousandths of a percent, or a number with a percent sign.
    private static Ratio SideOf(XmlReader fillRect, string name)
    {
        string? value = fillRect.GetAttribute(name);
        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int units) ? new Ratio(units)
            : value is not null && Ratio.TryParse(value, CultureInfo.InvariantCulture, out Ratio ratio) ? ratio : Ratio.Zero;
    }

    private static string? RelationshipOf(XmlReader blip)
    {
        while (blip.MoveToNextAttribute())
        {
            if (blip.LocalName == "embed" && blip.NamespaceURI.EndsWith("/relationships", System.StringComparison.Ordinal))
            {
                return blip.Value;
            }
        }

        return null;
    }

    // The image that a relationship of the part of the frame's page targets.
    private static Blip? ImageOf(ElementContext element, string relationshipId)
    {
        ModelNode? node = element.Shape.Parent;
        while (node is not (null or SlideBase))
        {
            node = node.Parent;
        }

        Presentation presentation = element.Page.Snapshot.Presentation;
        if (node is not SlideBase slide
            || presentation.SourcePackage is not { } package
            || !package.Pages.TryGetValue(slide, out SourcePage? source)
            || package.Content.Tracker is not { } tracker
            || !tracker.TryGetPart(source.Part.Name, out SourcePart? part)
            || part!.Relationships.FirstOrDefault(r => r.Id == relationshipId)?.ResolvedTarget is not { } target)
        {
            return null;
        }

        if (presentation.Images.FirstOrDefault(image => image.SourcePartNames.Contains(target.Value, System.StringComparer.OrdinalIgnoreCase)) is { } known)
        {
            return new Blip(known.Reference);
        }

        // Mostly nothing else of the document shows the picture, and then it is no image of the model.
        return element.Page.Request.Caches.LinkedImages.AddPart(element.Page, package.Package.GetPart(target)) is { } link ? new Blip(link: link) : null;
    }
}
