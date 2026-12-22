// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Tables;

// Inserting copies of rows and columns with their content (FR-TBL-109). Each call is one change.
public sealed partial class Table
{
    /// <summary>
    /// Inserts copies of <paramref name="count"/> rows from <paramref name="first"/> in front of the row at <paramref name="index"/>: heights, text, formatting and
    /// preserved content. Merged areas inside the copied rows are copied; the part of an area that reaches outside them becomes an area of its own. A merged area that
    /// reaches across the insertion point grows, and the copied cells that it then covers are empty.
    /// </summary>
    /// <param name="first">The first row to copy.</param>
    /// <param name="count">The number of rows, at least 1.</param>
    /// <param name="index">The position of the first copy, from 0 to the number of rows.</param>
    /// <returns>The new rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its range.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table would have more cells than the limit allows.</exception>
    public IReadOnlyList<TableRow> CloneRows(int first, int count, int index)
    {
        CheckRange(first, count, Rows.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Rows.Count);
        CheckCellLimit((long)Rows.Count + count, Columns.Count);
        var map = MergeMap.Build(this);
        var grown = new List<TableRange>();
        foreach (TableRange area in map.Areas)
        {
            if (area.Row < index && area.LastRow >= index)
            {
                grown.Add(new TableRange(area.Row, area.Column, area.RowSpan + count, area.ColumnSpan));
            }
        }

        var ids = TableIdAllocator.ForRows(this);
        var rows = new TableRow[count];
        for (int i = 0; i < count; i++)
        {
            TableRow source = Rows[first + i];
            var row = new TableRow(source.Height, Columns.Count) { RowId = ids.Next() };
            foreach (PreservedPayload payload in CellCopy.Payloads(source))
            {
                row.Preserved.Add(payload);
            }

            CellCopy.CopyImages(this, source, row);
            for (int c = 0; c < Columns.Count; c++)
            {
                if (Covers(grown, index + i, c))
                {
                    CellCopy.Formatting(this, source.CellList[c], row.CellList[c]);
                }
                else
                {
                    CellCopy.Full(this, source.CellList[c], row.CellList[c]);
                }
            }

            rows[i] = row;
        }

        var copied = new List<TableRange>();
        foreach (TableRange area in map.Areas)
        {
            int top = Math.Max(area.Row, first);
            int bottom = Math.Min(area.LastRow, first + count - 1);
            if (bottom >= top)
            {
                copied.Add(new TableRange(index + top - first, area.Column, bottom - top + 1, area.ColumnSpan));
            }
        }

        using var batch = ChangeBatch.Begin(this);
        for (int i = 0; i < count; i++)
        {
            Rows.AttachAt(index + i, rows[i]);
        }

        ApplyAreas(grown, copied);
        return rows;
    }

    /// <summary>Inserts copies of <paramref name="count"/> columns from <paramref name="first"/> in front of the column at <paramref name="index"/>; see <see cref="CloneRows"/>.</summary>
    /// <param name="first">The first column to copy.</param>
    /// <param name="count">The number of columns, at least 1.</param>
    /// <param name="index">The position of the first copy, from 0 to the number of columns.</param>
    /// <returns>The new columns.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its range.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table would have more cells than the limit allows.</exception>
    public IReadOnlyList<TableColumn> CloneColumns(int first, int count, int index)
    {
        CheckRange(first, count, Columns.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Columns.Count);
        CheckCellLimit(Rows.Count, (long)Columns.Count + count);
        var map = MergeMap.Build(this);
        var grown = new List<TableRange>();
        foreach (TableRange area in map.Areas)
        {
            if (area.Column < index && area.LastColumn >= index)
            {
                grown.Add(new TableRange(area.Row, area.Column, area.RowSpan, area.ColumnSpan + count));
            }
        }

        var ids = TableIdAllocator.ForColumns(this);
        var columns = new TableColumn[count];
        var cells = new TableCell[count, Rows.Count];
        for (int i = 0; i < count; i++)
        {
            TableColumn source = Columns[first + i];
            columns[i] = new TableColumn(source.Width) { ColumnId = ids.Next() };
            foreach (PreservedPayload payload in CellCopy.Payloads(source))
            {
                columns[i].Preserved.Add(payload);
            }

            CellCopy.CopyImages(this, source, columns[i]);
            for (int r = 0; r < Rows.Count; r++)
            {
                cells[i, r] = new TableCell();
                if (Covers(grown, r, index + i))
                {
                    CellCopy.Formatting(this, Rows[r].CellList[first + i], cells[i, r]);
                }
                else
                {
                    CellCopy.Full(this, Rows[r].CellList[first + i], cells[i, r]);
                }
            }
        }

        var copied = new List<TableRange>();
        foreach (TableRange area in map.Areas)
        {
            int left = Math.Max(area.Column, first);
            int right = Math.Min(area.LastColumn, first + count - 1);
            if (right >= left)
            {
                copied.Add(new TableRange(area.Row, index + left - first, area.RowSpan, right - left + 1));
            }
        }

        using var batch = ChangeBatch.Begin(this);
        for (int i = 0; i < count; i++)
        {
            Columns.AttachAt(index + i, columns[i]);
            for (int r = 0; r < Rows.Count; r++)
            {
                Rows[r].CellList.AttachAt(index + i, cells[i, r]);
            }
        }

        ApplyAreas(grown, copied);
        return columns;
    }

    private static bool Covers(List<TableRange> areas, int row, int column)
    {
        foreach (TableRange area in areas)
        {
            if (area.Contains(row, column))
            {
                return true;
            }
        }

        return false;
    }

    // The grown areas first. A copied area that meets one of them is not copied: its cells inside belong to the grown area, and those outside stay single.
    private void ApplyAreas(List<TableRange> grown, List<TableRange> copied)
    {
        foreach (TableRange area in grown)
        {
            SetAreaStates(area);
        }

        foreach (TableRange area in copied)
        {
            if (!grown.Exists(area.IntersectsWith))
            {
                SetAreaStates(area);
            }
        }
    }
}
