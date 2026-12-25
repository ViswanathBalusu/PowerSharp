// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>What is drawn along one side of a grid rectangle.</summary>
/// <param name="Segment">The line that covers most of the side.</param>
/// <param name="Thickness">The distance between the outer edges of all lines; 0 for a hairline.</param>
/// <param name="IsDouble">Whether there are lines next to each other.</param>
internal sealed record GridBorder(RuleSegment Segment, double Thickness, bool IsDouble);

/// <summary>A cell, which covers one or more rectangles of the grid.</summary>
/// <param name="Row">The first row.</param>
/// <param name="Column">The first column.</param>
/// <param name="RowSpan">The number of rows.</param>
/// <param name="ColumnSpan">The number of columns.</param>
internal sealed record GridCell(int Row, int Column, int RowSpan, int ColumnSpan);

/// <summary>A grid of rules (spec 31 section 6.9 steps 3 and 4). All values are in slide points.</summary>
internal sealed class DetectedGrid
{
    /// <summary>Gets the places of the vertical lines from left to right.</summary>
    public required double[] Columns { get; init; }

    /// <summary>Gets the places of the horizontal lines from top to bottom.</summary>
    public required double[] Rows { get; init; }

    /// <summary>Gets what is drawn along the horizontal lines, by line and column.</summary>
    public required GridBorder?[,] Horizontal { get; init; }

    /// <summary>Gets what is drawn along the vertical lines, by row and line.</summary>
    public required GridBorder?[,] Vertical { get; init; }

    /// <summary>Gets the cells in the order of their first rectangles.</summary>
    public required IReadOnlyList<GridCell> Cells { get; init; }

    /// <summary>Gets the index of the cell of each rectangle, by row and column.</summary>
    public required int[,] CellIndex { get; init; }

    /// <summary>Gets the lines that make the grid.</summary>
    public required IReadOnlyList<RuleSegment> Segments { get; init; }

    /// <summary>Gets the box around the grid.</summary>
    public PdfRectangle Bounds => new(Columns[0], Rows[0], Columns[^1], Rows[^1]);

    /// <summary>Gets the box of a cell, up to the middle of its borders.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The box.</returns>
    public PdfRectangle GetBounds(GridCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return new PdfRectangle(Columns[cell.Column], Rows[cell.Row], Columns[cell.Column + cell.ColumnSpan], Rows[cell.Row + cell.RowSpan]);
    }

    /// <summary>Finds the interval of a coordinate.</summary>
    /// <param name="lines">The places of the lines.</param>
    /// <param name="value">The coordinate.</param>
    /// <returns>The index of the line in front of it; -1 in front of the first line and after the last one.</returns>
    public static int Find(double[] lines, double value)
    {
        ArgumentNullException.ThrowIfNull(lines);
        int index = Array.BinarySearch(lines, value);
        index = index >= 0 ? index : ~index - 1;
        return index < lines.Length - 1 ? index : -1;
    }

    /// <summary>Finds the cell at a place.</summary>
    /// <param name="x">The x-coordinate.</param>
    /// <param name="y">The y-coordinate.</param>
    /// <returns>The index of the cell; -1 outside of the grid.</returns>
    public int FindCell(double x, double y)
    {
        int column = Find(Columns, x);
        int row = Find(Rows, y);
        return column < 0 || row < 0 ? -1 : CellIndex[row, column];
    }
}

/// <summary>Builds grids of rules (T31.18.02, spec 31 FR-IMP-330, FR-IMP-331).</summary>
/// <param name="maxCells">The largest number of rectangles of a grid.</param>
/// <param name="budget">The comparisons that are left.</param>
internal sealed class GridBuilder(long maxCells, WorkBudget budget)
{
    /// <summary>The thickest border in points: the thickest pen that Office offers for tables. Thicker lines are areas.</summary>
    public const double MaxThickness = 6;

    // Section 6.9 steps 3 and 4.
    private const int MinLines = 3;
    private const double MinCoverage = 0.5;

