// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>
/// Separates the lines of a page into blocks in the order in which they are read (spec 31 section 6.5 step 4, FR-IMP-313): the page is cut along its widest empty
/// band again and again. Every line of a block is at its own height, so a block can become one text box.
/// </summary>
internal sealed class XyCut
{
    // Section 6.5 step 4: the narrowest bands between columns and between blocks that follow each other.
    private const double MinColumnGapOfSize = 1.5;
    private const double MinColumnGap = 10;
    private const double MinRowGapOfPitch = 1.5;

    // Two columns can be closer to each other than words in a line may be (section 6.5 step 3: three ems). A band inside of lines separates columns only when it goes
    // through this many rows and both sides are wider than the numbers and labels in front of a text.
    private const int MinColumnRows = 3;
    private const double MinColumnWidth = 5;

    // The pitch of lines without a neighbor: the usual height of a line.
    private const double DefaultPitch = 1.2;

    // Lines that share less than this part of the smaller one follow each other: boxes of tightly set lines touch.
    private const double MaxRowOverlap = 0.5;

    // A layout like a staircase gives a cut for every line, and each cut looks at all lines that are left. What is left when the work is used up is not cut.
    private const long WorkPerLine = 20;
    private const long MinWork = 100_000;

    // The lines that the parts of lines come from.
    private readonly Dictionary<TextLine, TextLine> _owners = new(ReferenceEqualityComparer.Instance);
    private readonly bool _isRightToLeft;
    private readonly List<IReadOnlyList<TextLine>> _blocks = [];
    private long _work;
    private int _separate;

    private XyCut(bool isRightToLeft, long work)
    {
        _isRightToLeft = isRightToLeft;
        _work = work;
    }

    /// <summary>Makes the blocks.</summary>
    /// <param name="lines">The lines of one direction.</param>
    /// <returns>The blocks in reading order, each with its lines from the top to the bottom.</returns>
    public static IReadOnlyList<IReadOnlyList<TextLine>> Cut(IReadOnlyList<TextLine> lines)
    {
        return Cut(lines, out _);
    }

    /// <summary>Makes the blocks.</summary>
    /// <param name="lines">The lines of one direction.</param>
    /// <param name="separate">Receives the number of lines that are blocks of their own because it is not clear what belongs together.</param>
    /// <returns>The blocks in reading order, each with its lines from the top to the bottom.</returns>
    public static IReadOnlyList<IReadOnlyList<TextLine>> Cut(IReadOnlyList<TextLine> lines, out int separate)
    {
        ArgumentNullException.ThrowIfNull(lines);
        separate = 0;
        if (lines.Count == 0)
        {
            return [];
        }

        var cut = new XyCut(2 * lines.Count(static line => line.IsRightToLeft) > lines.Count, Math.Max(MinWork, WorkPerLine * lines.Count));
        cut.Run([.. lines.SelectMany(cut.Split)]);
        separate = cut._separate;
        return cut._blocks;
    }

    private IReadOnlyList<TextLine> Split(TextLine line)
    {
        IReadOnlyList<TextLine> parts = line.Split(GetColumnGap(line.Size));
        if (parts.Count > 1)
        {
            foreach (TextLine part in parts)
            {
                _owners.Add(part, line);
            }
        }

        return parts;
    }

    // Puts the parts of lines together again that no cut separated. A line of which only some parts are left stays in parts.
    private TextLine[] Join(TextLine[] region)
    {
        if (_owners.Count == 0)
        {
            return region;
        }

        List<TextLine> lines = [];
        foreach (IGrouping<TextLine, TextLine> group in region.GroupBy(line => _owners.GetValueOrDefault(line, line)))
        {
            TextLine[] parts = [.. group];
            double start = parts.Min(static part => part.Start);
            double end = parts.Max(static part => part.End);
            TextLine line = parts.Length == 1 ? parts[0] : group.Key.Between(start, end);
            _ = _owners.Remove(line);
            foreach (TextLine part in parts)
            {
                _ = _owners.Remove(part);
            }

            lines.Add(line);
        }

        return [.. lines];
    }

