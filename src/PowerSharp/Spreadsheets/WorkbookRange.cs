// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>The cells of a range of a workbook, copied when the range was read (spec 31 FR-IMP-426).</summary>
public sealed class WorkbookRange
{
    internal WorkbookRange(WorkbookSheet sheet, GridRange bounds, int[] rows, int[] columns, Dictionary<CellAddress, WorkbookCell> filled)
    {
        Sheet = sheet.Name;
        Bounds = bounds;
        Rows = rows.AsReadOnly();
        Columns = columns.AsReadOnly();
        Cells = new CellList(sheet, rows, columns, filled);
    }

    /// <summary>Gets the name of the worksheet.</summary>
    public string Sheet { get; }

    /// <summary>Gets the first cell of the range, or <see langword="null"/> when the range has no cell.</summary>
    public CellAddress? Start => IsEmpty ? null : new CellAddress(Bounds.FirstRow, Bounds.FirstColumn);

    /// <summary>Gets the last cell of the range, or <see langword="null"/> when the range has no cell.</summary>
    public CellAddress? End => IsEmpty ? null : new CellAddress(Bounds.LastRow, Bounds.LastColumn);

    /// <summary>Gets the zero-based rows of the worksheet that were read, without the hidden ones when they were left out.</summary>
    public IReadOnlyList<int> Rows { get; }

    /// <summary>Gets the zero-based columns of the worksheet that were read, without the hidden ones when they were left out.</summary>
    public IReadOnlyList<int> Columns { get; }

    /// <summary>Gets the cells row by row, <c>Rows.Count</c> times <c>Columns.Count</c> of them; a cell with nothing in it has an empty value.</summary>
    public IReadOnlyList<WorkbookCell> Cells { get; }

    /// <summary>Gets the rows and columns that the reference led to.</summary>
    internal GridRange Bounds { get; }

    private bool IsEmpty => Bounds.LastRow < Bounds.FirstRow || Bounds.LastColumn < Bounds.FirstColumn;

    /// <summary>Gets a cell by its place in the range.</summary>
    /// <param name="row">The zero-based index into <see cref="Rows"/>.</param>
    /// <param name="column">The zero-based index into <see cref="Columns"/>.</param>
    /// <returns>The cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside of the range.</exception>
    public WorkbookCell this[int row, int column]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Count);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Count);
            return Cells[(row * Columns.Count) + column];
        }
    }

    /// <summary>Gets the reference of the range, for example <c>'Q1 Data'!A1:C5</c>.</summary>
    /// <returns>The text; only the name of the worksheet when the range has no cell.</returns>
    public override string ToString()
    {
        return IsEmpty ? SheetNameQuoting.Format(Sheet) : ReferenceText(Sheet, Bounds);
    }

    /// <summary>Writes a range as reference text with the name of its worksheet.</summary>
    internal static string ReferenceText(string sheet, GridRange range)
    {
        return SheetNameQuoting.Format(sheet) + "!" + AddressText(range);
    }

    /// <summary>Writes a range as reference text without a worksheet.</summary>
    internal static string AddressText(GridRange range)
    {
        string first = new CellAddress(range.FirstRow, range.FirstColumn).ToString();
        return range.FirstRow == range.LastRow && range.FirstColumn == range.LastColumn
            ? first
            : first + ":" + new CellAddress(range.LastRow, range.LastColumn);
    }

    // Only the cells that the worksheet has are kept. A file of a few bytes can have a name for millions of cells with nothing in them, which are made when they are asked for.
    private sealed class CellList(WorkbookSheet sheet, int[] rows, int[] columns, Dictionary<CellAddress, WorkbookCell> filled) : IReadOnlyList<WorkbookCell>
    {
        public int Count { get; } = checked(rows.Length * columns.Length);

        public WorkbookCell this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                var address = new CellAddress(rows[index / columns.Length], columns[index % columns.Length]);
                return filled.TryGetValue(address, out WorkbookCell cell) ? cell : Workbook.EmptyCell(sheet, address);
            }
        }

        public IEnumerator<WorkbookCell> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}

