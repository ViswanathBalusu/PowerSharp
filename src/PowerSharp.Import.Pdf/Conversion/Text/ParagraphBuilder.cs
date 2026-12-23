// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.RichText;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>A paragraph with what its lines say about its format. All lengths are in points.</summary>
/// <param name="lines">The lines.</param>
internal sealed class TextParagraph(IReadOnlyList<TextLine> lines)
{
    /// <summary>Gets the lines.</summary>
    public IReadOnlyList<TextLine> Lines { get; } = lines;

    /// <summary>Gets a value that tells whether the text runs from right to left.</summary>
    public bool IsRightToLeft { get; } = 2 * lines.Count(static line => line.IsRightToLeft) > lines.Count;

    /// <summary>Gets or sets the alignment; left and right are sides of the box, also for text that runs from right to left.</summary>
    public TextAlignment Alignment { get; set; }

    /// <summary>Gets or sets the distance of the lines from the side of the box at which they begin.</summary>
    public double Margin { get; set; }

    /// <summary>Gets or sets the distance of the lines from the other side.</summary>
    public double EndMargin { get; set; }

    /// <summary>Gets or sets how much farther in the first line begins; negative for a hanging indent.</summary>
    public double Indent { get; set; }

    /// <summary>Gets or sets the exact line spacing, or <see langword="null"/> for lines that are not equally far apart, or for a single line.</summary>
    public double? LineSpacing { get; set; }

    /// <summary>Gets or sets the bullet or number, or <see langword="null"/>.</summary>
    public ListMarker? Marker { get; set; }

    /// <summary>Gets or sets the level from 0 to 8.</summary>
    public int Level { get; set; }

    /// <summary>Gets the structure element whose text the paragraph is, or <see langword="null"/>.</summary>
    public StructureElement? Element { get; init; }

    /// <summary>Gets a value that tells whether the structure says that the paragraph begins with the label of a list item.</summary>
    public bool HasLabel { get; init; }

    /// <summary>Gets the level that the structure gives a list item, or <see langword="null"/>.</summary>
    public int? ItemLevel { get; init; }

    /// <summary>Gets the number of glyphs at the start of the first line that are not text of the paragraph.</summary>
    public int MarkerLength => Marker?.Length ?? 0;
}

/// <summary>The text of one box.</summary>
/// <param name="Paragraphs">The paragraphs.</param>
/// <param name="Left">The left end of the lines in points of the frame.</param>
/// <param name="Right">The right end.</param>
internal sealed record TextBlock(IReadOnlyList<TextParagraph> Paragraphs, double Left, double Right)
{
    /// <summary>Gets the direction.</summary>
    public TextFrame Frame => Paragraphs[0].Lines[0].Frame;

    /// <summary>Gets the lines.</summary>
    public IEnumerable<TextLine> Lines => Paragraphs.SelectMany(static paragraph => paragraph.Lines);
}

/// <summary>Separates blocks into paragraphs and measures their format (spec 31 section 6.5 step 5, FR-IMP-314, FR-IMP-318).</summary>
internal static class ParagraphBuilder
{
    // Section 6.5 step 5.
    private const double MaxPitch = 1.3;
    private const double MaxSizeChange = 0.15;
    private const double ShortLine = 0.85;
    private const double EdgeTolerance = 0.5;
    private const double MinAligned = 0.8;

    // FR-IMP-314.
    private const double SpacingTolerance = 0.05;

    // FR-IMP-318: the next word would have fitted with this much to spare, relative to the size. Less can be the difference between two fonts or two applications.
    private const double WellBefore = 1;

    // Justified lines end at the same place; those of other text sometimes end within half an em by chance.
    private const double JustifiedTolerance = 0.1;

    // Files keep positions to a tenth or a hundredth of a point, and nobody indents by less than a point.
    private const double MinIndent = 1;

    // The first line of a paragraph starts at most this many ems away from the others.
    private const double MaxIndent = 4;

    [Flags]
    private enum Fits
    {
        None = 0,
        Start = 1,
        End = 2,
        Center = 4,
    }

