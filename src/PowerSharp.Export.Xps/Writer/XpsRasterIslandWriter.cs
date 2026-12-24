// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Xml;
using PowerSharp.Export.Xps.Diagnostics;
using PowerSharp.Export.Xps.Images;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>Decides which content XPS cannot express and writes it as raster islands (spec 28 FR-XPS-044, FR-XPS-052 to FR-XPS-057, section 6.6).</summary>
internal static class XpsRasterIslandWriter
{
    /// <summary>Tells whether a command needs an island: a layer with effects, a blend mode or a mask that has no vector form or whose content needs an island, a paint without a brush, or a sub-list that holds one.</summary>
    public static bool Needs(XpsRendition rendition, DisplayList page, Command command, CommandPayloads payloads, int depth)
    {
        switch (command.Opcode)
        {
            case Opcode.PushLayer:
                LayerParams layer = command.AsPushLayer(payloads).Parameters;
                return layer.Effects is { Count: > 0 }
                    || layer.Blend != BlendMode.Normal
                    || layer.Composite != CompositeOperator.SourceOver
                    || (layer.Mask is { } mask && (!XpsOpacityWriter.IsVectorMask(page, mask) || MaskNeeds(rendition, page, mask, depth)));
            case Opcode.FillPath:
                FillPathView filled = command.AsFillPath();
                return NeedsFill(rendition, page, page.Resources[filled.Path], filled.FillRule, page.Resources[filled.Paint], depth);
            case Opcode.StrokePath:
                StrokePathView stroked = command.AsStrokePath();
                return NeedsStroke(rendition, page, page.Resources[stroked.Path], page.Resources[stroked.Stroke], page.Resources[stroked.Paint], depth);
            case Opcode.DrawImage:
                // A vector image is written as the commands of its sub-list, unless the options ask for pixels.
                return depth < XpsPageEmitter.MaxSubListDepth
                    && page.Resources[command.AsDrawImage(payloads).Image] is ImageResource { VectorContent: { } content } vector
                    && !XpsVectorImageWriter.DrawsPixels(rendition, vector)
                    && rendition.SubListNeeds(page, content, page.Resources.SubLists[content], depth + 1);
            case Opcode.DrawGlyphRun:
                DrawGlyphRunView glyphs = command.AsDrawGlyphRun(payloads);
                return NeedsGlyphs(rendition, page, glyphs, depth)
                    || (rendition.Embedding.Handling == PowerSharp.Rendering.Export.RestrictedFontHandling.Raster
                        && page.Resources[glyphs.GlyphRun] is GlyphRun run && rendition.Embedding.IsRestricted(run.Face));
            case Opcode.DrawList:
                if (depth >= XpsPageEmitter.MaxSubListDepth)
                {
                    return false;
                }

                SubList list = page.Resources.SubLists[command.AsDrawList(payloads).SubList];
                return rendition.SubListNeeds(page, command.AsDrawList(payloads).SubList, list, depth + 1);
            default:
                return false;
        }
    }

    // An alpha mask is written as the commands of its sub-list; a luminosity mask that has a vector form is one gradient.
    private static bool MaskNeeds(XpsRendition rendition, DisplayList page, SoftMask mask, int depth)
    {
        return mask.Kind == SoftMaskKind.Alpha
            && depth < XpsPageEmitter.MaxSubListDepth
            && rendition.SubListNeeds(page, mask.SubList, page.Resources.SubLists[mask.SubList], depth + 1);
    }

