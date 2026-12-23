// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>A line of text, or the part of one that a wide gap separates from the rest.</summary>
internal sealed class TextLine
{
    /// <summary>Initializes a line with the size and baseline of its widest part.</summary>
    /// <param name="frame">The direction.</param>
    /// <param name="glyphs">The glyphs, with one space between words.</param>
    public TextLine(TextFrame frame, IReadOnlyList<GlyphBox> glyphs)
        : this(frame, glyphs, FindMain(glyphs))
    {
    }

    /// <summary>Initializes a line.</summary>
    /// <param name="frame">The direction.</param>
    /// <param name="glyphs">The glyphs, with one space between words.</param>
    /// <param name="size">The main size.</param>
    /// <param name="baseline">The baseline of the glyphs with the main size.</param>
    public TextLine(TextFrame frame, IReadOnlyList<GlyphBox> glyphs, double size, double baseline)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        Frame = frame;
        Glyphs = glyphs;
        Size = size;
        Baseline = baseline;
        Start = double.PositiveInfinity;
        End = double.NegativeInfinity;
        Top = double.PositiveInfinity;
        Bottom = double.NegativeInfinity;
        Order = int.MaxValue;
        foreach (GlyphBox glyph in glyphs)
        {
            Start = Math.Min(Start, glyph.Start);
            End = Math.Max(End, glyph.InkEnd);
            Top = Math.Min(Top, glyph.Top);
            Bottom = Math.Max(Bottom, glyph.Bottom);
            Order = Math.Min(Order, glyph.Order);
        }
    }

    private TextLine(TextFrame frame, IReadOnlyList<GlyphBox> glyphs, GlyphBox main)
        : this(frame, glyphs, main.Size, main.Baseline)
    {
    }

    /// <summary>Gets the direction.</summary>
    public TextFrame Frame { get; }

    /// <summary>Gets the glyphs in the order in which they are read, with one space between words.</summary>
    public IReadOnlyList<GlyphBox> Glyphs { get; private set; }

    /// <summary>Gets the main size: that of the widest part of the line.</summary>
    public double Size { get; }

    /// <summary>Gets the baseline.</summary>
    public double Baseline { get; }

    /// <summary>Gets the left end.</summary>
    public double Start { get; }

    /// <summary>Gets the right end.</summary>
    public double End { get; }

    /// <summary>Gets the top of the highest box.</summary>
    public double Top { get; }

    /// <summary>Gets the bottom of the lowest box.</summary>
    public double Bottom { get; }

    /// <summary>Gets the index of the first mark in the content of the page.</summary>
    public int Order { get; }

    /// <summary>Gets a value that tells whether the line is read from right to left.</summary>
    public bool IsRightToLeft { get; private set; }

    /// <summary>Gets the text.</summary>
    public string Text
    {
        get
        {
            var text = new StringBuilder();
            foreach (GlyphBox glyph in Glyphs)
            {
                _ = text.Append(glyph.Text);
            }

            return text.ToString();
        }
    }

    /// <summary>Puts the glyphs into the order in which they are read.</summary>
    /// <param name="glyphs">The glyphs.</param>
    /// <param name="isRightToLeft">Whether the line is read from right to left.</param>
    public void SetOrder(IReadOnlyList<GlyphBox> glyphs, bool isRightToLeft)
    {
        Glyphs = glyphs;
        IsRightToLeft = isRightToLeft;
    }

    /// <summary>Separates the line where it has wide gaps.</summary>
    /// <param name="gap">The smallest gap.</param>
    /// <returns>The parts from left to right; the line itself when it has no such gap.</returns>
    public IReadOnlyList<TextLine> Split(double gap)
    {
        double[] ends = [.. Glyphs.Where(glyph => glyph.IsSpace && glyph.End - glyph.Start >= gap).Select(static glyph => glyph.End).Order()];
        if (ends.Length == 0)
        {
            return [this];
        }

        List<TextLine> parts = [];
        double from = double.NegativeInfinity;
        foreach (double end in ends.Append(double.PositiveInfinity))
        {
            // The order in which the line is read stays.
            GlyphBox[] part = [.. Glyphs.Where(glyph => glyph.Start >= from && glyph.Start < end)];
            int first = Array.FindIndex(part, static glyph => !glyph.IsSpace);
            int last = Array.FindLastIndex(part, static glyph => !glyph.IsSpace);
            if (first >= 0)
            {
                parts.Add(new TextLine(Frame, part[first..(last + 1)]) { IsRightToLeft = IsRightToLeft });
            }

            from = end;
        }

        return parts;
    }

    /// <summary>Gets a part of the line.</summary>
    /// <param name="start">Where it starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>The line itself when it is all of it.</returns>
    public TextLine Between(double start, double end)
    {
        return start <= Start && end >= End ? this
            : new TextLine(Frame, [.. Glyphs.Where(glyph => glyph.Start >= start && glyph.InkEnd <= end)]) { IsRightToLeft = IsRightToLeft };
    }

    /// <summary>Makes one line of parts at the same height.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The line, with a space between the parts.</returns>
    public static TextLine Join(IReadOnlyList<TextLine> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 1)
        {
            return parts[0];
        }

        TextLine[] sorted = [.. parts.OrderBy(static part => part.Start)];
        List<List<GlyphBox>> pieces = [];
        for (int i = 0; i < sorted.Length; i++)
        {
            if (i != 0)
            {
                pieces.Add([WordGrouper.CreateSpace(null, sorted[i - 1].Glyphs[^1], sorted[i - 1].End, sorted[i].Start)]);
            }

            pieces.Add([.. sorted[i].Glyphs]);
        }

        if (parts[0].IsRightToLeft)
        {
            pieces.Reverse();
        }

        GlyphBox[] glyphs = [.. pieces.SelectMany(static piece => piece)];
        return new TextLine(parts[0].Frame, glyphs) { IsRightToLeft = parts[0].IsRightToLeft };
    }

    private static GlyphBox FindMain(IReadOnlyList<GlyphBox> glyphs)
    {
        Dictionary<(double Size, double Baseline), (double Width, GlyphBox Glyph)> widths = [];
        foreach (GlyphBox glyph in glyphs)
        {
            (double, double) key = (Math.Round(glyph.Size, 1), Math.Round(glyph.Baseline, 1));
            (double width, GlyphBox first) = widths.GetValueOrDefault(key, (0, glyph));
            widths[key] = (width + (glyph.IsSpace ? 0 : glyph.InkEnd - glyph.Start) + (glyph.Size / 1000), first);
        }

        return widths.OrderByDescending(static pair => pair.Value.Width).ThenByDescending(static pair => pair.Key.Size).ThenBy(static pair => pair.Key.Baseline).First().Value.Glyph;
    }
}

