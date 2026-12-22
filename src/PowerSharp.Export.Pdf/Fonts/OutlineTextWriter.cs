// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Export;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>The paints of a glyph run as the content writer draws them: the fill color, and the stroke style with its color.</summary>
/// <param name="Fill">The fill color, or <see langword="null"/> when the glyphs are not filled.</param>
/// <param name="Stroke">The stroke style of the glyph outlines, or <see langword="null"/> when they are not stroked.</param>
/// <param name="StrokeColor">The stroke color; ignored without <paramref name="Stroke"/>.</param>
internal readonly record struct GlyphRunPaints(ColorF? Fill, StrokeStyle? Stroke = null, ColorF StrokeColor = default);

/// <summary>
/// The writer of the <see cref="PdfTextRendering.Raster"/> branch of restricted fonts (spec 27 FR-PDF-195): it draws a run as a raster island and
/// writes its text invisibly (<c>3 Tr</c>) in <see cref="FontEmbeddingDecision.InvisibleTextFace"/>, embedded through the font registry.
/// </summary>
/// <remarks>
/// The island needs the image XObjects of S27.08 and the invisible text the text operators of S27.10, neither of which exists when this seam is
/// made; the run writer of S27.10 implements it with them and passes it to <see cref="OutlineTextWriter.WriteRestricted"/>.
/// </remarks>
internal interface IRestrictedRunRasterizer
{
    /// <summary>Draws a run of a face that may not be embedded as a raster island with invisible text.</summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <param name="resources">The resources of the content stream, for the image and the font of the invisible text.</param>
    /// <param name="run">The run.</param>
    /// <param name="paints">The paints of the run.</param>
    /// <param name="decision">The decision of the face, whose <see cref="FontEmbeddingDecision.InvisibleTextFace"/> carries the invisible text.</param>
    /// <param name="style">The synthetic style of the run.</param>
    void Write(PdfContentWriter content, PdfResourceScope resources, GlyphRun run, in GlyphRunPaints paints, FontEmbeddingDecision decision, SyntheticStyle style);
}

/// <summary>
/// Draws glyph runs as filled glyph outlines in a marked-content sequence with ActualText (spec 27 FR-PDF-195, FR-PDF-197): the fallback for
/// fonts whose <c>fsType</c> forbids embedding (<see cref="RestrictedFontHandling.Outline"/>) and for font programs that cannot be read
/// (FR-PDF-208), so that the page looks as it would with the font and the text still extracts.
/// </summary>
/// <remarks>
/// <para>
/// <b>Geometry.</b> The outline of every glyph is <see cref="IFontFaceRef.GetOutline"/> placed by <see cref="GlyphRunGeometry.GetOutline(GlyphRun, SyntheticStyle)"/>,
/// the same helper that rasterizers and glyph clips use, so the glyphs land where every other backend draws them; synthetic bold and oblique
/// are part of that outline. The run's outline is one path, filled with the non-zero rule in the run's fill color and stroked with the run's
/// stroke; an opaque fill and stroke are one <c>B</c> as for any path (FR-PDF-058).
/// </para>
/// <para>
/// <b>Text.</b> The paths are enclosed in <c>/Span &lt;&lt;/ActualText (…)&gt;&gt; BDC</c> … <c>EMC</c> (ISO 32000-2 section 14.9.4), whose text is the
/// source text that the clusters of the run cover, in logical order, as a text string (printable ASCII literally, anything else in UTF-16BE
/// with a byte-order mark). A run without source text is drawn without the sequence. The sequence is written where the run is, so it sits
/// inside the marked content of the run's structure tag that the tagging of S27.16 writes around it, and the outlines keep that tag. Marked
/// content may not start inside a text object: the caller writes a run outside <c>BT</c> and <c>ET</c>.
/// </para>
/// </remarks>
internal static class OutlineTextWriter
{
    /// <summary>Gets the tag of the marked-content sequence that carries the ActualText.</summary>
    public static ReadOnlySpan<byte> SpanTag => "Span"u8;

    /// <summary>Gets the text that a run stands for: the source text from the first character to the last that its clusters cover, in logical order.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The text; empty when no cluster covers a character.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    public static string GetActualText(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        int start = int.MaxValue;
        int end = 0;
        foreach (GlyphCluster cluster in run.Clusters)
        {
            if (cluster.Length > 0)
            {
                start = Math.Min(start, cluster.Start);
                end = Math.Max(end, cluster.Start + cluster.Length);
            }
        }

