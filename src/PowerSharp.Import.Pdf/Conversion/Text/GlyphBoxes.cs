// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>
/// The direction of text on a slide. Its coordinates run along the baseline and across it, away from the ascenders, both in points. Vertical text runs along the
/// column and across from right to left, which is horizontal text turned by a quarter.
/// </summary>
/// <param name="Angle">The angle of the coordinates in degrees, clockwise as on a slide.</param>
/// <param name="IsVertical">Whether the text is written vertically.</param>
/// <param name="IsArtifact">Whether the text is not part of the document (spec 31 FR-IMP-226).</param>
/// <param name="IsInvisible">Whether nothing is painted.</param>
internal sealed record TextFrame(double Angle, bool IsVertical, bool IsArtifact, bool IsInvisible)
{
    private readonly double _cos = Cosine(Angle);
    private readonly double _sin = Cosine(Angle - 90);

    /// <summary>Converts a point of the slide.</summary>
    /// <param name="point">The point in slide points.</param>
    /// <returns>The place along the baseline as X and across it as Y.</returns>
    public PdfPoint FromSlide(PdfPoint point)
    {
        return new PdfPoint((point.X * _cos) + (point.Y * _sin), (point.Y * _cos) - (point.X * _sin));
    }

    /// <summary>Converts a point of the frame.</summary>
    /// <param name="along">The place along the baseline.</param>
    /// <param name="across">The place across it.</param>
    /// <returns>The point in slide points.</returns>
    public PdfPoint ToSlide(double along, double across)
    {
        return new PdfPoint((along * _cos) - (across * _sin), (along * _sin) + (across * _cos));
    }

    // Exact for the angles of nearly all text.
    private static double Cosine(double degrees)
    {
        double turn = Math.Abs(degrees % 360);
        return turn switch
        {
            0 => 1,
            90 or 270 => 0,
            180 => -1,
            _ => DeterministicMath.Cos(degrees * Math.PI / 180),
        };
    }
}

/// <summary>A glyph as the text reconstruction sees it, in the coordinates of its frame (spec 31 section 6.5 step 1).</summary>
internal sealed class GlyphBox
{
    /// <summary>Gets the mark with its normalized attributes; for a space that was added, that of the glyph in front of it.</summary>
    public required NormalizedText Source { get; init; }

    /// <summary>Gets the index of the glyph in its mark; -1 for a space that was added.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the index of the mark in the content of the page.</summary>
    public required int Order { get; init; }

    /// <summary>Gets or sets the text without control characters. It is empty for a glyph whose text another one has.</summary>
    public required string Text { get; set; }

    /// <summary>Gets the size of one em in points.</summary>
    public required double Size { get; init; }

    /// <summary>Gets where the glyph starts along the baseline.</summary>
    public required double Start { get; init; }

    /// <summary>Gets where the next glyph is expected, character spacing included.</summary>
    public required double End { get; init; }

    /// <summary>Gets where the glyph itself ends.</summary>
    public required double InkEnd { get; init; }

    /// <summary>Gets the width that the font gives the glyph at this size, not stretched.</summary>
    public required double FontWidth { get; init; }

    /// <summary>Gets the place of the baseline.</summary>
    public required double Baseline { get; init; }

    /// <summary>Gets the middle of the column for characters that stand upright in vertical text; <see langword="null"/> for others.</summary>
    public double? Middle { get; init; }

    /// <summary>Gets the top of the box: the ascent of the font.</summary>
    public required double Top { get; init; }

    /// <summary>Gets the bottom of the box: the descent of the font.</summary>
    public required double Bottom { get; init; }

    /// <summary>Gets or sets a value that tells whether the glyph is bold.</summary>
    public bool IsBold { get; set; }

    /// <summary>Gets the center along the baseline.</summary>
    public double Center => (Start + InkEnd) / 2;

    /// <summary>Gets the mark.</summary>
    public TextMark Mark => Source.Mark;

    /// <summary>Gets a value that tells whether the glyph is a space.</summary>
    public bool IsSpace => Text == " ";
}

/// <summary>The text of a page with one direction.</summary>
/// <param name="Frame">The direction.</param>
/// <param name="Glyphs">The glyphs in the order of the content.</param>
internal sealed record FramedGlyphs(TextFrame Frame, IReadOnlyList<GlyphBox> Glyphs);

/// <summary>Places the glyphs of a page on the slide and separates them by direction (spec 31 section 6.5 steps 1 and 3, FR-IMP-226).</summary>
internal static class GlyphBoxes
{
    // FR-IMP-312: text whose baselines differ by at most this many degrees has the same direction.
    private const double AngleTolerance = 1;

