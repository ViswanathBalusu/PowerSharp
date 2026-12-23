// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PowerSharp.Spreadsheet;

/// <summary>What a worksheet stores for one cell that is not blank and unformatted.</summary>
/// <remarks>
/// The value, which is the cached value of a formula cell, the formula text, the number format, and what the workbook reader found that the
/// model does not expose: the style index (<c>c@s</c>), the shared-string entry and the details of a formula. A record that holds none of them
/// is removed.
/// </remarks>
internal struct CellRecord
{
    /// <summary>The value, or the cached value of a formula cell.</summary>
    internal CellValue Value;

    /// <summary>The formula text in A1 notation without the leading <c>=</c>, or <see langword="null"/>.</summary>
    internal string? Formula;

    /// <summary>The number-format code, or <see langword="null"/> for <c>General</c>.</summary>
    internal string? NumberFormat;

    /// <summary>The built-in number-format ID that goes with <see cref="NumberFormat"/>, or <see langword="null"/> when the code is custom.</summary>
    internal int? BuiltInNumberFormatId;

    /// <summary>The <c>c@s</c> index into <c>x:cellXfs</c> as the file wrote it; 0 when absent. The styles reader resolves the number format from it (FR-CHM-274).</summary>
    internal int StyleIndex;

    /// <summary>One more than the index of the shared-string entry that the value came from, or 0 when it did not come from one, so that rich runs can be found again.</summary>
    internal int SharedStringIndexPlusOne;

    /// <summary>What the cell says about its formula beyond its text, or <see langword="null"/> for a plain constant or a plain formula.</summary>
    internal CellFormulaDetails? FormulaDetails;

    /// <summary>Gets a value that tells whether the record holds nothing and so need not be stored.</summary>
    internal readonly bool IsEmpty => Value.Kind == CellValueKind.Empty && Formula is null && NumberFormat is null && StyleIndex == 0 && FormulaDetails is null;
}

/// <summary>One stored cell: its position and its record. The package writer reads the cells of a worksheet in this form (spec 16 SR-CHM-123).</summary>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
/// <param name="Record">What the worksheet stores for the cell.</param>
internal readonly record struct StoredCell(int Row, int Column, CellRecord Record);

