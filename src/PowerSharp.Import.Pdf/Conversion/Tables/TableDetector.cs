// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>A table of a page.</summary>
/// <param name="Grid">The grid.</param>
/// <param name="Text">The lines of its cells.</param>
/// <param name="Fills">The filled rectangles of each cell in painting order.</param>
/// <param name="Order">The place in the content at which the table stands.</param>
internal sealed record DetectedTable(DetectedGrid Grid, AssignedText Text, IReadOnlyList<RuledPath>[] Fills, int Order)
{
    /// <summary>Gets the table of the structure that it is, or <see langword="null"/> for one that was found by its lines.</summary>
    public TaggedTable? Source { get; init; }
}

/// <summary>The tables of a page.</summary>
/// <param name="Tables">The tables from the top to the bottom.</param>
/// <param name="Rest">What is left of the lines that have text in tables.</param>
/// <param name="Consumed">The paths that are borders and fills of tables.</param>
/// <param name="Rejected">The number of grids with text that stay drawings.</param>
internal sealed record DetectedTables(IReadOnlyList<DetectedTable> Tables, IReadOnlyDictionary<TextLine, IReadOnlyList<TextLine>> Rest, IReadOnlySet<RuledPath> Consumed, int Rejected)
{
    /// <summary>Gets the tables of the structure by the first group of their text.</summary>
    public IReadOnlyDictionary<TextGroup, DetectedTable> Tagged { get; init; } = new Dictionary<TextGroup, DetectedTable>();

    /// <summary>Gets the result for a page without tables.</summary>
    public static DetectedTables None { get; } = new([], new Dictionary<TextLine, IReadOnlyList<TextLine>>(), new HashSet<RuledPath>(), 0);
}

/// <summary>
/// Finds the ruled tables of a page (spec 31 section 6.9). A path becomes part of tables as a whole or not at all, and content that a table would cover keeps
/// the grid a drawing, so that nothing gets lost.
/// </summary>
/// <param name="marks">The marks of the page.</param>
/// <param name="toSlide">The matrix from page space to slide points.</param>
/// <param name="maxCells">The largest number of cells.</param>
/// <param name="budget">The comparisons that are left.</param>
internal sealed class TableDetector(IReadOnlyList<PageMark> marks, PdfMatrix toSlide, long maxCells, WorkBudget budget)
{
    // Section 6.9 step 6: a rectangle is the fill of a cell when it covers most of it; the borders can lie around it. A small one is a drawing in the cell.
    private const double MinFillCoverage = 0.8;

    /// <summary>Finds the tables.</summary>
    /// <param name="paths">The paths with lines and rectangles.</param>
    /// <param name="lines">The lines of horizontal text.</param>
    /// <param name="others">Other text, which stays outside of tables.</param>
    /// <param name="tagged">The tables that are known already, whose text is not in <paramref name="lines"/>.</param>
    /// <returns>The tables.</returns>
    public DetectedTables Detect(IReadOnlyList<RuledPath> paths, IReadOnlyList<TextLine> lines, IReadOnlyList<TextLine> others, IReadOnlyList<TaggedTable> tagged)
    {
        ArgumentNullException.ThrowIfNull(tagged);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(others);
        RuledPath[] usable = [.. paths.Where(static path => !path.HasOther && path.Segments.TrueForAll(static segment => RuleCollector.IsAligned(segment) && segment.Thickness <= GridBuilder.MaxThickness))];
        List<Candidate> candidates = [];
        List<PdfRectangle> rejected = [];
        var builder = new GridBuilder(maxCells, budget);
        IReadOnlyList<Rule> rules = RuleCollector.Collect(usable);
        FilledArea[] areas = [.. usable.SelectMany(static path => path.Areas)];
        foreach (TaggedTable table in tagged)
        {
            if (Create(table, hasBorders: true) is { } candidate)
            {
                candidates.Add(candidate);
            }
        }

        if (usable.Length != 0 && lines.Count != 0)
        {
            var assigner = new CellAssigner(lines, others, budget);
            foreach (DetectedGrid grid in builder.Build(rules))
            {
                if (assigner.Assign(grid) is { } text && FindFills(grid, text, areas) is { } candidate)
                {
                    candidates.Add(candidate);
                }
                else
                {
                    rejected.Add(grid.Bounds);
                }
            }

            rejected.AddRange(builder.Rejected);
        }

        HashSet<RuledPath> consumed = Resolve(candidates, paths);
        int count = rejected.Count(box => HasText(box, lines) || HasText(box, others)) + candidates.Count(static candidate => candidate.IsRejected && candidate.Table.Source is null);
        if (budget.IsExhausted)
        {
            return DetectedTables.None;
        }

        // A table of the structure whose lines and fills are also something else is a table all the same, over them.
        Dictionary<TextGroup, DetectedTable> known = [];
        for (int i = 0; i < candidates.Count; i++)
        {
            if (candidates[i].Table.Source is { } source)
            {
                if (candidates[i].IsRejected && Create(source, hasBorders: false) is { } bare)
                {
                    candidates[i] = bare;
                }

                if (!candidates[i].IsRejected && source.Groups.Count != 0)
                {
                    known.Add(source.Groups[0], candidates[i].Table);
                }
            }
        }

        DetectedTable[] found = [.. candidates.Where(static candidate => !candidate.IsRejected).Select(static candidate => candidate.Table).Where(static table => table.Source is not { Groups.Count: > 0 })];
        return new DetectedTables(found, FindRest(candidates), consumed, count) { Tagged = known };

        Candidate? Create(TaggedTable table, bool hasBorders)
        {
            if (builder.Build(table, rules, hasBorders) is not { } grid)
            {
                return null;
            }

            var text = new AssignedText(table.Lines, table.Parts);
            return hasBorders && FindFills(grid, text, areas) is { } candidate ? candidate.For(table)
                : new Candidate(new DetectedTable(grid, text, [.. table.Cells.Select(static _ => new List<RuledPath>())], text.Lines.Max(static line => line.Order)), [], int.MaxValue).For(table);
        }
    }