    // Section 6.5 step 7.
    private const int AngleDigits = 1;

    // The box of section 6.5 step 1 when the font says nothing, and the limits within which its values are believed: some fonts give the box around
    // all of their glyphs, with which every line would overlap its neighbors.
    private const double DefaultAscent = 0.8;
    private const double DefaultDescent = -0.2;
    private const double MaxAscent = 1.2;
    private const double MaxDescent = -0.5;

    // The marks do not keep the origin for vertical writing. The default of ISO 32000-2 section 9.7.4.3 (DW2) puts it at half the width and 0.88 em above the
    // origin of the outline, and the em box from there reaches 1 em down.
    private const double VerticalOriginY = 0.88;

    // Vertical text stands on the middle of its column. The baseline of the em box of ISO 32000-2, 0.88 em above it and 0.12 em below, stands for the one that it does not have.
    private const double MiddleToBaseline = (0.88 - 0.12) / 2;

    // Many producers place the characters of vertical text one by one with a horizontal font. Three wide characters under each other, painted one after the other, are
    // a column; the last column of a text can be shorter and then starts at the height of the others.
    private const int MinColumnLength = 3;
    private const double MinColumnStep = 0.8;
    private const double MaxColumnStep = 2;
    private const double ColumnTolerance = 0.1;

    // No text on a slide is smaller or larger; the size of text goes to 4,000 pt, and what is far outside belongs to damaged files.
    private const double MinSize = 0.01;
    private const double MaxSize = 100_000;
    private const double MaxCoordinate = 1e7;

    /// <summary>Makes the boxes.</summary>
    /// <param name="marks">The marks of the page in painting order. Marks that are not text are ignored.</param>
    /// <param name="toSlide">The matrix from page space to slide points, y down.</param>
    /// <param name="guard">Receives PS3120.</param>
    /// <returns>The glyphs of each direction.</returns>
    public static IReadOnlyList<FramedGlyphs> Create(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(guard);
        Dictionary<TextMark, int> orders = [];
        for (int i = 0; i < marks.Count; i++)
        {
            if (marks[i] is TextMark mark)
            {
                orders[mark] = i;
            }
        }

        List<PlacedMark> placed = [];
        foreach (NormalizedText text in TextNormalization.Normalize(marks, guard))
        {
            if (Place(text, orders[text.Mark], toSlide, guard) is { } mark)
            {
                placed.Add(mark);
            }
        }

        FindColumns(placed, toSlide);
        List<FramedGlyphs> result = [];
        foreach ((TextFrame frame, List<PlacedMark> members) in GroupByFrame(placed))
        {
            List<GlyphBox> glyphs = [];
            foreach (PlacedMark mark in members)
            {
                guard.Tick();
                AddGlyphs(mark, frame, toSlide, glyphs);
            }

            if (glyphs.Count != 0)
            {
                result.Add(new FramedGlyphs(frame, glyphs));
            }
        }

        return result;
    }