    // A stack instead of recursion: the depth can be the number of lines.
    private void Run(TextLine[] page)
    {
        Stack<TextLine[]> regions = new();
        regions.Push(page);
        while (regions.TryPop(out TextLine[]? region))
        {
            if (region.Length == 1)
            {
                _blocks.Add(region);
                continue;
            }

            Array.Sort(region, static (a, b) => a.Baseline != b.Baseline ? a.Baseline.CompareTo(b.Baseline) : a.Start.CompareTo(b.Start));
            _work -= region.Length;
            (TextLine[] First, TextLine[] Second)? parts = _work < 0 ? null : CutBand(region);
            List<TextLine[]> rows = parts is null ? FindRows(region) : [];
            if (parts is null && rows.Count == region.Length)
            {
                _blocks.Add(region);
                continue;
            }

            if (parts is null && Array.Exists(region, _owners.ContainsKey))
            {
                parts = _work < 0 ? null : CutColumns(rows, isInLines: true);
                if (parts is null)
                {
                    regions.Push(Join(region));
                    continue;
                }
            }

            parts ??= _work < 0 ? null : CutColumns(rows, isInLines: false);
            if (parts is { } found)
            {
                regions.Push(found.Second);
                regions.Push(found.First);
                continue;
            }

            // Lines next to each other that no band separates: it is not clear what belongs together, so only what is alone in its rows stays together.
            AddRows(rows);
        }
    }

    private void AddRows(List<TextLine[]> rows)
    {
        List<TextLine> block = [];
        foreach (TextLine[] row in rows)
        {
            if (row.Length == 1)
            {
                block.Add(row[0]);
                continue;
            }

            Flush();
            _separate += row.Length;
            foreach (TextLine line in _isRightToLeft ? row.OrderByDescending(static line => line.Start) : row.OrderBy(static line => line.Start))
            {
                _blocks.Add([line]);
            }
        }

        Flush();

        void Flush()
        {
            if (block.Count != 0)
            {
                _blocks.Add([.. block]);
                block.Clear();
            }
        }
    }

    private (TextLine[] First, TextLine[] Second)? CutBand(TextLine[] region)
    {
        double[] sizes = [.. region.Select(static line => line.Size).Order()];
        (double Width, double At) column = FindGap(region, static line => (line.Start, line.End));
        (double Width, double At) row = FindGap(region, static line => (line.Top, line.Bottom));
        bool isColumn = column.Width >= GetColumnGap(sizes[sizes.Length / 2]) && SeparatesColumns(region, column.At);
        bool isRow = row.Width > 0 && row.Width >= MinRowGapOfPitch * FindPitch(region);
        if (isColumn && (!isRow || column.Width >= row.Width))
        {
            return Order([.. region.Where(line => line.Start < column.At)], [.. region.Where(line => line.Start >= column.At)]);
        }

        return isRow ? ([.. region.Where(line => line.Top < row.At)], [.. region.Where(line => line.Top >= row.At)]) : null;
    }

    private bool SeparatesColumns(TextLine[] region, double at)
    {
        HashSet<TextLine> left = new(ReferenceEqualityComparer.Instance);
        double leftWidth = 0;
        double rightWidth = 0;
        double size = 0;
        int rows = 0;
        foreach (TextLine line in region)
        {
            size = Math.Max(size, line.Size);
            bool isLeft = line.Start < at;
            leftWidth = isLeft ? Math.Max(leftWidth, line.End - line.Start) : leftWidth;
            rightWidth = isLeft ? rightWidth : Math.Max(rightWidth, line.End - line.Start);
            if (isLeft && _owners.TryGetValue(line, out TextLine? owner))
            {
                _ = left.Add(owner);
            }
        }

        foreach (TextLine line in region)
        {
            rows += line.Start >= at && _owners.TryGetValue(line, out TextLine? owner) && left.Remove(owner) ? 1 : 0;
        }

        return rows == 0 || (rows >= MinColumnRows && Math.Min(leftWidth, rightWidth) >= MinColumnWidth * size);
    }

    private (TextLine[] First, TextLine[] Second) Order(TextLine[] left, TextLine[] right)
    {
        return _isRightToLeft ? (right, left) : (left, right);
    }

    private static double GetColumnGap(double size)
    {
        return Math.Max(MinColumnGapOfSize * size, MinColumnGap);
    }

    // Returns the widest empty band across a region and where it ends.
    private static (double Width, double At) FindGap(TextLine[] region, Func<TextLine, (double From, double To)> extent)
    {
        (double From, double To)[] sorted = [.. region.Select(extent).Order()];
        double reach = sorted[0].To;
        (double Width, double At) widest = default;
        foreach ((double from, double to) in sorted)
        {
            if (from - reach > widest.Width)
            {
                widest = (from - reach, from);
            }

            reach = Math.Max(reach, to);
        }

        return widest;
    }

