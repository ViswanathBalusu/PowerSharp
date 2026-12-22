// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Tables;

// Splitting cells (spec 13 section 6.7, FR-TBL-026, FR-TBL-027), as PowerPoint 16.0 build 20625 does it: the sub-cells have equal sizes, whatever the grid lines
// inside the area, and a grid line is inserted where a boundary has none.
public sealed partial class Table
{
    // Grid lines that are this close are one line: sizes are rounded to whole EMU.
    internal const long SplitTolerance = 2;

    /// <summary>
    /// Splits the cell or merged area at a position into <paramref name="columns"/> by <paramref name="rows"/> cells of equal size (FR-TBL-026). Grid lines
    /// are inserted where a boundary has none, and the other cells of that column or row grow by one. The first cell keeps the text; the others are empty
    /// with its defaults and formatting. The call is one change.
    /// </summary>
    /// <param name="row">The zero-based row of any position of the cell.</param>
    /// <param name="column">The zero-based column of any position of the cell.</param>
    /// <param name="columns">The number of cells side by side, at least 1.</param>
    /// <param name="rows">The number of cells one above the other, at least 1.</param>
    /// <returns>The new cells and the first one, in row-major order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the grid, a count is below 1, or the cell is too narrow for so many cells.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table would exceed a table limit.</exception>
    public IReadOnlyList<TableCell> SplitCell(int row, int column, int columns, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        TableRange area = GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
        if (columns == 1 && rows == 1)
        {
            return [this[area.Row, area.Column]];
        }

        long width = SumWidths(area);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, columns == 1 ? 1 : width / (2 * SplitTolerance + 1), nameof(columns));
        long height = SumHeights(area);
        bool low = rows > 1 && height / rows <= 2 * SplitTolerance;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, TableLimits.MaxRows, nameof(rows));

        // Rows of almost no height, which some files declare, get the height of a new row.
        long split = low ? rows * DefaultRowHeightEmu : height;
        return Split(area, Boundaries(width, columns), Boundaries(split, rows), low ? split - height : 0);
    }

    /// <summary>
    /// Splits the cell or merged area at a position at a distance from its left or top edge (FR-TBL-027): one grid line each is inserted, or the one that is
    /// there is used. The call is one change.
    /// </summary>
    /// <param name="row">The zero-based row of any position of the cell.</param>
    /// <param name="column">The zero-based column of any position of the cell.</param>
    /// <param name="offsetX">The distance from the left edge in the logical order, or <see langword="null"/> not to split the width.</param>
    /// <param name="offsetY">The distance from the top edge, or <see langword="null"/> not to split the height.</param>
    /// <returns>The cells that came of the split, in row-major order.</returns>
    /// <exception cref="ArgumentException">Both offsets are <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the grid, or an offset is not inside the cell.</exception>
    public IReadOnlyList<TableCell> SplitCellAt(int row, int column, Length? offsetX, Length? offsetY)
    {
        if (offsetX is null && offsetY is null)
        {
            throw new ArgumentException("Give a horizontal or a vertical offset.", nameof(offsetX));
        }

        TableRange area = GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
        return Split(area, Offset(offsetX, SumWidths(area), nameof(offsetX)), Offset(offsetY, SumHeights(area), nameof(offsetY)), 0);

        static long[] Offset(Length? offset, long size, string name)
        {
            if (offset is not { } value)
            {
                return [];
            }

            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value.Emu, SplitTolerance, name);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value.Emu, size - SplitTolerance, name);
            return [value.Emu];
        }
    }

    // The distances of the inner boundaries of equal parts, rounded as PowerPoint rounds them.
    private static long[] Boundaries(long size, int count)
    {
        long[] result = new long[count - 1];
        for (int i = 1; i < count; i++)
        {
            result[i - 1] = (long)Math.Round((double)size * i / count, MidpointRounding.AwayFromZero);
        }

        return result;
    }

    private long SumWidths(TableRange area)
    {
        long sum = 0;
        for (int c = area.Column; c <= area.LastColumn; c++)
        {
            sum += Columns[c].Width.Emu;
        }

        return sum;
    }

    private long SumHeights(TableRange area)
    {
        long sum = 0;
        for (int r = area.Row; r <= area.LastRow; r++)
        {
            sum += Rows[r].Height.Emu;
        }

        return sum;
    }

    private TableCell[] Split(TableRange area, long[] xs, long[] ys, long addedHeight)
    {
        int newColumns = MissingLines(xs, area.Column, area.ColumnSpan, i => Columns[i].Width.Emu);
        int newRows = MissingLines(ys, area.Row, area.RowSpan, i => Rows[i].Height.Emu + (i == area.LastRow ? addedHeight : 0));
        CheckTableSize((long)Rows.Count + newRows, (long)Columns.Count + newColumns);

        using var batch = ChangeBatch.Begin(this);
        if (addedHeight > 0)
        {
            Rows[area.LastRow].Height = new Length(Rows[area.LastRow].Height.Emu + addedHeight);
        }

        int rowSpan = area.RowSpan;
        int columnSpan = area.ColumnSpan;
        var columnLines = new List<int> { 0 };
        foreach (long x in xs)
        {
            columnLines.Add(Line(x, area.Column, ref columnSpan, i => Columns[i].Width.Emu, InsertGridColumn));
        }

        var rowLines = new List<int> { 0 };
        foreach (long y in ys)
        {
            rowLines.Add(Line(y, area.Row, ref rowSpan, i => Rows[i].Height.Emu, InsertGridRow));
        }

        columnLines.Add(columnSpan);
        rowLines.Add(rowSpan);
        var grown = new TableRange(area.Row, area.Column, rowSpan, columnSpan);
        for (int r = grown.Row; r <= grown.LastRow; r++)
        {
            for (int c = grown.Column; c <= grown.LastColumn; c++)
            {
                _ = Rows[r].CellList[c].SetMergeState(default);
            }
        }

        var cells = new TableCell[(rowLines.Count - 1) * (columnLines.Count - 1)];
        for (int i = 0; i + 1 < rowLines.Count; i++)
        {
            for (int k = 0; k + 1 < columnLines.Count; k++)
            {
                var sub = new TableRange(grown.Row + rowLines[i], grown.Column + columnLines[k], rowLines[i + 1] - rowLines[i], columnLines[k + 1] - columnLines[k]);
                SetAreaStates(sub);
                cells[(i * (columnLines.Count - 1)) + k] = this[sub.Row, sub.Column];
            }
        }

        DressAfterSplit(grown);
        return cells;
    }

    // How many of the boundaries have no grid line.
    private static int MissingLines(long[] boundaries, int first, int span, Func<int, long> size)
    {
        int missing = 0;
        foreach (long boundary in boundaries)
        {
            long position = 0;
            bool found = false;
            for (int i = first; i < first + span && position < boundary + SplitTolerance; i++)
            {
                position += size(i);
                found |= Math.Abs(position - boundary) <= SplitTolerance;
            }

            missing += found ? 0 : 1;
        }

        return missing;
    }

    // The number of grid lines of the area in front of a boundary, after inserting the line at the boundary when there is none.
    private static int Line(long boundary, int first, ref int span, Func<int, long> size, Action<int, long> insert)
    {
        long position = 0;
        for (int i = 0; ; i++)
        {
            long next = position + size(first + i);
            if (Math.Abs(next - boundary) <= SplitTolerance)
            {
                return i + 1;
            }

            if (next > boundary)
            {
                insert(first + i, boundary - position);
                span++;
                return i + 1;
            }

            position = next;
        }
    }

    // Divides a column of the grid: every cell that covers it covers the new one too.
    private void InsertGridColumn(int column, long left)
    {
        var map = MergeMap.Build(this);
        var added = new TableColumn(new Length(Columns[column].Width.Emu - left)) { ColumnId = TableIdAllocator.ForColumns(this).Next() };
        var cells = new TableCell[Rows.Count];
        for (int r = 0; r < Rows.Count; r++)
        {
            cells[r] = new TableCell();
            CellCopy.Formatting(this, FormatCell(map, r, column), cells[r]);
        }

        Columns[column].Width = new Length(left);
        Columns.AttachAt(column + 1, added);
        for (int r = 0; r < Rows.Count; r++)
        {
            Rows[r].CellList.AttachAt(column + 1, cells[r]);
        }

        for (int r = 0; r < Rows.Count; r++)
        {
            if (map.AreaAt(r, column) is null)
            {
                SetAreaStates(new TableRange(r, column, 1, 2));
            }
        }

        foreach (TableRange area in map.Areas)
        {
            if (area.Column <= column && area.LastColumn >= column)
            {
                SetAreaStates(new TableRange(area.Row, area.Column, area.RowSpan, area.ColumnSpan + 1));
            }
        }
    }

    // Divides a row of the grid, as InsertGridColumn divides a column.
    private void InsertGridRow(int row, long top)
    {
        var map = MergeMap.Build(this);
        var added = new TableRow(new Length(Rows[row].Height.Emu - top), Columns.Count) { RowId = TableIdAllocator.ForRows(this).Next() };
        for (int c = 0; c < Columns.Count; c++)
        {
            CellCopy.Formatting(this, FormatCell(map, row, c), added.CellList[c]);
        }

        Rows[row].Height = new Length(top);
        Rows.AttachAt(row + 1, added);
        for (int c = 0; c < Columns.Count; c++)
        {
            if (map.AreaAt(row, c) is null)
            {
                SetAreaStates(new TableRange(row, c, 2, 1));
            }
        }

        foreach (TableRange area in map.Areas)
        {
            if (area.Row <= row && area.LastRow >= row)
            {
                SetAreaStates(new TableRange(area.Row, area.Column, area.RowSpan + 1, area.ColumnSpan));
            }
        }
    }
}
