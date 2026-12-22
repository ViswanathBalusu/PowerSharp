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

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the outline of a shape (FR-SCN-099 to FR-SCN-106), connectors included, with its arrowheads.</summary>
internal sealed class LineEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        LineProperties line = element.Line;
        if (!element.Format.Line.IsVisible || !element.Outline.Paths.Any(static path => path.IsStroked && !path.Path.IsEmpty))
        {
            return;
        }

        StrokeStyle style = StrokeStyleMapper.Map(line);
        DisplayListBuilder builder = element.Builder;
        using BuilderScope transform = builder.Transform(element.Transform);
        if (LinePaintMapper.Map(line, style, element) is not { } source)
        {
            return;
        }

        ArrowheadShape? head = ArrowheadShape.Of(line.Head, style);
        ArrowheadShape? tail = ArrowheadShape.Of(line.Tail, style);
        List<Path> paths = [.. element.Outline.Paths.Where(static path => path.IsStroked && !path.Path.IsEmpty).Select(static path => path.Path)];

        // PowerPoint puts the head on every subpath of the first open path and the tail on every subpath of the last one.
        int first = head is null ? -1 : paths.FindIndex(static path => !LineEndShortening.HasClosedSubpath(path));
        int last = tail is null ? -1 : paths.FindLastIndex(static path => !LineEndShortening.HasClosedSubpath(path));
        if (first < 0 && last < 0)
        {
            PaintId only = builder.AddPaint(source);
            paths.ForEach(path => Draw(builder, path, style, line, only));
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
            Path path = i == first || i == last ? LineEndShortening.Shorten(paths[i], i == first ? head : null, i == last ? tail : null, heads, tails) : paths[i];
            if (!path.IsEmpty)
            {
                Draw(builder, path, style, line, paint);
            }

            ArrowheadEmitter.Emit(builder, head.GetValueOrDefault(), heads, paint);
            ArrowheadEmitter.Emit(builder, tail.GetValueOrDefault(), tails, paint);
        }
    }

    private static void Draw(DisplayListBuilder builder, Path path, StrokeStyle style, LineProperties line, PaintId paint)
    {
        CompoundLine compound = line.Compound ?? CompoundLine.Single;
        bool isInset = line.Alignment == PenAlignment.Inset && !style.IsHairline;
        if (style.IsHairline || (compound == CompoundLine.Single && !isInset))
        {
            builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), paint);
        }
        else if (compound == CompoundLine.Single && InsetStrokeEmitter.CanClip(path))
        {
            InsetStrokeEmitter.Emit(builder, path, style, paint);
        }
        else
        {
            // PowerPoint also moves the line of an open path to the right of its direction, by half the width.
            foreach (Path band in CompoundLineExpander.Expand(path, style, compound, isInset ? -style.Width / 2 : 0))
            {
                if (!band.IsEmpty)
                {
                    builder.FillPath(builder.AddPath(band), paint, FillRule.NonZero);
                }
            }
        }
    }
}