/// <summary>Joins the glyphs of one direction to lines (spec 31 section 6.5 step 3, FR-IMP-312).</summary>
/// <param name="words">Separates the words.</param>
/// <param name="guard">Checks for cancellation.</param>
internal sealed class LineBuilder(WordGrouper words, LimitGuard guard)
{
    /// <summary>How far baselines of one line are apart at most, relative to the size (section 6.5 step 3).</summary>
    public const double BaselineTolerance = 0.25;

    private const double MinScriptOverlap = 0.5;

    // Section 6.5 step 6: only smaller glyphs that are off the baseline are superscripts and subscripts.
    private const double MaxScriptSize = 0.8;
    private const double MinScriptShift = 0.2;

    // Text that is painted over other text, not next to it, is a line of its own: mixing the two would give neither.
    private const double MaxOverlap = 1;

    // Glyphs that follow each other in the content are kept together while there is no room for other text between them, which can come later.
    private const double MaxStripGap = 0.5;

    // Marks at the same height on a page: more are never close to each other, but damaged files can stack any number of them.
    private const int MaxNeighbors = 32;

    // A line belongs to the direction that has this many times the letters of the other one; else the page decides.
    private const int ClearMajority = 2;

    /// <summary>Builds the lines.</summary>
    /// <param name="frame">The direction.</param>
    /// <param name="glyphs">The glyphs in the order of the content, without duplicates.</param>
    /// <returns>The lines from the top to the bottom.</returns>
    public IReadOnlyList<TextLine> Build(TextFrame frame, IReadOnlyList<GlyphBox> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        List<Strip> strips = Join(FindStrips(glyphs));
        AttachScripts(strips);
        List<TextLine> lines = [];
        foreach (Strip strip in strips)
        {
            guard.Tick();
            if (strip.IsAttached)
            {
                continue;
            }

            foreach (List<GlyphBox> part in words.Split([.. strip.Glyphs.OrderBy(static glyph => glyph.Start)]))
            {
                if (part.Exists(static glyph => glyph.Text.Length != 0))
                {
                    lines.Add(new TextLine(frame, part));
                }
            }
        }

        lines.Sort(static (a, b) => a.Baseline != b.Baseline ? a.Baseline.CompareTo(b.Baseline) : a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Order.CompareTo(b.Order));
        OrderForReading(lines);
        return lines;
    }