    private readonly List<PdfRectangle> _rejected = [];

    /// <summary>Gets the boxes of the grids that <see cref="Build(IReadOnlyList{Rule})"/> left out although they have enough lines.</summary>
    public IReadOnlyList<PdfRectangle> Rejected => _rejected;

    /// <summary>Finds the grids.</summary>
    /// <param name="rules">The rules of the page.</param>
    /// <returns>The grids; components that are no complete grid are left out.</returns>
    public IReadOnlyList<DetectedGrid> Build(IReadOnlyList<Rule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        Rule[] horizontal = [.. rules.Where(static rule => rule.IsHorizontal && rule.Thickness <= MaxThickness)];
        Rule[] vertical = [.. rules.Where(static rule => !rule.IsHorizontal && rule.Thickness <= MaxThickness).OrderBy(static rule => rule.Position)];
        List<DetectedGrid> grids = [];
        foreach ((List<Rule> across, List<Rule> down) in FindComponents(horizontal, vertical))
        {
            if (across.Count < MinLines || down.Count == 0)
            {
                continue;
            }

            List<GridLine> rowLines = Cluster(across);
            List<GridLine> columnLines = Cluster(down);
            AddSides(rowLines, columnLines);
            if (rowLines.Count < MinLines || columnLines.Count < MinLines)
            {
                continue;
            }

            if (BuildGrid(across, down, rowLines, columnLines) is { } grid)
            {
                grids.Add(grid);
            }
            else
            {
                _rejected.Add(new PdfRectangle(columnLines[0].Middle, rowLines[0].Middle, columnLines[^1].Middle, rowLines[^1].Middle));
            }
        }

        return budget.IsExhausted ? [] : grids;
    }

    /// <summary>Makes the grid of a table of the structure.</summary>
    /// <param name="table">The table.</param>
    /// <param name="rules">The rules of the page.</param>
    /// <param name="hasBorders">Whether the rules on the lines are borders of the table.</param>
    /// <returns>The grid, or <see langword="null"/> when the text is not in rows and columns.</returns>
    public DetectedGrid? Build(TaggedTable table, IReadOnlyList<Rule> rules, bool hasBorders)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(rules);
        if (!budget.Take(rules.Count) || TaggedTableBuilder.Place(table, rules) is not { } places)
        {
            return null;
        }

        (double[] x, double[] y) = places;
        var horizontal = new GridBorder?[table.Rows + 1, table.Columns];
        var vertical = new GridBorder?[table.Rows, table.Columns + 1];
        List<RuleSegment> segments = [];
        if (hasBorders)
        {
            for (int i = 0; i <= table.Rows; i++)
            {
                GridBorder?[]? borders = Find(isHorizontal: true, y, i, x);
                for (int k = 0; k < table.Columns && borders is not null; k++)
                {
                    horizontal[i, k] = borders[k];
                }
            }

            for (int i = 0; i <= table.Columns; i++)
            {
                GridBorder?[]? borders = Find(isHorizontal: false, x, i, y);
                for (int k = 0; k < table.Rows && borders is not null; k++)
                {
                    vertical[k, i] = borders[k];
                }
            }
        }

        return new DetectedGrid
        {
            Columns = x,
            Rows = y,
            Horizontal = horizontal,
            Vertical = vertical,
            Cells = table.Cells,
            CellIndex = table.CellIndex,
            Segments = segments,
        };

