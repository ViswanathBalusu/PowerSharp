// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>The text of a grid.</summary>
/// <param name="Cells">The lines of each cell from the top to the bottom.</param>
/// <param name="Lines">The lines of the page that the text was taken from.</param>
internal sealed record AssignedText(IReadOnlyList<TextLine>[] Cells, IReadOnlyList<TextLine> Lines);

/// <summary>Gives lines of text to the cells of grids and rejects grids that are no tables (T31.18.03, spec 31 FR-IMP-332).</summary>
internal sealed class CellAssigner
{
    // Letters reach at least this far above the baseline, relative to their size. Only this part has to be inside of a cell, because fonts declare more height
    // than their letters take, and tight rows are lower than that.
    private const double LetterHeight = 0.5;

    // The middle of the box from -0.2 to 0.8 of the size (section 6.5 step 1).
    private const double Middle = 0.3;

    private readonly WorkBudget _budget;
    private readonly (double Y, TextLine Line)[] _lines;
    private readonly double _reach;
    private readonly (double Y, double X)[] _others;

    /// <summary>Initializes the text of a page.</summary>
    /// <param name="lines">The lines that can be in cells: horizontal ones that become text.</param>
    /// <param name="others">Other lines, which no cell can hold.</param>
    /// <param name="budget">The comparisons that are left.</param>
    public CellAssigner(IEnumerable<TextLine> lines, IEnumerable<TextLine> others, WorkBudget budget)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(others);
        _budget = budget;
        _lines = [.. lines.Select(static line => (line.Baseline - (Middle * line.Size), line)).OrderBy(static pair => pair.Item1).ThenBy(static pair => pair.line.Start)];

