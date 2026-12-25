// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>
/// Finds the words of lines (spec 31 section 6.5 step 2, FR-IMP-310, FR-IMP-311): removes glyphs that are drawn more than once, puts one space where the source has
/// some or where a gap is wide enough, and ends the line where a gap is too wide for a space.
/// </summary>
internal sealed class WordGrouper
{
    /// <summary>The widest gap inside a line relative to the size (section 6.5 step 3).</summary>
    public const double MaxLineGap = 3;

    // Section 6.5 step 2: the word gap, and the width of a space when the page does not show it.
    private const double MinWordGap = 0.1;
    private const double WordGapOfSpace = 0.4;
    private const double DefaultSpaceWidth = 0.25;

    // In a line that has spaces of its own, a gap without one is more often between letters that are spaced out. Text that is placed word by word has no spaces.
    private const double MinGapBesideSpaces = 0.24;

    // Section 6.5 step 2: glyphs that share more than 0.7 of their advance are the same. Narrow letters count as half an em wide, because the shadow of a word is as
    // far from its "i" as from its "m"; no pair of equal letters is set as close as that.
    private const double MaxDuplicateOffset = 1 - 0.7;
    private const double MinDuplicateAdvance = 0.5;

    // FR-IMP-227. Closer copies do not look heavier.
    private const double MaxBoldOffset = 0.1;
    private const double MinBoldOffset = 0.005;

    // Letters that are spaced out have gaps that are alike and narrower than a space, and only wider ones separate words. Fewer gaps could be those of short words.
    private const int MinTrackedGaps = 4;
    private const double MaxTrackingOfSpace = 0.9;
    private const double MaxTrackingSpread = 1.5;

    // Positions are rounded in files.
    private const double PositionTolerance = 0.02;

    // How many neighbors are looked at for the letter under an accent.
    private const int MaxBaseDistance = 3;
    private const double AccentTolerance = 0.2;

    private readonly Dictionary<PdfFont, double> _spaces = [];

    /// <summary>Initializes a grouper that knows how wide spaces are in the fonts of the glyphs.</summary>
    /// <param name="glyphs">The glyphs of the page.</param>
    public WordGrouper(IEnumerable<GlyphBox> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        foreach (GlyphBox glyph in glyphs)
        {
            if (glyph.IsSpace && glyph.FontWidth > 0)
            {
                _ = _spaces.TryAdd(glyph.Mark.Font, glyph.FontWidth / glyph.Size);
            }
        }
    }

    /// <summary>Removes glyphs that are drawn again at the same place, of which the last one is seen.</summary>
    /// <param name="glyphs">The glyphs of one direction in the order of the content.</param>
    /// <returns>The glyphs that are left.</returns>
    public static IReadOnlyList<GlyphBox> RemoveDuplicates(IReadOnlyList<GlyphBox> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        List<GlyphBox?> kept = new(glyphs.Count);
        Dictionary<(string Text, long Size, long Along, long Across), int> cells = [];
        foreach (GlyphBox glyph in glyphs)
        {
            // Copies have the same size and width, so they are in the same cell or in the next one, and what is in one cell is one glyph.
            double most = MaxDuplicateOffset * Math.Max(glyph.End - glyph.Start, MinDuplicateAdvance * glyph.Size);
            long size = (long)Math.Round(glyph.Size * 4);
            if (glyph.Text.Length != 0 && Find(glyph, size, most) is { } index && kept[index] is { } copy)
            {
                kept[index] = null;
                double offset = DeterministicMath.Hypot(copy.Start - glyph.Start, copy.Baseline - glyph.Baseline) / glyph.Size;
                glyph.IsBold |= copy.IsBold || (offset is >= MinBoldOffset and <= MaxBoldOffset && copy.Mark.Fill == glyph.Mark.Fill && copy.Mark.Mode == glyph.Mark.Mode);
            }

            cells[(glyph.Text, size, Cell(glyph.Start, most), Cell(glyph.Baseline, most))] = kept.Count;
            kept.Add(glyph);
        }

        return [.. kept.OfType<GlyphBox>()];

        int? Find(GlyphBox glyph, long size, double most)
        {
            long lastAlong = Cell(glyph.Start + most, most);
            long lastAcross = Cell(glyph.Baseline + most, most);
            for (long along = Cell(glyph.Start - most, most); along <= lastAlong; along++)
            {
                for (long across = Cell(glyph.Baseline - most, most); across <= lastAcross; across++)
                {
                    if (cells.TryGetValue((glyph.Text, size, along, across), out int index) && kept[index] is { } other
                        && Math.Abs(other.Start - glyph.Start) < most && Math.Abs(other.Baseline - glyph.Baseline) < most)
                    {
                        return index;
                    }
                }
            }

            return null;
        }
    }