    // A grid without text is a drawing and nothing else.
    private bool HasText(in PdfRectangle box, IReadOnlyList<TextLine> lines)
    {
        if (!budget.Take(lines.Count))
        {
            return false;
        }

        foreach (TextLine line in lines)
        {
            PdfPoint middle = line.Frame.ToSlide((line.Start + line.End) / 2, (line.Top + line.Bottom) / 2);
            if (middle.X >= box.X0 && middle.X <= box.X1 && middle.Y >= box.Y0 && middle.Y <= box.Y1)
            {
                return true;
            }
        }

        return false;
    }

    private static Dictionary<TextLine, IReadOnlyList<TextLine>> FindRest(List<Candidate> candidates)
    {
        HashSet<GlyphBox> taken = [];
        HashSet<TextLine> lines = [];
        foreach (Candidate candidate in candidates)
        {
            if (!candidate.IsRejected)
            {
                taken.UnionWith(candidate.Table.Text.Cells.SelectMany(static cell => cell).SelectMany(static line => line.Glyphs));
                lines.UnionWith(candidate.Table.Text.Lines);
            }
        }

        return lines.ToDictionary(static line => line, line => (IReadOnlyList<TextLine>)[.. CellAssigner.GetRest(line, taken)]);
    }

    private Candidate? FindFills(DetectedGrid grid, AssignedText text, FilledArea[] areas)
    {
        if (!budget.Take(areas.Length))
        {
            return null;
        }

        var fills = new List<RuledPath>[grid.Cells.Count];
        for (int i = 0; i < fills.Length; i++)
        {
            fills[i] = [];
        }

        PdfRectangle bounds = grid.Bounds;
        Dictionary<RuledPath, int> parts = [];
        int first = int.MaxValue;
        int last = -1;
        foreach (FilledArea area in areas)
        {
            PdfRectangle box = area.Bounds;
            if (box.X0 < bounds.X0 - GridBuilder.MaxThickness || box.Y0 < bounds.Y0 - GridBuilder.MaxThickness || box.X1 > bounds.X1 + GridBuilder.MaxThickness
                || box.Y1 > bounds.Y1 + GridBuilder.MaxThickness)
            {
                continue;
            }

            if (FindCovered(grid, box) is not { } cells)
            {
                return null;
            }

            if (cells.Count != 0)
            {
                cells.ForEach(cell => fills[cell].Add(area.Source));
                parts[area.Source] = parts.GetValueOrDefault(area.Source) + 1;
                first = Math.Min(first, area.Source.Order);
                last = Math.Max(last, area.Source.Order);
            }
        }

        foreach (RuleSegment segment in grid.Segments)
        {
            parts[segment.Source] = parts.GetValueOrDefault(segment.Source) + 1;
        }

        // A table without fills hides nothing, so it can stand above everything that was painted before it.
        int order = last >= 0 ? last : text.Lines.Select(static line => line.Order).Concat(parts.Keys.Select(static path => path.Order)).DefaultIfEmpty(0).Max();
        return new Candidate(new DetectedTable(grid, text, fills, order), parts, first);
    }

