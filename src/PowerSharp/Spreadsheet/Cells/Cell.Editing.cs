// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet;

public sealed partial class Cell
{
    /// <summary>The longest text that a cell holds, in UTF-16 code units (FR-CHM-276).</summary>
    private const int MaxTextLength = 32_767;

    /// <summary>The built-in format that Excel gives a General cell when a date is entered.</summary>
    private const int DateFormatId = 14;

    /// <summary>The built-in format that Excel gives a General cell when a date with a time of day is entered.</summary>
    private const int DateTimeFormatId = 22;

    /// <summary>The number of built-in number-format IDs that are searched for the ID of a code: 0 to 81.</summary>
    private const int BuiltInIdCount = 82;

    /// <summary>
    /// Sets the value to a number and removes the formula (FR-CHM-276). Negative zero is stored as zero.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <exception cref="UnsupportedCellValueException"><paramref name="value"/> is NaN or an infinity; the cell is unchanged.</exception>
    public void SetValue(double value)
    {
        if (!double.IsFinite(value))
        {
            ThrowUnsupported(typeof(double), "NaN and infinities are not numbers that a cell can hold");
        }

        Commit(CellValue.FromNumber(value == 0d ? 0d : value), 0);
    }

    /// <summary>Sets the value to text, or empties the cell when the text is <see langword="null"/>, and removes the formula (FR-CHM-276).</summary>
    /// <param name="value">The text, which may be empty, or <see langword="null"/> to empty the cell. The number format is kept.</param>
    /// <exception cref="UnsupportedCellValueException"><paramref name="value"/> has more than 32,767 UTF-16 code units; the cell is unchanged.</exception>
    public void SetValue(string? value)
    {
        if (value is null)
        {
            Commit(default, 0);
            return;
        }

        if (value.Length > MaxTextLength)
        {
            ThrowUnsupported(typeof(string), "text of more than 32,767 UTF-16 code units does not fit in a cell");
        }

        Commit(CellValue.FromText(value), 0);
    }

    /// <summary>Sets the value to a Boolean and removes the formula (FR-CHM-276).</summary>
    /// <param name="value">The Boolean.</param>
    public void SetValue(bool value)
    {
        Commit(CellValue.FromBoolean(value), 0);
    }

    /// <summary>
    /// Sets the value to a date and time as a serial of the date system of the workbook, using the clock components of the value without any
    /// time-zone conversion, and removes the formula (FR-CHM-276). A cell whose format is <c>General</c> gets the built-in format 14 (date), or 22
    /// when the value has a time of day, as Excel does when a date is typed.
    /// </summary>
    /// <param name="value">The date and time.</param>
    /// <exception cref="UnsupportedCellValueException"><paramref name="value"/> has no serial in the date system; the cell is unchanged.</exception>
    public void SetValue(DateTime value)
    {
        if (!TryGetSerial(value, out double serial))
        {
            ThrowUnsupported(typeof(DateTime), "the date has no serial in the date system of the workbook");
        }

        Commit(CellValue.FromNumber(serial), value.TimeOfDay == TimeSpan.Zero ? DateFormatId : DateTimeFormatId);
    }

    /// <summary>
    /// Sets the value from an object (FR-CHM-276): <see cref="double"/>, <see cref="int"/>, <see cref="long"/> and <see cref="decimal"/> as numbers,
    /// <see cref="string"/>, <see cref="bool"/>, <see cref="DateTime"/> and <see cref="DateOnly"/> as the overloads do (a <see cref="DateOnly"/> is a
    /// date with the built-in format 14 on a General cell), and <see langword="null"/> as an empty cell.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <exception cref="UnsupportedCellValueException">
    /// The value is NaN, an infinity, text over 32,767 UTF-16 code units, a date outside the date system, or of any other type; the cell is unchanged.
    /// </exception>
    public void SetValue(object? value)
    {
        switch (value)
        {
            case null:
                SetValue((string?)null);
                break;
            case double number:
                SetValue(number);
                break;
            case int integer:
                SetValue((double)integer);
                break;
            case long wide:
                SetValue((double)wide);
                break;
            case decimal exact:
                SetValue((double)exact);
                break;
            case string text:
                SetValue(text);
                break;
            case bool flag:
                SetValue(flag);
                break;
            case DateTime dateTime:
                SetValue(dateTime);
                break;
            case DateOnly date:
                if (!TryGetSerial(date, out double serial))
                {
                    ThrowUnsupported(typeof(DateOnly), "the date has no serial in the date system of the workbook");
                }

                Commit(CellValue.FromNumber(serial), DateFormatId);
                break;
            default:
                ThrowUnsupported(value.GetType(), "only double, int, long, decimal, string, bool, DateTime and DateOnly values can be set");
                break;
        }
    }

