// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws glyph runs with their fill and outline (FR-SCN-130, FR-SCN-135, FR-SCN-136). The transform of the text frame is current.</summary>
internal static class GlyphRunEmitter
{
    /// <summary>Draws a run.</summary>
    internal static void Emit(PositionedGlyphRun run, in TextLineFrame line)
    {
        Emit(run, line.Element.Page.TextInputs.Paints[run.Style.StyleKey], line);
    }

    /// <summary>
    /// Draws a run with the given formatting. One without a fill is drawn invisibly, which keeps the text searchable; so is one that a picture fills,
    /// above the picture, and text in 3D, above its outlines.
    /// </summary>
    internal static void Emit(PositionedGlyphRun run, in TextPaintSource source, in TextLineFrame line)
    {
        if (run.Run.GlyphCount == 0)
        {
            return;
        }

        line.Element.Page.Work.CountGlyphRun();
        DisplayListBuilder builder = line.Element.Builder;
        if (line.IsInvisible)
        {
            DrawInvisibly(builder, run);
            return;
        }

        if (run.IsUpright)
        {
            using BuilderScope upright = builder.Transform(VerticalTextEmitter.UprightToFrame);
            Draw(builder, VerticalTextEmitter.Create(run), run.Coordinates, source, line.ToUpright());
            return;
        }

        Draw(builder, run.Run, run.Coordinates, source, line);
    }

    // The outlines of text in 3D are drawn already; the glyphs keep it searchable (FR-SCN-145).
    private static void DrawInvisibly(DisplayListBuilder builder, PositionedGlyphRun run)
    {
        if (run.IsUpright)
        {
            using BuilderScope upright = builder.Transform(VerticalTextEmitter.UprightToFrame);
            builder.DrawGlyphRun(builder.AddGlyphRun(VerticalTextEmitter.Create(run)));
            return;
        }

        builder.DrawGlyphRun(builder.AddGlyphRun(run.Run));
    }

    private static void Draw(DisplayListBuilder builder, GlyphRun run, in VariationCoordinates coordinates, in TextPaintSource source, in TextLineFrame line)
    {
        Fill fill = RunPaintMapper.GetFill(source);
        bool hasOutline = source.Run.Outline is { Fill: not (null or NoFill) };
        if (ColorGlyphSceneBuilder.Split(run, coordinates, fill, hasOutline, line) is not { } segments)
        {
            DrawText(builder, run, fill, source, line);
            return;
        }

        foreach (ColorGlyphSegment segment in segments)
        {
            if (segment.Glyphs is null)
            {
                DrawText(builder, segment.Run, fill, source, line);
            }
            else
            {
                ColorGlyphSceneBuilder.Draw(segment, coordinates, RunPaintMapper.Add(fill, line), line);
            }
        }
    }

    private static void DrawText(DisplayListBuilder builder, GlyphRun run, Fill fill, in TextPaintSource source, in TextLineFrame line)
    {
        GlyphRunId glyphs = builder.AddGlyphRun(run);
        PaintId? paint = fill is PictureFill picture && TryFill(builder, glyphs, picture, line) ? null : RunPaintMapper.Add(fill, line);
        if (RunPaintMapper.AddOutline(source.Run.Outline, line) is not { } outline)
        {
            builder.DrawGlyphRun(glyphs, paint);
        }
        else if (StrokeEmitter.IsPlain(outline.Line, outline.Style) && !outline.Style.IsHairline)
        {
            builder.DrawGlyphRun(glyphs, paint, builder.AddStroke(outline.Style), outline.Paint);
        }
        else
        {
            // A glyph run has a centered single stroke only.
            builder.DrawGlyphRun(glyphs, paint);
            Path outlines = GlyphRunGeometry.GetOutline(run);
            if (!outlines.IsEmpty)
            {
                StrokeEmitter.Draw(builder, outlines, outline.Style, outline.Line, outline.Paint, FillRule.NonZero);
            }
        }
    }

    private static bool TryFill(DisplayListBuilder builder, GlyphRunId glyphs, PictureFill picture, in TextLineFrame line)
    {
        using BuilderScope clip = builder.ClipGlyphs(glyphs);
        return TextClipFillEmitter.TryDraw(picture, line);
    }
}