        // The rules at a line that lie between its ends. The others are no borders and stay shapes.
        GridBorder?[]? Find(bool isHorizontal, double[] lines, int line, double[] cuts)
        {
            const double Reach = RuleCollector.Tolerance + (MaxThickness / 2);
            List<Rule> near = [.. rules.Where(rule => rule.IsHorizontal == isHorizontal && rule.Thickness <= MaxThickness && Math.Abs(rule.Position - lines[line]) <= Reach
                && rule.From >= cuts[0] - Reach && rule.To <= cuts[^1] + Reach && FindNearest(lines, rule.Position) == line)];
            if (near.Count == 0 || !budget.Take(rules.Count) || FindBorders(near, cuts, Reach) is not { } borders)
            {
                return null;
            }

            segments.AddRange(near.SelectMany(static rule => rule.Segments));
            return borders;
        }
    }

    private static int FindNearest(double[] lines, double value)
    {
        int next = FindFirst(lines, value);
        return next == lines.Length || (next > 0 && value - lines[next - 1] <= lines[next] - value) ? next - 1 : next;
    }

    // Section 6.9 step 2: rules that touch belong together.
    private IReadOnlyList<(List<Rule> Horizontal, List<Rule> Vertical)> FindComponents(Rule[] horizontal, Rule[] vertical)
    {
        var sets = new DisjointSets(horizontal.Length + vertical.Length);
        double[] positions = [.. vertical.Select(static rule => rule.Position)];
        const double Reach = RuleCollector.Tolerance + (MaxThickness / 2);
        for (int i = 0; i < horizontal.Length; i++)
        {
            Rule rule = horizontal[i];
            int first = FindFirst(positions, rule.From - Reach);
            int last = first;
            while (last < vertical.Length && positions[last] <= rule.To + Reach)
            {
                Rule other = vertical[last++];
                double x = RuleCollector.Tolerance + (other.Thickness / 2);
                double y = RuleCollector.Tolerance + (rule.Thickness / 2);
                if (other.Position >= rule.From - x && other.Position <= rule.To + x && rule.Position >= other.From - y && rule.Position <= other.To + y)
                {
                    sets.Join(i, horizontal.Length + last - 1);
                }
            }

            if (!budget.Take(last - first + 1))
            {
                return [];
            }
        }

        Dictionary<int, (List<Rule> Horizontal, List<Rule> Vertical)> components = [];
        for (int i = 0; i < horizontal.Length + vertical.Length; i++)
        {
            int root = sets.Find(i);
            if (!components.TryGetValue(root, out (List<Rule> Horizontal, List<Rule> Vertical) component))
            {
                components.Add(root, component = ([], []));
            }

            if (i < horizontal.Length)
            {
                component.Horizontal.Add(horizontal[i]);
            }
            else
            {
                component.Vertical.Add(vertical[i - horizontal.Length]);
            }
        }

        // In the order in which the rules were found, which is from the top to the bottom.
        return [.. components.Values];
    }

    private DetectedGrid? BuildGrid(List<Rule> across, List<Rule> down, List<GridLine> rowLines, List<GridLine> columnLines)
    {
        int rows = rowLines.Count - 1;
        int columns = columnLines.Count - 1;
        ResourceLimits limits = ResourceLimits.Server;
        if ((long)rows * columns > Math.Min(maxCells, limits.MaxTableCells) || rows > limits.MaxTableRows || columns > limits.MaxTableColumns)
        {
            budget.ReportLimit();
            return null;
        }

        double[] x = [.. columnLines.Select(static line => line.Middle)];
        double[] y = [.. rowLines.Select(static line => line.Middle)];
        var horizontal = new GridBorder?[rows + 1, columns];
        for (int i = 0; i <= rows; i++)
        {
            if (FindBorders(rowLines[i].Rules, x, GetReach(columnLines)) is not { } borders)
            {
                return null;
            }

            for (int k = 0; k < columns; k++)
            {
                horizontal[i, k] = borders[k];
            }
        }

        var vertical = new GridBorder?[rows, columns + 1];
        for (int i = 0; i <= columns; i++)
        {
            if (FindBorders(columnLines[i].Rules, y, GetReach(rowLines)) is not { } borders)
            {
                return null;
            }

            for (int k = 0; k < rows; k++)
            {
                vertical[k, i] = borders[k];
            }
        }

        int[,] index = new int[rows, columns];
        return FindCells(horizontal, vertical, index) is not { } cells ? null : new DetectedGrid
        {
            Columns = x,
            Rows = y,
            Horizontal = horizontal,
            Vertical = vertical,
            Cells = cells,
            CellIndex = index,
            Segments = [.. across.Concat(down).SelectMany(static rule => rule.Segments)],
        };
    }

    // How far a line can go beyond the outermost ones that it meets.
    private static double GetReach(List<GridLine> lines)
    {
        return RuleCollector.Tolerance + (Math.Max(lines[0].High - lines[0].Low, lines[^1].High - lines[^1].Low) / 2);
    }

    // Many tables have no lines at their sides. All horizontal lines end at the same place then, away from the vertical ones.
    private static void AddSides(List<GridLine> rowLines, List<GridLine> columnLines)
    {
        double[] starts = [.. rowLines.Select(static line => line.Rules.Min(static rule => rule.From))];
        double[] ends = [.. rowLines.Select(static line => line.Rules.Max(static rule => rule.To))];
        if (starts.Max() - starts.Min() <= RuleCollector.Tolerance && starts.Min() < columnLines[0].Low - MaxThickness)
        {
            columnLines.Insert(0, new GridLine(starts.Min(), starts.Min(), []));
        }

        if (ends.Max() - ends.Min() <= RuleCollector.Tolerance && ends.Max() > columnLines[^1].High + MaxThickness)
        {
            columnLines.Add(new GridLine(ends.Max(), ends.Max(), []));
        }
    }

    // Rules whose edges are within the tolerance are one line of the grid, such as the two of a double line, up to the width of the thickest border.
    private static List<GridLine> Cluster(List<Rule> rules)
    {
        List<GridLine> lines = [];
        double first = 0;
        double end = 0;
        foreach (Rule rule in rules.OrderBy(static rule => rule.Position - (rule.Thickness / 2)))
        {
            double low = rule.Position - (rule.Thickness / 2);
            double high = rule.Position + (rule.Thickness / 2);
            if (lines.Count == 0 || low - end > RuleCollector.Tolerance || high - first > Math.Max(MaxThickness, RuleCollector.Tolerance))
            {
                lines.Add(new GridLine(low, high, []));
                (first, end) = (low, high);
            }

            lines[^1].Rules.Add(rule);
            end = Math.Max(end, high);
            lines[^1] = lines[^1] with { High = end };
        }

        return lines;
    }

    // Finds what is drawn on a line between those that cross it. Returns null when a rule would get lost: one that goes on outside of the grid, or a short one.
    private GridBorder?[]? FindBorders(List<Rule> rules, double[] cuts, double reach)
    {
        int count = cuts.Length - 1;
        double[] covered = new double[count];
        double[] ends = new double[count];
        Array.Fill(ends, double.NegativeInfinity);
        var best = new (RuleSegment? Segment, double Length)[count];
        var width = new (double Low, double High, int Lines)[count];
        foreach (Rule rule in rules.OrderBy(static rule => rule.From))
        {
            if (rule.From < cuts[0] - reach || rule.To > cuts[^1] + reach)
            {
                return null;
            }

            bool isUsed = false;
            double low = rule.Position - (rule.Thickness / 2);
            double high = rule.Position + (rule.Thickness / 2);
            for (int i = FindInterval(cuts, rule.From); i < count && cuts[i] < rule.To; i++)
            {
                double length = cuts[i + 1] - cuts[i];
                double from = Math.Max(rule.From, cuts[i]);
                double to = Math.Min(rule.To, cuts[i + 1]);
                covered[i] += Math.Max(0, to - Math.Max(from, ends[i]));
                ends[i] = Math.Max(ends[i], to);
                if (to - from >= MinCoverage * length)
                {
                    isUsed = true;
                    (double first, double last, int lines) = width[i];
                    width[i] = lines == 0 ? (low, high, 1) : (Math.Min(first, low), Math.Max(last, high), lines + (low > last || high < first ? 1 : 0));
                }
            }

            foreach (RuleSegment segment in rule.Segments)
            {
                (double from, double to) = rule.IsHorizontal ? (segment.From.X, segment.To.X) : (segment.From.Y, segment.To.Y);
                (from, to) = (Math.Min(from, to), Math.Max(from, to));
                int i = FindInterval(cuts, from);
                int start = i;
                for (; i < count && cuts[i] < to; i++)
                {
                    // Of lines on the same place the last one is seen.
                    double length = Math.Min(to, cuts[i + 1]) - Math.Max(from, cuts[i]);
                    if (best[i].Segment is not { } other || length > best[i].Length + RuleCollector.Tolerance
                        || (length >= best[i].Length - RuleCollector.Tolerance && segment.Source.Order >= other.Source.Order))
                    {
                        best[i] = (segment, length);
                    }
                }

                if (!budget.Take(i - start + 1))
                {
                    return null;
                }
            }

            if (!isUsed)
            {
                return null;
            }
        }

        var borders = new GridBorder?[count];
        for (int i = 0; i < count; i++)
        {
            if (covered[i] >= MinCoverage * (cuts[i + 1] - cuts[i]) && best[i].Segment is { } segment)
            {
                (double low, double high, int lines) = width[i];
                borders[i] = new GridBorder(segment, lines == 0 ? segment.Thickness : high - low, lines > 1);
            }
        }

        return borders;
    }

    // Section 6.9 step 4. Cells are rectangles, so areas of another form are no table.
    private static List<GridCell>? FindCells(GridBorder?[,] horizontal, GridBorder?[,] vertical, int[,] index)
    {
        int rows = index.GetLength(0);
        int columns = index.GetLength(1);
        var sets = new DisjointSets(rows * columns);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int place = (row * columns) + column;
                if (column > 0 && vertical[row, column] is null)
                {
                    sets.Join(place - 1, place);
                }

                if (row > 0 && horizontal[row, column] is null)
                {
                    sets.Join(place - columns, place);
                }
            }
        }

        Dictionary<int, int> numbers = [];
        List<(int Top, int Left, int Bottom, int Right, int Count)> boxes = [];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int root = sets.Find((row * columns) + column);
                if (!numbers.TryGetValue(root, out int number))
                {
                    numbers.Add(root, number = boxes.Count);
                    boxes.Add((row, column, row, column, 0));
                }

                (int top, int left, int bottom, int right, int count) = boxes[number];
                boxes[number] = (top, Math.Min(left, column), Math.Max(bottom, row), Math.Max(right, column), count + 1);
                index[row, column] = number;
            }
        }

        return boxes.Exists(static box => (box.Bottom - box.Top + 1) * (box.Right - box.Left + 1) != box.Count) ? null
            : [.. boxes.Select(static box => new GridCell(box.Top, box.Left, box.Bottom - box.Top + 1, box.Right - box.Left + 1))];
    }

    private static int FindInterval(double[] cuts, double value)
    {
        int index = Array.BinarySearch(cuts, value);
        return Math.Max(0, index >= 0 ? index : ~index - 1);
    }

    private static int FindFirst(double[] positions, double value)
    {
        int low = 0;
        int high = positions.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (positions[middle] < value)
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

    // The place of a line and what is drawn there; nothing at a side that is open.
    private readonly record struct GridLine(double Low, double High, List<Rule> Rules)
    {
        public double Middle => (Low + High) / 2;
    }

    private sealed class DisjointSets(int count)
    {
        private readonly int[] _parents = [.. Enumerable.Range(0, count)];

        public int Find(int item)
        {
            while (_parents[item] != item)
            {
                _parents[item] = _parents[_parents[item]];
                item = _parents[item];
            }

            return item;
        }

        // The first member stays the root.
        public void Join(int first, int second)
        {
            int a = Find(first);
            int b = Find(second);
            _parents[Math.Max(a, b)] = Math.Min(a, b);
        }
    }
}
