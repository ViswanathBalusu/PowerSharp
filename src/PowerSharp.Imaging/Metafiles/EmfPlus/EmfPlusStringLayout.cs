// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>The StringFormat object of [MS-EMFPLUS] section 2.2.1.9. The defaults are those of a new format of GDI+.</summary>
internal sealed record EmfPlusStringFormat
{
    internal const uint RightToLeft = 0x1;
    internal const uint Vertical = 0x2;
    internal const uint MeasureTrailingSpaces = 0x800;
    internal const uint NoWrap = 0x1000;
    internal const uint LineLimit = 0x2000;
    internal const uint NoClip = 0x4000;
    private const int MaxTabStops = 256;

    internal uint Flags { get; init; }

    /// <summary>Gets the alignment along the lines: near, center or far.</summary>
    internal uint Align { get; init; }

    internal uint LineAlign { get; init; }

    internal float FirstTabOffset { get; init; }

    /// <summary>Gets what a single ampersand does: 0 nothing, 1 it underlines the next character, 2 it is removed.</summary>
    internal uint Hotkey { get; init; }

    /// <summary>Gets the margins in em.</summary>
    internal float LeadingMargin { get; init; } = 1f / 6f;

    internal float TrailingMargin { get; init; } = 1f / 6f;

    /// <summary>Gets the factor of the advances.</summary>
    internal float Tracking { get; init; } = 1.03f;

    internal uint Trimming { get; init; }

    internal float[] TabStops { get; init; } = [];

    /// <summary>Reads the object; a damaged one fails the cursor.</summary>
    internal static EmfPlusStringFormat? Read(ref MetafileCursor cursor)
    {
        cursor.Skip(4);
        uint flags = cursor.U32();
        cursor.Skip(4);
        uint align = cursor.U32();
        uint lineAlign = cursor.U32();
        cursor.Skip(8);
        float firstTab = cursor.F32();
        uint hotkey = cursor.U32();
        float leading = cursor.F32();
        float trailing = cursor.F32();
        float tracking = cursor.F32();
        uint trimming = cursor.U32();
        uint tabCount = cursor.U32();
        cursor.Skip(4);
        if (cursor.Failed || tabCount > (uint)cursor.Remaining / 4)
        {
            return null;
        }

        float[] tabs = new float[Math.Min(tabCount, MaxTabStops)];
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i] = Sane(cursor.F32(), 0f);
        }

        return new EmfPlusStringFormat
        {
            Flags = flags,
            Align = align,
            LineAlign = lineAlign,
            FirstTabOffset = Sane(firstTab, 0f),
            Hotkey = hotkey,
            LeadingMargin = Sane(leading, 0f),
            TrailingMargin = Sane(trailing, 0f),
            Tracking = tracking is > 0f and < 100f ? tracking : 1f,
            Trimming = trimming,
            TabStops = tabs,
        };
    }

    private static float Sane(float value, float other)
    {
        return float.IsFinite(value) && value >= 0f ? value : other;
    }
}

/// <summary>Text that stands at a distance from the start of its line.</summary>
internal sealed record EmfPlusSegment(float Start, float Width, List<TextPiece> Pieces);

/// <summary>A line of a layout.</summary>
/// <param name="Left">The left end of the text in the layout space, whose x runs along the line.</param>
/// <param name="Baseline">The distance of the baseline from the near side of the layout rectangle.</param>
/// <param name="Width">The width that the alignment used.</param>
/// <param name="Segments">The stretches between tabs, placed from <paramref name="Left"/>.</param>
/// <param name="Underlines">The places of hotkey underlines from <paramref name="Left"/>: start and width.</param>
internal sealed record EmfPlusLine(float Left, float Baseline, float Width, List<EmfPlusSegment> Segments, List<(float Start, float Width)> Underlines);

/// <summary>
/// Lays the text of a DrawString record out in its rectangle (FR-IMG-458). Shaping, bidi and fallback are those of chapter 12, and lines break
/// by UAX #14. The metrics of GDI+ were measured with it: a line is as high as the line spacing of the font, the block of lines is an eighth of
/// an em higher than its lines, a margin of a sixth of an em stands at each end of a line, and every advance is 3 % wider (the margins and
/// the factor are fields of the format).
/// </summary>
internal sealed class EmfPlusStringLayout
{
    /// <summary>The longest text that is laid out; a record of a picture has a few hundred characters.</summary>
    internal const int MaxLength = 1 << 16;

    private const int MaxLines = 4096;

    private readonly MetafileText _text;
    private readonly ResolvedFont _font;
    private readonly LogFont _request;
    private readonly EmfPlusStringFormat _format;
    private readonly float _em;
    private readonly bool _rightToLeft;

    private EmfPlusStringLayout(MetafileText text, ResolvedFont font, LogFont request, EmfPlusStringFormat format, float em)
    {
        _text = text;
        _font = font;
        _request = request;
        _format = format;
        _em = em;
        _rightToLeft = (format.Flags & EmfPlusStringFormat.RightToLeft) != 0;
    }

