// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Pictures;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the outline of a shape (FR-SCN-099 to FR-SCN-106), connectors included, with its arrowheads.</summary>
internal sealed class LineEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        // The line of a picture has no alignment.
        LineProperties line = element.Shape is PictureFrame ? element.Line with { Alignment = PenAlignment.Center } : element.Line;
        if (!element.Format.Line.IsVisible || !element.Outline.Paths.Any(static path => path.IsStroked && !path.Path.IsEmpty))
        {
            return;
        }

        if (ThreeDEmitter.HasBevel(element))
        {
            line = line with { Join = new MiterJoin() };
        }

        if (SketchProfiles.Get(line.Sketch) is not null)
        {
            // An inset line is cut off at the outline, which a sketched one crosses all the time.
            line = line with { Alignment = PenAlignment.Center };
        }

        StrokeStyle style = StrokeStyleMapper.Map(line);
        DisplayListBuilder builder = element.Builder;
        using BuilderScope transform = builder.Transform(element.Transform);
        if (LinePaintMapper.Map(line, style, element) is not { } source)
        {
            return;
        }

        Draw(
            builder,
            line,
            style,
            source,
            [.. element.Outline.Paths.Where(static path => path.IsStroked && !path.Path.IsEmpty).Select(path => SketchStrokeBuilder.Build(GetCenter(element, path.Path, style), line.Sketch, style.Width, element.Shape.Id))],
            !element.Page.Options.DisableLineEndCropping);
    }

    private static Path GetCenter(ElementContext element, Path path, StrokeStyle style)
    {
        Path center = PictureLine.GetCenter(element, path, style);
        return style.DashArray.IsEmpty || !ReferenceEquals(center, path) ? center : DashStart.Move(path);
    }

    /// <summary>Draws paths with a line and its arrowheads.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="line">The line.</param>
    /// <param name="style">Its stroke style.</param>
    /// <param name="source">Its paint.</param>
    /// <param name="paths">The paths.</param>
    /// <param name="cropsEnds">Whether the line is shortened under its arrowheads.</param>
    internal static void Draw(DisplayListBuilder builder, LineProperties line, StrokeStyle style, Paint source, List<Path> paths, bool cropsEnds)
    {
        using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(builder, PaintRole.Line);
        ArrowheadShape? head = ArrowheadShape.Of(line.Head, style);
        ArrowheadShape? tail = ArrowheadShape.Of(line.Tail, style);

        // PowerPoint puts the head on every subpath of the first open path and the tail on every subpath of the last one.
        int first = head is null ? -1 : paths.FindIndex(static path => !LineEndShortening.HasClosedSubpath(path));
        int last = tail is null ? -1 : paths.FindLastIndex(static path => !LineEndShortening.HasClosedSubpath(path));
        if (first < 0 && last < 0)
        {
            PaintId only = builder.AddPaint(source);
            paths.ForEach(path => StrokeEmitter.Draw(builder, path, style, line, only, ShapeOutline.FillRule));
            return;
        }

        // The line and its heads are one translucent area, which does not darken where they overlap.
        float opacity = 1;
        if (source is SolidPaint { Color.A: < 1 } translucent)
        {
            opacity = translucent.Color.A;
            source = new SolidPaint(translucent.Color with { A = 1 });
        }

        PaintId paint = builder.AddPaint(source);
        using BuilderScope layer = opacity < 1 ? builder.Layer(new LayerParams(opacity)) : default;
        for (int i = 0; i < paths.Count; i++)
        {
            var heads = new List<ArrowheadPlacement>();
            var tails = new List<ArrowheadPlacement>();
            Path path = i == first || i == last ? LineEndShortening.Shorten(paths[i], i == first ? head : null, i == last ? tail : null, heads, tails, cropsEnds) : paths[i];
            if (!path.IsEmpty)
            {
                StrokeEmitter.Draw(builder, path, style, line, paint, ShapeOutline.FillRule);
            }

            ArrowheadEmitter.Emit(builder, head.GetValueOrDefault(), heads, paint);
            ArrowheadEmitter.Emit(builder, tail.GetValueOrDefault(), tails, paint);
        }
    }
}
