// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Paths;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tables;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>The bounds of an element on its page (FR-SCN-450, spec 24 section 6.18).</summary>
/// <param name="Geometry">The bounds of the outline.</param>
/// <param name="Visual">The bounds with the line, the arrowheads and the effects.</param>
/// <param name="Outline">The outline on the page, when it is not the rectangle of <paramref name="Geometry"/>.</param>
internal sealed record VisualBounds(RectangleF Geometry, RectangleF Visual, Path? Outline)
{
    /// <summary>The line of a sharp corner counts as reaching no farther than this many halves of its width.</summary>
    private const float MaxMiterLimit = 10;

    private const float StrokeTolerance = 0.05f;

    /// <summary>Measures an element. A group reaches as far as its children.</summary>
    internal static VisualBounds Of(ElementContext element)
    {
        return element.Shape switch
        {
            GroupShape => OfGroup(element, static child => child.Bounds.Visual),
            Table { Rows.Count: > 0, Columns.Count: > 0 } => OfTable(element),
            ChartFrame => OfChart(element),
            SmartArtFrame or UnknownGraphicFrame { ReadOnlyDiagram: not null } => OfSmartArt(element),
            InkShape { Traces.Count: > 0 } ink => OfInk(element, ink),
            _ => OfShape(element),
        };
    }

    /// <summary>Gets the rectangle around two; unlike <see cref="RectangleF.Union(RectangleF, RectangleF)"/> it keeps those without a width or height, as of a level line.</summary>
    internal static RectangleF Unite(RectangleF a, RectangleF b)
    {
        return RectangleF.FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }

    /// <summary>Gets the bounds of the outline with the line and the arrowheads, without effects.</summary>
    internal static RectangleF GetContent(ElementContext element)
    {
        Path outline = PathTransform.Transform(element.Outline.Whole, element.Transform);
        return GetContent(element, outline.IsEmpty ? GetBox(element) : outline.Bounds, isExact: false, out _);
    }

    /// <summary>
    /// Gets what an element really covers, where <see cref="Visual"/> leaves room for the sharpest corner that a line could have. A filter of an animation runs over this box.
    /// </summary>
    internal static RectangleF GetDrawn(ElementContext element)
    {
        return element.Shape switch
        {
            GroupShape => OfGroup(element, GetDrawn).Visual,
            AutoShape or Connector or PictureFrame => OfShape(element, isExact: true).Visual,
            _ => element.Bounds.Visual,
        };
    }

    private static RectangleF GetContent(ElementContext element, RectangleF geometry, bool isExact, out float outset)
    {
        RectangleF visual = geometry;
        outset = 0;
        if (element.Shape is AutoShape or Connector or PictureFrame && element.Format.Line.IsVisible && element.Outline.Paths.Any(static path => path.IsStroked && !path.Path.IsEmpty))
        {
            (outset, float around) = GetLineReach(element);
            visual = isExact ? GetStroked(element, geometry, outset) : geometry.Inflate(around, around);
            visual = GetArrowheads(element.Outline, element.Line, element.Transform).Aggregate(visual, Unite);
        }

        if (ThreeDEmitter.GetContourReach(element) is > 0 and var contour)
        {
            visual = Unite(visual, geometry.Inflate(outset + contour, outset + contour));
        }

        if (ThreeDEmitter.GetDepth(element) is { } depth)
        {
            depth = Vector2.TransformNormal(depth, element.Transform);
            visual = Unite(visual, geometry.Inflate(outset, outset).Offset(depth.X, depth.Y));
        }

        return visual;
    }

    // The line with the corners that it has, as wide as it reaches out of the outline on both sides.
    private static RectangleF GetStroked(ElementContext element, RectangleF geometry, float outset)
    {
        if (outset <= 0)
        {
            return geometry;
        }

        StrokeStyle style = StrokeStyleMapper.Map(element.Line);
        var wide = new StrokeStyle(2 * outset, style.Cap, style.Join, Math.Min(style.MiterLimit, MaxMiterLimit));
        return element.Outline.Paths.Where(static path => path.IsStroked && !path.Path.IsEmpty)
            .Select(path => Stroker.Stroke(path.Path, wide, StrokeTolerance)).Where(static path => !path.IsEmpty)
            .Select(path => PathTransform.Transform(path, element.Transform).Bounds).Aggregate(geometry, Unite);
    }

