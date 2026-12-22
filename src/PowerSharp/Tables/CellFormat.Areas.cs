// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Tables;

// Borders on shared edges and on merged areas (spec 13 section 6.4, FR-TBL-048). PowerPoint draws the border of the upper or left cell of a shared edge,
// and along a merged area that of the origin in its first row or column and that of the neighbor elsewhere (measured in PowerPoint 16.0 build 20625).
// A border set through the API therefore goes to both sides of each edge, as PowerPoint writes it.
public sealed partial class CellFormat
{
    /// <summary>Sets one side border as declared, without touching another cell: what a reader and the structural edits need.</summary>
    internal void SetDeclaredBorder(CellEdge edge, LineProperties? line)
    {
        _ = edge switch
        {
            CellEdge.Left => ModelProperty.Set(this, ref _borderLeft, line),
            CellEdge.Right => ModelProperty.Set(this, ref _borderRight, line),
            CellEdge.Top => ModelProperty.Set(this, ref _borderTop, line),
            _ => ModelProperty.Set(this, ref _borderBottom, line),
        };
    }

    /// <summary>Gets one side border as declared.</summary>
    internal LineProperties? GetDeclaredBorder(CellEdge edge)
    {
        return edge switch
        {
            CellEdge.Left => _borderLeft,
            CellEdge.Right => _borderRight,
            CellEdge.Top => _borderTop,
            _ => _borderBottom,
        };
    }

    // A border set by a caller: on every cell that PowerPoint would write it to, as one change.
    internal void SetSharedBorder(CellEdge edge, LineProperties? line)
    {
        if (Parent is not TableCell { Row.Table: { } table } cell || cell.RowIndex < 0)
        {
            SetDeclaredBorder(edge, line);
            return;
        }

        List<(TableCell Cell, CellEdge Edge)> sides = SidesOf(table, cell.RowIndex, cell.ColumnIndex, edge);
        using var batch = ChangeBatch.Begin(table);
        SetDeclaredBorder(edge, line);
        foreach ((TableCell other, CellEdge side) in sides)
        {
            // A neighbor without any formatting has no border to remove.
            if (line is not null || other.FormatOrNull is not null)
            {
                other.Format.SetDeclaredBorder(side, line);
            }
        }
    }

    // The other declarations of the same edges. On the origin of a merged area the side is that of the whole area.
    private static List<(TableCell, CellEdge)> SidesOf(Table table, int row, int column, CellEdge edge)
    {
        TableRange area = AreaOf(table, row, column);
        var sides = new List<(TableCell, CellEdge)>();
        bool vertical = edge is CellEdge.Left or CellEdge.Right;
        bool origin = row == area.Row && column == area.Column;
        bool interior = !origin && edge switch
        {
            CellEdge.Left => column > area.Column,
            CellEdge.Right => column < area.LastColumn,
            CellEdge.Top => row > area.Row,
            _ => row < area.LastRow,
        };
        if (interior)
        {
            return sides;
        }

        CellEdge opposite = edge switch
        {
            CellEdge.Left => CellEdge.Right,
            CellEdge.Right => CellEdge.Left,
            CellEdge.Top => CellEdge.Bottom,
            _ => CellEdge.Top,
        };
        int count = !origin ? 1 : vertical ? area.RowSpan : area.ColumnSpan;
        for (int i = 0; i < count; i++)
        {
            int r = !origin ? row : vertical ? area.Row + i : edge == CellEdge.Top ? area.Row : area.LastRow;
            int c = !origin ? column : !vertical ? area.Column + i : edge == CellEdge.Left ? area.Column : area.LastColumn;
            if (r != row || c != column)
            {
                sides.Add((table[r, c], edge));
            }

            int otherRow = r + (edge == CellEdge.Top ? -1 : edge == CellEdge.Bottom ? 1 : 0);
            int otherColumn = c + (edge == CellEdge.Left ? -1 : edge == CellEdge.Right ? 1 : 0);
            if ((uint)otherRow >= (uint)table.Rows.Count || (uint)otherColumn >= (uint)table.Columns.Count)
            {
                continue;
            }

            sides.Add((table[otherRow, otherColumn], opposite));
            AddOrigin(AreaOf(table, otherRow, otherColumn), otherRow, otherColumn, opposite);
        }

        if (!origin)
        {
            AddOrigin(area, row, column, edge);
        }

        return sides;

        // The origin of a merged area declares the edge for the segments in its first row or column.
        void AddOrigin(TableRange merged, int r, int c, CellEdge side)
        {
            if ((r != merged.Row || c != merged.Column) && (vertical ? r == merged.Row : c == merged.Column))
            {
                sides.Add((table[merged.Row, merged.Column], side));
            }
        }
    }

    private static TableRange AreaOf(Table table, int row, int column)
    {
        return MergeMap.Find(table, row, column) ?? new TableRange(row, column, 1, 1);
    }
}