    // Glyphs that follow each other on a baseline. Most lines are found here, in one pass.
    private static List<Strip> FindStrips(IReadOnlyList<GlyphBox> glyphs)
    {
        List<Strip> strips = [];
        Strip? strip = null;
        foreach (GlyphBox glyph in glyphs)
        {
            if (strip is null || !strip.Continues(glyph))
            {
                strip = new Strip(strips.Count, glyph.Size, glyph.Baseline);
                strips.Add(strip);
            }

            strip.Add(glyph);
        }

        return strips;
    }

    // Joins strips on the same baseline, from left to right, so that each one is compared only with the ends of those that are close.
    private static List<Strip> Join(List<Strip> strips)
    {
        List<Strip> lines = [];
        SortedSet<Strip> open = new(Comparer<Strip>.Create(static (a, b) => a.Baseline != b.Baseline ? a.Baseline.CompareTo(b.Baseline) : a.Id.CompareTo(b.Id)));
        List<Strip> closed = [];
        foreach (Strip strip in strips.OrderBy(static strip => strip.Start))
        {
            Strip? best = null;
            closed.Clear();
            int count = 0;
            double tolerance = BaselineTolerance * strip.Size;
            var low = new Strip(int.MinValue, strip.Size, strip.Baseline - tolerance);
            var high = new Strip(int.MaxValue, strip.Size, strip.Baseline + tolerance);
            foreach (Strip line in open.GetViewBetween(low, high))
            {
                if (line.End + (WordGrouper.MaxLineGap * line.Size) < strip.Start)
                {
                    closed.Add(line);
                }
                else if (++count > MaxNeighbors)
                {
                    break;
                }
                else if (line.CanJoin(strip) && (best is null || Math.Abs(line.Baseline - strip.Baseline) < Math.Abs(best.Baseline - strip.Baseline)))
                {
                    best = line;
                }
            }

            foreach (Strip line in closed)
            {
                _ = open.Remove(line);
            }

            if (best is null)
            {
                lines.Add(strip);
                _ = open.Add(strip);
            }
            else
            {
                best.Add(strip);
            }
        }

        return lines;
    }

    // Puts superscripts and subscripts into the line next to them. One that would be drawn over other text stays on its own, and so do the parts of a fraction.
    private static void AttachScripts(List<Strip> strips)
    {
        Strip[] sorted = [.. strips.OrderBy(static strip => strip.Baseline)];
        List<(Strip Script, Strip Line)> found = [];
        for (int i = 0; i < sorted.Length; i++)
        {
            Strip? best = null;
            Look(sorted[i], i, 1, ref best);
            Look(sorted[i], i, -1, ref best);
            if (best is not null)
            {
                found.Add((sorted[i], best));
            }
        }

        foreach (IGrouping<Strip, (Strip Script, Strip Line)> group in found.GroupBy(static pair => pair.Line))
        {
            if (group.Key.IsScript)
            {
                continue;
            }

            Strip[] scripts = [.. group.Select(static pair => pair.Script).OrderBy(static script => script.Start)];
            double[] reach = new double[scripts.Length];
            for (int i = 0; i < scripts.Length; i++)
            {
                reach[i] = Math.Max(scripts[i].End, i == 0 ? double.NegativeInfinity : reach[i - 1]);
            }

            GlyphBox[] line = [.. group.Key.Glyphs.Where(static glyph => !glyph.IsSpace).OrderBy(static glyph => glyph.Start)];
            for (int i = 0; i < scripts.Length; i++)
            {
                Strip script = scripts[i];
                double tolerance = MinScriptShift * script.Size;
                bool isStacked = (i > 0 && reach[i - 1] > script.Start + tolerance) || (i + 1 < scripts.Length && scripts[i + 1].Start < script.End - tolerance);
                if (!isStacked && !IsOver(line, script, tolerance))
                {
                    script.IsAttached = true;
                    group.Key.Append(script);
                }
            }
        }

        void Look(Strip script, int index, int step, ref Strip? best)
        {
            for (int i = index + step, count = 0; i >= 0 && i < sorted.Length && count < MaxNeighbors; i += step, count++)
            {
                Strip line = sorted[i];
                double shift = Math.Abs(line.Baseline - script.Baseline);
                if (script.Size > MaxScriptSize * line.Size || shift < MinScriptShift * line.Size)
                {
                    continue;
                }

                double overlap = Math.Min(line.Bottom, script.Bottom) - Math.Max(line.Top, script.Top);
                double gap = Math.Max(script.Start - line.End, line.Start - script.End);
                if (overlap >= MinScriptOverlap * (script.Bottom - script.Top) && gap <= WordGrouper.MaxLineGap * script.Size
                    && (best is null || Distance(line) < Distance(best)))
                {
                    best = line;
                    script.IsScript = true;
                }
            }

            double Distance(Strip line)
            {
                return Math.Max(0, Math.Max(script.Start - line.End, line.Start - script.End)) + Math.Abs(line.Baseline - script.Baseline);
            }
        }
    }