    /// <summary>
    /// Sets the formula of the cell in A1 notation (FR-CHM-300, spec 16 section 6.11). The text is parsed by the grammar of section 6.11.2 and stored
    /// exactly as given, without one leading <c>=</c>; the cell becomes a plain formula (no shared group, array or <c>ca</c> flag) and keeps its
    /// value as the cached value until a recalculation replaces it. Nothing changes, and nobody is told, when the cell already holds that plain
    /// formula. The formula is evaluated as a dynamic-array formula, as Excel does (spec 16 section 6.12.7): when its result has more than one cell the
    /// recalculation makes the cell a dynamic-array anchor that spills into the cells below and to the right (section 6.12.8); otherwise it stays a
    /// normal formula. A dynamic-array anchor that the formula replaces gives up its spill range, whose cells become empty.
    /// </summary>
    /// <param name="formula">The formula, for example <c>SUM(B2:B5)</c> or <c>=Sheet2!A1*2</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormulaSyntaxException">
    /// The text is empty or not valid, is longer than <see cref="ChartWorkbookOptions.MaxFormulaLength"/>, nests deeper than
    /// <see cref="ChartWorkbookOptions.MaxEvaluationDepth"/> or nests calls deeper than 64 levels, or calls a function with more than 255 arguments;
    /// <see cref="FormulaSyntaxException.Position"/> is the offset of the first offending character in the text without the <c>=</c>, and the cell
    /// is unchanged.
    /// </exception>
    public void SetFormula(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        string text = formula.Length > 0 && formula[0] == '=' ? formula[1..] : formula;
        _ = FormulaParser.Parse(text, FormulaParseContext.CellFormula, Worksheet.Workbook.Options, budget: null, CellText());
        StoreFormulaText(text);
    }

    /// <summary>
    /// Sets the formula of the cell from R1C1 text (FR-CHM-314, spec 16 section 6.11.1): <c>R2C3</c> is absolute, <c>R[-1]C[2]</c> relative to this
    /// cell, <c>RC</c> the cell itself, and <c>R</c>, <c>C</c>, <c>R2</c> and <c>C[1]</c> whole rows and columns. The text is converted to A1 notation,
    /// which is what <see cref="Formula"/> shows and what files store, and then follows <see cref="SetFormula"/>. Text that A1 notation would read as
    /// a cell (<c>B2</c>) or that has a <c>$</c> is refused.
    /// </summary>
    /// <param name="formula">The formula in R1C1 notation, for example <c>SUM(R[-3]C:R[-1]C)</c> or <c>=Sheet2!R1C1*2</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormulaSyntaxException">
    /// A reference resolves to a row or a column outside the grid, or the formula is not valid, as <see cref="SetFormula"/> defines;
    /// <see cref="FormulaSyntaxException.Position"/> is an offset in the R1C1 text without the <c>=</c>, and the cell is unchanged.
    /// </exception>
    public void SetFormulaR1C1(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        string text = formula.Length > 0 && formula[0] == '=' ? formula[1..] : formula;
        StoreFormulaText(R1C1Reader.ToA1(text, Row, Column, Worksheet.Workbook.Options, CellText()));
    }

