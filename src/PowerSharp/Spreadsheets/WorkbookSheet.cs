// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Whether a sheet of a workbook is shown.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SheetVisibility>))]
public enum SheetVisibility
{
    /// <summary>The sheet is shown.</summary>
    [JsonStringEnumMemberName("visible")]
    Visible = 0,

    /// <summary>The sheet is hidden and listed for the user to show it.</summary>
    [JsonStringEnumMemberName("hidden")]
    Hidden = 1,

    /// <summary>The sheet is hidden and not listed; only a macro shows it.</summary>
    [JsonStringEnumMemberName("veryHidden")]
    VeryHidden = 2,
}

/// <summary>What a sheet of a workbook is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorksheetKind>))]
public enum WorksheetKind
{
    /// <summary>A sheet of cells.</summary>
    [JsonStringEnumMemberName("worksheet")]
    Worksheet = 0,

    /// <summary>A sheet that is one chart.</summary>
    [JsonStringEnumMemberName("chartSheet")]
    ChartSheet = 1,
}

/// <summary>A worksheet or chart sheet of a <see cref="Workbook"/> that is opened to be read.</summary>
public sealed class WorkbookSheet
{
    private readonly Workbook _workbook;
    private readonly WorkbookSheetEntry? _entry;
    private SheetAxis? _rows;
    private SheetAxis? _columns;
    private Dictionary<int, StoredCell>? _sharedFormulas;
    private IReadOnlyList<WorkbookChart>? _charts;

    internal WorkbookSheet(Workbook workbook, int index, WorkbookSheetEntry? entry, Worksheet? cells)
    {
        _workbook = workbook;
        _entry = entry;
        Index = index;
        Cells = cells;
        Name = entry?.Name ?? cells?.Name ?? string.Empty;
        Kind = cells is null ? WorksheetKind.ChartSheet : WorksheetKind.Worksheet;
        Visibility = entry?.State switch
        {
            WorkbookSheetState.Hidden => SheetVisibility.Hidden,
            WorkbookSheetState.VeryHidden => SheetVisibility.VeryHidden,
            _ => SheetVisibility.Visible,
        };
    }

    /// <summary>Gets the name of the sheet.</summary>
    public string Name { get; }

    /// <summary>Gets the zero-based position in <see cref="Workbook.Worksheets"/>.</summary>
    public int Index { get; }

    /// <summary>Gets a value that tells whether the sheet is shown.</summary>
    public SheetVisibility Visibility { get; }

    /// <summary>Gets what the sheet is.</summary>
    public WorksheetKind Kind { get; }

    /// <summary>Gets the first cell of the rectangle that holds every cell with a value, a formula or a format, or <see langword="null"/> when there is none.</summary>
    public CellAddress? UsedRangeStart => _workbook.Read(() => Cells?.UsedRange is { } used ? new CellAddress(used.Start.Row, used.Start.Column) : (CellAddress?)null);

    /// <summary>Gets the last cell of the rectangle that holds every cell with a value, a formula or a format, or <see langword="null"/> when there is none.</summary>
    public CellAddress? UsedRangeEnd => _workbook.Read(() => Cells?.UsedRange is { } used ? new CellAddress(used.End.Row, used.End.Column) : (CellAddress?)null);

    /// <summary>Gets the charts of the sheet in the order of its drawing; a chart sheet has one.</summary>
    public IReadOnlyList<WorkbookChartInfo> Charts => _workbook.Read(() => ReadCharts().Select(static chart => chart.Info).ToArray().AsReadOnly());

    /// <summary>Gets the merged ranges in the order of the file. Such a range shows the value of its first cell.</summary>
    public IReadOnlyList<CellRange> MergedRanges => _workbook.Read(() => (Cells?.MergedRanges ?? [])
        .Select(range => new CellRange(new CellReference(range.FirstRow, range.FirstColumn, false, false, Name), new CellReference(range.LastRow, range.LastColumn, false, false, Name)))
        .ToArray().AsReadOnly());

    /// <summary>Gets the cells in the model, or <see langword="null"/> for a chart sheet.</summary>
    internal Worksheet? Cells { get; }

    /// <summary>Gets the entry of the sheet in the package, or <see langword="null"/> for the sheet of a CSV source.</summary>
    internal WorkbookSheetEntry? Entry => _entry;

    /// <summary>Gets the sizes and the hidden state of the rows. Read it inside <see cref="Workbook.Read{T}"/>.</summary>
    internal SheetAxis Rows => _rows ??= SheetAxis.OfRows(Cells);

