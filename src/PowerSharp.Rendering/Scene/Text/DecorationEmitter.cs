// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws highlights, underlines and strikethroughs, whose outlines come from text layout (FR-SCN-137 to FR-SCN-140).</summary>
internal static class DecorationEmitter
{
    // A width of 0 is one pixel of the device; the sides of a wave meet in points.
    private static readonly StrokeStyle s_hairline = new(0);

    internal static void Emit(TextDecoration decoration, in TextLineFrame line)
    {
        PageBuildState page = line.Element.Page;
        EffectiveRunProperties run = page.TextInputs.Paints[decoration.StyleKey].Run;

        // The model knows only underlines that follow the text until T11.28.01.
        Fill fill = decoration.Kind != TextDecorationKind.Highlight ? run.Fill : run.Highlight is { } color ? Fill.Solid(color) : Fill.None;
        if (fill is NoFill || decoration.Outline.IsEmpty)
        {
            return;
        }

        DisplayListBuilder builder = page.Builder;
        PathId outline = builder.AddPath(decoration.Outline);

        // No clip is as thin as a hairline, so one below text that a picture fills has the color of plain text.
        if (fill is PictureFill picture && !decoration.IsHairline && TryFill(builder, outline, picture, line))
        {
            return;
        }

        if (RunPaintMapper.Add(fill, line) is not { } paint)
        {
            return;
        }

        if (decoration.IsHairline)
        {
            builder.StrokePath(outline, builder.AddStroke(s_hairline), paint);
        }
        else
        {
            builder.FillPath(outline, paint, FillRule.NonZero);
        }
    }

    private static bool TryFill(DisplayListBuilder builder, PathId outline, PictureFill picture, in TextLineFrame line)
    {
        using BuilderScope clip = builder.Clip(outline, FillRule.NonZero);
        return TextClipFillEmitter.TryDraw(picture, line);
    }
}