    /// <summary>Gets a value that tells whether text was left out that the format wants cut with an ellipsis.</summary>
    internal bool IsTrimmed { get; private set; }

    /// <summary>Lays out text.</summary>
    /// <param name="text">The text shaper.</param>
    /// <param name="font">The face.</param>
    /// <param name="request">The font that was asked for.</param>
    /// <param name="format">The format.</param>
    /// <param name="value">The characters.</param>
    /// <param name="em">The em size in the unit of the rectangle.</param>
    /// <param name="length">The size of the rectangle along the lines, or 0 for no bound.</param>
    /// <param name="across">The size of the rectangle across the lines, or 0 for no bound.</param>
    /// <returns>The lines, and whether text was cut with an ellipsis.</returns>
    internal static (List<EmfPlusLine> Lines, bool IsTrimmed) Create(
        MetafileText text, ResolvedFont font, LogFont request, EmfPlusStringFormat format, string value, float em, float length, float across)
    {
        var layout = new EmfPlusStringLayout(text, font, request, format, em);
        return (layout.Lines(value, length, across), layout.IsTrimmed);
    }

    /// <summary>
    /// Gets the height of a line and the part of it above the baseline. GDI+ takes the typographic metrics of a face that asks for them, and the
    /// Windows metrics with the external leading of the horizontal header otherwise.
    /// </summary>
    internal static (float Height, float Ascent) LineMetrics(FontFace face, float em)
    {
        FontMetrics m = face.Metrics;
        float scale = em / face.UnitsPerEm;
        if (m.UseTypoMetrics)
        {
            return ((m.TypoAscender + Math.Abs(m.TypoDescender) + Math.Max(m.TypoLineGap, 0)) * scale, m.TypoAscender * scale);
        }

        int cell = m.WinAscent + m.WinDescent;
        int gap = Math.Max(0, m.LineGap - (cell - (m.Ascender + Math.Abs(m.Descender))));
        return ((cell + gap) * scale, m.WinAscent * scale);
    }

    private List<EmfPlusLine> Lines(string value, float length, float across)
    {
        (string clean, List<int> marks) = RemoveHotkeys(value);
        float lead = _format.LeadingMargin * _em;
        float trail = _format.TrailingMargin * _em;
        float available = length > 0 ? Math.Max(length - lead - trail, 0f) : 0f;
        bool wraps = length > 0 && (_format.Flags & EmfPlusStringFormat.NoWrap) == 0;
        (float lineHeight, float ascent) = LineMetrics(_font.Face, _em);
        bool whole = (_format.Flags & EmfPlusStringFormat.LineLimit) != 0;
        int most = MaxLines;
        if (across > 0 && lineHeight > 0)
        {
            double fit = whole ? Math.Floor((across + 0.01) / lineHeight) : Math.Ceiling(across / lineHeight);
            most = (int)Math.Clamp(fit, 0, MaxLines);
        }

        var ranges = new List<(int Start, int End)>();
        int at = 0;
        while (at <= clean.Length && ranges.Count < most)
        {
            int newline = clean.IndexOf('\n', at);
            int end = newline < 0 ? clean.Length : newline;
            int stop = end > at && clean[end - 1] == '\r' ? end - 1 : end;
            Break(clean, at, stop, wraps ? available : float.PositiveInfinity, most, ranges);
            if (newline < 0)
            {
                at = clean.Length + 1;
                break;
            }

            at = newline + 1;
        }

        bool cut = (ranges.Count > 0 ? ranges[^1].End : 0) < clean.AsSpan().TrimEnd().Length;
        var lines = new List<EmfPlusLine>(ranges.Count);
        float block = (ranges.Count * lineHeight) + (_em / 8f);
        float top = _format.LineAlign switch { 1 => (across - block) / 2f, 2 => across - block, _ => 0f };
        for (int i = 0; i < ranges.Count; i++)
        {
            EmfPlusLine line = Place(clean, ranges[i].Start, ranges[i].End, marks);
            float factor = _format.Align switch { 1 => 0.5f, 2 => 1f, _ => 0f };
            float space = length > 0 ? available : -(lead + trail);
            float shift = (space - line.Width) * factor;
            float left = _rightToLeft ? (length > 0 ? length : 0) - lead - shift - line.Width : lead + shift;
            cut |= length > 0 && line.Width > available + 0.01f;
            lines.Add(line with { Left = left, Baseline = top + (i * lineHeight) + ascent });
        }

        IsTrimmed = cut && _format.Trimming >= 3;
        return lines;
    }