    /// <summary>Separates the glyphs on one baseline into words with one space between them.</summary>
    /// <param name="glyphs">The glyphs from left to right.</param>
    /// <returns>The parts of the line, from left to right; none begins or ends with a space.</returns>
    public IReadOnlyList<List<GlyphBox>> Split(IReadOnlyList<GlyphBox> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        IReadOnlyList<GlyphBox> sorted = AttachAccents(glyphs);
        double tracking = FindTracking(sorted);
        bool hasSpaces = HasSpaces(sorted);
        List<List<GlyphBox>> parts = [];
        List<GlyphBox> part = [];
        GlyphBox? last = null;
        GlyphBox? space = null;
        GlyphBox? covered = null;
        double reach = double.NegativeInfinity;
        double spaces = 0;
        int count = 0;
        foreach (GlyphBox glyph in sorted)
        {
            if (glyph.IsSpace)
            {
                if (glyph.Start < reach - (PositionTolerance * glyph.Size))
                {
                    // Other text is painted over this space. The next letter tells whether enough of it is left.
                    covered = glyph;
                    continue;
                }

                space ??= glyph;
                spaces += glyph.End - glyph.Start;
                count++;
                continue;
            }

            if (last is not null)
            {
                double gap = glyph.Start - reach;
                if (count == 0 && covered is not null && Math.Min(gap, covered.End - reach) >= (covered.End - covered.Start) / 2 && covered.End > reach)
                {
                    space = covered;
                    spaces = covered.End - reach;
                    count = 1;
                }

                double size = Math.Min(last.Size, glyph.Size);
                double most = MaxLineGap * size;
                if (gap > most && (count != 1 || gap - spaces > most))
                {
                    parts.Add(part);
                    part = [];
                }
                else if (count != 0 || (glyph.Text.Length != 0 && gap > Math.Max(hasSpaces ? MinGapBesideSpaces * size : tracking, GetWordGap(last, glyph))))
                {
                    part.Add(CreateSpace(space, last, reach, glyph.Start));
                }
            }

            part.Add(glyph);
            last = glyph;
            reach = Math.Max(reach, glyph.End);
            space = covered = null;
            spaces = 0;
            count = 0;
        }

        if (part.Count != 0)
        {
            parts.Add(part);
        }

        return parts;
    }

    private static bool HasSpaces(IReadOnlyList<GlyphBox> glyphs)
    {
        for (int i = 1; i < glyphs.Count - 1; i++)
        {
            if (glyphs[i].IsSpace)
            {
                return true;
            }
        }

        return false;
    }

    private static long Cell(double value, double width)
    {
        return (long)Math.Floor(value / width);
    }

    /// <summary>Makes a space between two glyphs.</summary>
    /// <param name="source">The space of the page, or <see langword="null"/>.</param>
    /// <param name="last">The glyph in front of it.</param>
    /// <param name="start">Where the space starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>The space.</returns>
    public static GlyphBox CreateSpace(GlyphBox? source, GlyphBox last, double start, double end)
    {
        GlyphBox model = source ?? last;
        return new GlyphBox
        {
            Source = model.Source,
            Index = source?.Index ?? -1,
            Order = model.Order,
            Text = " ",
            Size = model.Size,
            Start = Math.Min(start, end),
            End = end,
            InkEnd = end,
            FontWidth = source?.FontWidth ?? 0,
            Baseline = model.Baseline,
            Top = model.Top,
            Bottom = model.Bottom,
            IsBold = model.IsBold,
        };
    }

    // Some producers place the accents of a text on their own, in any order; in the text they follow their letter.
    private static IReadOnlyList<GlyphBox> AttachAccents(IReadOnlyList<GlyphBox> glyphs)
    {
        bool[]? isAttached = null;
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (!IsAccent(glyphs[i].Text))
            {
                continue;
            }

            GlyphBox accent = glyphs[i];
            double center = accent.Center;
            GlyphBox? letter = null;
            for (int j = Math.Max(0, i - MaxBaseDistance); j <= Math.Min(glyphs.Count - 1, i + MaxBaseDistance); j++)
            {
                GlyphBox other = glyphs[j];
                double tolerance = AccentTolerance * other.Size;
                if (other.Text.Length != 0 && !other.IsSpace && !IsAccent(other.Text) && center >= other.Start - tolerance && center <= other.InkEnd + tolerance
                    && (letter is null || Math.Abs(other.Center - center) < Math.Abs(letter.Center - center)))
                {
                    letter = other;
                }
            }

            if (letter is not null)
            {
                letter.Text += accent.Text;
                isAttached ??= new bool[glyphs.Count];
                isAttached[i] = true;
            }
        }

        return isAttached is null ? glyphs : [.. glyphs.Where((_, i) => !isAttached[i])];
    }

    private static bool IsAccent(string text)
    {
        if (text.Length == 0 || text[0] < '\u0300')
        {
            return false;
        }

        foreach (Rune rune in text.EnumerateRunes())
        {
            if (CoreUnicode.GetGeneralCategory(rune.Value) is not (UnicodeGeneralCategory.NonspacingMark or UnicodeGeneralCategory.EnclosingMark))
            {
                return false;
            }
        }

        return true;
    }

    private double GetWordGap(GlyphBox last, GlyphBox next)
    {
        double size = Math.Min(last.Size, next.Size);
        return Math.Max(MinWordGap, WordGapOfSpace * GetSpaceWidth(last)) * size;
    }

    private double GetSpaceWidth(GlyphBox glyph)
    {
        return _spaces.GetValueOrDefault(glyph.Mark.Font, DefaultSpaceWidth);
    }

    // Returns the gap above which words are separated in letters that are spaced out by their positions, or 0.
    private double FindTracking(IReadOnlyList<GlyphBox> glyphs)
    {
        List<double> gaps = [];
        double wordGap = 0;
        double spaceWidth = 0;
        for (int i = 1; i < glyphs.Count; i++)
        {
            GlyphBox last = glyphs[i - 1];
            GlyphBox next = glyphs[i];
            if (!last.IsSpace && !next.IsSpace)
            {
                gaps.Add(next.Start - last.End);
                wordGap = Math.Max(wordGap, GetWordGap(last, next));
                spaceWidth = Math.Max(spaceWidth, GetSpaceWidth(last) * last.Size);
            }
        }

        if (gaps.Count < MinTrackedGaps)
        {
            return 0;
        }

        gaps.Sort();
        double median = gaps[gaps.Count / 2];
        return median > wordGap && median < MaxTrackingOfSpace * spaceWidth && gaps[gaps.Count / 4] * MaxTrackingSpread > median ? median * MaxTrackingSpread : 0;
    }
}