    // The median distance to the closest line above that is over the same place. Lines of other columns say nothing about the pitch.
    private static double FindPitch(TextLine[] region)
    {
        const int MaxNeighbors = 32;
        List<double> pitches = [];
        for (int i = 0; i < region.Length; i++)
        {
            for (int j = i - 1; j >= Math.Max(0, i - MaxNeighbors); j--)
            {
                double pitch = region[i].Baseline - region[j].Baseline;
                if (region[j].End > region[i].Start && region[i].End > region[j].Start && pitch > MaxRowOverlap * region[i].Size)
                {
                    pitches.Add(pitch);
                    break;
                }
            }
        }

        // One distance does not tell a pitch: two lines that are far apart would never be separated.
        double[] sizes = [.. region.Select(static line => line.Size).Order()];
        double usual = DefaultPitch * sizes[sizes.Length / 2];
        pitches.Sort();
        return pitches.Count > 1 ? pitches[(pitches.Count - 1) / 2] : usual;
    }

    // Lines whose boxes overlap in height are next to each other.
    private static List<TextLine[]> FindRows(TextLine[] region)
    {
        List<TextLine[]> rows = [];
        List<TextLine> row = [];
        double bottom = double.NegativeInfinity;
        double height = 0;
        foreach (TextLine line in region.OrderBy(static line => line.Top).ThenBy(static line => line.Start))
        {
            double own = line.Bottom - line.Top;
            if (row.Count != 0 && bottom - line.Top <= MaxRowOverlap * Math.Min(own, height))
            {
                rows.Add([.. row]);
                row.Clear();
                bottom = double.NegativeInfinity;
            }

            row.Add(line);
            height = bottom < line.Bottom ? own : height;
            bottom = Math.Max(bottom, line.Bottom);
        }

        rows.Add([.. row]);
        return rows;
    }

    // A title over two columns, or a note under them, hides the band between them. The most rows at the end or at the start that have a band are cut off.
    private (TextLine[] First, TextLine[] Second)? CutColumns(List<TextLine[]> rows, bool isInLines)
    {
        int fromEnd = CountRowsWithBand(rows, fromEnd: true);
        int fromStart = CountRowsWithBand(rows, fromEnd: false);
        int at = fromEnd >= fromStart ? rows.Count - fromEnd : fromStart;
        if (isInLines)
        {
            // Only a band that would be cut next is worth it; the others are chance.
            TextLine[] part = [.. (fromEnd >= fromStart ? rows.Skip(at) : rows.Take(at)).SelectMany(static row => row)];
            return part.Length != 0 && at != 0 && at != rows.Count && CutBand(part) is not null && FindRows(part).Exists(static row => row.Length > 1)
                ? ([.. rows.Take(at).SelectMany(static row => row)], [.. rows.Skip(at).SelectMany(static row => row)]) : null;
        }

        if (Math.Max(fromEnd, fromStart) == 0)
        {
            // Columns between a title and a note: the title goes first, and then the band reaches the start.
            int first = rows.FindIndex(static row => row.Length > 1);
            at = first > 0 ? first : rows.FindLastIndex(static row => row.Length > 1) + 1;
        }

        if (at == rows.Count)
        {
            return null;
        }

        return ([.. rows.Take(at).SelectMany(static row => row)], [.. rows.Skip(at).SelectMany(static row => row)]);
    }

    private int CountRowsWithBand(List<TextLine[]> rows, bool fromEnd)
    {
        // What the rows cover, as ranges that do not touch, in order.
        List<(double From, double To)> covered = [];
        double size = 0;
        int best = 0;
        bool isSideBySide = false;
        for (int count = 1; count < rows.Count; count++)
        {
            TextLine[] row = rows[fromEnd ? rows.Count - count : count - 1];
            foreach (TextLine line in row)
            {
                Cover(covered, line.Start, line.End);
                size = Math.Max(size, line.Size);
            }

            _work -= covered.Count + row.Length;
            isSideBySide |= row.Length > 1;
            double gap = GetColumnGap(size);
            bool hasBand = false;
            for (int i = 1; i < covered.Count && !hasBand; i++)
            {
                hasBand = covered[i].From - covered[i - 1].To >= gap;
            }

            if (_work < 0 || (!hasBand && isSideBySide))
            {
                break;
            }

            best = hasBand && isSideBySide ? count : best;
        }

        return best;
    }

    private static void Cover(List<(double From, double To)> covered, double from, double to)
    {
        int first = 0;
        while (first < covered.Count && covered[first].To < from)
        {
            first++;
        }

        int end = first;
        while (end < covered.Count && covered[end].From <= to)
        {
            from = Math.Min(from, covered[end].From);
            to = Math.Max(to, covered[end].To);
            end++;
        }

        covered.RemoveRange(first, end - first);
        covered.Insert(first, (from, to));
    }
}