    /// <summary>Gets the sizes and the hidden state of the columns. Read it inside <see cref="Workbook.Read{T}"/>.</summary>
    internal SheetAxis Columns => _columns ??= SheetAxis.OfColumns(Cells, _workbook.DigitWidth);

    /// <summary>Gets a cell.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The cell; one with an empty value when the worksheet has nothing there.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside of the grid.</exception>
    public WorkbookCell GetCell(int row, int column)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        return _workbook.Read(() => _workbook.ReadCell(this, row, column, NumberFormatCulture.Invariant));
    }

    /// <summary>Gets a cell.</summary>
    /// <param name="a1">The address as A1 text, such as <c>B3</c>; <c>$</c> signs are allowed.</param>
    /// <returns>The cell; one with an empty value when the worksheet has nothing there.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="a1"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="a1"/> is not the address of a cell of this worksheet.</exception>
    public WorkbookCell GetCell(string a1)
    {
        ArgumentNullException.ThrowIfNull(a1);
        WorkbookCell cell = _workbook.GetCell(a1, this);
        return string.Equals(cell.Sheet, Name, StringComparison.OrdinalIgnoreCase)
            ? cell
            : throw new ArgumentException("The reference is to a cell of another worksheet.", nameof(a1));
    }

    /// <summary>Gets the width of a column when it is shown.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The width, which <see cref="WorkbookOpenOptions.MaximumDigitWidth"/> has a part in.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside of the grid.</exception>
    public Length GetColumnWidth(int column)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        return _workbook.Read(() => Columns[column].Size);
    }

    /// <summary>Gets the height of a row when it is shown.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <returns>The height.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside of the grid.</exception>
    public Length GetRowHeight(int row)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        return _workbook.Read(() => Rows[row].Size);
    }

    /// <summary>Tells whether a row is hidden: by somebody, by a collapsed outline or by a filter.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <returns><see langword="true"/> when the row is hidden.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside of the grid.</exception>
    public bool IsRowHidden(int row)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        return _workbook.Read(() => Rows[row].Hidden);
    }

    /// <summary>Tells whether a column is hidden: by somebody or by a collapsed outline.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the column is hidden.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside of the grid.</exception>
    public bool IsColumnHidden(int column)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        return _workbook.Read(() => Columns[column].Hidden);
    }

    /// <summary>Gets the name of the sheet.</summary>
    /// <returns>The name.</returns>
    public override string ToString()
    {
        return Name;
    }

    /// <summary>Gets the charts with their parts. Read it inside <see cref="Workbook.Read{T}"/>.</summary>
    internal IReadOnlyList<WorkbookChart> ReadCharts()
    {
        return _charts ??= WorkbookDrawings.Read(_workbook, this);
    }

    /// <summary>Gets the formula of a cell as the file stores it; that of a member of a shared formula is the formula of the group, moved to the cell.</summary>
    internal string? FormulaOf(int row, int column, in CellRecord record)
    {
        if (record.Formula is { } own)
        {
            return own;
        }

        if (record.FormulaDetails is not { Kind: CellFormulaKind.Shared, SharedIndex: { } group })
        {
            return null;
        }

        if (_sharedFormulas is null)
        {
            _sharedFormulas = [];
            foreach (StoredCell cell in Cells!.Store.GetOrdered())
            {
                if (cell.Record is { Formula: not null, FormulaDetails: { IsSharedAnchor: true, SharedIndex: { } index } })
                {
                    _ = _sharedFormulas.TryAdd(index, cell);
                }
            }
        }

        return _sharedFormulas.TryGetValue(group, out StoredCell anchor)
            ? FormulaReferenceShifter.Shift(anchor.Record.Formula!, row - anchor.Row, column - anchor.Column)
            : null;
    }

    /// <summary>Gets the index of the cell format of a cell: its own, else that of its row, else that of its column.</summary>
    internal int StyleOf(int row, int column)
    {
        if (Cells is null)
        {
            return 0;
        }

        if (Cells.Store.TryGet(row, column, out CellRecord record))
        {
            return record.StyleIndex;
        }

        if (Cells.RowStyles.TryGetValue(row, out int style))
        {
            return style;
        }

        foreach (ColumnStyleSpan span in Cells.ColumnStyles)
        {
            if (column >= span.FirstColumn && column <= span.LastColumn)
            {
                return span.Style;
            }
        }

        return 0;
    }
}