    // Stores formula text that has been parsed: the cell becomes a plain formula entered as a dynamic-array formula (spec 16 section 6.12.7), whose
    // result spills when it has more than one cell, and nobody is told when it already was that one. The spill of a dynamic-array anchor it replaces
    // is emptied.
    /// <summary>Stores an error as a constant, as a cache holds it.</summary>
    /// <param name="token">The literal, such as <c>#N/A</c>.</param>
    internal void SetError(string? token)
    {
        CellError error = token switch
        {
            "#NULL!" => CellError.Null,
            "#DIV/0!" => CellError.Div0,
            "#VALUE!" => CellError.Value,
            "#REF!" => CellError.Ref,
            "#NAME?" => CellError.Name,
            "#NUM!" => CellError.Num,
            _ => CellError.NA,
        };
        Commit(CellValue.FromError(error), 0);
    }

    private void StoreFormulaText(string text)
    {
        Worksheet.Workbook.ThrowIfReadOnly();
        CellStore store = Worksheet.Store;
        CellRecord record = store.TryGet(Row, Column, out CellRecord stored) ? stored : default;
        if (string.Equals(record.Formula, text, StringComparison.Ordinal) && record.FormulaDetails is null or { IsDynamicEntry: true })
        {
            return;
        }

        CellFormulaDetails? replaced = record.FormulaDetails;
        record.Formula = text;
        record.FormulaDetails = CellFormulaDetails.DynamicEntry;
        store.Put(Row, Column, in record);
        Worksheet.Workbook.Recalculator.Spill.Release(Worksheet, Row, Column, replaced);
        Worksheet.Workbook.NotifyCellChanged(Worksheet, Row, Column, WorkbookCellChange.Formula);
        Worksheet.Workbook.Calculation.AfterCellEdit(WorkbookCellChange.Formula);
    }

    /// <summary>
    /// Parses the stored formula of the cell when evaluation or reference rewriting needs its tree (FR-CHM-273). A formula that does not parse,
    /// as a loaded one may not, is reported with PS1620 naming the cell and is to be treated as unsupported: the cell keeps its text and its
    /// cached value. A member of a shared group, which stores no text of its own, and a cell without a formula give <see langword="false"/> without
    /// a report.
    /// </summary>
    /// <param name="budget">The budget of the operation, whose reporter receives PS1620, or <see langword="null"/>.</param>
    /// <param name="expression">The root of the tree when the formula parses.</param>
    /// <returns><see langword="true"/> when the cell holds formula text that parses.</returns>
    internal bool TryParseFormula(ResourceBudget? budget, [NotNullWhen(true)] out FormulaExpression? expression)
    {
        expression = null;

        // The tree is of the stored text, prefixes included, so that its offsets are those of the text the reference rewriting edits.
        return Worksheet.Store.TryGet(Row, Column, out CellRecord record)
            && record.Formula is { } text
            && FormulaParser.TryParseStored(text, CellText(), Worksheet.Workbook.Options, budget, out expression);
    }

    /// <summary>
    /// Sets the number format of the cell and stores the code as it is given (FR-CHM-276). The built-in ID of the cell becomes the ID that the code
    /// has for the format culture of the workbook, or <see langword="null"/> when the code is custom.
    /// </summary>
    /// <param name="formatCode">The format code, for example <c>0.00</c>, <c>#,##0</c> or <c>yyyy-mm-dd</c>; <c>General</c> removes the format.</param>
    /// <exception cref="ArgumentNullException"><paramref name="formatCode"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="formatCode"/> is empty or does not parse (<see cref="PowerSharp.Spreadsheet.NumberFormatCode.Errors"/> is not empty); the format of the cell is unchanged.</exception>
    public void SetNumberFormat(string formatCode)
    {
        ArgumentException.ThrowIfNullOrEmpty(formatCode);
        Worksheet.Workbook.ThrowIfReadOnly();
        var parsed = PowerSharp.Spreadsheet.NumberFormatCode.Parse(formatCode);
        if (parsed.Errors.Count > 0)
        {
            throw new ArgumentException(
                "The number-format code '" + MessageText.Sanitize(formatCode) + "' is not valid: " + MessageText.Sanitize(parsed.Errors[0]) + ".",
                nameof(formatCode));
        }

        int? id = FindBuiltInId(formatCode, Worksheet.Workbook.Options.FormatCulture);
        CellStore store = Worksheet.Store;
        bool exists = store.TryGet(Row, Column, out CellRecord before);
        bool toDefault = id == 0;
        string? oldCode = exists ? before.NumberFormat : null;
        int? oldId = exists ? before.BuiltInNumberFormatId : null;
        if (toDefault ? oldCode is null : string.Equals(oldCode, formatCode, StringComparison.Ordinal) && oldId == id)
        {
            return;
        }

        store.SetNumberFormat(Row, Column, formatCode, id);
        Worksheet.Workbook.NotifyCellChanged(Worksheet, Row, Column, WorkbookCellChange.NumberFormat);
    }

