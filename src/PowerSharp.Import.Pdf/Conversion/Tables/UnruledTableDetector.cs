// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>
/// Finds tables without lines (spec 31 FR-IMP-334, T31.22.04): three rows or more below each other whose texts stand in the same columns, with gaps of 1 em at least between
/// the columns. Columns of prose and lists with wide tabs look alike and are left out.
/// </summary>
/// <param name="maxCells">The largest number of cells.</param>
/// <param name="budget">The work that is left.</param>
internal sealed class UnruledTableDetector(long maxCells, WorkBudget budget)
{
    private const int MinRows = 3;
    private const int MinColumns = 2;

    // Rows are not farther apart than this, from baseline to baseline and relative to the size, and what is nearer than the second one is the next line of a cell.
    private const double MaxPitch = 4;
    private const double MaxLinePitch = 1.35;

    // Texts of a column are at the same place on one side or in the middle.
    private const double AlignmentTolerance = 1.5;

    // The part of the cells of a column that have text, and of those that are at the same place.
    private const double MinFilled = 0.5;
    private const double MinAligned = 0.75;

    // Cells of prose have this many words at least.
    private const int ProseWords = 5;

    /// <summary>Finds the tables.</summary>
    /// <param name="lines">The upright lines of text.</param>
    /// <returns>The tables from the top to the bottom. Their groups are empty.</returns>
    public IReadOnlyList<TaggedTable> Detect(IReadOnlyList<TextLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        List<TaggedTable> tables = [];
        List<List<TextLine>> open = [];
        List<(double Start, double End)> columns = [];
        Dictionary<TextLine, TextLine> sources = new(ReferenceEqualityComparer.Instance);
        foreach (TextLine line in lines)
        {
            foreach (TextLine part in line.Split(line.Size))
            {
                sources.Add(part, line);
            }
        }

        foreach (List<TextLine> row in FindRows(sources.Keys))
        {
            if (!budget.Take(row.Count + columns.Count))
            {
                return [];
            }

            if (open.Count != 0 && IsNear(open[^1], row))
            {
                if (IsContinuation(open[^1], row, columns))
                {
                    open[^1].AddRange(row);
                    columns = Join(columns, row);
                    continue;
                }

                // A row that spans two columns, such as a heading or prose, ends the table.
                List<(double Start, double End)> joined = Join(columns, row);
                if (row.Count >= MinColumns && joined.Count >= MinColumns && joined.Count >= Math.Min(columns.Count, row.Count))
                {
                    open.Add(row);
                    columns = joined;
                    continue;
                }
            }

            Finish();
            if (row.Count >= MinColumns)
            {
                open.Add(row);
                columns = Join([], row);
            }
        }

        Finish();
        return tables;

        void Finish()
        {
            if (open.Count >= MinRows && Create(open, columns) is { } table)
            {
                tables.Add(table with { Parts = [.. table.Parts.Select(part => sources[part]).Distinct()] });
            }

            open = [];
            columns = [];
        }
    }

    private static List<List<TextLine>> FindRows(IEnumerable<TextLine> lines)
    {
        List<List<TextLine>> rows = [];
        foreach (TextLine line in lines.OrderBy(static line => line.Baseline).ThenBy(static line => line.Start))
        {
            if (rows.Count == 0 || line.Baseline - rows[^1][0].Baseline > LineBuilder.BaselineTolerance * Math.Min(line.Size, rows[^1][0].Size))
            {
                rows.Add([]);
            }

            rows[^1].Add(line);
        }

        foreach (List<TextLine> row in rows)
        {
            row.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        }

        return rows;
    }

    private static bool IsNear(List<TextLine> previous, List<TextLine> next)
    {
        return next[0].Baseline - previous.Max(static line => line.Baseline) <= MaxPitch * Math.Max(previous[0].Size, next[0].Size);
    }

    // The next lines of cells: tight below texts of the row, and without a text in the first column.
    private static bool IsContinuation(List<TextLine> previous, List<TextLine> next, List<(double Start, double End)> columns)
    {
        double last = previous.Max(static line => line.Baseline);
        return next[0].Baseline - last <= MaxLinePitch * next[0].Size && next.Count < columns.Count && next.TrueForAll(line => line.Start > columns[0].End)
            && next.TrueForAll(line => previous.Exists(above => above.Start < line.End && above.End > line.Start && last - above.Baseline <= line.Size * LineBuilder.BaselineTolerance));
    }

