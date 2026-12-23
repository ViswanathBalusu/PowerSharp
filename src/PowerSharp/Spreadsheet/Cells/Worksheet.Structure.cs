// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet;

/// <content>
/// The structural edits of a worksheet (spec 16 FR-CHM-278, section 6.8): rows and columns inserted and deleted, with the cells, row and column
/// properties, hidden flags, formula ranges and tables moved, and every reference into the moved area rewritten (<see cref="ReferenceRewriter"/>).
/// </content>
public sealed partial class Worksheet
{
    /// <summary>
    /// Inserts empty rows (FR-CHM-278). The cells, row styles and hidden flags of the rows from <paramref name="row"/> down move down by
    /// <paramref name="count"/>, and every reference to them moves with them, as Excel does: in the formulas of every worksheet, in defined names,
    /// in table ranges, in the ranges of formula arrays and in the references of the owning chart. A range that spans the inserted rows (starts
    /// above <paramref name="row"/> and ends at or below it) grows; whole columns do not change.
    /// </summary>
    /// <param name="row">The zero-based row before which the rows are inserted, from 0 to 1,048,575.</param>
    /// <param name="count">The number of rows, at least 1; <paramref name="row"/> plus <paramref name="count"/> is at most 1,048,576.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside the grid, or <paramref name="count"/> is less than 1 or reaches past it.</exception>
    /// <exception cref="InvalidOperationException">A cell with a value, a formula or a format would be pushed off the grid, or the insertion would split a legacy array formula or a data table.</exception>
    public void InsertRows(int row, int count)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        CheckCount(row, count, SpreadsheetGrid.MaxRows);
        ApplyStructureEdit(new WorksheetStructureEdit(IsColumns: false, row, count, IsInsert: true));
    }

    /// <summary>
    /// Deletes rows (FR-CHM-278). The cells, row styles and hidden flags of the rows <paramref name="row"/> to <paramref name="row"/> plus
    /// <paramref name="count"/> minus 1 go, the rows below move up, and every reference is rewritten as Excel does: a reference to a deleted cell
    /// becomes <c>#REF!</c>, a range that loses rows at an edge or inside shrinks, a range whose rows all go becomes <c>#REF!</c>, and a table whose
    /// rows all go is removed.
    /// </summary>
    /// <param name="row">The zero-based first row to delete, from 0 to 1,048,575.</param>
    /// <param name="count">The number of rows, at least 1; <paramref name="row"/> plus <paramref name="count"/> is at most 1,048,576.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside the grid, or <paramref name="count"/> is less than 1 or reaches past it.</exception>
    /// <exception cref="InvalidOperationException">The deletion would remove part of a legacy array formula or a data table.</exception>
    public void DeleteRows(int row, int count)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        CheckCount(row, count, SpreadsheetGrid.MaxRows);
        ApplyStructureEdit(new WorksheetStructureEdit(IsColumns: false, row, count, IsInsert: false));
    }

    /// <summary>
    /// Inserts empty columns (FR-CHM-278), as <see cref="InsertRows(int, int)"/> inserts rows: the cells, column styles and hidden flags from
    /// <paramref name="column"/> on move right and every reference moves with them. A table that the insertion falls inside gains a column for each
    /// inserted one, named <c>ColumnN</c> with the smallest free N, which its header cell takes.
    /// </summary>
    /// <param name="column">The zero-based column before which the columns are inserted, from 0 to 16,383.</param>
    /// <param name="count">The number of columns, at least 1; <paramref name="column"/> plus <paramref name="count"/> is at most 16,384.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid, or <paramref name="count"/> is less than 1 or reaches past it.</exception>
    /// <exception cref="InvalidOperationException">A cell with a value, a formula or a format would be pushed off the grid, or the insertion would split a legacy array formula or a data table.</exception>
    public void InsertColumns(int column, int count)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        CheckCount(column, count, SpreadsheetGrid.MaxColumns);
        ApplyStructureEdit(new WorksheetStructureEdit(IsColumns: true, column, count, IsInsert: true));
    }

    /// <summary>
    /// Deletes columns (FR-CHM-278), as <see cref="DeleteRows(int, int)"/> deletes rows. A table loses the names of its deleted columns.
    /// </summary>
    /// <param name="column">The zero-based first column to delete, from 0 to 16,383.</param>
    /// <param name="count">The number of columns, at least 1; <paramref name="column"/> plus <paramref name="count"/> is at most 16,384.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid, or <paramref name="count"/> is less than 1 or reaches past it.</exception>
    /// <exception cref="InvalidOperationException">The deletion would remove part of a legacy array formula or a data table.</exception>
    public void DeleteColumns(int column, int count)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        CheckCount(column, count, SpreadsheetGrid.MaxColumns);
        ApplyStructureEdit(new WorksheetStructureEdit(IsColumns: true, column, count, IsInsert: false));
    }

    /// <summary>Gives the tables of the worksheet the new name of the worksheet in their ranges, after a rename.</summary>
    /// <param name="oldName">The name that the worksheet had.</param>
    internal void RenameTables(string oldName)
    {
        for (int i = 0; i < _tables.Count; i++)
        {
            SpreadsheetTable table = _tables[i];
            CellRange range = table.Range;
            if (string.Equals(range.Start.Sheet, oldName, StringComparison.Ordinal) || string.Equals(range.End.Sheet, oldName, StringComparison.Ordinal))
            {
                var renamed = new CellRange(range.Start with { Sheet = _name }, range.End with { Sheet = _name });
                _tables[i] = new SpreadsheetTable(table.Name, table.DisplayName, renamed, table.HeaderRowCount, table.TotalsRowCount, table.Columns);
            }
        }
    }

    private static void CheckCount(int index, int count, int limit)
    {
        if (count < 1 || (long)index + count > limit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(count),
                count,
                string.Create(CultureInfo.InvariantCulture, $"The count must be at least 1, and the index plus the count at most {limit}."));
        }
    }

    // The span of a cell record's formula range along the axis of an edit.
    private static (int First, int Last) SpanOf(GridRange range, WorksheetStructureEdit edit)
    {
        return edit.IsColumns ? (range.FirstColumn, range.LastColumn) : (range.FirstRow, range.LastRow);
    }

    private void ApplyStructureEdit(WorksheetStructureEdit edit)
    {
        Workbook.ThrowIfReadOnly();
        // Every formula of the workbook is rewritten, so every worksheet is read first; nothing changes until every check passed.
        Workbook.EnsureAllLoaded();
        StoredCell[] cells = _store.GetOrdered();
        CheckStructureEdit(cells, edit);

        var rewriter = ReferenceRewriter.ForStructure(this, edit);
        var changedCells = new List<RewrittenCell>();
        var changedNames = new List<(DefinedName Old, DefinedName New)>();
        rewriter.RewriteWorkbook(changedCells, changedNames);

        MoveCells(edit);
        MoveProperties(edit);
        MoveTables(edit);
        Workbook.CompleteRewrite(rewriter, changedCells, changedNames);
    }

    // Excel refuses an edit that pushes cells off the grid or that changes part of an array formula or a data table.
    private static void CheckStructureEdit(StoredCell[] cells, WorksheetStructureEdit edit)
    {
        int end = edit.Index + edit.Count - 1;
        foreach (StoredCell cell in cells)
        {
            int index = edit.IsColumns ? cell.Column : cell.Row;
            if (edit.IsInsert && index >= edit.Limit - edit.Count)
            {
                throw new InvalidOperationException(
                    "The insertion would push the cell " + WorkbookCellName(cell.Row, cell.Column) + " off the grid; delete or move the cells at the edge first.");
            }

            if (cell.Record.FormulaDetails is not { Range: { } range } details
                || !(details.Kind == CellFormulaKind.DataTable || (details.Kind == CellFormulaKind.Array && !details.IsDynamicArray)))
            {
                continue;
            }

            (int first, int last) = SpanOf(range, edit);
            bool partial = edit.IsInsert
                ? edit.Index > first && edit.Index <= last
                : edit.Index <= last && end >= first && !(edit.Index <= first && end >= last);
            if (partial)
            {
                throw new InvalidOperationException(
                    "The edit would change part of the array formula or data table at " + WorkbookCellName(cell.Row, cell.Column) + "; an array is changed as a whole.");
            }
        }
    }

    private static string WorkbookCellName(int row, int column)
    {
        return CellReferenceFormatter.ColumnName(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    // The cells move or go; the ranges of arrays, data tables and spills move with them.
    private void MoveCells(WorksheetStructureEdit edit)
    {
        StoredCell[] cells = _store.GetOrdered();
        _store.Clear();
        foreach (StoredCell cell in cells)
        {
            int row = cell.Row;
            int column = cell.Column;
            int moved = edit.Map(edit.IsColumns ? column : row);
            if (moved < 0)
            {
                continue;
            }

            if (edit.IsColumns)
            {
                column = moved;
            }
            else
            {
                row = moved;
            }

            CellRecord record = cell.Record;
            if (record.FormulaDetails is { Range: { } range } details)
            {
                GridRange movedRange = range;
                if (edit.TryMapRange(ref movedRange) && movedRange != range)
                {
                    record.FormulaDetails = new CellFormulaDetails
                    {
                        Kind = details.Kind,
                        CalculateAlways = details.CalculateAlways,
                        SharedIndex = details.SharedIndex,
                        Range = movedRange,
                        MetadataIndex = details.MetadataIndex,
                        IsDynamicArray = details.IsDynamicArray,
                        IsDynamicEntry = details.IsDynamicEntry,
                        OtherAttributes = details.OtherAttributes,
                    };
                }
            }

            _store.Put(row, column, in record);
        }
    }

    // Row styles and hidden rows on a row edit, column styles and hidden columns on a column edit; merged ranges on both, as the writer moves them.
    private void MoveProperties(WorksheetStructureEdit edit)
    {
        MoveMergedRanges(edit);
        MoveSet(edit.IsColumns ? _hiddenColumns : _hiddenRows, edit);
        if (!edit.IsColumns)
        {
            if (_rowStyles.Count > 0)
            {
                var styles = new List<KeyValuePair<int, int>>(_rowStyles);
                _rowStyles.Clear();
                foreach (KeyValuePair<int, int> style in styles)
                {
                    int moved = edit.Map(style.Key);
                    if (moved >= 0)
                    {
                        _rowStyles[moved] = style.Value;
                    }
                }
            }

            return;
        }

        for (int i = _columnStyles.Count - 1; i >= 0; i--)
        {
            ColumnStyleSpan span = _columnStyles[i];
            int first = span.FirstColumn;
            int last = span.LastColumn;
            if (edit.TryMapSpan(ref first, ref last))
            {
                _columnStyles[i] = span with { FirstColumn = first, LastColumn = last };
            }
            else
            {
                _columnStyles.RemoveAt(i);
            }
        }
    }

    private static void MoveSet(HashSet<int> set, WorksheetStructureEdit edit)
    {
        if (set.Count == 0)
        {
            return;
        }

        int[] items = [.. set];
        set.Clear();
        foreach (int item in items)
        {
            int moved = edit.Map(item);
            if (moved >= 0)
            {
                _ = set.Add(moved);
            }
        }
    }

    // Table ranges move, grow and shrink as ranges do; a table whose cells all go is removed.
    private void MoveTables(WorksheetStructureEdit edit)
    {
        bool changed = false;
        for (int i = _tables.Count - 1; i >= 0; i--)
        {
            SpreadsheetTable table = _tables[i];
            SpreadsheetTable? moved = MoveTable(table, edit);
            if (moved is null)
            {
                _tables.RemoveAt(i);
                changed = true;
            }
            else if (!ReferenceEquals(moved, table))
            {
                _tables[i] = moved;
                changed = true;
            }
        }

        if (changed)
        {
            Workbook.Source?.Changes?.MarkTablesChanged(this);
        }
    }

    private SpreadsheetTable? MoveTable(SpreadsheetTable table, WorksheetStructureEdit edit)
    {
        CellRange range = table.Range;
        var grid = new GridRange(range.Start.Row, range.Start.Column, range.End.Row, range.End.Column);
        GridRange moved = grid;
        if (!edit.TryMapRange(ref moved))
        {
            return null;
        }

        int headerRows = table.HeaderRowCount;
        int totalsRows = table.TotalsRowCount;
        List<string> columns = [.. table.Columns];
        if (!edit.IsColumns)
        {
            // A deleted header row or totals row takes the role with it.
            if (headerRows == 1 && edit.Map(grid.FirstRow) < 0)
            {
                headerRows = 0;
            }

            if (totalsRows == 1 && edit.Map(grid.LastRow) < 0)
            {
                totalsRows = 0;
            }
        }
        else if (edit.IsInsert)
        {
            if (edit.Index > grid.FirstColumn && edit.Index <= grid.LastColumn)
            {
                int position = Math.Min(edit.Index - grid.FirstColumn, columns.Count);
                for (int k = 0; k < edit.Count; k++)
                {
                    string name = FreeColumnName(columns);
                    columns.Insert(position + k, name);
                    if (headerRows == 1)
                    {
                        // The header cell names the new column, as Excel writes it; the cells have moved, so the inserted ones are empty.
                        _store.SetValue(grid.FirstRow, edit.Index + k, CellValue.FromText(name));
                    }
                }
            }
        }
        else
        {
            for (int k = Math.Min(columns.Count, grid.LastColumn - grid.FirstColumn + 1) - 1; k >= 0; k--)
            {
                if (edit.Map(grid.FirstColumn + k) < 0)
                {
                    columns.RemoveAt(k);
                }
            }
        }

        if (moved == grid && headerRows == table.HeaderRowCount && totalsRows == table.TotalsRowCount && columns.Count == table.Columns.Count)
        {
            return table;
        }

        var newRange = new CellRange(
            range.Start with { Row = moved.FirstRow, Column = moved.FirstColumn },
            range.End with { Row = moved.LastRow, Column = moved.LastColumn });
        return new SpreadsheetTable(table.Name, table.DisplayName, newRange, headerRows, totalsRows, columns);
    }

    private static string FreeColumnName(List<string> columns)
    {
        for (int n = 1; ; n++)
        {
            string candidate = "Column" + n.ToString(CultureInfo.InvariantCulture);
            if (!columns.Exists(name => string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                return candidate;
            }
        }
    }
}
