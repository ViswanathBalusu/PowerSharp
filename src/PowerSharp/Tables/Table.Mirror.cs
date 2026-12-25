// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Tables;

// Mirroring a table for languages that are read from right to left (spec 40 FR-ENH-143).
public sealed partial class Table
{
    /// <summary>
    /// Puts the columns into the opposite order, as one change: the grid columns with their widths, the cells with their merged areas, the borders and margins of the sides, and the settings for the first and the
    /// last column. A merged area keeps its content, which goes to the cell that is its first one now.
    /// </summary>
    internal void MirrorColumns()
    {
        var map = MergeMap.Build(this);
        TableRange[] areas = [.. map.Areas];
        int count = Columns.Count;
        using var batch = ChangeBatch.Begin(this);
        for (int i = 0; i < count - 1; i++)
        {
            _ = Columns.MoveItem(count - 1, i);
        }

        foreach (TableRow row in Rows)
        {
            for (int i = 0; i < row.CellList.Count - 1; i++)
            {
                _ = row.CellList.MoveItem(row.CellList.Count - 1, i);
            }

            foreach (TableCell cell in row.CellList)
            {
                _ = cell.SetMergeState(new CellMergeState(1, 1, horizontalContinuation: false, verticalContinuation: false));
                cell.FormatOrNull?.MirrorSides();
            }
        }

        foreach (TableRange area in areas)
        {
            int column = count - area.Column - area.ColumnSpan;
            for (int r = area.Row; r < area.Row + area.RowSpan && area.ColumnSpan > 1; r++)
            {
                // The cells of the area get their old order back, so that the one with the content is the first. The borders at its ends change places with them.
                TableCellCollection cells = Rows[r].CellList;
                LineProperties? left = cells[column].FormatOrNull?.BorderLeft;
                LineProperties? right = cells[column + area.ColumnSpan - 1].FormatOrNull?.BorderRight;
                for (int i = 0; i < area.ColumnSpan - 1; i++)
                {
                    _ = cells.MoveItem(column + area.ColumnSpan - 1, column + i);
                }

                TableCell first = cells[column];
                TableCell last = cells[column + area.ColumnSpan - 1];
                if (left is not null)
                {
                    first.Format.SetOwnSides(left, first.Format.BorderRight);
                }

                if (right is not null)
                {
                    last.Format.SetOwnSides(last.Format.BorderLeft, right);
                }
            }

            SetAreaStates(new TableRange(area.Row, column, area.RowSpan, area.ColumnSpan));
        }

        Options = Options with { FirstColumn = Options.LastColumn, LastColumn = Options.FirstColumn };
    }
}