    /// <summary>Tells whether a paint has no brush in XPS (FR-XPS-044, FR-XPS-045).</summary>
    public static bool NeedsPaint(XpsRendition rendition, DisplayList page, Paint paint, int depth)
    {
        switch (paint)
        {
            case PatternPaint pattern when XpsPatternWriter.IsVisible(pattern) && !XpsPatternWriter.HasWritableTile(pattern):
                return true;
            case ImagePaint image:
                return page.Resources[image.Image] is ImageResource { IsVector: true };
            case PatternPaint { TileImage: { } tile }:
                return page.Resources[tile] is ImageResource resource && (resource.IsVector || !resource.Effects.IsEmpty);
            case PatternPaint { TileSubList: { } list }:
                return depth < XpsPageEmitter.MaxSubListDepth && rendition.SubListNeeds(page, list, page.Resources.SubLists[list], depth + 1);
            default:
                return paint.Kind is PaintKind.ShapeGradient or PaintKind.SweepGradient
                    || (paint.Kind == PaintKind.RadialGradient && XpsBrushWriter.Plan(paint).Outcome == XpsBrushOutcome.Island);
        }
    }

    private static bool NeedsFill(XpsRendition rendition, DisplayList page, Path path, FillRule rule, Paint paint, int depth)
    {
        return paint is RectGradientPaint rect
            ? XpsRectGradientWriter.Plan(rect).Outcome == XpsRectGradientOutcome.Wedges && !XpsRectGradientWriter.CanPrepare(rect, path, rule)
            : NeedsPaint(rendition, page, paint, depth);
    }

    // The wedges of a rectangle gradient fill the outline of the stroke. The transform to the page, which decides how fine the outline is, is not known inside a sub-list; the bounds of an outline at the scale
    // of the page, with a margin for what a finer or coarser one differs by, answer for all.
    private static bool NeedsStroke(XpsRendition rendition, DisplayList page, Path path, StrokeStyle style, Paint paint, int depth)
    {
        if (paint is not RectGradientPaint rect)
        {
            return NeedsPaint(rendition, page, paint, depth);
        }

        if (path.IsEmpty || XpsRectGradientWriter.Plan(rect).Outcome != XpsRectGradientOutcome.Wedges)
        {
            return false;
        }

        if (!XpsRectGradientWriter.TryCreateStrokeArea(path, style, Matrix3x2.Identity, out Path outline, XpsRectGradientWriter.MaxOutlinedDashes))
        {
            return true;
        }

        if (outline.IsEmpty)
        {
            return false;
        }

        const float RelativeMargin = 0.01f;
        RectangleF bounds = outline.Bounds;
        float margin = XpsRectGradientWriter.OutlineTolerance + (style.Width * RelativeMargin);
        var reach = new PathBuilder()
            .MoveTo(new Vector2(bounds.Left - margin, bounds.Top - margin))
            .LineTo(new Vector2(bounds.Right + margin, bounds.Top - margin))
            .LineTo(new Vector2(bounds.Right + margin, bounds.Bottom + margin))
            .LineTo(new Vector2(bounds.Left - margin, bounds.Bottom + margin))
            .Close()
            .ToPath();
        return !XpsRectGradientWriter.CanPrepare(rect, reach, FillRule.NonZero);
    }

    private static bool NeedsGlyphs(XpsRendition rendition, DisplayList page, DrawGlyphRunView glyphs, int depth)
    {
        Paint? fill = glyphs.FillPaint is { } f ? page.Resources[f] : null;
        Paint? stroke = glyphs.StrokePaint is { } s ? page.Resources[s] : null;
        if ((fill is RectGradientPaint || stroke is RectGradientPaint) && page.Resources[glyphs.GlyphRun] is GlyphRun { GlyphCount: > 0 } run)
        {
            // Such text is drawn as its outlines.
            Path outline = GlyphRunGeometry.GetOutline(run);
            return (fill is not null && NeedsFill(rendition, page, outline, FillRule.NonZero, fill, depth))
                || (stroke is not null && glyphs.Stroke is { } style && NeedsStroke(rendition, page, outline, page.Resources[style], stroke, depth));
        }

        return (fill is not null && NeedsPaint(rendition, page, fill, depth)) || (stroke is not null && NeedsPaint(rendition, page, stroke, depth));
    }

