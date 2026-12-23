// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>A part of a run that is one text object.</summary>
/// <param name="Start">The index of the first glyph.</param>
/// <param name="End">The index after the last glyph.</param>
/// <param name="ActualText">The text for extraction, or <see langword="null"/> when the glyphs give it.</param>
/// <param name="AsOutline">Whether the glyph must not be shown as text, as glyph 0 in PDF/A (FR-PDF-192).</param>
internal readonly record struct TextSegment(int Start, int End, string? ActualText, bool AsOutline = false);

/// <summary>
/// Gives every glyph of a run its text in the ToUnicode CMap and finds the glyphs that need an ActualText span as well (spec 27 section 6.9, FR-PDF-190,
/// FR-PDF-191, FR-PDF-193): those with another text elsewhere, clusters of several glyphs, and right-to-left runs. A span encloses whole
/// text objects, so each part becomes a text object of its own.
/// </summary>
/// <param name="unicode">The texts of the glyphs.</param>
/// <param name="unmapped">The policy for glyphs without a text.</param>
/// <param name="spansForRtl">Whether right-to-left runs get their text in logical order.</param>
/// <param name="outlinesNotdef">Whether glyph 0 is drawn as an outline.</param>
internal sealed class ActualTextPlanner(ToUnicodeBuilder unicode, UnmappedGlyphPolicy unmapped, bool spansForRtl, bool outlinesNotdef)
{
    /// <summary>Plans a run.</summary>
    /// <param name="shown">The run.</param>
    /// <param name="hidden">Whether the text is extracted from somewhere else on the page, so that this use must give none.</param>
    /// <param name="wholeRun">Whether the run must stay one text object, as for a clip.</param>
    /// <returns>The parts in the order of the glyphs, without gaps.</returns>
    public List<TextSegment> Plan(ShownRun shown, bool hidden = false, bool wholeRun = false)
    {
        GlyphRun run = shown.Run;
        int count = run.GlyphCount;
        var segments = new List<TextSegment>();
        bool missing = false;
        for (int start = 0; start < count;)
        {
            GlyphCluster cluster = run.GetCluster(start);
            int end = start + 1;
            while (end < count && cluster.Length > 0 && run.GetCluster(end) == cluster)
            {
                end++;
            }

            string text = UnmappedGlyphPolicy.Clean(run.SourceText.AsSpan(cluster.Start, cluster.Length));
            bool needsSpan = Map(shown, start, end, text);
            missing |= text.Length == 0;
            bool outline = outlinesNotdef && end == start + 1 && shown.Codes[start] == 0 && shown.CodeBytes == 2;
            Add(segments, new TextSegment(start, end, needsSpan || outline ? text : null, outline), run.IsRightToLeft);
            start = end;
        }

        if (hidden)
        {
            return [new TextSegment(0, count, string.Empty)];
        }

        bool whole = missing || (run.IsRightToLeft && spansForRtl) || (wholeRun && segments.Exists(static segment => segment.ActualText is not null));
        if (!whole)
        {
            return segments;
        }

        string all = GetText(run);
        if (wholeRun || !segments.Exists(static segment => segment.AsOutline))
        {
            return [new TextSegment(0, count, all)];
        }

        // Outlined glyphs stay parts of their own; the first part has the text of the run and the others none.
        for (int i = 0; i < segments.Count; i++)
        {
            segments[i] = segments[i] with { ActualText = i == 0 ? all : string.Empty };
        }

        return segments;
    }

    /// <summary>Gets the text of a run in logical order.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The text without control characters.</returns>
    public static string GetText(GlyphRun run)
    {
        return UnmappedGlyphPolicy.Clean(OutlineTextWriter.GetActualText(run));
    }

    // Maps the glyphs of a cluster and returns whether the CMap does not give its text.
    private bool Map(ShownRun shown, int start, int end, string text)
    {
        if (shown.Fonts is null)
        {
            // WinAnsiEncoding gives the text of a font that is not embedded.
            return false;
        }

        IFontFaceRef face = shown.Run.Face;
        if (end == start + 1)
        {
            ushort glyph = shown.Codes[start];
            PdfFont font = shown.GetFont(start)!;
            if (text.Length > 0)
            {
                if (IsSmallCapital(face, glyph, text))
                {
                    // The glyph keeps the capital as its text elsewhere: readers that ignore ActualText must not find "a" for every "A" of the document.
                    unicode.MapWeakly(font, glyph, text);
                    return true;
                }

                return !unicode.Map(font, glyph, text);
            }

            unicode.MapWeakly(font, glyph, unmapped.FindCharacter(face, glyph) ?? UnmappedGlyphPolicy.Replacement);
            return true;
        }

        // Glyphs are in visual order, so the first one of the text is the last one of a right-to-left cluster.
        int first = shown.Run.IsRightToLeft ? end - 1 : start;
        for (int i = start; i < end; i++)
        {
            string? part = i == first ? text : unmapped.FindCharacter(face, shown.Codes[i]) ?? (unmapped.RequiresText ? UnmappedGlyphPolicy.Replacement : null);
            if (part is not null)
            {
                unicode.MapWeakly(shown.GetFont(i)!, shown.Codes[i], part);
            }
        }

        return true;
    }

    // Whether the glyph is the capital of the letter that it stands for, as in synthesized small capitals.
    private static bool IsSmallCapital(IFontFaceRef face, ushort glyph, string text)
    {
        if (face is not FontFace font || Rune.DecodeFromUtf16(text, out Rune letter, out int length) != OperationStatus.Done || length != text.Length
            || (font.TryGetGlyph(letter.Value, out ushort own) && own == glyph))
        {
            return false;
        }

        // The capital of i in Turkish and Azerbaijani has a dot.
        var capital = Rune.ToUpperInvariant(letter);
        return (capital != letter && font.TryGetGlyph(capital.Value, out ushort upper) && upper == glyph)
            || (letter.Value == 'i' && font.TryGetGlyph(0x0130, out ushort dotted) && dotted == glyph);
    }

    // Joins neighbours that both have a span or both have none.
    private static void Add(List<TextSegment> segments, TextSegment next, bool rightToLeft)
    {
        if (segments.Count > 0 && segments[^1] is var last && !last.AsOutline && !next.AsOutline && last.ActualText is null == next.ActualText is null)
        {
            string? text = last.ActualText is null ? null : rightToLeft ? next.ActualText + last.ActualText : last.ActualText + next.ActualText;
            segments[^1] = new TextSegment(last.Start, next.End, text);
            return;
        }

        segments.Add(next);
    }
}
