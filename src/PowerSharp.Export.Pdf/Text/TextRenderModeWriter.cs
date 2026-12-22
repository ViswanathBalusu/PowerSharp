// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Content;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>The text rendering modes of ISO 32000-2 Table 104 that the export uses.</summary>
internal enum TextRenderMode
{
    /// <summary>Fills the glyphs.</summary>
    Fill = 0,

    /// <summary>Strokes the glyphs.</summary>
    Stroke = 1,

    /// <summary>Fills and strokes the glyphs.</summary>
    FillStroke = 2,

    /// <summary>Paints nothing; the text can still be found.</summary>
    Invisible = 3,

    /// <summary>Adds the glyphs to the clip.</summary>
    Clip = 7,
}

/// <summary>How the paints of a run are written.</summary>
/// <param name="AsOutline">Whether text operators cannot draw the run, which then becomes outlines.</param>
/// <param name="Mode">The rendering mode.</param>
/// <param name="StrokeAfter">Whether the stroke follows as the stroked outline of the glyphs.</param>
internal readonly record struct TextPaintPlan(bool AsOutline, TextRenderMode Mode, bool StrokeAfter);

/// <summary>Chooses and writes text rendering modes (spec 27 FR-PDF-198, FR-PDF-206, FR-PDF-213, RR-PDF-006).</summary>
internal static class TextRenderModeWriter
{
    /// <summary>Chooses how the paints of a run are written.</summary>
    /// <param name="fill">The paint of the glyphs, or <see langword="null"/> when nothing of it is visible.</param>
    /// <param name="stroke">The stroke, or <see langword="null"/> for none.</param>
    /// <param name="strokePaint">The paint of the stroke, or <see langword="null"/> when nothing of it is visible.</param>
    /// <param name="opacity">The opacity that multiplies the alpha of the paints.</param>
    /// <param name="isBold">Whether the run has a synthetic bold.</param>
    /// <returns>The plan.</returns>
    public static TextPaintPlan Choose(Paint? fill, StrokeStyle? stroke, Paint? strokePaint, float opacity, bool isBold)
    {
        bool hasStroke = stroke is not null && strokePaint is not null;
        if (fill is null && !hasStroke)
        {
            return new TextPaintPlan(false, TextRenderMode.Invisible, false);
        }

        bool opaqueFill = IsOpaque(fill, opacity);
        if (isBold)
        {
            // The stroke of the bold and the fill must not show through each other, and a second stroke needs the bold outline.
            return hasStroke || !opaqueFill ? new TextPaintPlan(true, TextRenderMode.Fill, false) : new TextPaintPlan(false, TextRenderMode.FillStroke, false);
        }

        if (fill is not null and not SolidPaint)
        {
            return new TextPaintPlan(false, TextRenderMode.Clip, hasStroke);
        }

        if (!hasStroke)
        {
            return new TextPaintPlan(false, TextRenderMode.Fill, false);
        }

        bool textStroke = strokePaint is SolidPaint && !PdfContentWriter.NeedsOutline(Path.Empty, stroke!);
        if (fill is null)
        {
            return textStroke ? new TextPaintPlan(false, TextRenderMode.Stroke, false) : new TextPaintPlan(false, TextRenderMode.Invisible, true);
        }

        return textStroke && opaqueFill && IsOpaque(strokePaint, opacity)
            ? new TextPaintPlan(false, TextRenderMode.FillStroke, false)
            : new TextPaintPlan(false, TextRenderMode.Fill, true);
    }

    /// <summary>Sets the colors, the stroke and the rendering mode, outside a text object.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="run">The run.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="fill">The color of the glyphs.</param>
    /// <param name="stroke">The stroke, or <see langword="null"/>.</param>
    /// <param name="strokeColor">The color of the stroke.</param>
    public static void Apply(PdfContentWriter content, GlyphRun run, TextRenderMode mode, ColorF fill, StrokeStyle? stroke, ColorF strokeColor)
    {
        if (mode is TextRenderMode.Fill or TextRenderMode.FillStroke)
        {
            content.SetFillColor(fill);
        }

        if (mode is TextRenderMode.Stroke or TextRenderMode.FillStroke)
        {
            bool isBold = run.SyntheticStyle.IsBold;
            content.SetStrokeColor(isBold ? fill : strokeColor);
            content.SetStrokeStyle(isBold ? new StrokeStyle(run.SyntheticStyle.BoldWidth * run.EmSize, StrokeCap.Flat, StrokeJoin.Round) : stroke!);
        }

        content.SetTextRenderMode((int)mode);
    }

    private static bool IsOpaque(Paint? paint, float opacity)
    {
        return opacity >= 1f && paint is SolidPaint { Color.A: >= 1f };
    }
}