    // Tells whether a script covers glyphs of the line: whether it does not fit between the two that are around its middle.
    private static bool IsOver(GlyphBox[] line, Strip script, double tolerance)
    {
        double center = (script.Start + script.End) / 2;
        int low = 0;
        int high = line.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (line[middle].Center < center)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return (low > 0 && line[low - 1].InkEnd > script.Start + tolerance) || (low < line.Length && line[low].Start < script.End - tolerance);
    }

    /// <summary>
    /// Puts the glyphs of lines with right-to-left letters into the order in which they are read. A page shows glyphs from left to right, so the rules that UAX #9
    /// applies to show text are applied once more, which undoes them.
    /// </summary>
    private static void OrderForReading(List<TextLine> lines)
    {
        List<(TextLine Line, int Left, int Right)> mixed = [];
        int leftLines = 0;
        int rightLines = 0;
        foreach (TextLine line in lines)
        {
            (int left, int right) = CountLetters(line);
            if (right == 0)
            {
                leftLines += left > 0 ? 1 : 0;
            }
            else if (left == 0)
            {
                rightLines++;
                Reorder(line, isRightToLeft: true);
            }
            else
            {
                mixed.Add((line, left, right));
            }
        }

        // The first strong letter does not tell the direction, because it is not known which one is the first.
        foreach ((TextLine line, int left, int right) in mixed)
        {
            // On a page whose other lines all have one direction, a line of names or terms in the other script has it too.
            bool isRightToLeft = leftLines == 0 != (rightLines == 0) ? leftLines == 0
                : right >= ClearMajority * left || (left < ClearMajority * right && (rightLines == leftLines ? right > left : rightLines > leftLines));
            Reorder(line, isRightToLeft);
        }
    }

    private static (int Left, int Right) CountLetters(TextLine line)
    {
        int left = 0;
        int right = 0;
        foreach (GlyphBox glyph in line.Glyphs)
        {
            switch (GetDirection(glyph.Text))
            {
                case UcdBidiClass.LeftToRight:
                    left++;
                    break;
                case UcdBidiClass.RightToLeft or UcdBidiClass.ArabicLetter:
                    right++;
                    break;
                default:
                    break;
            }
        }

        return (left, right);
    }

    private static UcdBidiClass? GetDirection(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            UcdBidiClass value = UnicodeData.GetBidiClass(rune.Value);
            if (value is UcdBidiClass.LeftToRight or UcdBidiClass.RightToLeft or UcdBidiClass.ArabicLetter)
            {
                return value;
            }
        }