    private static VisualBounds OfShape(ElementContext element, bool isExact = false)
    {
        Path outline = PathTransform.Transform(element.Outline.Whole, element.Transform);
        RectangleF geometry = outline.IsEmpty ? GetBox(element) : outline.Bounds;
        RectangleF visual = GetContent(element, geometry, isExact, out float outset);
        EffectProperties effects = element.Shape is GraphicFrame ? EffectList.Empty : element.Format.Effects.Value;
        visual = AddEffects(element, effects, visual, new EffectPlacement(element.Transform, element.Size, outset));
        if (element.Projection is { } view)
        {
            outline = PathTransform.Transform(outline, view);
            geometry = outline.IsEmpty ? AffineCameraProjector.Project(geometry, view) : outline.Bounds;
            visual = Unite(geometry, AffineCameraProjector.Project(visual, view));
        }

        return new VisualBounds(geometry, visual, outline.IsEmpty ? null : outline);
    }

    /// <summary>Gets how far the line of an element reaches out of its outline: beside a straight side, and at most at a corner.</summary>
    internal static (float Side, float Corner) GetLineReach(ElementContext element)
    {
        if (!ThreeDEmitter.HasBevel(element))
        {
            return GetLineReach(element.Shape, element.Line);
        }

        float half = StrokeStyleMapper.Map(element.Line).Width / 2;
        float noise = SketchProfiles.Get(element.Line.Sketch)?.GetAmplitude(2 * half) ?? 0;
        return (half + noise, (half * MaxMiterLimit) + noise);
    }

    /// <summary>Gets how far a line reaches out of the outline: beside a straight side, and at most at a corner.</summary>
    internal static (float Side, float Corner) GetLineReach(Shape shape, LineProperties line)
    {
        StrokeStyle style = StrokeStyleMapper.Map(line);
        float half = style.Width / 2;

        // The line of a picture lies outside of it, an inset one inside, and a sketched one on both sides.
        SketchProfile? sketch = SketchProfiles.Get(line.Sketch);
        float center = (shape is PictureFrame ? half : 0) + (sketch?.GetAmplitude(style.Width) ?? 0);
        float reach = shape is not PictureFrame && line.Alignment == PenAlignment.Inset && sketch is null ? 0 : half;
        return (center + reach, center + (reach * (style.Join == StrokeJoin.Miter ? Math.Min(style.MiterLimit, MaxMiterLimit) : 1)));
    }

    /// <summary>Gets the bounds of a group with its children and without its own effects.</summary>
    internal static RectangleF GetGroupContent(ElementContext element)
    {
        return GetGroupContent(element, static child => child.Bounds.Visual);
    }

    private static RectangleF GetGroupContent(ElementContext element, Func<ElementContext, RectangleF> getBounds)
    {
        RectangleF visual = GetBox(element);
        foreach (Shape child in ((GroupShape)element.Shape).Shapes)
        {
            // A group is measured before its first child is drawn.
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            if (element.Page.Components.Filter?.IsDrawn(child, element.Page) != false)
            {
                visual = Unite(visual, getBounds(new ElementContext(element.Page, child)));
            }
        }

        return visual;
    }

    private static VisualBounds OfGroup(ElementContext element, Func<ElementContext, RectangleF> getBounds)
    {
        RectangleF visual = GetGroupContent(element, getBounds);
        return new VisualBounds(GetBox(element), AddEffects(element, EffectScope.OfGroup(element.Format.Effects.Value), visual, new EffectPlacement(element.Transform, element.Size, 0)), null);
    }

    /// <summary>The shapes of a SmartArt drawing can reach beyond their frame, and are not cut off there.</summary>
    private static VisualBounds OfSmartArt(ElementContext element)
    {
        RectangleF box = GetBox(element);
        if (!SmartArtSceneBuilder.IsDrawnBuiltIn(element))
        {
            return new VisualBounds(box, box, null);
        }

        return new VisualBounds(box, element.SmartArt.Select(static part => part.Element.Bounds.Visual).Where(static bounds => bounds.IsFinite).Aggregate(box, Unite), null);
    }

