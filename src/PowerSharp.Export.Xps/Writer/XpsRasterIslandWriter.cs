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
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>Decides which content XPS cannot express and writes it as raster islands (spec 28 FR-XPS-044, FR-XPS-052 to FR-XPS-057, section 6.6).</summary>
internal static class XpsRasterIslandWriter
{
    /// <summary>Tells whether a command needs an island: a layer with effects, a blend mode or a mask that has no vector form, a paint without a brush, or a sub-list that holds one.</summary>
    public static bool Needs(XpsRendition rendition, DisplayList page, Command command, CommandPayloads payloads, int depth)
    {
        switch (command.Opcode)
        {
            case Opcode.PushLayer:
                LayerParams layer = command.AsPushLayer(payloads).Parameters;
                return layer.Effects is { Count: > 0 }
                    || layer.Blend != BlendMode.Normal
                    || layer.Composite != CompositeOperator.SourceOver
                    || (layer.Mask is { } mask && !XpsOpacityWriter.IsVectorMask(page, mask));
            case Opcode.FillPath:
                return NeedsPaint(rendition, page, page.Resources[command.AsFillPath().Paint], depth);
            case Opcode.StrokePath:
                return NeedsPaint(rendition, page, page.Resources[command.AsStrokePath().Paint], depth);
            case Opcode.DrawGlyphRun:
                DrawGlyphRunView glyphs = command.AsDrawGlyphRun(payloads);
                return (glyphs.FillPaint is { } fill && NeedsPaint(rendition, page, page.Resources[fill], depth))
                    || (glyphs.StrokePaint is { } stroke && NeedsPaint(rendition, page, page.Resources[stroke], depth))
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

    /// <summary>Tells whether a paint has no brush in XPS (FR-XPS-044, FR-XPS-045).</summary>
    public static bool NeedsPaint(XpsRendition rendition, DisplayList page, Paint paint, int depth)
    {
        switch (paint)
        {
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