    /// <summary>Makes one block of lines.</summary>
    /// <param name="lines">The lines from the top to the bottom.</param>
    /// <param name="detectBullets">Whether bullets and numbers become the format of their paragraphs.</param>
    /// <returns>The block.</returns>
    public static TextBlock Build(IReadOnlyList<TextLine> lines, bool detectBullets)
    {
        return Assemble(Split(lines), detectBullets, separatesLists: false)[0];
    }

    /// <summary>Makes blocks of paragraphs.</summary>
    /// <param name="paragraphs">The paragraphs from the top to the bottom.</param>
    /// <param name="detectBullets">Whether bullets and numbers become the format of their paragraphs.</param>
    /// <param name="separatesLists">Whether a list that starts anew right after another one of the same kind starts a block; otherwise it stays text, because PowerPoint would count on.</param>
    /// <returns>The blocks; at least one.</returns>
    public static IReadOnlyList<TextBlock> Assemble(IReadOnlyList<TextParagraph> paragraphs, bool detectBullets, bool separatesLists)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        List<TextBlock> blocks = [];
        int first = 0;
        foreach (int end in (detectBullets ? BulletDetector.Apply(paragraphs, separatesLists) : []).Append(paragraphs.Count))
        {
            TextParagraph[] part = [.. paragraphs.Skip(first).Take(end - first)];
            TextLine[] lines = [.. part.SelectMany(static paragraph => paragraph.Lines)];
            var block = new TextBlock(part, lines.Min(static line => line.Start), lines.Max(static line => line.End));
            TextAlignment alignment = lines.Length < 2 ? TextAlignment.Left : Align(lines, IsRightToLeft(lines));
            foreach (TextParagraph paragraph in part)
            {
                Measure(paragraph, block, alignment);
            }

            blocks.Add(block);
            first = end;
        }

