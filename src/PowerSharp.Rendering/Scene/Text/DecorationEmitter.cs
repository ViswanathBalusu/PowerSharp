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

    /// <summary>Draws a decoration.</summary>
    /// <remarks>
    /// Measured in PowerPoint: an underline is a shape that is drawn as the glyphs are, with a fill and an outline. The fill is that of <c>a:uFill</c>
    /// or of the run, the outline that of <c>a:uLn</c> or of the run; <c>a:uLn</c> does not set how thick the underline is. A strikethrough
    /// has the fill and the outline of the run, a highlight only its color.
    /// </remarks>
    internal static void Emit(TextDecoration decoration, in TextLineFrame line)
    {
        if (!line.IsInvisible)
        {
            Emit(decoration, decoration.Outline, line);
        }
    }

    /// <summary>Draws a decoration with another outline: the one of bent text.</summary>
    internal static void Emit(TextDecoration decoration, Path path, in TextLineFrame line)
    {
        if (path.IsEmpty)
        {
            return;
        }

        EffectiveRunProperties run = line.Element.Page.TextInputs.Paints[decoration.StyleKey].Run;
        switch (decoration.Kind)
        {
            case TextDecorationKind.Highlight:
                Draw(path, decoration.IsHairline, run.Highlight is { } color ? Fill.Solid(color) : Fill.None, null, line);
                break;
            case TextDecorationKind.Underline:
                Draw(path, decoration.IsHairline, GetFill(run), GetOutline(run), line);
                break;
            default:
                Draw(path, decoration.IsHairline, run.Fill, run.Outline, line);
                break;
        }
    }

    /// <summary>Gets the fill and the outline of an underline or a strikethrough.</summary>
    internal static (Fill Fill, LineProperties? Line) GetFormat(TextDecorationKind kind, EffectiveRunProperties run)
    {
        return (kind == TextDecorationKind.Underline ? GetFill(run) : run.Fill, GetOutline(kind, run));
    }

    /// <summary>Gets the outline of a decoration.</summary>
    internal static LineProperties? GetOutline(TextDecorationKind kind, EffectiveRunProperties run)
    {
        return kind == TextDecorationKind.Underline ? GetOutline(run) : run.Outline;
    }

    private static Fill GetFill(EffectiveRunProperties run)
    {
        return run.UnderlineFill is UnderlineFill.Explicit { Fill: not GroupFill } own ? own.Fill : run.Fill;
    }

    private static LineProperties? GetOutline(EffectiveRunProperties run)
    {
        return run.UnderlineLine is UnderlineLine.Explicit own ? own.Line : run.Outline;
    }

    /// <summary>Draws an outline with a fill and a line.</summary>
    internal static void Draw(Path path, bool isHairline, Fill fill, LineProperties? outline, in TextLineFrame line)
    {
        DisplayListBuilder builder = line.Element.Builder;
        if (fill is not NoFill)
        {
            DrawFill(builder, path, isHairline, fill, line);
        }

        if (RunPaintMapper.AddOutline(outline, line) is { } stroke)
        {
            StrokeEmitter.Draw(builder, path, stroke.Style, stroke.Line, stroke.Paint, FillRule.NonZero);
        }
    }

    private static void DrawFill(DisplayListBuilder builder, Path path, bool isHairline, Fill fill, in TextLineFrame line)
    {
        PathId outline = builder.AddPath(path);

        // No clip is as thin as a hairline, so one below text that a picture fills has the color of plain text.
        if (fill is PictureFill picture && !isHairline && TryFill(builder, outline, picture, line))
        {
            return;
        }

        if (RunPaintMapper.Add(fill, line) is not { } paint)
        {
            return;
        }

        if (isHairline)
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
