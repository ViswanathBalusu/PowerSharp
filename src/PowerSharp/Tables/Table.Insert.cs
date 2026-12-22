// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

// Inserting rows and columns (spec 13 section 6.8, FR-TBL-102 to FR-TBL-104). Each call is one change.
public sealed partial class Table
{
    /// <summary>The height of a new row that has no neighbour to copy it from: PowerPoint's height for one line of 18 pt text.</summary>
    private const long DefaultRowHeightEmu = 370_840;

    private const long DefaultColumnWidthEmu = 914_400;

    /// <summary>
    /// Inserts <paramref name="count"/> rows in front of the row at <paramref name="index"/> (or behind the last row). Each takes the height, the cell formatting and the
    /// text defaults of the neighbour that <paramref name="source"/> names; merged areas that reach across the insertion point grow (FR-TBL-102).
    /// </summary>
    /// <param name="index">The position of the first new row, from 0 to the number of rows.</param>
    /// <param name="count">The number of rows, at least 1.</param>
    /// <param name="source">The neighbour to copy.</param>
    /// <returns>The new rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its range.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table would have more cells than the limit allows.</exception>
    public IReadOnlyList<TableRow> InsertRows(int index, int count, FormatSource source = FormatSource.Before)
    {
        CheckInsert(index, Rows.Count, count, source);
        CheckCellLimit((long)Rows.Count + count, Columns.Count);
        var map = MergeMap.Build(this);
        int? from = SourceIndex(index, Rows.Count, source);
        Length height = from is { } f ? Rows[f].Height : new Length(DefaultRowHeightEmu);
        var ids = TableIdAllocator.ForRows(this);
        var rows = new TableRow[count];
        for (int i = 0; i < count; i++)
        {
            var row = new TableRow(height, Columns.Count) { RowId = ids.Next() };
            for (int c = 0; c < Columns.Count; c++)
            {
                TableCell? cell = from is { } r ? FormatCell(map, r, c) : null;
                CellCopy.Formatting(this, cell, row.CellList[c]);
            }

            rows[i] = row;
        }

        using var batch = ChangeBatch.Begin(this);
        for (int i = 0; i < count; i++)
        {
            Rows.AttachAt(index + i, rows[i]);
        }

        foreach (TableRange area in map.Areas)
        {
            if (area.Row < index && area.LastRow >= index)
            {
                SetAreaStates(new TableRange(area.Row, area.Column, area.RowSpan + count, area.ColumnSpan));
            }
        }

        return rows;
    }

    /// <summary>
    /// Inserts <paramref name="count"/> columns in front of the column at <paramref name="index"/> (or behind the last column). Each takes the width, the cell formatting
    /// and the text defaults of the neighbour that <paramref name="source"/> names; merged areas that reach across the insertion point grow, and the table gets wider
    /// (FR-TBL-103).
    /// </summary>
    /// <param name="index">The position of the first new column in the logical order, from 0 to the number of columns.</param>
    /// <param name="count">The number of columns, at least 1.</param>
    /// <param name="source">The neighbour to copy.</param>
    /// <returns>The new columns.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its range.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table would have more cells than the limit allows.</exception>
    public IReadOnlyList<TableColumn> InsertColumns(int index, int count, FormatSource source = FormatSource.Before)
    {
        return InsertColumnsCore(index, count, source, keepTableWidth: false);
    }

    /// <summary>Inserts columns like <see cref="InsertColumns(int, int, FormatSource)"/> and keeps the width of the table by shrinking the old columns in proportion (FR-TBL-104).</summary>
    /// <param name="index">The position of the first new column.</param>
    /// <param name="count">The number of columns, at least 1.</param>
    /// <param name="source">The neighbour to copy.</param>
    /// <returns>The new columns.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The new columns are as wide as the table or wider; nothing changes.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table would have more cells than the limit allows.</exception>
    public IReadOnlyList<TableColumn> InsertColumnsKeepingWidth(int index, int count, FormatSource source = FormatSource.Before)
    {
        return InsertColumnsCore(index, count, source, keepTableWidth: true);
    }

