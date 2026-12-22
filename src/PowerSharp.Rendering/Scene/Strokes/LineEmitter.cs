// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the outline of a shape (FR-SCN-099 to FR-SCN-105). Arrowheads follow with T24.02.08.</summary>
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
        if (LinePaintMapper.Add(line, style, element) is not { } paint)
        {
            return;
        }

        foreach (ShapePath path in element.Outline.Paths)
        {
            if (path.IsStroked && !path.Path.IsEmpty)
            {
                Draw(builder, path.Path, style, line, paint);
            }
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