    private (string Text, List<int> Underlined) RemoveHotkeys(string value)
    {
        var marks = new List<int>();
        if (_format.Hotkey == 0 || !value.Contains('&', StringComparison.Ordinal))
        {
            return (value, marks);
        }

        var text = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != '&')
            {
                _ = text.Append(value[i]);
            }
            else if (i + 1 < value.Length && value[i + 1] == '&')
            {
                _ = text.Append('&');
                i++;
            }
            else if (_format.Hotkey == 1 && i + 1 < value.Length)
            {
                marks.Add(text.Length);
            }
        }

        return (text.ToString(), marks);
    }

    // Splits a paragraph into lines: at the opportunities of UAX #14, and inside a word only when it is alone longer than a line.
    private void Break(string text, int start, int end, float available, int most, List<(int Start, int End)> lines)
    {
        if (start >= end || float.IsPositiveInfinity(available))
        {
            lines.Add((start, end));
            return;
        }

        var breaks = new LineBreakEnumerator(text.AsSpan(start, end - start));
        int line = start;
        int chunk = start;
        float used = 0f;
        while (breaks.MoveNext() && lines.Count < most)
        {
            int next = start + breaks.Current;
            int visible = next;
            while (visible > chunk && char.IsWhiteSpace(text[visible - 1]))
            {
                visible--;
            }

            float width = Measure(text, chunk, visible);
            if (used + width > available + 0.01f && chunk > line)
            {
                lines.Add((line, chunk));
                line = chunk;
                used = 0f;
            }

            if (width > available + 0.01f)
            {
                // A word that is longer than a line is cut between characters.
                float part = 0f;
                for (int i = chunk; i < visible && lines.Count < most;)
                {
                    int units = char.IsHighSurrogate(text[i]) && i + 1 < visible ? 2 : 1;
                    float one = Measure(text, i, i + units);
                    if (part + one > available + 0.01f && i > line)
                    {
                        lines.Add((line, i));
                        line = i;
                        part = 0f;
                    }

                    part += one;
                    i += units;
                }

                used = part;
                width = 0f;
            }

            for (int i = visible; i < next; i++)
            {
                width += text[i] == '\t' ? TabAdvance(used + width) : Measure(text, i, i + 1);
            }

            used += width;
            chunk = next;
        }

        if (line < end && lines.Count < most)
        {
            lines.Add((line, end));
        }
    }

    // Tab stops are distances from one another after the first offset; after the last the last distance repeats. Without stops a tab has no width.
    private float TabAdvance(float position)
    {
        float[] stops = _format.TabStops;
        if (stops.Length == 0)
        {
            return 0f;
        }

        float target = _format.FirstTabOffset;
        foreach (float stop in stops)
        {
            target += stop;
            if (target > position + 0.01f)
            {
                return target - position;
            }
        }

        float last = stops[^1];
        return last > 0 ? target + (((float)Math.Floor((position - target) / last) + 1f) * last) - position : 0f;
    }

    private float Measure(string text, int start, int end)
    {
        float width = 0f;
        foreach (TextPiece piece in Shape(text, start, end))
        {
            width += piece.Width;
        }

        return width;
    }

    private List<TextPiece> Shape(string text, int start, int end)
    {
        if (end <= start)
        {
            return [];
        }

        List<TextPiece> pieces = _text.LayoutText(
            _font, _request, text.Substring(start, end - start).Replace('\t', ' '), _rightToLeft, _em, 1f, null, null, 0f, 0f);
        for (int i = 0; _format.Tracking != 1f && i < pieces.Count; i++)
        {
            TextPiece p = pieces[i];
            float[] advances = new float[p.Advances.Length];
            for (int g = 0; g < advances.Length; g++)
            {
                advances[g] = p.Advances[g] * _format.Tracking;
            }

            pieces[i] = new TextPiece(p.Face, p.Style, p.Glyphs, advances, p.Offsets, p.Clusters, p.Text, p.IsRightToLeft);
        }

        return pieces;
    }

    private EmfPlusLine Place(string text, int start, int end, List<int> marks)
    {
        if ((_format.Flags & EmfPlusStringFormat.MeasureTrailingSpaces) == 0)
        {
            while (end > start && char.IsWhiteSpace(text[end - 1]))
            {
                end--;
            }
        }

        var segments = new List<EmfPlusSegment>();
        var underlines = new List<(float Start, float Width)>();
        float x = 0f;
        for (int from = start; ;)
        {
            int tab = text.IndexOf('\t', from, end - from);
            int to = tab < 0 ? end : tab;
            List<TextPiece> pieces = Shape(text, from, to);
            float width = 0f;
            foreach (TextPiece piece in pieces)
            {
                width += piece.Width;
            }

            foreach (int mark in marks)
            {
                if (mark >= from && mark < to)
                {
                    // The place of a character of a line from left to right.
                    float before = Measure(text, from, mark);
                    float of = Measure(text, mark, mark + 1);
                    underlines.Add((x + (_rightToLeft ? width - before - of : before), of));
                }
            }

            segments.Add(new EmfPlusSegment(x, width, pieces));
            x += width;
            if (tab < 0)
            {
                break;
            }

            x += TabAdvance(x);
            from = tab + 1;
        }

        // From right to left the first segment stands at the right end.
        if (_rightToLeft)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                segments[i] = segments[i] with { Start = x - segments[i].Start - segments[i].Width };
            }

            for (int i = 0; i < underlines.Count; i++)
            {
                underlines[i] = (x - underlines[i].Start - underlines[i].Width, underlines[i].Width);
            }
        }

        return new EmfPlusLine(0f, 0f, x, segments, underlines);
    }
}