    private TableColumn[] InsertColumnsCore(int index, int count, FormatSource source, bool keepTableWidth)
    {
        CheckInsert(index, Columns.Count, count, source);
        CheckCellLimit(Rows.Count, (long)Columns.Count + count);
        var map = MergeMap.Build(this);
        int? from = SourceIndex(index, Columns.Count, source);
        long total = 0;
        foreach (TableColumn column in Columns)
        {
            total += column.Width.Emu;
        }

        Length width = from is { } f ? Columns[f].Width : new Length(Columns.Count == 0 ? DefaultColumnWidthEmu : total / Columns.Count);
        long added = width.Emu * count;
        if (keepTableWidth && added >= total)
        {
            throw new InvalidOperationException("The new columns do not fit into the width of the table.");
        }

        var ids = TableIdAllocator.ForColumns(this);
        var columns = new TableColumn[count];
        var cells = new TableCell[count, Rows.Count];
        for (int i = 0; i < count; i++)
        {
            columns[i] = new TableColumn(width) { ColumnId = ids.Next() };
            for (int r = 0; r < Rows.Count; r++)
            {
                cells[i, r] = new TableCell();
                CellCopy.Formatting(this, from is { } c ? FormatCell(map, r, c) : null, cells[i, r]);
            }
        }

        int oldCount = Columns.Count;
        using var batch = ChangeBatch.Begin(this);
        if (keepTableWidth)
        {
            long left = total - added;
            long used = 0;
            for (int c = 0; c < oldCount; c++)
            {
                long scaled = c == oldCount - 1 ? left - used : (long)((Int128)Columns[c].Width.Emu * left / total);
                used += scaled;
                Columns[c].Width = new Length(scaled);
            }
        }

        for (int i = 0; i < count; i++)
        {
            Columns.AttachAt(index + i, columns[i]);
            for (int r = 0; r < Rows.Count; r++)
            {
                Rows[r].CellList.AttachAt(index + i, cells[i, r]);
            }
        }

        foreach (TableRange area in map.Areas)
        {
            if (area.Column < index && area.LastColumn >= index)
            {
                SetAreaStates(new TableRange(area.Row, area.Column, area.RowSpan, area.ColumnSpan + count));
            }
        }

        return columns;
    }

    // Writes the spans and flags of an area over its cells; an area of one cell is not merged.
    private void SetAreaStates(TableRange area)
    {
        for (int r = 0; r < area.RowSpan; r++)
        {
            for (int c = 0; c < area.ColumnSpan; c++)
            {
                _ = Rows[area.Row + r].CellList[area.Column + c].SetMergeState(
                    r == 0 && c == 0
                        ? new CellMergeState(area.RowSpan, area.ColumnSpan, horizontalContinuation: false, verticalContinuation: false)
                        : new CellMergeState(1, 1, horizontalContinuation: c > 0, verticalContinuation: r > 0));
            }
        }
    }

    // The cell whose formatting stands for a position: the origin of the area when the position continues one (section 6.8).
    private TableCell FormatCell(MergeMap map, int row, int column)
    {
        TableCell cell = Rows[row].CellList[column];
        return cell.MergeState.IsContinuation && map.AreaAt(row, column) is { } area ? Rows[area.Row].CellList[area.Column] : cell;
    }

    private static int? SourceIndex(int index, int length, FormatSource source)
    {
        if (source == FormatSource.None || length == 0)
        {
            return null;
        }

        return Math.Clamp(source == FormatSource.Before ? index - 1 : index, 0, length - 1);
    }

    private static void CheckInsert(int index, int length, int count, FormatSource source)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, length);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ModelProperty.ThrowIfUndefined(source, nameof(source));
    }

    // MaxTableCells for the edits, as the reader applies it to a file; no columns or no rows count as one.
    private void CheckCellLimit(long rows, long columns)
    {
        using var budget = new ResourceBudget(new ResourceLimits(), TextLimits.ReporterOf(this), CancellationToken.None);
        _ = budget.Check(LimitIds.MaxTableCells, (long)Int128.Min((Int128)Math.Max(rows, 1) * Math.Max(columns, 1), long.MaxValue));
    }
}
