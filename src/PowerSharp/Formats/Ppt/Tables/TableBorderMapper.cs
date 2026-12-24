// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>
/// Gives the cells of a table the borders that the line shapes of its group draw (FR-PPT-301). A line can go along several cells; a line across a cell is its diagonal.
/// </summary>
internal static class TableBorderMapper
{
    /// <summary>Sets the borders and diagonals. The merged cells of the table have to be set before.</summary>
    /// <param name="source">The table group.</param>
    /// <param name="table">The table made from it.</param>
    /// <param name="blips">The pictures of the file.</param>
    /// <param name="reporter">Receives the diagnostics of the formatting.</param>
    internal static void Apply(TableGroupReader source, Table table, BlipStoreReader blips, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(table);
        int rows = table.Rows.Count;
        int columns = table.Columns.Count;
        foreach (TableLineShape line in source.Lines)
        {
            LineProperties? format = LineMapper.Map(new ShapeFormatContext(line.Shape.Properties, line.Shape.ShapeType, false, blips, reporter));
            if (format?.Fill is null or NoFill)
            {
                continue;
            }

            int left = TableGroupReader.FindEdge(source.ColumnEdges, line.Left);
            int right = TableGroupReader.FindEdge(source.ColumnEdges, line.Right);
            int top = TableGroupReader.FindEdge(source.RowEdges, line.Top);
            int bottom = TableGroupReader.FindEdge(source.RowEdges, line.Bottom);
            if (line.Right - line.Left <= TableGroupReader.EdgeTolerance)
            {
                for (int row = top; row < bottom; row++)
                {
                    SetEdge(table, row, left - 1, CellEdge.Right, format);
                    SetEdge(table, row, left, CellEdge.Left, format);
                }
            }
            else if (line.Bottom - line.Top <= TableGroupReader.EdgeTolerance)
            {
                for (int column = left; column < right; column++)
                {
                    SetEdge(table, top - 1, column, CellEdge.Bottom, format);
                    SetEdge(table, top, column, CellEdge.Top, format);
                }
            }
            else if (top < rows && left < columns)
            {
                CellFormat cell = table[top, left].MergeOrigin.Format;
                bool isUp = line.Shape.Is(OfficeArtShapeFlags.FlipHorizontal) != line.Shape.Is(OfficeArtShapeFlags.FlipVertical);
                if (isUp)
                {
                    cell.BorderDiagonalUp = format;
                }
                else
                {
                    cell.BorderDiagonalDown = format;
                }
            }
        }
    }

    // Every cell of the grid has its own sides, the covered ones too: a merged area can have another border along each of its cells.
    private static void SetEdge(Table table, int row, int column, CellEdge edge, LineProperties line)
    {
        if ((uint)row >= (uint)table.Rows.Count || (uint)column >= (uint)table.Columns.Count)
        {
            return;
        }

        TableRange area = table.GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
        bool isInside = edge switch
        {
            CellEdge.Left => column > area.Column,
            CellEdge.Top => row > area.Row,
            CellEdge.Right => column < area.LastColumn,
            _ => row < area.LastRow,
        };
        if (isInside)
        {
            return;
        }

        table[row, column].Format.SetDeclaredBorder(edge, line);
        bool isFirst = edge is CellEdge.Left or CellEdge.Right ? row == area.Row : column == area.Column;
        if (isFirst && (row != area.Row || column != area.Column))
        {
            table[area.Row, area.Column].Format.SetDeclaredBorder(edge, line);
        }
    }
}
