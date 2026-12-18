// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// One worksheet of a <see cref="ChartWorkbook"/> (spec 16 section 3.15). Rows and columns are zero-based: the grid has the rows 0 to 1,048,575
/// and the columns 0 to 16,383, which are A1 rows 1 to 1,048,576 and columns A to XFD.
/// </summary>
/// <remarks>
/// <para>
/// The storage is sparse: a cell takes room only when it holds a value, a formula or a number format, so the size of a worksheet follows the
/// number of cells that were set and not the area they cover. Hidden rows and columns are sparse in the same way. Chart sheets, dialog sheets
/// and macro sheets of a workbook package are not worksheets of the model (FR-CHM-271). Workbooks are not safe for concurrent use.
/// </para>
/// </remarks>
public sealed partial class Worksheet
{
    private readonly CellStore _store = new();
    private readonly List<SpreadsheetTable> _tables = [];
    private readonly HashSet<int> _hiddenRows = [];
    private readonly HashSet<int> _hiddenColumns = [];
    private readonly ReadOnlyCollection<SpreadsheetTable> _tablesView;

    internal Worksheet(ChartWorkbook workbook, int index, string name)
    {
        Workbook = workbook;
        Index = index;
        Name = name;
        _tablesView = new ReadOnlyCollection<SpreadsheetTable>(_tables);
    }

    /// <summary>
    /// Gets the name of the worksheet. The rules of the name, and changing it, come with the editing of spec 16 FR-CHM-277.
    /// </summary>
    public string Name { get; internal set; }

    /// <summary>Gets the zero-based position of the worksheet in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    public int Index { get; }

    /// <summary>Gets the tables of the worksheet in the order of the workbook package.</summary>
    public IReadOnlyList<SpreadsheetTable> Tables => _tablesView;

    /// <summary>
    /// Gets the bounds of the cells that hold a value, a formula or a number format, with this worksheet's name as the qualifier of both corners,
    /// or <see langword="null"/> when no cell does.
    /// </summary>
    public CellRange? UsedRange
    {
        get
        {
            if (!Store.TryGetBounds(out int firstRow, out int firstColumn, out int lastRow, out int lastColumn))
            {
                return null;
            }

            return new CellRange(
                new CellReference(firstRow, firstColumn, RowAbsolute: false, ColumnAbsolute: false, Name),
                new CellReference(lastRow, lastColumn, RowAbsolute: false, ColumnAbsolute: false, Name));
        }
    }

    internal ChartWorkbook Workbook { get; }

    /// <summary>Gets the cells of the worksheet. A worksheet that was read from a package is parsed here, on the first access (FR-CHM-270).</summary>
    internal CellStore Store
    {
        get
        {
            EnsureLoaded();
            return _store;
        }
    }

    /// <summary>Gets a handle on one cell. The handle allocates no storage, so any cell of the grid can be asked for.</summary>
    /// <param name="row">The zero-based row, from 0 to 1,048,575.</param>
    /// <param name="column">The zero-based column, from 0 to 16,383.</param>
    /// <returns>The cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    public Cell this[int row, int column]
    {
        get
        {
            SpreadsheetGrid.CheckRow(row, nameof(row));
            SpreadsheetGrid.CheckColumn(column, nameof(column));
            return new Cell(this, row, column);
        }
    }

    /// <summary>Tells whether a row is hidden (<c>row@hidden</c>, which Excel also sets for rows hidden by a filter or a collapsed outline).</summary>
    /// <param name="row">The zero-based row, from 0 to 1,048,575.</param>
    /// <returns><see langword="true"/> when the row is hidden.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside the grid.</exception>
    public bool IsRowHidden(int row)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        EnsureLoaded();
        return _hiddenRows.Contains(row);
    }

    /// <summary>Tells whether a column is hidden (<c>col@hidden</c>).</summary>
    /// <param name="column">The zero-based column, from 0 to 16,383.</param>
    /// <returns><see langword="true"/> when the column is hidden.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    public bool IsColumnHidden(int column)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        EnsureLoaded();
        return _hiddenColumns.Contains(column);
    }

    internal void AddTable(SpreadsheetTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _tables.Add(table);
    }

    internal void SetRowHidden(int row, bool hidden)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        EnsureLoaded();
        if (hidden)
        {
            _hiddenRows.Add(row);
        }
        else
        {
            _hiddenRows.Remove(row);
        }
    }

    internal void SetColumnHidden(int column, bool hidden)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        EnsureLoaded();
        if (hidden)
        {
            _hiddenColumns.Add(column);
        }
        else
        {
            _hiddenColumns.Remove(column);
        }
    }
}