/// <summary>
/// The sparse storage of the cells of one worksheet (spec 16 section 3.15): a cell takes room only when it has a value, a formula or a number
/// format, so a worksheet that sets one cell at XFD1048576 holds one record, and the handles that <see cref="Cell"/> hands out take none.
/// </summary>
/// <remarks>
/// <para>
/// The store knows nothing of the workbook, of formulas or of formats beyond what a record holds; checking of values, parsing and the limits of
/// <see cref="ChartWorkbookOptions"/> belong to the callers. It is not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class CellStore
{
    private readonly Dictionary<long, CellRecord> _records = [];
    private int _minRow = int.MaxValue;
    private int _maxRow = -1;
    private int _minColumn = int.MaxValue;
    private int _maxColumn = -1;
    private bool _boundsStale;
    private List<GridRange>? _pendingRanges;

    /// <summary>Gets the number of cells that take room.</summary>
    internal int Count => _records.Count;

    /// <summary>
    /// Gets the spill ranges that a recalculation is filling and has not committed yet: their cells count as used, so that the functions that clip a
    /// reference to the used range, or scan the stored cells, see the pending values of a spill (spec 16 section 6.12.8).
    /// </summary>
    internal IReadOnlyList<GridRange> PendingRanges => (IReadOnlyList<GridRange>?)_pendingRanges ?? [];

    /// <summary>Adds a spill range that a recalculation is filling; <see cref="ClearPendingRanges"/> removes them all when it ends.</summary>
    /// <param name="range">The range.</param>
    internal void AddPendingRange(GridRange range)
    {
        (_pendingRanges ??= []).Add(range);
    }

    /// <summary>Removes the spill ranges of <see cref="AddPendingRange"/>.</summary>
    internal void ClearPendingRanges()
    {
        _pendingRanges = null;
    }

    /// <summary>Gets the bounds of the stored cells and of the <see cref="PendingRanges"/>.</summary>
    /// <param name="firstRow">The first row that holds a cell.</param>
    /// <param name="firstColumn">The first column that holds a cell.</param>
    /// <param name="lastRow">The last row that holds a cell.</param>
    /// <param name="lastColumn">The last column that holds a cell.</param>
    /// <returns><see langword="false"/> when the store is empty.</returns>
    internal bool TryGetBounds(out int firstRow, out int firstColumn, out int lastRow, out int lastColumn)
    {
        if (_boundsStale)
        {
            RecomputeBounds();
        }

        firstRow = _minRow;
        firstColumn = _minColumn;
        lastRow = _maxRow;
        lastColumn = _maxColumn;
        if (_pendingRanges is not null)
        {
            foreach (GridRange range in _pendingRanges)
            {
                firstRow = Math.Min(firstRow, range.FirstRow);
                firstColumn = Math.Min(firstColumn, range.FirstColumn);
                lastRow = Math.Max(lastRow, range.LastRow);
                lastColumn = Math.Max(lastColumn, range.LastColumn);
            }

            return _records.Count > 0 || _pendingRanges.Count > 0;
        }

        return _records.Count > 0;
    }

    /// <summary>Lists the stored cells in row-major order: by row, then by column (SR-CHM-123, SR-CHM-125).</summary>
    /// <returns>A new array that holds every stored cell; the order does not depend on the order in which the cells were set.</returns>
    internal StoredCell[] GetOrdered()
    {
        long[] keys = new long[_records.Count];
        _records.Keys.CopyTo(keys, 0);
        Array.Sort(keys);
        var cells = new StoredCell[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            long key = keys[i];
            cells[i] = new StoredCell((int)(key / SpreadsheetGrid.MaxColumns), (int)(key % SpreadsheetGrid.MaxColumns), _records[key]);
        }

        return cells;
    }

    /// <summary>Reads what is stored for a cell.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="record">The record, or <c>default</c> when nothing is stored.</param>
    /// <returns><see langword="true"/> when a record is stored.</returns>
    internal bool TryGet(int row, int column, out CellRecord record)
    {
        return _records.TryGetValue(KeyOf(row, column), out record);
    }

    /// <summary>Sets the value of a cell and keeps its formula and format. An empty value on a cell that holds nothing else removes the cell.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="value">The value.</param>
    internal void SetValue(int row, int column, CellValue value)
    {
        Update(row, column, static (ref CellRecord record, CellValue state) => record.Value = state, value);
    }

    /// <summary>Sets the formula of a cell and keeps its value as the cached value. <see langword="null"/> removes the formula.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="formula">The formula without <c>=</c>, or <see langword="null"/>.</param>
    internal void SetFormula(int row, int column, string? formula)
    {
        Update(row, column, static (ref CellRecord record, string? state) => record.Formula = state, formula);
    }

    /// <summary>Sets the number format of a cell. <see langword="null"/> or <c>General</c> without an ID is the default and is not stored.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="code">The format code, or <see langword="null"/> for <c>General</c>.</param>
    /// <param name="builtInId">The built-in ID of the code, or <see langword="null"/> when it is custom.</param>
    internal void SetNumberFormat(int row, int column, string? code, int? builtInId)
    {
        bool isDefault = code is null || (string.Equals(code, "General", StringComparison.Ordinal) && (builtInId is null or 0));
        Update(
            row,
            column,
            static (ref CellRecord record, (string? Code, int? Id) state) =>
            {
                record.NumberFormat = state.Code;
                record.BuiltInNumberFormatId = state.Id;
            },
            isDefault ? ((string?)null, (int?)null) : (code, builtInId));
    }

    /// <summary>Stores a whole record, replacing what the cell held. An empty record removes the cell. The workbook reader uses it.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="record">The record.</param>
    internal void Put(int row, int column, in CellRecord record)
    {
        if (record.IsEmpty)
        {
            Remove(row, column);
            return;
        }

        ref CellRecord slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_records, KeyOf(row, column), out bool exists);
        slot = record;
        if (!exists)
        {
            _minRow = Math.Min(_minRow, row);
            _maxRow = Math.Max(_maxRow, row);
            _minColumn = Math.Min(_minColumn, column);
            _maxColumn = Math.Max(_maxColumn, column);
        }
    }

    /// <summary>Removes a cell: its value, formula and format.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the cell took room.</returns>
    internal bool Remove(int row, int column)
    {
        bool removed = _records.Remove(KeyOf(row, column));
        if (removed)
        {
            _boundsStale = true;
        }

        return removed;
    }

    /// <summary>Copies the records, for <see cref="SetRecords"/>.</summary>
    /// <returns>The copy.</returns>
    internal Dictionary<long, CellRecord> CopyRecords()
    {
        return new Dictionary<long, CellRecord>(_records);
    }

    /// <summary>Replaces every cell.</summary>
    /// <param name="records">The records of <see cref="CopyRecords"/>, which are copied, or <see langword="null"/> for none.</param>
    internal void SetRecords(Dictionary<long, CellRecord>? records)
    {
        Clear();
        ClearPendingRanges();
        foreach ((long key, CellRecord record) in records ?? [])
        {
            _records.Add(key, record);
        }

        _boundsStale = true;
    }

    /// <summary>Removes every cell.</summary>
    internal void Clear()
    {
        _records.Clear();
        _minRow = int.MaxValue;
        _maxRow = -1;
        _minColumn = int.MaxValue;
        _maxColumn = -1;
        _boundsStale = false;
    }

    private delegate void Mutation<TState>(ref CellRecord record, TState state);

    private static long KeyOf(int row, int column)
    {
        return ((long)row * SpreadsheetGrid.MaxColumns) + column;
    }

    private void Update<TState>(int row, int column, Mutation<TState> mutation, TState state)
    {
        long key = KeyOf(row, column);
        ref CellRecord record = ref CollectionsMarshal.GetValueRefOrAddDefault(_records, key, out bool exists);
        mutation(ref record, state);
        if (record.IsEmpty)
        {
            _records.Remove(key);
            if (exists)
            {
                _boundsStale = true;
            }

            return;
        }

        if (!exists)
        {
            _minRow = Math.Min(_minRow, row);
            _maxRow = Math.Max(_maxRow, row);
            _minColumn = Math.Min(_minColumn, column);
            _maxColumn = Math.Max(_maxColumn, column);
        }
    }

    private void RecomputeBounds()
    {
        _minRow = int.MaxValue;
        _maxRow = -1;
        _minColumn = int.MaxValue;
        _maxColumn = -1;
        foreach (long key in _records.Keys)
        {
            int row = (int)(key / SpreadsheetGrid.MaxColumns);
            int column = (int)(key % SpreadsheetGrid.MaxColumns);
            _minRow = Math.Min(_minRow, row);
            _maxRow = Math.Max(_maxRow, row);
            _minColumn = Math.Min(_minColumn, column);
            _maxColumn = Math.Max(_maxColumn, column);
        }

        _boundsStale = false;
    }
}
