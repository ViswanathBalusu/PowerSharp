// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// A handle on one cell of a worksheet (spec 16 section 3.15). Row and column are zero-based. The handle takes no room in the worksheet: the
/// worksheet allocates storage for the cell only when a value, a formula or a number format is set, so any cell of the grid can be asked for
/// at no cost and a cell that was never set reads as empty with the number format <c>General</c>.
/// </summary>
/// <remarks>
/// <para>
/// Two handles are equal when they address the same cell of the same worksheet, so a handle can be kept as a key. A handle does not follow its
/// cell when rows or columns are inserted or deleted above or to the left of it. The members that change a cell (<c>SetValue</c>,
/// <c>SetFormula</c>, <c>SetNumberFormat</c>), <c>Calculate</c> and <c>Explain</c> come with the editing and calculation of spec 16 sections 3.15,
/// 6.11 and 6.12. Workbooks are not safe for concurrent use.
/// </para>
/// </remarks>
public sealed partial class Cell : IEquatable<Cell>
{
    /// <summary>The code and ID of the default number format.</summary>
    private const string GeneralCode = "General";

    internal Cell(Worksheet worksheet, int row, int column)
    {
        Worksheet = worksheet;
        Row = row;
        Column = column;
    }

    /// <summary>Gets the worksheet that holds the cell.</summary>
    public Worksheet Worksheet { get; }

    /// <summary>Gets the zero-based row of the cell.</summary>
    public int Row { get; }

    /// <summary>Gets the zero-based column of the cell.</summary>
    public int Column { get; }

    /// <summary>
    /// Gets the value of the cell: the empty value when nothing was set, and for a formula cell the cached value, which a recalculation replaces. A
    /// formula cell without a cached value is evaluated when it is first read and the value is committed, except in
    /// <see cref="CalculationMode.Manual"/>, where it reads as empty (spec 16 section 6.12.1).
    /// </summary>
    public CellValue Value => Worksheet.Store.TryGet(Row, Column, out CellRecord record) ? Worksheet.Workbook.Calculation.ReadValue(Worksheet, Row, Column, in record) : default;

    /// <summary>
    /// Gets the formula of the cell in A1 notation without the leading <c>=</c>, or <see langword="null"/> when the cell holds no formula. The
    /// future-function prefixes <c>_xlfn.</c>, <c>_xlfn._xlws.</c> and <c>_xlpm.</c> of the file are not shown (FR-CHM-300): the formula of a cell that
    /// the file stores as <c>_xlfn.CONCAT(A1,B1)</c> reads <c>CONCAT(A1,B1)</c>, and the writer adds the prefixes again.
    /// </summary>
    public string? Formula => Worksheet.Store.TryGet(Row, Column, out CellRecord record) && record.Formula is { } stored ? FutureFunctionPrefixes.ToApiText(stored) : null;

    /// <summary>
    /// Gets the formula of the cell in R1C1 notation relative to the cell, or <see langword="null"/> when the cell holds no formula or the formula
    /// text does not tokenize (FR-CHM-314): <c>R2C3</c> is absolute, <c>R[-1]C[2]</c> relative, <c>RC</c> the cell itself, and <c>R</c>, <c>C</c>,
    /// <c>R2</c> and <c>C[1]</c> are whole rows and columns; worksheet prefixes are as in A1. Workbook files always store A1 text.
    /// </summary>
    public string? FormulaR1C1 => Formula is { } a1 && R1C1Formatter.TryFormat(a1, Row, Column, Worksheet.Workbook.Options, out string? r1c1) ? r1c1 : null;

    /// <summary>Gets the effective number-format code of the cell: <c>General</c> when none was set.</summary>
    public string NumberFormatCode => Worksheet.Store.TryGet(Row, Column, out CellRecord record) && record.NumberFormat is { } code ? code : GeneralCode;

    /// <summary>
    /// Gets the built-in number-format ID that the code of the cell has (spec 16 section 6.13): 0 for <c>General</c>, or <see langword="null"/>
    /// when the format is custom.
    /// </summary>
    public int? BuiltInNumberFormatId => Worksheet.Store.TryGet(Row, Column, out CellRecord record) && record.NumberFormat is not null ? record.BuiltInNumberFormatId : 0;

    /// <summary>Gets a value that tells whether the row or the column of the cell is hidden (FR-CHM-274).</summary>
    public bool IsHidden => Worksheet.IsRowHidden(Row) || Worksheet.IsColumnHidden(Column);

    /// <summary>
    /// Evaluates the cell and those of its precedents that are dirty or have no cached value, in every calculation mode, commits their values, marks
    /// the dependants of what changed dirty, and returns the value of the cell (spec 16 section 6.12.1). A cell without a formula returns its value.
    /// Volatile cells with a cached value keep it unless <see cref="ChartWorkbookOptions.RecalculateVolatileFunctions"/> is set. A call made while a
    /// recalculation of the workbook runs evaluates nothing and returns the stored value.
    /// </summary>
    /// <returns>The value of the cell.</returns>
    /// <exception cref="FormulaCircularReferenceException">
    /// The cell or one of the precedents evaluated is in a circular reference while <see cref="ChartWorkbookOptions.ThrowOnCircularReference"/> is
    /// <see langword="true"/>; no value changed.
    /// </exception>
    public CellValue Calculate()
    {
        WorkbookCalculation calculation = Worksheet.Workbook.Calculation;
        if (calculation.IsCalculating)
        {
            return Worksheet.Store.TryGet(Row, Column, out CellRecord record) ? record.Value : default;
        }

        return calculation.Run(() => Worksheet.Workbook.Recalculator.Calculate(Worksheet, Row, Column));
    }

    /// <summary>
    /// Explains why the cell has its value (spec 16 section 6.12.9, FR-CHM-327): evaluates the cell's formula on a snapshot of the committed values,
    /// as a recalculation would, and returns the steps in evaluation order with their text, value, the references they read, the functions they call
    /// and where an error or a kept cached value came from. Nothing in the workbook changes; the trace is the same for the same workbook and options.
    /// A cell without a formula gives one step: its value, marked as spilled when a dynamic array put it there.
    /// </summary>
    /// <param name="options">The bounds of the trace, or <see langword="null"/> for the defaults (200 steps, 32 levels, 10 range values).</param>
    /// <returns>The trace.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="EvaluationTraceOptions.MaxSteps"/> or <see cref="EvaluationTraceOptions.MaxDepth"/> is below 1, or <see cref="EvaluationTraceOptions.MaxRangeValues"/> is negative.</exception>
    public EvaluationTrace Explain(EvaluationTraceOptions? options = null)
    {
        return EvaluationTracer.Explain(this, options ?? new EvaluationTraceOptions());
    }

    /// <summary>Gets a value that tells whether another cell is the same cell of the same worksheet.</summary>
    /// <param name="other">The other handle, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both handles address the same cell.</returns>
    public bool Equals(Cell? other)
    {
        return other is not null && ReferenceEquals(Worksheet, other.Worksheet) && Row == other.Row && Column == other.Column;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as Cell);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(RuntimeHelpers.GetHashCode(Worksheet), Row, Column);
    }

    internal void StoreValue(CellValue value)
    {
        Worksheet.Store.SetValue(Row, Column, value);
    }

    internal void StoreFormula(string? formula)
    {
        Worksheet.Store.SetFormula(Row, Column, formula);
    }

    internal void StoreNumberFormat(string? code, int? builtInId)
    {
        Worksheet.Store.SetNumberFormat(Row, Column, code, builtInId);
    }

    internal void StoreClear()
    {
        Worksheet.Store.Remove(Row, Column);
    }
}