    /// <summary>
    /// Stores a constant value: the value replaces the old one, the formula goes, and a General cell gets a date format when one is asked for.
    /// Nothing is stored, and nobody is told, when nothing would change.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="dateFormatId">0, or the built-in ID of the date format that a General cell gets.</param>
    private void Commit(CellValue value, int dateFormatId)
    {
        Worksheet.Workbook.ThrowIfReadOnly();
        CellStore store = Worksheet.Store;
        CellRecord record = store.TryGet(Row, Column, out CellRecord stored) ? stored : default;
        WorkbookCellChange change = WorkbookCellChange.None;

        if (record.Value != value)
        {
            record.Value = value;

            // The rich runs of a shared string belong to the text that was read, and not to the text that replaces it.
            record.SharedStringIndexPlusOne = 0;
            change |= WorkbookCellChange.Value;
        }

        if (record.Formula is not null || record.FormulaDetails is not null)
        {
            record.Formula = null;
            record.FormulaDetails = null;
            change |= WorkbookCellChange.Formula;
        }

        if (dateFormatId != 0 && string.Equals(NumberFormatCode, GeneralCode, StringComparison.OrdinalIgnoreCase))
        {
            NumberFormatCulture culture = Worksheet.Workbook.Options.FormatCulture;
            record.NumberFormat = BuiltInNumberFormats.GetCode(dateFormatId, culture) ?? (dateFormatId == DateFormatId ? "m/d/yyyy" : "m/d/yyyy h:mm");
            record.BuiltInNumberFormatId = dateFormatId;
            change |= WorkbookCellChange.NumberFormat;
        }

        if (change == WorkbookCellChange.None)
        {
            return;
        }

        CellFormulaDetails? replaced = stored.FormulaDetails;
        store.Put(Row, Column, in record);
        Worksheet.Workbook.Recalculator.Spill.Release(Worksheet, Row, Column, replaced);
        Worksheet.Workbook.NotifyCellChanged(Worksheet, Row, Column, change);
        Worksheet.Workbook.Calculation.AfterCellEdit(change);
    }

    private bool TryGetSerial(DateTime value, out double serial)
    {
        try
        {
            serial = DateSerial.FromDateTime(value, Worksheet.Workbook.DateSystem);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            serial = 0d;
            return false;
        }
    }

    private bool TryGetSerial(DateOnly value, out double serial)
    {
        try
        {
            serial = DateSerial.FromDateOnly(value, Worksheet.Workbook.DateSystem);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            serial = 0d;
            return false;
        }
    }

    private static int? FindBuiltInId(string code, NumberFormatCulture culture)
    {
        for (int id = 0; id < BuiltInIdCount; id++)
        {
            if (string.Equals(BuiltInNumberFormats.GetCode(id, culture), code, StringComparison.Ordinal))
            {
                return id;
            }
        }

        return null;
    }

    // The cell as A1 text with its worksheet, such as Sheet1!B2, for exceptions and diagnostics.
    private string CellText()
    {
        return CellReferenceFormatter.Format(new CellReference(Row, Column, RowAbsolute: false, ColumnAbsolute: false, Worksheet.Name));
    }

    [DoesNotReturn]
    private void ThrowUnsupported(Type? valueType, string reason)
    {
        var exception = new UnsupportedCellValueException(valueType, reason, CellText());
        var diagnostic = new Diagnostic
        {
            Code = exception.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
        };
        new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(diagnostic, exception);
    }
}