        // Lines whose middle is outside of a grid can still lie across its sides.
        _reach = _lines.Length == 0 ? 0 : LetterHeight * _lines.Max(static pair => pair.Line.Size);
        _others = [.. others.Select(static line => line.Frame.ToSlide((line.Start + line.End) / 2, (line.Top + line.Bottom) / 2)).Select(static point => (point.Y, point.X)).Order()];
    }

    /// <summary>Finds the text of a grid.</summary>
    /// <param name="grid">The grid.</param>
    /// <returns>The text, or <see langword="null"/> when the grid is no table.</returns>
    public AssignedText? Assign(DetectedGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        PdfRectangle bounds = grid.Bounds;
        for (int i = FindFirst(_others.Length, k => _others[k].Y, bounds.Y0); i < _others.Length && _others[i].Y <= bounds.Y1; i++)
        {
            if (!_budget.Take(1) || (_others[i].X >= bounds.X0 && _others[i].X <= bounds.X1))
            {
                return null;
            }
        }

        var cells = new List<TextLine>[grid.Cells.Count];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = [];
        }

        List<TextLine> used = [];
        for (int i = FindFirst(_lines.Length, k => _lines[k].Y, bounds.Y0 - _reach); i < _lines.Length && _lines[i].Y <= bounds.Y1 + _reach; i++)
        {
            TextLine line = _lines[i].Line;
            if (!_budget.Take(1))
            {
                return null;
            }

            if (line.End <= bounds.X0 || line.Start >= bounds.X1)
            {
                continue;
            }

            if (!_budget.Take(line.Glyphs.Count) || Split(grid, line, _lines[i].Y) is not { } parts)
            {
                return null;
            }

            foreach ((int cell, TextLine part) in parts)
            {
                if (cell >= 0)
                {
                    cells[cell].Add(part);
                }
            }

            if (parts.Exists(static part => part.Cell >= 0))
            {
                used.Add(line);
            }
        }

        return 2 * cells.Count(static cell => cell.Count != 0) < cells.Length ? null : new AssignedText([.. cells.Select(JoinRows)], used);
    }

    // Separates a line at the grid lines. Returns null when one goes through a letter or between two letters of a word.
    private static List<(int Cell, TextLine Part)>? Split(DetectedGrid grid, TextLine line, double y)
    {
        double top = line.Baseline - (LetterHeight * line.Size);
        PdfRectangle bounds = grid.Bounds;
        bool isBeside = y >= bounds.Y0 && y <= bounds.Y1;
        Dictionary<int, List<GlyphBox>> parts = [];
        Dictionary<GlyphBox, int> places = [];
        int last = -1;
        bool isAfterSpace = true;
        foreach (GlyphBox glyph in line.Glyphs.OrderBy(static glyph => glyph.Start))
        {
            if (glyph.IsSpace)
            {
                isAfterSpace = true;
                continue;
            }

            int cell = grid.FindCell(glyph.Center, y);
            PdfRectangle box = cell >= 0 ? grid.GetBounds(grid.Cells[cell]) : default;
            bool crosses = cell >= 0
                ? glyph.Start < box.X0 - RuleCollector.Tolerance || glyph.InkEnd > box.X1 + RuleCollector.Tolerance
                : isBeside && Math.Min(glyph.InkEnd, bounds.X1) - Math.Max(glyph.Start, bounds.X0) > RuleCollector.Tolerance;
            if (crosses || grid.FindCell(glyph.Center, top) != cell || grid.FindCell(glyph.Center, line.Baseline - RuleCollector.Tolerance) != cell || (!isAfterSpace && cell != last))
            {
                return null;
            }

            places.Add(glyph, cell);
            last = cell;
            isAfterSpace = false;
        }

        // Spaces go with the letter that is read before them, and none is at the end.
        GlyphBox? space = null;
        foreach (GlyphBox glyph in line.Glyphs)
        {
            if (glyph.IsSpace)
            {
                space = glyph;
                continue;
            }

            int cell = places[glyph];
            if (!parts.TryGetValue(cell, out List<GlyphBox>? part))
            {
                parts.Add(cell, part = []);
            }

            if (space is not null && part.Count != 0)
            {
                part.Add(space);
            }

            part.Add(glyph);
            space = null;
        }

        return [.. parts.Where(static part => part.Value.Exists(static glyph => glyph.Text.Length != 0)).Select(part => (part.Key, parts.Count == 1 ? line : Create(line, part.Value)))];
    }

    /// <summary>Gets what is left of a line without the glyphs that cells hold.</summary>
    /// <param name="line">The line.</param>
    /// <param name="taken">The glyphs of the cells.</param>
    /// <returns>The parts; those on the two sides of a table are separate.</returns>
    public static IEnumerable<TextLine> GetRest(TextLine line, IReadOnlySet<GlyphBox> taken)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(taken);
        List<GlyphBox> part = [];
        foreach (GlyphBox? glyph in line.Glyphs.Append(null))
        {
            if (glyph is not null && !taken.Contains(glyph))
            {
                if (!glyph.IsSpace || part.Count != 0)
                {
                    part.Add(glyph);
                }

                continue;
            }

            while (part.Count != 0 && part[^1].IsSpace)
            {
                part.RemoveAt(part.Count - 1);
            }

            if (part.Exists(static item => item.Text.Length != 0))
            {
                yield return Create(line, part);
            }

            part = [];
        }
    }

    // A wide gap separates lines, but in a cell what is on one baseline is one line.
    private static IReadOnlyList<TextLine> JoinRows(List<TextLine> lines)
    {
        List<List<TextLine>> rows = [];
        foreach (TextLine line in lines.OrderBy(static line => line.Baseline).ThenBy(static line => line.Start))
        {
            if (rows.Count != 0 && rows[^1][0] is var first && Math.Abs(line.Baseline - first.Baseline) <= LineBuilder.BaselineTolerance * Math.Min(line.Size, first.Size))
            {
                rows[^1].Add(line);
            }
            else
            {
                rows.Add([line]);
            }
        }

        return [.. rows.Select(JoinRow)];
    }

    private static TextLine JoinRow(List<TextLine> parts)
    {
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

        return Create(parts[0], [.. pieces.SelectMany(static piece => piece)]);
    }

    private static TextLine Create(TextLine model, IReadOnlyList<GlyphBox> glyphs)
    {
        var line = new TextLine(model.Frame, glyphs);
        line.SetOrder(glyphs, model.IsRightToLeft);
        return line;
    }
    private static int FindFirst(int count, Func<int, double> get, double value)
    {
        int low = 0;
        int high = count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (get(middle) < value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