    // The cells that a rectangle fills; none when it is something else; null when there is no budget.
    private List<int>? FindCovered(DetectedGrid grid, in PdfRectangle box)
    {
        List<int> cells = [];
        int top = Math.Max(0, DetectedGrid.Find(grid.Rows, box.Y0));
        int left = Math.Max(0, DetectedGrid.Find(grid.Columns, box.X0));
        for (int row = top; row < grid.Rows.Length - 1 && grid.Rows[row] < box.Y1; row++)
        {
            for (int column = left; column < grid.Columns.Length - 1 && grid.Columns[column] < box.X1; column++)
            {
                if (!budget.Take(1))
                {
                    return null;
                }

                int index = grid.CellIndex[row, column];
                GridCell cell = grid.Cells[index];
                if (row != Math.Max(cell.Row, top) || column != Math.Max(cell.Column, left))
                {
                    continue;
                }

                PdfRectangle bounds = grid.GetBounds(cell);
                double width = Math.Min(bounds.X1, box.X1) - Math.Max(bounds.X0, box.X0);
                double height = Math.Min(bounds.Y1, box.Y1) - Math.Max(bounds.Y0, box.Y0);
                if (width * height >= MinFillCoverage * bounds.Width * bounds.Height)
                {
                    cells.Add(index);
                }
                else if (width > GridBuilder.MaxThickness / 2 && height > GridBuilder.MaxThickness / 2)
                {
                    return [];
                }
            }
        }

        return cells;
    }

    // Rejects tables until every path that they use is used up and nothing is covered. Returns the used paths.
    private HashSet<RuledPath> Resolve(List<Candidate> candidates, IReadOnlyList<RuledPath> paths)
    {
        Dictionary<RuledPath, (int Left, List<Candidate> Users)> uses = [];
        foreach (Candidate candidate in candidates)
        {
            foreach ((RuledPath path, int count) in candidate.Parts)
            {
                (int left, List<Candidate> users) = uses.GetValueOrDefault(path, (path.Segments.Count + path.Areas.Count, []));
                users.Add(candidate);
                uses[path] = (left - count, users);
            }
        }

        foreach ((int left, List<Candidate> users) in uses.Values)
        {
            if (left != 0)
            {
                users.ForEach(Reject);
            }
        }

        var byOrder = paths.ToDictionary(static path => path.Order);
        bool isChanged = true;
        while (isChanged)
        {
            isChanged = false;
            foreach (Candidate candidate in candidates)
            {
                if (!candidate.IsRejected && Covers(candidate))
                {
                    Reject(candidate);
                    isChanged = true;
                }
            }
        }

        return [.. uses.Where(static use => use.Value.Users.TrueForAll(static user => !user.IsRejected)).Select(static use => use.Key)];

        void Reject(Candidate candidate)
        {
            var open = new Stack<Candidate>([candidate]);
            while (open.TryPop(out Candidate? next))
            {
                if (!next.IsRejected)
                {
                    next.IsRejected = true;
                    foreach (RuledPath path in next.Parts.Keys)
                    {
                        uses[path].Users.ForEach(open.Push);
                    }
                }
            }
        }

        // The fills of a table hide what was painted between them, and what is painted between them and the text would hide the text.
        bool Covers(Candidate candidate)
        {
            DetectedTable table = candidate.Table;
            if (candidate.FirstFill == int.MaxValue)
            {
                return false;
            }

            TextLine[] text = [.. table.Text.Lines];
            int end = text.Max(static line => line.Order);
            for (int i = candidate.FirstFill + 1; i < end; i++)
            {
                if (!budget.Take(1))
                {
                    return true;
                }

                if (marks[i] is TextMark)
                {
                    continue;
                }

                if (byOrder.TryGetValue(i, out RuledPath? path) && ((uses.TryGetValue(path, out (int Left, List<Candidate> Users) use) && !use.Users[0].IsRejected) || IsLine(path)))
                {
                    continue;
                }

                PdfRectangle box = TextConverter.GetBounds(marks[i], toSlide);
                if (i < table.Order ? !box.Intersect(table.Grid.Bounds).IsEmpty
                    : !budget.Take(text.Length) || Array.Exists(text, line => line.Order > i && !box.Intersect(new PdfRectangle(line.Start, line.Top, line.End, line.Bottom)).IsEmpty))
                {
                    return true;
                }
            }

            return false;
        }

        // Lines under and through text cover nothing.
        static bool IsLine(RuledPath path)
        {
            return !path.HasOther && path.Areas.Count == 0 && path.Segments.TrueForAll(static segment => segment.Thickness <= GridBuilder.MaxThickness);
        }
    }

    private sealed class Candidate(DetectedTable table, Dictionary<RuledPath, int> parts, int firstFill)
    {
        public DetectedTable Table { get; } = table;

        // How many lines and rectangles of each path the table uses.
        public Dictionary<RuledPath, int> Parts { get; } = parts;

        public int FirstFill { get; } = firstFill;

        public bool IsRejected { get; set; }

        public Candidate For(TaggedTable source)
        {
            return new Candidate(Table with { Source = source }, Parts, FirstFill);
        }
    }
}