        return blocks;
    }

    /// <summary>Separates the lines of a paragraph of the structure where it has a line break: where the next word would have fitted on the line.</summary>
    /// <param name="lines">The lines from the top to the bottom.</param>
    /// <returns>The lines of each part.</returns>
    public static IReadOnlyList<IReadOnlyList<TextLine>> SplitBreaks(IReadOnlyList<TextLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        double left = lines.Min(static line => line.Start);
        double right = lines.Max(static line => line.End);
        TextAlignment alignment = lines.Count < 2 ? TextAlignment.Left : Align(lines, IsRightToLeft(lines));
        List<List<TextLine>> parts = [[lines[0]]];
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].IsRightToLeft != lines[i - 1].IsRightToLeft || WouldHaveFitted(lines[i - 1], lines[i], GetSlack(lines[i - 1], alignment, left, right)))
            {
                parts.Add([]);
            }

            parts[^1].Add(lines[i]);
        }

        return parts;
    }

    /// <summary>Separates lines into paragraphs by their places, sizes and text.</summary>
    /// <param name="lines">The lines from the top to the bottom.</param>
    /// <returns>The paragraphs.</returns>
    public static IReadOnlyList<TextParagraph> Split(IReadOnlyList<TextLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        double left = lines.Min(static line => line.Start);
        double right = lines.Max(static line => line.End);
        double pitch = FindPitch(lines);
        TextAlignment block = lines.Count < 2 ? TextAlignment.Left : Align(lines, IsRightToLeft(lines));

        List<TextParagraph> paragraphs = [];
        List<TextLine> current = [lines[0]];
        Fits fits = Fits.Start | Fits.End | Fits.Center;
        bool isList = BulletDetector.Find(lines[0]) is not null;
        for (int i = 1; i < lines.Count; i++)
        {
            TextLine last = lines[i - 1];
            TextLine next = lines[i];
            double slack = GetSlack(last, block, left, right);
            bool isShort = slack > (1 - ShortLine) * (right - left);
            Fits still = Fit(current, next, fits, block);
            bool isItem = BulletDetector.StartsItem(next, isShort, isList);
            if (isItem || next.Baseline - last.Baseline > MaxPitch * pitch || Math.Abs(next.Size - last.Size) > MaxSizeChange * Math.Max(last.Size, next.Size)
                || next.IsRightToLeft != last.IsRightToLeft || (isShort && EndsSentence(last.Text)) || WouldHaveFitted(last, next, slack) || still == Fits.None)
            {
                paragraphs.Add(new TextParagraph(current));
                current = [];
                still = Fits.Start | Fits.End | Fits.Center;
                isList = isItem || (isList && BulletDetector.Find(next) is not null);
            }

            current.Add(next);
            fits = still;
        }

        paragraphs.Add(new TextParagraph(current));
        return paragraphs;
    }

    /// <summary>Makes a block of one paragraph.</summary>
    /// <param name="paragraph">The paragraph, which was measured in the block of its neighbors.</param>
    /// <returns>The block.</returns>
    public static TextBlock Separate(TextParagraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (paragraph.Marker is { Character: null } marker)
        {
            // Nothing in front of it counts.
            paragraph.Marker = marker with { StartAt = marker.Number };
        }

        var block = new TextBlock([paragraph], paragraph.Lines.Min(static line => line.Start), paragraph.Lines.Max(static line => line.End));
        Measure(paragraph, block, paragraph.Alignment);
        return block;
    }

    /// <summary>Tells what is between the last glyph of a line and the first one of the next line of the same paragraph (FR-IMP-318).</summary>
    /// <param name="last">The text of the last glyph.</param>
    /// <param name="beforeLast">The text of the glyph in front of it.</param>
    /// <param name="next">The text of the first glyph of the next line.</param>
    /// <returns>Whether a space is, and whether the last character is a soft hyphen, which goes away.</returns>
    public static (bool HasSpace, bool DropsHyphen) Join(string last, string beforeLast, string next)
    {
        ArgumentNullException.ThrowIfNull(last);
        ArgumentNullException.ThrowIfNull(beforeLast);
        ArgumentNullException.ThrowIfNull(next);
        if (last.EndsWith('\u00AD'))
        {
            return (false, true);
        }

        // A hyphen inside of a word stays, and the word stays one.
        bool isInWord = last is "-" or "\u2010" && beforeLast.Length != 0 && char.IsLetter(beforeLast[^1]) && next.Length != 0 && char.IsLetter(next[0]);
        return (!isInWord && !(IsWide(last, atEnd: true) && IsWide(next, atEnd: false)), false);
    }

    private static bool IsRightToLeft(IReadOnlyList<TextLine> lines)
    {
        return 2 * lines.Count(static line => line.IsRightToLeft) > lines.Count;
    }

    private static double FindPitch(IReadOnlyList<TextLine> lines)
    {
        if (lines.Count < 2)
        {
            return double.PositiveInfinity;
        }

        double[] pitches = new double[lines.Count - 1];
        for (int i = 0; i < pitches.Length; i++)
        {
            pitches[i] = lines[i + 1].Baseline - lines[i].Baseline;
        }

        Array.Sort(pitches);
        return pitches[(pitches.Length - 1) / 2];
    }

    // How much room a line leaves in the block.
    private static double GetSlack(TextLine line, TextAlignment alignment, double left, double right)
    {
        return alignment switch
        {
            TextAlignment.Center => right - left - (line.End - line.Start),
            TextAlignment.Right => line.Start - left,
            TextAlignment.Left => right - line.End,
            _ => line.IsRightToLeft ? line.Start - left : right - line.End,
        };
    }

    // Finds the alignments that the lines of a paragraph still have with one line more; none when the line belongs to another paragraph.
    private static Fits Fit(List<TextLine> lines, TextLine next, Fits fits, TextAlignment block)
    {
        TextLine last = lines[^1];
        double tolerance = EdgeTolerance * Math.Min(last.Size, next.Size);
        double start = next.IsRightToLeft ? last.End - next.End : next.Start - last.Start;
        double end = next.IsRightToLeft ? last.Start - next.Start : next.End - last.End;
        bool startsAlike = Math.Abs(start) <= tolerance;
        bool wasAligned = lines.Count > 1 && Math.Abs(next.IsRightToLeft ? last.End - lines[^2].End : last.Start - lines[^2].Start) <= tolerance;

        // The second line shows the indent of the first one.
        Fits now = startsAlike || (lines.Count == 1 && Math.Abs(start) <= MaxIndent * next.Size) ? Fits.Start : Fits.None;
        now |= Math.Abs(end) <= tolerance ? Fits.End : Fits.None;
        now |= Math.Abs(start + end) <= tolerance ? Fits.Center : Fits.None;
        now &= fits;

        // An indented line under lines that began alike starts a paragraph, also when all of them end at the same place, as justified text does. Lines that are aligned at
        // their end or their middle begin alike by chance.
        bool startsAtSide = block == TextAlignment.Justify || block == (next.IsRightToLeft ? TextAlignment.Right : TextAlignment.Left);
        return startsAtSide && (fits & Fits.Start) != 0 && wasAligned && start > tolerance && (now & Fits.Center) == 0 ? Fits.None : now;
    }

    private static bool EndsSentence(string text)
    {
        ReadOnlySpan<char> end = text.AsSpan().TrimEnd(" \"')]\u2019\u201D\u00BB\u300D\u300F\uFF09");
        return end.Length != 0 && end[^1] is '.' or '!' or '?' or ':' or '\u2026' or '\u3002' or '\uFF01' or '\uFF1F' or '\u061F' or '\u06D4' or '\u0964';
    }

    private static bool WouldHaveFitted(TextLine last, TextLine next, double slack)
    {
        // A word that is divided did not fit.
        GlyphBox end = last.Glyphs[^1];
        if (end.Text is "\u00AD" or "-" or "\u2010")
        {
            return false;
        }

        double from = double.PositiveInfinity;
        double to = double.NegativeInfinity;
        foreach (GlyphBox glyph in next.Glyphs)
        {
            if (glyph.IsSpace)
            {
                break;
            }

            from = Math.Min(from, glyph.Start);
            to = Math.Max(to, glyph.InkEnd);
            if (IsWide(glyph.Text, atEnd: true))
            {
                break;
            }
        }

        return slack >= to - from + (WellBefore * Math.Max(last.Size, next.Size));
    }

    private static bool IsWide(string text, bool atEnd)
    {
        if (text.Length == 0)
        {
            return false;
        }

        Decode(text, atEnd, out Rune rune);
        return VerticalOrientation.IsEastAsianWide(rune.Value, ambiguousIsWide: false);
    }

    private static void Decode(string text, bool atEnd, out Rune rune)
    {
        _ = atEnd ? Rune.DecodeLastFromUtf16(text, out rune, out _) : Rune.DecodeFromUtf16(text, out rune, out _);
    }

    private static void Measure(TextParagraph paragraph, TextBlock block, TextAlignment neighbors)
    {
        IReadOnlyList<TextLine> lines = paragraph.Lines;
        bool isRightToLeft = paragraph.IsRightToLeft;
        double size = lines[0].Size;
        TextAlignment start = isRightToLeft ? TextAlignment.Right : TextAlignment.Left;
        paragraph.Alignment = lines.Count > 1 && paragraph.Marker is null ? Align(lines, isRightToLeft)
            : lines.Count > 1 && Align(lines, isRightToLeft) == TextAlignment.Justify ? TextAlignment.Justify
            : paragraph.Marker is null && IsAlignedLike(lines[0], block, neighbors) ? neighbors : start;
        paragraph.LineSpacing = FindSpacing(lines);

        // A line that only has the bullet in front of it starts where its text does.
        (double first, double firstEnd) = GetTextExtent(paragraph);
        double[] starts = [.. lines.Skip(1).Select(static line => line.Start).Order()];
        double[] ends = [.. lines.Skip(1).Select(static line => line.End).Order()];
        double left = starts.Length == 0 ? first : starts[starts.Length / 2];
        double right = ends.Length == 0 ? firstEnd : ends[ends.Length / 2];
        double margin;
        double endMargin = 0;
        double indent = 0;
        if (paragraph.Alignment == TextAlignment.Center)
        {
            double shift = lines.Average(static line => line.Start + line.End) - (block.Left + block.Right);
            margin = isRightToLeft ? -shift : shift;
            endMargin = -margin;
        }
        else if (paragraph.Alignment is TextAlignment.Left or TextAlignment.Right && paragraph.Alignment != start)
        {
            margin = 0;
            endMargin = isRightToLeft ? lines.Average(static line => line.Start) - block.Left : block.Right - lines.Average(static line => line.End);
        }
        else
        {
            margin = isRightToLeft ? block.Right - right : left - block.Left;
            indent = isRightToLeft ? right - (paragraph.Marker is null ? firstEnd : lines[0].End) : (paragraph.Marker is null ? first : lines[0].Start) - left;
        }

        paragraph.Margin = Round(margin);
        paragraph.EndMargin = Round(endMargin);
        paragraph.Indent = Math.Abs(indent) < MinIndent ? 0 : Math.Max(indent, -paragraph.Margin);

        double Round(double value)
        {
            return value < Math.Min(MinIndent, size) ? 0 : value;
        }
    }

    private static (double Start, double End) GetTextExtent(TextParagraph paragraph)
    {
        TextLine line = paragraph.Lines[0];
        if (paragraph.MarkerLength == 0)
        {
            return (line.Start, line.End);
        }

        IEnumerable<GlyphBox> text = line.Glyphs.Skip(paragraph.MarkerLength);
        return (text.Min(static glyph => glyph.Start), text.Max(static glyph => glyph.InkEnd));
    }

    // One line shows no alignment; it can have that of the lines around it.
    private static bool IsAlignedLike(TextLine line, TextBlock block, TextAlignment alignment)
    {
        double tolerance = EdgeTolerance * line.Size;
        double left = line.Start - block.Left;
        double right = block.Right - line.End;
        return alignment switch
        {
            TextAlignment.Center => Math.Abs(left - right) <= tolerance,
            TextAlignment.Right => right <= tolerance,
            _ => false,
        };
    }

    private static TextAlignment Align(IReadOnlyList<TextLine> lines, bool isRightToLeft)
    {
        double tolerance = EdgeTolerance * lines[lines.Count / 2].Size;

        // The first line can be indented; with two lines nothing else would be compared.
        int skip = lines.Count > 2 ? 1 : 0;
        bool left = Share(lines.Skip(isRightToLeft ? 0 : skip), static line => line.Start, tolerance);
        bool right = Share(lines.Skip(isRightToLeft ? skip : 0), static line => line.End, tolerance);
        if (IsJustified(lines, isRightToLeft))
        {
            return TextAlignment.Justify;
        }

        TextAlignment start = isRightToLeft ? TextAlignment.Right : TextAlignment.Left;
        return (isRightToLeft ? right : left) ? start
            : Share(lines, static line => (line.Start + line.End) / 2, tolerance / 2) ? TextAlignment.Center
            : (isRightToLeft ? left : right) ? (isRightToLeft ? TextAlignment.Left : TextAlignment.Right) : start;
    }

    // Two full lines at least, besides the last one.
    private static bool IsJustified(IReadOnlyList<TextLine> lines, bool isRightToLeft)
    {
        if (lines.Count < 3)
        {
            return false;
        }

        double start = isRightToLeft ? lines[1].End : lines[1].Start;
        double end = isRightToLeft ? lines[0].Start : lines[0].End;
        for (int i = 0; i < lines.Count; i++)
        {
            TextLine line = lines[i];
            double tolerance = JustifiedTolerance * line.Size;
            double away = isRightToLeft ? line.Start - end : end - line.End;
            if ((i != 0 && Math.Abs((isRightToLeft ? line.End : line.Start) - start) > tolerance) || away < -tolerance || (i < lines.Count - 1 && away > tolerance))
            {
                return false;
            }
        }

        return true;
    }

    // Whether enough lines have a value close to the middle one.
    private static bool Share(IEnumerable<TextLine> lines, Func<TextLine, double> get, double tolerance)
    {
        double[] values = [.. lines.Select(get).Order()];
        double middle = values.Length == 2 ? (values[0] + values[1]) / 2 : values[values.Length / 2];
        double most = values.Length == 2 ? tolerance / 2 : tolerance;
        return values.Count(value => Math.Abs(value - middle) <= most) >= MinAligned * values.Length;
    }

    private static double? FindSpacing(IReadOnlyList<TextLine> lines)
    {
        if (lines.Count < 2)
        {
            return null;
        }

        double least = double.PositiveInfinity;
        double most = 0;
        for (int i = 1; i < lines.Count; i++)
        {
            double pitch = lines[i].Baseline - lines[i - 1].Baseline;
            least = Math.Min(least, pitch);
            most = Math.Max(most, pitch);
        }

        double mean = (lines[^1].Baseline - lines[0].Baseline) / (lines.Count - 1);
        return least > 0 && most - least <= SpacingTolerance * mean ? mean : null;
    }
}
