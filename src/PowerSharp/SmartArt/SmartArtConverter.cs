// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>Makes ordinary shapes of the drawing of a diagram (spec 18 section 6.12).</summary>
internal static class SmartArtConverter
{
    // Rounding in the files of PowerPoint.
    private const long Tolerance = 2;

    /// <summary>Makes the group that stands for a frame, detached. The coordinates of its shapes are those of the drawing.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="drawing">The drawing to use.</param>
    /// <returns>The group, without the ID of the frame.</returns>
    internal static GroupShape CreateGroup(SmartArtFrame frame, SmartArtDrawing drawing)
    {
        ShapeFrame place = frame.GetEffectiveFrame().Value;
        var size = new Size2D(place.Width, place.Height);
        var group = new GroupShape
        {
            Name = frame.Name,
            AltText = frame.AltText,
            AltTextTitle = frame.AltTextTitle,
            DeclaredDecorative = frame.DeclaredDecorative,
            IsHidden = frame.IsHidden,
            IsUserDrawn = frame.IsUserDrawn,
            DeclaredGroupTransform = new DeclaredGroupTransform(
                place.Offset,
                size,
                default(Point2D),
                size,
                place.Rotation == Angle.Zero ? null : place.Rotation,
                place.FlipHorizontal ? true : null,
                place.FlipVertical ? true : null),
        };
        group.CopyHyperlinksFrom(frame);
        if (frame.ExistingCustomData is { IsEmpty: false } customData)
        {
            group.CreateCustomData(null).CopyFrom(customData);
        }

        var sources = SmartArtStyleSources.Of(frame.Diagram);
        if (CreateBackground(frame.Diagram.Background, size) is { } background)
        {
            group.Shapes.Add(background);
        }

        bool isSolid = false;
        foreach (SmartArtDrawingShape source in drawing.Shapes)
        {
            foreach (AutoShape shape in CreateShapes(source, frame.Diagram, sources))
            {
                group.Shapes.Add(shape);
                isSolid |= shape.FormatOrNull?.Shape3D is not null;
            }
        }

        // The shapes of a diagram stand in one scene (FR-SMA-115), which is that of the group.
        if (isSolid && GetSharedScene(sources) is { } scene)
        {
            group.Format.Scene3D = scene;
        }

        return group;
    }

    /// <summary>Gets the scene that the quick style gives all shapes of a diagram together.</summary>
    /// <param name="sources">The definitions of the diagram.</param>
    /// <returns>The scene, or <see langword="null"/>.</returns>
    internal static Scene3D? GetSharedScene(SmartArtStyleSources sources)
    {
        return SmartArtSceneResolver.Resolve(sources.QuickStyle, null, new SmartArtPoint(string.Empty, PointType.Presentation)).Scene;
    }

    /// <summary>
    /// Gets the style references of a drawing shape. The color of the font is the text color of the colors definition: PowerPoint does not write it into the drawing (docs/smartart/engine-notes.md).
    /// </summary>
    /// <param name="source">The drawing shape.</param>
    /// <param name="diagram">The diagram, whose presentation point the shape names.</param>
    /// <param name="sources">The definitions of the diagram.</param>
    /// <returns>A copy that the caller can use, or <see langword="null"/>.</returns>
    internal static ShapeStyleReference? GetStyle(SmartArtDrawingShape source, SmartArtDiagram diagram, SmartArtStyleSources sources)
    {
        if (source.Style?.Copy() is not { } style)
        {
            return null;
        }

        if (diagram.Data.FindPoint(source.ModelId) is { } point && sources.GetTextColor(point) is { } color)
        {
            style.Font = new FontReference(style.Font.Collection, color);
        }

        return style;
    }

    /// <summary>Gets where the text of a drawing shape is when it has a place of its own.</summary>
    /// <param name="source">The drawing shape, with a text transform.</param>
    /// <returns>The place. Measured in PowerPoint: it does not turn with the shape, its rotation is added to that of the shape, and flips change nothing.</returns>
    internal static DeclaredTransform GetTextPlace(SmartArtDrawingShape source)
    {
        DeclaredTransform text = source.TextTransform!;
        return text with { Rotation = (source.Transform?.Rotation ?? default) + (text.Rotation ?? default) };
    }