    /// <summary>Writes the island of the commands <paramref name="first"/> to <paramref name="last"/> of the page, then their text as transparent glyphs.</summary>
    /// <param name="rendition">The export.</param>
    /// <param name="emitter">The page emitter, at the scope of the first command.</param>
    /// <param name="page">The page.</param>
    /// <param name="first">The first command.</param>
    /// <param name="last">The command that closes the scope of the first.</param>
    /// <param name="outer">The last command of the outermost scope that is open around the first, or -1.</param>
    /// <param name="ct">Cancellation.</param>
    public static void Write(XpsRendition rendition, XpsPageEmitter emitter, DisplayList page, int first, int last, int outer, CancellationToken ct)
    {
        Command command = page.Commands[first];
        var sheet = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        RectangleF bounds = sheet;
        bool backdrop = false;
        if (page.HasCommandBounds)
        {
            bounds = page.GetCommandBounds(first);
            for (int i = first + 1; i <= last; i++)
            {
                bounds = Union(bounds, page.GetCommandBounds(i));
            }
        }

        if (command.Opcode == Opcode.PushLayer)
        {
            LayerParams layer = command.AsPushLayer(page.Payloads).Parameters;
            backdrop = layer.Blend != BlendMode.Normal || layer.Composite != CompositeOperator.SourceOver;
            if (layer.Effects is { Count: > 0 } effects)
            {
                bounds = EffectBounds.Compute(bounds, effects);
            }

            if (layer.Mask is { Kind: SoftMaskKind.Luminosity })
            {
                rendition.Reporter.Report(DiagnosticDescriptors.LuminosityMaskRasterized);
            }
        }
        else if (command.Opcode is Opcode.FillPath or Opcode.StrokePath)
        {
            Paint paint = page.Resources[command.Opcode == Opcode.FillPath ? command.AsFillPath().Paint : command.AsStrokePath().Paint];
            if (paint.Kind == PaintKind.RadialGradient)
            {
                rendition.Reporter.Report(DiagnosticDescriptors.RadialGradientWithFocalRadius);
            }
        }

        float left = Math.Max(bounds.Left, 0f);
        float top = Math.Max(bounds.Top, 0f);
        float right = Math.Min(bounds.Right, sheet.Right);
        float bottom = Math.Min(bounds.Bottom, sheet.Bottom);
        if (right > left && bottom > top)
        {
            var area = new RectangleF(left, top, right - left, bottom - top);
            float requested = rendition.Options.Images.RasterIslandDpi;

            // A blend layer is drawn over what was painted before it, so its island holds that too and is opaque (FR-XPS-053).
            int from = backdrop ? 0 : first;
            int to = backdrop && outer >= 0 ? outer : last;
            var request = IslandRequest.ForCommandRange(
                page, from, to - from + 1, area, requested, backdrop ? IslandBackground.PageBackground : IslandBackground.Transparent);
            using RasterIsland island = rendition.Backend.Render(request, ct);
            if (island.Dpi < requested)
            {
                rendition.Reporter.Report(DiagnosticDescriptors.RasterIslandResolutionReducedToPixel2);
            }

            rendition.RasterIslands++;
            rendition.RasterIslandPixels += (long)island.PixelSize.Width * island.PixelSize.Height;
            int index = rendition.Images.InternIsland(island.Image);
            rendition.UseImage(index);
            if (Matrix3x2.Invert(emitter.CurrentTransform, out Matrix3x2 inverse))
            {
                RectangleF at = island.Placement;
                Matrix3x2 placement = new Matrix3x2(at.Width, 0f, 0f, at.Height, at.X, at.Y) * inverse;
                emitter.PrepareContent();
                XpsImagePlacement.Write(emitter, index, new RectangleF(0f, 0f, 1f, 1f), placement, 1f);
            }
        }

        emitter.EmitTextOnly(first, last - first + 1, ct);
    }

    private static RectangleF Union(RectangleF a, RectangleF b)
    {
        if (b.IsEmpty)
        {
            return a;
        }

        if (a.IsEmpty)
        {
            return b;
        }

        float left = Math.Min(a.Left, b.Left);
        float top = Math.Min(a.Top, b.Top);
        return new RectangleF(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }
}
