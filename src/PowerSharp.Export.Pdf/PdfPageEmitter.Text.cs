// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf;

/// <content>Paints glyph runs (S27.10, SR-PDF-022, SR-PDF-027): as text when the font and the paints allow it, otherwise as outlines or pixels with their text.</content>
internal sealed partial class PdfPageEmitter
{
    private readonly PdfTextWriter? _text;

    private void DrawGlyphRun(DrawGlyphRunView view, int depth, CancellationToken ct)
    {
        DisplayList page = _page!;
        GlyphRun run = GetRun(view.GlyphRun);
        if (run.GlyphCount == 0)
        {
            return;
        }

        Paint? fill = view.FillPaint is { } fillId ? GetVisible(page.Resources[fillId], "text") : null;
        StrokeStyle? stroke = view.Stroke is { } strokeId ? page.Resources[strokeId] : null;
        Paint? strokePaint = stroke is not null && view.StrokePaint is { } paintId ? GetVisible(page.Resources[paintId], "the outline of text") : null;
        FontEmbeddingDecision decision = _text!.Decide(run);
        PdfTextRendering rendering = decision.IsEmbedded ? _text.ChooseStyle(run) : decision.Rendering;
        TextPaintPlan plan = TextRenderModeWriter.Choose(fill, stroke, strokePaint, _scaledOpacity, run.SyntheticStyle.IsBold);
        if (rendering == PdfTextRendering.Raster && fill is null or SolidPaint && strokePaint is null or SolidPaint && _text.Rasterizer is not null)
        {
            var paints = new GlyphRunPaints(
                fill is null ? null : Scaled(SolidColor(fill)),
                strokePaint is null ? null : stroke,
                strokePaint is null ? default : Scaled(SolidColor(strokePaint)));
            _text.Rasterizer.Write(_content, Resources, run, paints, decision, run.SyntheticStyle);
            return;
        }

        if (rendering != PdfTextRendering.TextOperators || plan.AsOutline)
        {
            DrawOutlines(run, fill, stroke, strokePaint, depth, ct);
            return;
        }

        ShownRun shown = _text.Use(run, Resources);
        TextRenderMode mode = plan.Mode;
        if (mode == TextRenderMode.Clip)
        {
            Path outline = GlyphRunGeometry.GetOutline(run);
            List<TextSegment> parts = _text.Plan(shown, wholeRun: !outline.IsEmpty);
            if (!outline.IsEmpty)
            {
                FillGlyphs(shown, parts[0], fill!, PathBounds.Compute(outline), depth, ct);
            }
            else
            {
                // Spaces have nothing to clip to, but they are text.
                ShowText(shown, parts, TextRenderMode.Invisible, null, null, null, depth, ct);
            }
        }
        else
        {
            ShowText(shown, _text.Plan(shown), mode, fill, stroke, strokePaint, depth, ct);
        }

        if (plan.StrokeAfter)
        {
            StrokeOutline(GlyphRunGeometry.GetOutline(run), stroke!, strokePaint!, depth, ct);
        }
    }

    private void ShowText(ShownRun shown, List<TextSegment> segments, TextRenderMode mode, Paint? fill, StrokeStyle? stroke, Paint? strokePaint, int depth, CancellationToken ct)
    {
        foreach (TextSegment segment in segments)
        {
            if (segment.AsOutline)
            {
                // FR-PDF-192: glyph 0 is drawn, not shown.
                OutlineTextWriter.BeginActualText(_content, segment.ActualText, OutlineTextWriter.SpanTag);
                PaintOutline(GlyphOutlineFallback.GetOutline(shown.Run, segment.Start), fill, stroke, strokePaint, depth, ct);
                OutlineTextWriter.EndMarkedContent(_content);
                continue;
            }

            TextRenderModeWriter.Apply(
                _content,
                shown.Run,
                mode,
                fill is SolidPaint ? Scaled(SolidColor(fill)) : default,
                stroke,
                strokePaint is SolidPaint ? Scaled(SolidColor(strokePaint)) : default);
            PdfTextWriter.WriteText(_content, shown, segment);
        }
    }

    // FR-PDF-119, FR-PDF-206: the glyphs become the clip of a rectangle with the paint.
    private void FillGlyphs(ShownRun shown, TextSegment segment, Paint fill, RectangleF bounds, int depth, CancellationToken ct)
    {
        if (segment.ActualText is not null)
        {
            OutlineTextWriter.BeginActualText(_content, segment.ActualText, OutlineTextWriter.SpanTag);
        }

        if (_paints is not null && NonSolidPaintRouter.Handles(fill) && !(_patternIslands is not null && NonSolidPaintRouter.NeedsPixels(fill, bounds, null)))
        {
            if (!_paints.TryFillGlyphs(_content, Resources, fill, bounds, (shown, segment), static (content, state) => GlyphRunWriter.Show(content, state.shown, state.segment.Start, state.segment.End), _scaledOpacity))
            {
                throw DepthLimit();
            }
        }
        else
        {
            OpenGlyphClip(shown, segment with { ActualText = null });
            FillOutline(CreateRectangle(bounds), fill, depth, ct);
            _content.RestoreState();
        }

        if (segment.ActualText is not null)
        {
            OutlineTextWriter.EndMarkedContent(_content);
        }
    }

    // SR-PDF-022: q BT 7 Tr … ET; the clip lasts until the matching Q.
    private void OpenGlyphClip(ShownRun shown, TextSegment segment)
    {
        if (!_content.TrySaveState())
        {
            throw DepthLimit();
        }

        _content.SetTextRenderMode((int)TextRenderMode.Clip);
        PdfTextWriter.WriteText(_content, shown, segment);
    }