    /// <summary>Gets the background of a diagram as a shape: the fill and the line are drawn behind the shapes (RR-SMA-007).</summary>
    /// <param name="background">The background.</param>
    /// <param name="size">The size of the frame.</param>
    /// <returns>The shape, or <see langword="null"/> when there is nothing to see.</returns>
    internal static AutoShape? CreateBackground(SmartArtBackground background, Size2D size)
    {
        bool hasArea = background.Fill is not (null or NoFill) || background.Effects is EffectList { IsEmpty: false } or EffectDag;
        bool hasLine = background.Line?.Fill is not (null or NoFill);
        if (!hasArea && !hasLine)
        {
            return null;
        }

        var shape = new AutoShape
        {
            DeclaredTransform = new DeclaredTransform(default(Point2D), size, null, null, null),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle),
        };
        shape.Format.Fill = background.Fill ?? Fill.None;
        shape.Format.Line = hasLine ? background.Line : new LineProperties(fill: Fill.None);
        shape.Format.Effects = background.Effects;
        return shape;
    }

    private static IEnumerable<AutoShape> CreateShapes(SmartArtDrawingShape source, SmartArtDiagram diagram, SmartArtStyleSources sources)
    {
        TextBody? text = source.Text?.Clone();
        bool ownBox = false;
        if (text is not null)
        {
            RemoveRelationships(text);
            ownBox = source.TextTransform is not null && !TryPlaceInside(source, text);
        }

        if (source.Transform is { } transform)
        {
            var shape = new AutoShape
            {
                Name = source.Name,
                DeclaredTransform = transform,
                DeclaredGeometry = source.Geometry ?? PresetGeometry.Create(PresetShape.Rectangle),
                Style = GetStyle(source, diagram, sources),
                ClickAction = source.ClickAction,
            };
            shape.Format.CopyStateFrom(source.Properties.Format);
            RemoveRelationships(shape.Format);
            RemoveRelationships(shape.Style);
            if (source.Properties.BlackWhiteModeToken is { } token)
            {
                shape.SetBlackWhiteModeFromToken(token);
            }

            if (diagram.Data.FindPoint(source.ModelId) is { PropertySet.Coherent3DOff: true } point)
            {
                // Such a shape does not stand in the scene of the diagram.
                shape.Format.Scene3D ??= SmartArtSceneResolver.Resolve(sources.QuickStyle, sources.GetQuickStyleLabel(point.PropertySet.StyleLabel), point).Scene;
            }

            if (text is not null && !ownBox)
            {
                ((ITextBodyOwner)shape).SetTextBody(text);
            }

            yield return shape;
        }

        if (text is not null && (ownBox || source.Transform is null) && source.TextTransform is not null && text.Paragraphs.Any(static paragraph => paragraph.Items.Count > 0))
        {
            var box = new AutoShape
            {
                IsTextBox = true,
                DeclaredTransform = GetTextPlace(source),
                DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle),
                Style = GetStyle(source, diagram, sources),
            };
            box.Format.Fill = Fill.None;
            box.Format.Line = new LineProperties(fill: Fill.None);
            box.Format.Effects = EffectList.Empty;
            ((ITextBodyOwner)box).SetTextBody(text);
            yield return box;
        }
    }

    // FR-SMA-222: a text rectangle inside a shape that is not turned becomes insets from the text rectangle of the geometry.
    private static bool TryPlaceInside(SmartArtDrawingShape source, TextBody text)
    {
        if (source.Transform is not { Offset: { } offset, Extent: { } extent } shape
            || source.TextTransform is not { Offset: { } textOffset, Extent: { } textExtent } place
            || (shape.Rotation ?? default) != default
            || (place.Rotation ?? default) != default
            || shape.FlipHorizontal == true
            || shape.FlipVertical == true)
        {
            return false;
        }

        double left = (textOffset.X - offset.X).Emu;
        double top = (textOffset.Y - offset.Y).Emu;
        double right = left + textExtent.Width.Emu;
        double bottom = top + textExtent.Height.Emu;
        if (left < -Tolerance || top < -Tolerance || right > extent.Width.Emu + Tolerance || bottom > extent.Height.Emu + Tolerance)
        {
            return false;
        }

        EvaluatedRect area = GeometryEvaluator.EvaluateGeometry(source.Geometry ?? PresetGeometry.Create(PresetShape.Rectangle), extent.Width, extent.Height, default).TextRect;
        TextBodyProperties properties = text.Properties;
        properties.InsetLeft = Inset(properties.InsetLeft, 91_440, left - area.Left);
        properties.InsetTop = Inset(properties.InsetTop, 45_720, top - area.Top);
        properties.InsetRight = Inset(properties.InsetRight, 91_440, area.Right - right);
        properties.InsetBottom = Inset(properties.InsetBottom, 45_720, area.Bottom - bottom);
        return true;

        static Length? Inset(Length? declared, long standard, double distance)
        {
            return Math.Abs(distance) <= Tolerance ? declared : new Length((declared?.Emu ?? standard) + (long)Math.Round(distance, MidpointRounding.AwayFromZero));
        }
    }

    // What is kept as XML and names a relationship of the drawing part means nothing in the part of the page. The images and hyperlinks of the model get relationships of their own when the page is written.
    internal static void RemoveRelationships(TextBody text)
    {
        RemoveRelationships((ModelNode)text);
        RemoveRelationships(text.Properties);
        foreach (Paragraph paragraph in text.Paragraphs)
        {
            RemoveRelationships((ModelNode)paragraph);
            RemoveRelationships(paragraph.Properties);
            RemoveRelationships(paragraph.EndProperties);
            foreach (InlineItem item in paragraph.Items)
            {
                RemoveRelationships(item);
                RemoveRelationships(item switch
                {
                    Run run => run.Properties,
                    TextField field => field.Properties,
                    LineBreak lineBreak => lineBreak.Properties,
                    _ => null,
                });
            }
        }
    }

    private static void RemoveRelationships(ModelNode? node)
    {
        if (node?.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return;
        }

        PreservedPayload[] payloads = preserved.SnapshotPayloads();
        PreservedPayload[] kept = [.. payloads.Where(static payload => payload.RelationshipReferences.Count == 0)];
        if (kept.Length < payloads.Length)
        {
            preserved.RestorePayloads(kept);
        }
    }
}