        return start >= end ? string.Empty : run.SourceText[start..end];
    }

    /// <summary>Opens a marked-content sequence with an ActualText property list: <c>/tag &lt;&lt;/ActualText (text)&gt;&gt; BDC</c>.</summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <param name="text">The text that replaces the content of the sequence for extraction.</param>
    /// <param name="tag">The tag, a name without the solidus; <see cref="SpanTag"/> for the fallbacks of the text writer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is not a valid name.</exception>
    public static void BeginActualText(PdfContentWriter content, ReadOnlySpan<char> text, ReadOnlySpan<byte> tag)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArrayBufferWriter<byte> properties = new(text.Length + 32);
        PdfValueWriter values = new(properties);
        values.BeginDictionary();
        values.WriteName("ActualText"u8);
        values.WriteTextString(text);
        values.EndDictionary();
        content.WriteNameOperand(tag);
        content.WriteSerializedOperand(properties.WrittenSpan);
        content.WriteOperator("BDC"u8);
    }

    /// <summary>Closes the innermost marked-content sequence with <c>EMC</c>.</summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static void EndMarkedContent(PdfContentWriter content)
    {
        ArgumentNullException.ThrowIfNull(content);
        content.WriteOperator("EMC"u8);
    }

    /// <summary>
    /// Draws a run as filled (and stroked) glyph outlines in a <c>/Span</c> with the ActualText of <see cref="GetActualText"/> (FR-PDF-197). A run
    /// without glyphs writes nothing; paints whose alpha is 0 draw nothing.
    /// </summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <param name="run">The run, in the current user space of <paramref name="content"/>.</param>
    /// <param name="paints">The paints of the run; an alpha between 0 and 1 is applied as the content writer applies it.</param>
    /// <param name="style">The synthetic bold and oblique of the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> or <paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A coordinate of the outline leaves the range of <see cref="float"/>.</exception>
    public static void Write(PdfContentWriter content, GlyphRun run, in GlyphRunPaints paints, SyntheticStyle style = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(run);
        if (run.GlyphCount == 0)
        {
            return;
        }

        Path outline = GlyphRunGeometry.GetOutline(run, style);
        string text = GetActualText(run);
        bool span = text.Length != 0;
        if (span)
        {
            BeginActualText(content, text, SpanTag);
        }

        Paint(content, outline, paints);
        if (span)
        {
            EndMarkedContent(content);
        }
    }

    /// <summary>
    /// Draws a run of a face that is not embedded as its decision says: outlines (<see cref="PdfTextRendering.Outline"/>) or a raster island
    /// with invisible text through <paramref name="rasterizer"/> (<see cref="PdfTextRendering.Raster"/>).
    /// </summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="run">The run.</param>
    /// <param name="paints">The paints of the run.</param>
    /// <param name="decision">The decision of <see cref="EmbeddingPermissionPolicy.Decide(GlyphRun)"/> for the face of the run.</param>
    /// <param name="rasterizer">The writer of raster islands with invisible text, or <see langword="null"/> while there is none.</param>
    /// <param name="style">The synthetic bold and oblique of the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/>, <paramref name="resources"/>, <paramref name="run"/> or <paramref name="decision"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The decision embeds the face, so the run is written with text operators, not here.</exception>
    /// <exception cref="NotSupportedException">The decision is <see cref="PdfTextRendering.Raster"/> and <paramref name="rasterizer"/> is <see langword="null"/>.</exception>
    public static void WriteRestricted(
        PdfContentWriter content,
        PdfResourceScope resources,
        GlyphRun run,
        in GlyphRunPaints paints,
        FontEmbeddingDecision decision,
        IRestrictedRunRasterizer? rasterizer,
        SyntheticStyle style = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(decision);
        switch (decision.Rendering)
        {
            case PdfTextRendering.Outline:
                Write(content, run, paints, style);
                break;
            case PdfTextRendering.Raster:
                if (rasterizer is null)
                {
                    throw new NotSupportedException(
                        "A run of a restricted font cannot be written as a raster island yet; it needs the image XObjects of S27.08 and the text operators of S27.10 (use Restricted = Outline meanwhile).");
                }

                rasterizer.Write(content, resources, run, paints, decision, style);
                break;
            default:
                throw new ArgumentException("The face of the run is embedded; its runs are written with text operators.", nameof(decision));
        }
    }

    private static void Paint(PdfContentWriter content, Path outline, in GlyphRunPaints paints)
    {
        bool fill = paints.Fill is { A: > 0f };
        bool stroke = paints.Stroke is not null && paints.StrokeColor.A > 0f;
        if (fill && stroke && paints.Fill!.Value.A >= 1f && paints.StrokeColor.A >= 1f)
        {
            // FR-PDF-058: one B for an opaque fill and stroke of the same path.
            content.FillAndStrokePath(outline, FillRule.NonZero, paints.Fill.Value, paints.Stroke!, paints.StrokeColor);
            return;
        }

        if (fill)
        {
            content.FillPath(outline, FillRule.NonZero, paints.Fill!.Value);
        }

        if (stroke)
        {
            content.StrokePath(outline, paints.Stroke!, paints.StrokeColor);
        }
    }
}