    // The columns after another row: texts without a gap of 1 em between them are in one column.
    private static List<(double Start, double End)> Join(List<(double Start, double End)> columns, List<TextLine> row)
    {
        double gap = row.Max(static line => line.Size);
        List<(double Start, double End)> result = [];
        foreach ((double start, double end) in columns.Concat(row.Select(static line => (line.Start, line.End))).OrderBy(static part => part.Item1))
        {
            if (result.Count != 0 && start - result[^1].End < gap)
            {
                result[^1] = (result[^1].Start, Math.Max(result[^1].End, end));
            }
            else
            {
                result.Add((start, end));
            }
        }

        return result;
    }

    private static bool IsAligned(TextLine[] texts)
    {
        double needed = Math.Max(2, MinAligned * texts.Length);
        return Count(static line => line.Start) >= needed || Count(static line => line.End) >= needed || Count(static line => (line.Start + line.End) / 2) >= needed;

        // How many texts are where most of them are.
        int Count(Func<TextLine, double> getPlace)
        {
            double[] places = [.. texts.Select(getPlace).Order()];
            int best = 0;
            int first = 0;
            for (int i = 0; i < places.Length; i++)
            {
                while (places[i] - places[first] > AlignmentTolerance)
                {
                    first++;
                }

                best = Math.Max(best, i - first + 1);
            }

            return best;
        }
    }

    private static int CountWords(IEnumerable<TextLine> cell)
    {
        return cell.Sum(static line => line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    private TaggedTable? Create(List<List<TextLine>> rows, List<(double Start, double End)> columns)
    {
        if (columns.Count < MinColumns || columns.Count > ResourceLimits.Server.MaxTableColumns || rows.Count > ResourceLimits.Server.MaxTableRows
            || (long)rows.Count * columns.Count > maxCells || !budget.Take((long)rows.Count * columns.Count))
        {
            return null;
        }

        var cells = new List<TextLine>[rows.Count, columns.Count];
        for (int row = 0; row < rows.Count; row++)
        {
            for (int column = 0; column < columns.Count; column++)
            {
                cells[row, column] = [];
            }

            int place = 0;
            foreach (TextLine line in rows[row].OrderBy(static line => line.Start))
            {
                while (line.Start > columns[place].End)
                {
                    place++;
                }

                cells[row, place].Add(line);
            }
        }

        int prose = 0;
        for (int column = 0; column < columns.Count; column++)
        {
            List<TextLine>[] texts = [.. Enumerable.Range(0, rows.Count).Select(row => cells[row, column]).Where(static cell => cell.Count != 0)];

            // The heading can be aligned in another way.
            TextLine[] firsts = [.. texts.Select(static cell => cell[0])];
            if (texts.Length < MinFilled * rows.Count || !(IsAligned(firsts) || (firsts.Length > MinRows && IsAligned(firsts[1..]))))
            {
                return null;
            }

            int[] words = [.. texts.Select(CountWords).Order()];
            prose += words[words.Length / 2] >= ProseWords ? 1 : 0;
        }

        if (prose >= MinColumns || (columns.Count == MinColumns && Enumerable.Range(0, rows.Count).Count(row => IsItem(cells[row, 0], cells[row, 1])) * 2 > rows.Count))
        {
            return null;
        }

        var grid = new GridCell[rows.Count * columns.Count];
        var content = new IReadOnlyList<TextLine>[grid.Length];
        int[,] index = new int[rows.Count, columns.Count];
        for (int i = 0; i < grid.Length; i++)
        {
            (int row, int column) = (i / columns.Count, i % columns.Count);
            grid[i] = new GridCell(row, column, 1, 1);
            content[i] = CellAssigner.JoinRows(cells[row, column]);
            index[row, column] = i;
        }

        return new TaggedTable(rows.Count, columns.Count, grid, index, content, []) { HasHeaderRow = false, HasHeaderColumn = false, Parts = [.. rows.SelectMany(static row => row)] };
    }

    // A bullet or number with a wide tab behind it.
    private static bool IsItem(List<TextLine> first, List<TextLine> second)
    {
        return first.Count == 1 && second.Count != 0 && BulletDetector.Find(TextLine.Join([first[0], second[0]])) is not null;
    }
}