    /// <summary>Makes text that XML and the text model accept: white space and control characters become spaces, and presentation forms become letters.</summary>
    /// <param name="text">The text of a glyph.</param>
    /// <returns>The text; one space when it has nothing else.</returns>
    public static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0 || (text.Length == 1 && char.IsAsciiLetterOrDigit(text[0])))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(c).Append(text[++i]);
            }
            else if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                if (result.Length == 0 || result[^1] != ' ')
                {
                    _ = result.Append(' ');
                }
            }
            else if (c is >= '\uFB00' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC')
            {
                // The ligatures and positional forms of Latin, Hebrew and Arabic, which fonts choose on their own.
                _ = result.Append(Normalizer.Normalize(c.ToString(), UnicodeNormalizationForm.Nfkc));
            }
            else if (!char.IsSurrogate(c) && c is not ('\uFFFE' or '\uFFFF' or '\uFEFF' or '\u200B'))
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    private static PlacedMark? Place(NormalizedText text, int order, in PdfMatrix toSlide, LimitGuard guard)
    {
        TextMark mark = text.Mark;
        PdfMatrix em = mark.Matrix * toSlide with { E = 0, F = 0 };
        double length = DeterministicMath.Hypot(em.A, em.B);
        double size = Math.Abs(em.Determinant) / length;
        if (!(size is >= MinSize and <= MaxSize) || !double.IsFinite(length))
        {
            return null;
        }

        // The page has y up and the slide y down, so upright text has a negative determinant.
        if (em.Determinant > 0)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfGeometryApproximated);
        }

        double angle = DeterministicMath.Atan2(em.B, em.A) * 180 / Math.PI;
        angle += angle < -AngleTolerance / 2 ? 360 : 0;
        return new PlacedMark(text, order, size, length) { Angle = angle };
    }

    // Sorted by angle, so the work does not depend on how many directions there are. No group spans more than the tolerance.
    private static IEnumerable<(TextFrame Frame, List<PlacedMark> Marks)> GroupByFrame(List<PlacedMark> marks)
    {
        IOrderedEnumerable<IGrouping<(bool, bool, bool), PlacedMark>> kinds = marks
            .GroupBy(static mark => (mark.IsVertical, mark.Text.Mark.IsArtifact, mark.Text.Mark.IsInvisible))
            .OrderBy(static group => group.First().Order);
        foreach (IGrouping<(bool IsVertical, bool IsArtifact, bool IsInvisible), PlacedMark> kind in kinds)
        {
            PlacedMark[] sorted = [.. kind.OrderBy(static mark => mark.Angle)];
            int first = 0;
            for (int i = 1; i <= sorted.Length; i++)
            {
                if (i < sorted.Length && sorted[i].Angle - sorted[first].Angle <= AngleTolerance)
                {
                    continue;
                }

                List<PlacedMark> members = [.. sorted[first..i].OrderBy(static mark => mark.Order)];
                double angle = Math.Round(MainAngle(members), AngleDigits, MidpointRounding.AwayFromZero);
                yield return (new TextFrame(kind.Key.IsVertical ? angle + 90 : angle, kind.Key.IsVertical, kind.Key.IsArtifact, kind.Key.IsInvisible), members);
                first = i;
            }
        }
    }

    // The angle of the most glyphs, so that one mark that is off does not turn a page.
    private static double MainAngle(List<PlacedMark> marks)
    {
        Dictionary<double, long> counts = [];
        foreach (PlacedMark mark in marks)
        {
            double angle = Math.Round(mark.Angle, 2);
            counts[angle] = counts.GetValueOrDefault(angle) + mark.Text.Mark.Glyphs.Length;
        }

        return counts.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key).First().Key;
    }

    private static void AddGlyphs(PlacedMark placed, TextFrame frame, in PdfMatrix toSlide, List<GlyphBox> glyphs)
    {
        TextMark mark = placed.Text.Mark;
        PdfFont font = mark.Font;
        double size = placed.Size;
        double ascent = font.Ascent is > 0 and <= MaxAscent ? font.Ascent : font.Ascent > MaxAscent ? MaxAscent : DefaultAscent;
        double descent = font.Descent is < 0 and >= MaxDescent ? font.Descent : font.Descent < MaxDescent ? MaxDescent : DefaultDescent;
        PdfMatrix em = mark.Matrix * toSlide with { E = 0, F = 0 };
        for (int i = 0; i < mark.Glyphs.Length; i++)
        {
            TextGlyph glyph = mark.Glyphs[i];
            PdfPoint origin = toSlide.Transform(glyph.Origin);
            PdfPoint next = toSlide.Transform(glyph.Origin.X + glyph.Advance.X, glyph.Origin.Y + glyph.Advance.Y);
            double width = glyph.Width;
            if (placed.IsUpright)
            {
                PdfPoint shift = em.Transform(width / 2, VerticalOriginY);
                origin = new PdfPoint(origin.X + shift.X, origin.Y + shift.Y);
                next = new PdfPoint(next.X + shift.X, next.Y + shift.Y);
            }

            PdfPoint at = frame.FromSlide(origin);
            PdfPoint to = frame.FromSlide(next);
            if (!(Math.Abs(at.X) <= MaxCoordinate && Math.Abs(at.Y) <= MaxCoordinate && Math.Abs(to.X) <= MaxCoordinate && Math.Abs(width) <= MaxSize))
            {
                continue;
            }

            double baseline = placed.IsUpright ? at.Y + (MiddleToBaseline * size) : at.Y;
            double advance = placed.IsUpright && !mark.IsVertical ? size : Math.Max(0, to.X - at.X);
            double ink = placed.IsUpright ? Math.Min(size, advance == 0 ? size : advance) : Math.Max(0, width) * placed.Length;
            glyphs.Add(new GlyphBox
            {
                Source = placed.Text,
                Index = i,
                Order = placed.Order,
                Text = Clean(glyph.Text),
                Size = size,
                Start = at.X,
                End = at.X + advance,
                InkEnd = at.X + ink,
                FontWidth = placed.IsUpright ? size : Math.Max(0, width) * size,
                Baseline = baseline,
                Top = placed.IsUpright ? at.Y - (size / 2) : baseline - (ascent * size),
                Bottom = placed.IsUpright ? at.Y + (size / 2) : baseline - (descent * size),
                Middle = placed.IsUpright ? at.Y : null,
                IsBold = placed.Text.IsBold,
            });
        }
    }

    // Finds the columns of vertical text that is written with horizontal fonts, and the text between them that is turned by a quarter, which belongs to the same lines.
    private static void FindColumns(List<PlacedMark> marks, PdfMatrix toSlide)
    {
        List<(int First, int Count, bool IsColumn)> runs = [];
        for (int i = 0; i < marks.Count;)
        {
            int first = i++;
            if (marks[first].IsUpright || !IsWide(marks[first]))
            {
                continue;
            }

            while (i < marks.Count && IsWide(marks[i]) && HasStep(marks[i - 1], marks[i]))
            {
                i++;
            }

            runs.Add((first, i - first, i - first >= MinColumnLength));
        }

        for (int i = 0; i < runs.Count; i++)
        {
            (int first, int count, bool isColumn) = runs[i];
            isColumn = isColumn || (i > 0 && runs[i - 1].IsColumn && runs[i - 1].First + runs[i - 1].Count == first && IsNext(marks[runs[i - 1].First], marks[first]));
            runs[i] = (first, count, isColumn);
            for (int k = first; isColumn && k < first + count; k++)
            {
                marks[k].IsUpright = marks[k].IsVertical = true;
            }
        }

        if (marks.Find(static mark => mark.IsVertical) is { } vertical)
        {
            foreach (PlacedMark mark in marks)
            {
                double turned = mark.Angle - vertical.Angle - 90;
                if (!mark.IsVertical && Math.Abs(turned - (360 * Math.Round(turned / 360))) <= AngleTolerance)
                {
                    mark.IsVertical = true;
                    mark.Angle = vertical.Angle;
                }
            }
        }

        // The middle of the glyph along its baseline, and the baseline, in ems.
        (double Along, double Across) Middle(PlacedMark mark)
        {
            TextGlyph glyph = mark.Text.Mark.Glyphs[0];
            PdfPoint at = toSlide.Transform(glyph.Origin);
            double radians = mark.Angle * Math.PI / 180;
            (double sin, double cos) = DeterministicMath.SinCos(radians);
            return ((((at.X * cos) + (at.Y * sin)) / mark.Size) + (glyph.Width / 2), ((at.Y * cos) - (at.X * sin)) / mark.Size);
        }

        bool HasStep(PlacedMark last, PlacedMark next)
        {
            (double x, double y) = Middle(last);
            (double nextX, double nextY) = Middle(next);
            return IsAlike(last, next) && Math.Abs(nextX - x) <= ColumnTolerance && nextY - y is >= MinColumnStep and <= MaxColumnStep;
        }

        bool IsNext(PlacedMark last, PlacedMark next)
        {
            (double x, double y) = Middle(last);
            (double nextX, double nextY) = Middle(next);
            return IsAlike(last, next) && Math.Abs(nextY - y) <= ColumnTolerance && x - nextX is >= MinColumnStep and <= WordGrouper.MaxLineGap;
        }

        static bool IsAlike(PlacedMark last, PlacedMark next)
        {
            return Math.Abs(last.Size - next.Size) <= ColumnTolerance * last.Size && Math.Abs(last.Angle - next.Angle) <= AngleTolerance;
        }

        static bool IsWide(PlacedMark mark)
        {
            return mark.Text.Mark.Glyphs is [var glyph] && glyph.Text.Length != 0 && Rune.DecodeFromUtf16(glyph.Text, out Rune rune, out _) == System.Buffers.OperationStatus.Done
                && VerticalOrientation.IsEastAsianWide(rune.Value, ambiguousIsWide: false);
        }
    }

    private sealed record PlacedMark(NormalizedText Text, int Order, double Size, double Length)
    {
        public required double Angle { get; set; }

        // Whether the frame is vertical.
        public bool IsVertical { get; set; } = Text.Mark.IsVertical;

        // Whether the glyphs stand in the column; text that is turned by a quarter does not.
        public bool IsUpright { get; set; } = Text.Mark.IsVertical;
    }
}