/// <content>Reading cells and ranges.</content>
public sealed partial class Workbook
{
    private readonly Dictionary<(int Style, NumberFormatCulture Culture), NumberFormatCode> _formats = [];

    /// <summary>Gets or sets what counts the reports of the import that is running, or <see langword="null"/>. Use it inside <see cref="Read{T}"/>.</summary>
    internal ImportDiagnosticAggregator? Aggregator { get; set; }

    /// <summary>Gets a cell.</summary>
    /// <param name="reference">The reference of one cell: <c>B3</c> on the first worksheet, <c>'Q1 Data'!B3</c>, or a name that refers to one cell.</param>
    /// <returns>The cell; one with an empty value when the worksheet has nothing there.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is not a reference to one cell of the workbook.</exception>
    public WorkbookCell GetCell(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return GetCell(reference, null);
    }

    /// <summary>Gets the cells of a range row by row.</summary>
    /// <param name="reference">
    /// The reference: <c>A1:C5</c> on the first worksheet, <c>Sheet1!A1:C5</c>, <c>'Q1 Data'!$A$1:$B$2</c>, whole columns <c>A:C</c> or rows <c>1:3</c>, a defined name, or
    /// cells of a table such as <c>Table1[#All]</c> and <c>Table1[Amount]</c>. Whole rows and columns end where the cells in use end, which is reported with <c>PS3157</c>.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The cells.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is not a reference to one range of the workbook.</exception>
    /// <exception cref="ResourceLimitExceededException">The range has more cells than <see cref="WorkbookLimits.MaxCellsRead"/>.</exception>
    public WorkbookRange GetRange(string reference, RangeReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reference);
        options ??= new RangeReadOptions();
        return Read(() =>
        {
            ResolvedReference resolved = Resolve(reference, (WorkbookSheet?)null);
            ReportClipping(resolved);
            return ReadRange(resolved, options);
        });
    }

    /// <summary>Gets one cell, for a reference that may leave out the worksheet.</summary>
    internal WorkbookCell GetCell(string reference, WorkbookSheet? defaultSheet)
    {
        return Read(() =>
        {
            ResolvedReference resolved = Resolve(reference, defaultSheet);
            return resolved.CellCount == 1
                ? ReadCell(resolved.Sheet, resolved.Range.FirstRow, resolved.Range.FirstColumn, NumberFormatCulture.Invariant)
                : throw InvalidReference(reference, "it is not one cell");
        });
    }

    /// <summary>Finds the cells of a reference. Call it inside <see cref="Read{T}"/>.</summary>
    internal bool TryResolve(string reference, out ResolvedReference resolved, out ReferenceProblem problem, out string? reason)
    {
        return WorkbookReferences.TryResolve(this, reference, _sheets.Find(static sheet => sheet.Cells is not null), out resolved, out problem, out reason);
    }

    /// <summary>Reports that a reference to whole rows or columns ended where the cells in use end.</summary>
    internal void ReportClipping(in ResolvedReference resolved)
    {
        if (resolved.IsClipped)
        {
            Report(DiagnosticDescriptors.WorkbookRangeClipped, Locate(resolved.Sheet, null));
        }
    }

    /// <summary>Reads the cells of a range. Call it inside <see cref="Read{T}"/>.</summary>
    internal WorkbookRange ReadRange(in ResolvedReference resolved, RangeReadOptions options)
    {
        WorkbookSheet sheet = resolved.Sheet;
        GridRange range = resolved.Range;
        if (resolved.CellCount > Limits.MaxCellsRead)
        {
            Diagnostics.ThrowLimitExceeded(Limits[WorkbookLimitKind.MaxCellsRead].Id, Limits.MaxCellsRead, resolved.CellCount, Locate(sheet, null));
        }

        int[] rows = Shown(sheet.Rows, range.FirstRow, range.LastRow, options.IncludeHidden);
        int[] columns = Shown(sheet.Columns, range.FirstColumn, range.LastColumn, options.IncludeHidden);
        NumberFormatCulture culture = options.Culture is { } asked ? NumberFormatCulture.FromCultureInfo(asked) : NumberFormatCulture.Invariant;
        var filled = new Dictionary<CellAddress, WorkbookCell>();
        foreach ((int row, int column) in FilledCells(sheet.Cells, range))
        {
            if (options.IncludeHidden || (!sheet.Rows[row].Hidden && !sheet.Columns[column].Hidden))
            {
                filled.Add(new CellAddress(row, column), ReadCell(sheet, row, column, culture));
            }
        }

        return new WorkbookRange(sheet, range, rows, columns, filled);
    }

    /// <summary>
    /// Gets the cells of a part of a worksheet that the worksheet has, by row and column. The time goes by the smaller of the range and the worksheet, so a large range with little
    /// in it is quick.
    /// </summary>
    internal static IEnumerable<(int Row, int Column)> FilledCells(Worksheet? sheet, GridRange range)
    {
        if (sheet is null || range.LastRow < range.FirstRow || range.LastColumn < range.FirstColumn)
        {
            yield break;
        }

        if ((long)(range.LastRow - range.FirstRow + 1) * (range.LastColumn - range.FirstColumn + 1) > sheet.Store.Count)
        {
            foreach (StoredCell cell in sheet.Store.GetOrdered())
            {
                if (cell.Row >= range.FirstRow && cell.Row <= range.LastRow && cell.Column >= range.FirstColumn && cell.Column <= range.LastColumn)
                {
                    yield return (cell.Row, cell.Column);
                }
            }

            yield break;
        }

        for (int row = range.FirstRow; row <= range.LastRow; row++)
        {
            for (int column = range.FirstColumn; column <= range.LastColumn; column++)
            {
                if (sheet.Store.TryGet(row, column, out _))
                {
                    yield return (row, column);
                }
            }
        }
    }

    /// <summary>Gets a cell that the worksheet does not have.</summary>
    internal static WorkbookCell EmptyCell(WorkbookSheet sheet, CellAddress address)
    {
        return new WorkbookCell(sheet.Name, address, CellValue.Empty, null, string.Empty, sheet.StyleOf(address.Row, address.Column));
    }

    /// <summary>Reads one cell. Call it inside <see cref="Read{T}"/>.</summary>
    internal WorkbookCell ReadCell(WorkbookSheet sheet, int row, int column, NumberFormatCulture culture)
    {
        var address = new CellAddress(row, column);
        if (sheet.Cells is not { } cells || !cells.Store.TryGet(row, column, out CellRecord record))
        {
            return EmptyCell(sheet, address);
        }

        string? formula = sheet.FormulaOf(row, column, record);
        formula = formula is null ? null : FutureFunctionPrefixes.ToApiText(formula);
        bool isTooLong = formula?.Length > Limits.MaxFormulaChars;
        CellValue value = isTooLong ? record.Value : cells[row, column].Value;
        if (formula is not null && value.IsEmpty)
        {
            Report(DiagnosticDescriptors.WorkbookValueMissing, Locate(sheet, address));
        }

        return new WorkbookCell(sheet.Name, address, value, isTooLong ? null : formula, FormatValue(value, sheet, address, record.StyleIndex, culture).Text, record.StyleIndex);
    }

    /// <summary>Shows a value with the number format of a style. Call it inside <see cref="Read{T}"/>.</summary>
    internal FormattedValue FormatValue(CellValue value, WorkbookSheet sheet, CellAddress address, int style, NumberFormatCulture culture)
    {
        switch (value.Kind)
        {
            case CellValueKind.Empty:
                return new FormattedValue(string.Empty, null, false, false);
            case CellValueKind.Boolean:
                return NumberFormatter.FormatBoolean(value.Boolean);
            case CellValueKind.Error:
                // An error that the model does not know keeps the text of the file.
                return NumberFormatter.FormatError(value.Text ?? ErrorPolicy.Literal(value.Error));
            default:
                break;
        }

        NumberFormatCode code = FormatOf(style, culture);
        if (code.IsApproximated)
        {
            Report(DiagnosticDescriptors.WorkbookNumberFormatApproximated, Locate(sheet, address), "format-" + code.Text);
        }

        var context = new NumberFormatContext(culture, Book.DateSystem, GeneralFormatMode.Cell);
        return value.Kind == CellValueKind.Text ? NumberFormatter.FormatText(value.Text, code, context) : NumberFormatter.Format(value.Number, code, context);
    }

    /// <summary>Gets the number format of a style. The built-in formats that depend on the language are those of the culture.</summary>
    internal NumberFormatCode FormatOf(int style, NumberFormatCulture culture)
    {
        if (Book.Source is not { } source)
        {
            return NumberFormatCode.General;
        }

        if (!_formats.TryGetValue((style, culture), out NumberFormatCode? code))
        {
            ResolvedNumberFormat format = source.Styles.Resolve(style);
            string text = format.Code ?? NumberFormatCode.General.Text;

            // A workbook can define a code for an ID that is built in, and then the code of the workbook counts.
            if (format.BuiltInId is { } id && string.Equals(BuiltInNumberFormats.GetCode(id, source.FormatCulture), text, StringComparison.Ordinal))
            {
                text = BuiltInNumberFormats.GetCode(id, culture) ?? text;
            }

            code = NumberFormatCode.Parse(text);
            _formats.Add((style, culture), code);
        }

        return code;
    }

    /// <summary>Gets the place of a cell or a worksheet for a report.</summary>
    internal static DiagnosticLocation Locate(WorkbookSheet sheet, CellAddress? address)
    {
        return new DiagnosticLocation(PartName: sheet.Entry?.Part?.Value, XmlPath: address is { } cell ? "/x:worksheet/x:sheetData/x:row/x:c[@r='" + cell + "']" : "/x:worksheet");
    }

    /// <summary>Reports something about the cells: to the import that is running, which counts it, else where the workbook reports.</summary>
    internal void Report(DiagnosticDescriptor descriptor, DiagnosticLocation location, string? deduplicationKey = null)
    {
        if (Aggregator is { } aggregator)
        {
            aggregator.Report(descriptor);
        }
        else
        {
            Diagnostics.Report(descriptor, location, deduplicationKey: deduplicationKey);
        }
    }

    /// <summary>Gets the rows or columns of a part of a worksheet, without the hidden ones when they are left out.</summary>
    internal static int[] Shown(SheetAxis axis, int first, int last, bool includeHidden)
    {
        if (last < first)
        {
            return [];
        }

        var shown = new List<int>(last - first + 1);
        for (int i = first; i <= last; i++)
        {
            if (includeHidden || !axis[i].Hidden)
            {
                shown.Add(i);
            }
        }

        return [.. shown];
    }

    private ResolvedReference Resolve(string reference, WorkbookSheet? defaultSheet)
    {
        bool found = defaultSheet is null
            ? TryResolve(reference, out ResolvedReference resolved, out _, out string? reason)
            : WorkbookReferences.TryResolve(this, reference, defaultSheet, out resolved, out _, out reason);
        return found ? resolved : throw InvalidReference(reference, reason!);
    }

    /// <summary>Finds the cells of a reference that is an argument of an import.</summary>
    internal ResolvedReference Resolve(string reference, string parameter)
    {
        return TryResolve(reference, out ResolvedReference resolved, out _, out string? reason) ? resolved : throw InvalidReference(reference, reason!, parameter);
    }

    private static ArgumentException InvalidReference(string reference, string reason, string parameter = "reference")
    {
        return new ArgumentException("The reference '" + MessageText.Sanitize(reference) + "' cannot be used: " + reason + ".", parameter);
    }
}
