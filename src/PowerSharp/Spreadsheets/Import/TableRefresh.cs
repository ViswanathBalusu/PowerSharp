// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Brings a table that was imported up to date with the range that it came from (spec 31 FR-IMP-449). It is used inside <see cref="Workbook.Read{T}"/>.</summary>
/// <remarks>
/// Rows and columns are compared by their position, so new ones go to the end and those that are too many go from the end. A cell whose text is the same is not touched, so runs that
/// were formatted by hand stay. The other cells take the format of their first run.
/// </remarks>
internal static class TableRefresh
{
    /// <summary>Writes the present content of the range into the table.</summary>
    /// <param name="table">The table.</param>
    /// <param name="import">The plan of a new import of the range.</param>
    /// <param name="reapplyStyles">Whether the cells get the look of the workbook again.</param>
    internal static void Run(Table table, TableImport import, bool reapplyStyles)
    {
        var merged = new HashSet<TableRange>(import.Cells.Where(static cell => cell.RowSpan * cell.ColumnSpan > 1).Select(static cell => new TableRange(cell.Row, cell.Column, cell.RowSpan, cell.ColumnSpan)));
        foreach (TableRange area in MergeMap.Build(table).Areas.Where(area => !merged.Contains(area)).ToList())
        {
            _ = table.UnmergeCells(area.Row, area.Column);
        }

        Resize(table, import.RowCount, import.ColumnCount);
        foreach (TableRange area in merged.Except(MergeMap.Build(table).Areas).OrderBy(static area => (area.Row, area.Column)).ToList())
        {
            _ = table.MergeCells(area);
        }

        double scale = reapplyStyles ? import.GetScaleOf(table) : 1;
        CellTextMapper texts = import.CreateTexts(reapplyStyles, scale);
        CellFormatMapper formats = import.CreateFormats(scale);
        foreach (ImportedCell cell in import.Cells)
        {
            TableCell target = table[cell.Row, cell.Column];
            if (reapplyStyles)
            {
                target.EnsureTextBody().SetText(string.Empty, TextSetMode.ClearFormatting);
                target.Format.Vertical = null;
                target.Format.BorderDiagonalDown = null;
                target.Format.BorderDiagonalUp = null;
                texts.Write(target, cell.Source);
                formats.Write(table, cell);
                continue;
            }

            string text = texts.GetText(cell.Source);
            if ((target.TextBody?.GetPlainText() ?? string.Empty) != text)
            {
                // The lines of a cell are lines of one paragraph.
                target.EnsureTextBody().SetText(text.Replace('\n', '\v'));
            }
        }
    }

    private static void Resize(Table table, int rows, int columns)
    {
        if (columns > table.Columns.Count)
        {
            _ = table.InsertColumns(table.Columns.Count, columns - table.Columns.Count);
        }
        else if (columns < table.Columns.Count)
        {
            table.DeleteColumns(columns, table.Columns.Count - columns);
        }

        if (rows > table.Rows.Count)
        {
            _ = table.InsertRows(table.Rows.Count, rows - table.Rows.Count);
        }
        else if (rows < table.Rows.Count)
        {
            table.DeleteRows(rows, table.Rows.Count - rows);
        }
    }
}