    /// <summary>A table has the size of its rows and columns, whatever its frame says.</summary>
    private static VisualBounds OfTable(ElementContext element)
    {
        TableScene scene = element.Table;
        SizeF size = TableScene.ToSize(scene.Content.Layout.Size.Width, scene.Content.Layout.Size.Height);
        var box = new RectangleF(scene.ToPage.M31, scene.ToPage.M32, size.Width, size.Height);
        float outset = TableSceneBuilder.GetOutset(BorderPainter.GetLines(scene));
        EffectProperties effects = scene.Table.GetEffectiveTableFormat().Effects.Value;
        return new VisualBounds(box, AddEffects(element, effects, box.Inflate(outset, outset), new EffectPlacement(scene.ToPage, size, outset)), null);
    }

    /// <summary>Ink reaches as far as its strokes, which can lie beside the frame by half a pen and more.</summary>
    private static VisualBounds OfInk(ElementContext element, InkShape ink)
    {
        VisualBounds frame = OfShape(element);
        return InkRenderer.GetStrokeBounds(ink, element.Size, element.Page.CancellationToken) is { } strokes
            ? frame with { Visual = Unite(frame.Visual, PathTransform.Transform(TableScene.GetRectangle(new SizeF(strokes.Width, strokes.Height)), Matrix3x2.CreateTranslation(strokes.X, strokes.Y) * element.Transform).Bounds) }
            : frame;
    }

    /// <summary>A chart is drawn upright, whatever the rotation of its frame says.</summary>
    private static VisualBounds OfChart(ElementContext element)
    {
        Vector2 corner = ChartRenderer.GetCorner(element);
        var box = new RectangleF(corner.X, corner.Y, element.Size.Width, element.Size.Height);
        return new VisualBounds(box, box, null);
    }

    private static RectangleF AddEffects(ElementContext element, EffectProperties effects, RectangleF content, in EffectPlacement placement)
    {
        // What a fill overlay draws stays inside the content.
        return EffectDagMapper.ToList(effects) is { IsEmpty: false } list ? EffectLayerPlanner.GetBounds(content, list, element.Page.Colors.Theme, placement) : content;
    }

    /// <summary>Gets the bounds of the arrowheads of a line.</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="line">The line.</param>
    /// <param name="transform">The matrix from the outline to the space of the bounds.</param>
    internal static List<RectangleF> GetArrowheads(ShapeOutline outline, LineProperties line, Matrix3x2 transform)
    {
        var bounds = new List<RectangleF>();
        StrokeStyle style = StrokeStyleMapper.Map(line);
        ArrowheadShape? head = ArrowheadShape.Of(line.Head, style);
        ArrowheadShape? tail = ArrowheadShape.Of(line.Tail, style);
        if (head is null && tail is null)
        {
            return bounds;
        }

        // As the line is drawn: the head is on the first open path and the tail on the last one.
        List<Path> paths = [.. outline.Paths.Where(static path => path.IsStroked && !path.Path.IsEmpty).Select(static path => path.Path).Where(static path => !LineEndShortening.HasClosedSubpath(path))];
        for (int i = 0; i < paths.Count; i++)
        {
            var heads = new List<ArrowheadPlacement>();
            var tails = new List<ArrowheadPlacement>();
            _ = LineEndShortening.Shorten(paths[i], i == 0 ? head : null, i == paths.Count - 1 ? tail : null, heads, tails);
            Add(head, heads);
            Add(tail, tails);
        }

        return bounds;

        void Add(ArrowheadShape? shape, List<ArrowheadPlacement> places)
        {
            foreach (ArrowheadPlacement place in places)
            {
                RectangleF box = PathTransform.Transform(ArrowheadEmitter.GetPath(shape!.Value, place), transform).Bounds;

                // The open arrow is a line.
                float around = shape.Value.Type == LineEndType.Arrow ? shape.Value.LineWidth / 2 : 0;
                bounds.Add(box.Inflate(around, around));
            }
        }
    }

    /// <summary>Gets the rectangle around the turned box of an element.</summary>
    internal static RectangleF GetBox(ElementContext element)
    {
        return PathTransform.Transform(TableScene.GetRectangle(element.Size), element.Transform).Bounds;
    }
}