        return null;
    }

    private static void Reorder(TextLine line, bool isRightToLeft)
    {
        // One character for each glyph is enough: a letter that decides, else the first.
        IReadOnlyList<GlyphBox> glyphs = line.Glyphs;
        char[] text = new char[glyphs.Count];
        for (int i = 0; i < text.Length; i++)
        {
            string part = glyphs[i].Text;
            text[i] = GetDirection(part) switch
            {
                UcdBidiClass.LeftToRight => 'a',
                UcdBidiClass.RightToLeft => '\u05D0',
                UcdBidiClass.ArabicLetter => '\u0627',
                _ => part.Length != 0 && !char.IsSurrogate(part[0]) ? part[0] : ' ',
            };
        }

        var paragraph = BidiParagraph.Create(text, isRightToLeft ? BidiDirection.RightToLeft : BidiDirection.LeftToRight);
        int[] order = new int[text.Length];
        paragraph.ReorderLine(0, text.Length, order);
        ReadOnlySpan<byte> levels = paragraph.Levels;
        var read = new GlyphBox[text.Length];
        for (int i = 0; i < read.Length; i++)
        {
            read[i] = glyphs[order[i]];
        }

        MirrorBrackets(read, order, levels);
        line.SetOrder(read, isRightToLeft);
    }

    // Some fonts map a bracket in right-to-left text to the character that it looks like, others to the one that it is. When a closing one comes first they are the former.
    private static void MirrorBrackets(GlyphBox[] glyphs, int[] order, ReadOnlySpan<byte> levels)
    {
        for (int i = 0; i < glyphs.Length; i++)
        {
            if ((levels[order[i]] & 1) == 0 || !IsBracket(glyphs[i].Text, out bool opens))
            {
                continue;
            }

            if (opens)
            {
                return;
            }

            break;
        }

        for (int i = 0; i < glyphs.Length; i++)
        {
            string text = glyphs[i].Text;
            if ((levels[order[i]] & 1) != 0 && IsBracket(text, out _) && UnicodeData.TryGetBidiMirroringGlyph(text[0], out int mirrored))
            {
                glyphs[i].Text = ((char)mirrored).ToString();
            }
        }
    }

    private static bool IsBracket(string text, out bool opens)
    {
        opens = text is "(" or "[" or "{" or "\u00AB";
        return opens || text is ")" or "]" or "}" or "\u00BB";
    }

    // Glyphs on one baseline. The size and the baseline are those of the first glyph.
    private sealed class Strip(int id, double size, double baseline)
    {
        public int Id { get; } = id;

        public double Size { get; } = size;

        public double Baseline { get; } = baseline;

        public List<GlyphBox> Glyphs { get; } = [];

        public double Start { get; private set; } = double.PositiveInfinity;

        public double End { get; private set; } = double.NegativeInfinity;

        public double Top { get; private set; } = double.PositiveInfinity;

        public double Bottom { get; private set; } = double.NegativeInfinity;

        public bool IsScript { get; set; }

        public bool IsAttached { get; set; }

        public bool Continues(GlyphBox glyph)
        {
            double size = Math.Min(Size, glyph.Size);

            // A step back is the next letter of text that runs from right to left, or a letter that is set closer; more is other text.
            return Math.Abs(glyph.Baseline - Baseline) <= BaselineTolerance * size && glyph.Start - End <= MaxStripGap * size && Start - glyph.End <= MaxStripGap * size
                && Math.Min(End - glyph.Start, glyph.End - Start) <= Math.Max(MaxOverlap * size, Glyphs.Count == 0 ? 0 : glyph.End - glyph.Start);
        }

        public bool CanJoin(Strip next)
        {
            double size = Math.Min(Size, next.Size);
            return Math.Abs(next.Baseline - Baseline) <= BaselineTolerance * size && next.Start - End <= WordGrouper.MaxLineGap * size && End - next.Start <= MaxOverlap * size;
        }

        public void Add(GlyphBox glyph)
        {
            // Spaces take no room, because other text can be painted over them.
            Glyphs.Add(glyph);
            if (glyph.IsSpace && Glyphs.Count > 1)
            {
                return;
            }

            Start = Math.Min(Start, glyph.Start);
            End = Math.Max(End, glyph.IsSpace ? glyph.Start : glyph.End);
            Top = Math.Min(Top, glyph.Top);
            Bottom = Math.Max(Bottom, glyph.Bottom);
        }

        public void Add(Strip next)
        {
            foreach (GlyphBox glyph in next.Glyphs)
            {
                Add(glyph);
            }
        }

        public void Append(Strip script)
        {
            Glyphs.AddRange(script.Glyphs);
        }
    }
}
