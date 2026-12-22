// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What is drawn for a graphic frame that nobody renders (FR-SCN-237): the picture of <c>mc:Fallback</c>, else the shapes of the drawing of a
/// SmartArt diagram (<c>dsp:drawing</c>) through the pipeline of shapes, else nothing.
/// </summary>
internal static class FrameFallbackChain
{
    private const string McNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Draws the first fallback that the frame has; <see langword="false"/> when it has none.</summary>
    internal static bool TryDraw(ElementContext element)
    {
        if (ReadFallbackPicture(element) is { } picture)
        {
            DrawPicture(element, picture);
            return true;
        }

        return element.Shape is SmartArtFrame smartArt && TryDrawDrawing(element, smartArt);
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
                    return ImageOf(element, id) is { } image ? new PictureFill(new Blip(image.Reference), mode: new StretchMode(null)) : null;
                }
            }
        }
        catch (XmlException)
        {
            // A block that cannot be read has no picture.
        }

        return null;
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
    private static PresentationImage? ImageOf(ElementContext element, string relationshipId)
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

        return presentation.Images.FirstOrDefault(image => image.SourcePartNames.Contains(target.Value, System.StringComparer.OrdinalIgnoreCase));
    }

    private static bool TryDrawDrawing(ElementContext element, SmartArtFrame frame)
    {
        if (frame.Diagram.Drawing is not { Shapes.Count: > 0 })
        {
            return false;
        }

        foreach ((ElementContext shape, bool fillAndLine) in GetDrawing(element, frame))
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            EmitShape(shape, fillAndLine);
        }

        return true;
    }

    /// <summary>Gets the shapes of the drawing of a diagram at their places, in drawing order; a text with a box of its own is a shape without fill and line.</summary>
    internal static IEnumerable<(ElementContext Shape, bool FillAndLine)> GetDrawing(ElementContext element, SmartArtFrame frame)
    {
        foreach (SmartArtDrawingShape source in frame.Diagram.Drawing?.Shapes ?? [])
        {
            bool hasOwnTextBox = source.TextTransform is not null && source.Text is not null;
            if (source.Transform is not null)
            {
                AutoShape shape = Shape(source, source.Transform, source.Properties.Geometry, hasOwnTextBox ? null : source.Text);
                shape.Format.CopyStateFrom(source.Properties.Format);
                yield return (Place(element, shape, frame), true);
            }

            if (hasOwnTextBox)
            {
                // Measured in PowerPoint: the place of the text does not turn with the shape, and its rotation is added to that of the shape. Flips change nothing.
                DeclaredTransform text = source.TextTransform!;
                Angle rotation = (source.Transform?.Rotation ?? default) + (text.Rotation ?? default);
                yield return (Place(element, Shape(source, text with { Rotation = rotation }, geometry: null, source.Text), frame), false);
            }
        }
    }

    private static ElementContext Place(ElementContext element, AutoShape shape, SmartArtFrame frame)
    {
        shape.AttachTo(frame);
        Matrix3x2 own = element.Page.Components.Transforms.GetShapeTransform(shape, out Primitives.Geometry.SizeF size);
        return new ElementContext(element.Page, shape, element.Ref, own * element.Transform, size);
    }
    // A shape for the time of the drawing: it has the values of the drawing shape and, attached to the frame, the theme of its page.
    private static AutoShape Shape(SmartArtDrawingShape source, DeclaredTransform? transform, ShapeGeometry? geometry, RichText.TextBody? text)
    {
        var shape = new AutoShape
        {
            DeclaredTransform = transform,
            DeclaredGeometry = geometry ?? new PresetGeometry(PresetShape.Rectangle, []),
            Style = source.Style?.Copy(),
        };
        if (text is not null)
        {
            ((RichText.ITextBodyOwner)shape).SetTextBody(text.Clone());
        }

        return shape;
    }

    private static void EmitShape(ElementContext element, bool fillAndLine)
    {
        PageBuildState page = element.Page;
        SceneComponents components = page.Components;
        using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
        using var layer = EmissionScope.Open(page.Builder);
        if (fillAndLine)
        {
            components.Effects?.Open(element);
            Run(components.Fill, element);
        }

        if (element.TextBody is { } body && PlaceholderFilter.HasContent(body))
        {
            Run(components.Text, element);
        }

        if (fillAndLine)
        {
            Run(components.Line, element);
        }
    }

    private static void Run(IElementPart? part, ElementContext element)
    {
        using var scope = EmissionScope.Open(element.Builder);
        part?.Emit(element);
    }
}