    private void PushClipGlyphs(GlyphRunId id, ReadOnlySpan<Command> commands, CommandPayloads payloads, int index)
    {
        GlyphRun run = GetRun(id);
        bool isText = run.GlyphCount > 0 && _text!.Decide(run).IsEmbedded;
        bool isShownLater = IsShownLater(id, commands, payloads, index);
        Path outline = GlyphRunGeometry.GetOutline(run);
        if (isText && !run.SyntheticStyle.IsBold && !outline.IsEmpty)
        {
            ShownRun shown = _text!.Use(run, Resources);
            TextSegment segment = _text.Plan(shown, hidden: isShownLater, wholeRun: true)[0];
            OpenGlyphClip(shown, segment);
            Open(ScopeKind.GlyphClip);
            return;
        }

        if (isText && !isShownLater)
        {
            _text!.WriteInvisible(_content, run, Resources);
        }

        // An empty clip lets nothing through, which a text object without outlines would not say.
        if (!_content.TryPushClip(outline, FillRule.NonZero))
        {
            throw DepthLimit();
        }

        Open(ScopeKind.Clip);
    }

    // Whether the run of a clip is drawn after the clip in the same space, as text with a picture fill is; its text must be there once.
    private static bool IsShownLater(GlyphRunId id, ReadOnlySpan<Command> commands, CommandPayloads payloads, int index)
    {
        int transforms = 0;
        for (int i = index + 1; i < commands.Length && transforms >= 0; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.PushTransform:
                    transforms++;
                    break;
                case Opcode.PopTransform:
                    transforms--;
                    break;
                case Opcode.DrawGlyphRun when transforms == 0 && commands[i].AsDrawGlyphRun(payloads).GlyphRun == id:
                    return true;
                default:
                    break;
            }
        }

        return false;
    }

    // FR-PDF-197: the outlines with the paints of the run, and its text for extraction.
    private void DrawOutlines(GlyphRun run, Paint? fill, StrokeStyle? stroke, Paint? strokePaint, int depth, CancellationToken ct)
    {
        string text = ActualTextPlanner.GetText(run);
        if (text.Length > 0)
        {
            OutlineTextWriter.BeginActualText(_content, text, OutlineTextWriter.SpanTag);
        }

        PaintOutline(GlyphRunGeometry.GetOutline(run), fill, stroke, strokePaint, depth, ct);
        if (text.Length > 0)
        {
            OutlineTextWriter.EndMarkedContent(_content);
        }
    }

    private void PaintOutline(Path outline, Paint? fill, StrokeStyle? stroke, Paint? strokePaint, int depth, CancellationToken ct)
    {
        if (outline.IsEmpty)
        {
            return;
        }

        if (fill is not null)
        {
            FillOutline(outline, fill, depth, ct);
        }

        if (stroke is not null && strokePaint is not null)
        {
            StrokeOutline(outline, stroke, strokePaint, depth, ct);
        }
    }

    private void FillOutline(Path outline, Paint paint, int depth, CancellationToken ct)
    {
        if (DrawGradientAsPixels(outline, FillRule.NonZero, null, paint, ct))
        {
            return;
        }

        if (paint is PatternPaint pattern && _patterns is not null)
        {
            FillWithPattern(outline, FillRule.NonZero, pattern, depth, ct);
        }
        else if (paint is ImagePaint image && _islands?.Images is { } pictures)
        {
            PaintWithImage(pictures, outline, FillRule.NonZero, null, image, depth, ct);
        }
        else if (_paints is not null && NonSolidPaintRouter.Handles(paint))
        {
            if (!_paints.TryFill(_content, Resources, outline, FillRule.NonZero, paint, _scaledOpacity))
            {
                throw DepthLimit();
            }
        }
        else
        {
            _content.FillPath(outline, FillRule.NonZero, Scaled(SolidColor(paint)));
        }
    }

    private void StrokeOutline(Path outline, StrokeStyle style, Paint paint, int depth, CancellationToken ct)
    {
        if (DrawStrokeAsPixels(outline, style, paint, ct))
        {
            return;
        }

        if (paint is PatternPaint pattern && _patterns is not null)
        {
            StrokeWithPattern(outline, style, pattern, depth, ct);
        }
        else if (paint is ImagePaint image && _islands?.Images is { } pictures)
        {
            PaintWithImage(pictures, outline, default, style, image, depth, ct);
        }
        else if (_paints is not null && NonSolidPaintRouter.Handles(paint))
        {
            if (!_paints.TryStroke(_content, Resources, outline, style, paint, _scaledOpacity))
            {
                throw DepthLimit();
            }
        }
        else
        {
            _content.StrokePath(outline, style, Scaled(SolidColor(paint)));
        }
    }

    private GlyphRun GetRun(GlyphRunId id)
    {
        if (_text is null)
        {
            throw NotYet("A glyph run", "the text writer of S27.10");
        }

        return _page!.Resources[id] as GlyphRun ?? throw NotYet("A glyph run of another kind", "a GlyphRun");
    }

    private Paint? GetVisible(Paint paint, string what)
    {
        return paint is SolidPaint solid && !Visible(Scaled(solid.Color), what) ? null : paint;
    }

    private static Path CreateRectangle(RectangleF bounds)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(bounds.Left, bounds.Top))
            .LineTo(new Vector2(bounds.Right, bounds.Top))
            .LineTo(new Vector2(bounds.Right, bounds.Bottom))
            .LineTo(new Vector2(bounds.Left, bounds.Bottom))
            .Close()
            .ToPath();
    }
}
