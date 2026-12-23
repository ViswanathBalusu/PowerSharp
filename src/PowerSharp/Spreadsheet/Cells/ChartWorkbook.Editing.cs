// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet;

public sealed partial class ChartWorkbook
{
    /// <summary>The deepest chain of defined names that refer to defined names that <c>GetCell</c> and <c>GetCells</c> follow.</summary>
    private const int MaxNameChain = 8;

    private readonly List<IWorkbookChangeListener> _listeners = [];

    /// <summary>
    /// Appends a worksheet (FR-CHM-277). The name has 1 to 31 characters, holds none of <c>:</c> <c>\</c> <c>/</c> <c>?</c> <c>*</c> <c>[</c> <c>]</c>,
    /// neither starts nor ends with an apostrophe, and differs from the name of every other worksheet when both are compared in ordinal order
    /// without regard to case.
    /// </summary>
    /// <param name="name">The name of the new worksheet.</param>
    /// <returns>The empty worksheet, which is the last of <see cref="Worksheets"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> breaks a rule above.</exception>
    public Worksheet AddWorksheet(string name)
    {
        ThrowIfReadOnly();
        WorksheetNames.Validate(this, name, null, nameof(name));
        Worksheet worksheet = AppendWorksheet(name);
        for (int i = 0; i < _listeners.Count; i++)
        {
            _listeners[i].OnWorksheetAdded(worksheet);
        }

        return worksheet;
    }

    /// <summary>
    /// Gets a cell by its A1 reference (FR-CHM-275): a cell with optional <c>$</c> markers, or a defined name that refers to one cell. The worksheet
    /// prefix is optional, unquoted or quoted with <c>'</c> and doubled apostrophes, and is matched in ordinal order without regard to case; without
    /// one the cell is on the first worksheet.
    /// </summary>
    /// <param name="reference">The reference, for example <c>B2</c>, <c>Sheet1!B2</c> or <c>'My sheet'!$B$2</c>.</param>
    /// <returns>A handle on the cell, which allocates storage only when a value, a formula or a format is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidCellReferenceException">
    /// The text is malformed or outside A1:XFD1048576, names an unknown worksheet or defined name, or does not address exactly one cell;
    /// <see cref="ChartWorkbookException.CellReference"/> holds the text.
    /// </exception>
    public Cell GetCell(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var areas = new List<ResolvedArea>();
        CollectAreas(reference, ParseReference(reference), FirstWorksheet(), 0, areas);
        if (areas.Count != 1 || areas[0].FirstRow != areas[0].LastRow || areas[0].FirstColumn != areas[0].LastColumn)
        {
            ThrowInvalidReference(reference, "the text does not address exactly one cell");
        }

        ResolvedArea area = areas[0];
        return area.Sheet[area.FirstRow, area.FirstColumn];
    }

    /// <summary>Gets a cell by the zero-based index of its worksheet, its row and its column.</summary>
    /// <param name="worksheetIndex">The zero-based index of the worksheet in <see cref="Worksheets"/>.</param>
    /// <param name="row">The zero-based row, from 0 to 1,048,575.</param>
    /// <param name="column">The zero-based column, from 0 to 16,383.</param>
    /// <returns>A handle on the cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the workbook or the grid.</exception>
    public Cell GetCell(int worksheetIndex, int row, int column)
    {
        return GetWorksheet(worksheetIndex)[row, column];
    }

    /// <summary>
    /// Gets the cells of a range (FR-CHM-275): a cell, a range, whole rows or columns, a defined name, or a parenthesized union of areas on one
    /// worksheet. The cells come in the order of the areas, and row by row within each area. A whole row or column covers the part of it that lies
    /// inside <see cref="Worksheet.UsedRange"/>.
    /// </summary>
    /// <param name="range">The reference text, for example <c>A1:C3</c>, <c>Sheet1!B:B</c> or <c>(A1:A3,C1:C3)</c>.</param>
    /// <param name="skipHidden"><see langword="true"/> to leave out the cells of hidden rows and hidden columns.</param>
    /// <returns>The cells, empty when the areas cover none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="range"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidCellReferenceException">
    /// The text is malformed or outside A1:XFD1048576, names an unknown worksheet or defined name, or covers more cells than
    /// <see cref="ChartWorkbookOptions.MaxCells"/>; <see cref="ChartWorkbookException.CellReference"/> holds the text.
    /// </exception>
    public IReadOnlyList<Cell> GetCells(string range, bool skipHidden = false)
    {
        ArgumentNullException.ThrowIfNull(range);
        var areas = new List<ResolvedArea>();
        CollectAreas(range, ParseReference(range), FirstWorksheet(), 0, areas);

        // The size of the answer is known before anything is allocated for it.
        long total = 0;
        for (int i = 0; i < areas.Count; i++)
        {
            areas[i] = areas[i].ClipToUsedRange();
            total += areas[i].CellCount;
            if (total > Options.MaxCells)
            {
                ThrowInvalidReference(range, "the text covers more cells than ChartWorkbookOptions.MaxCells allows");
            }
        }

        var cells = new List<Cell>((int)total);
        foreach (ResolvedArea area in areas)
        {
            for (int row = area.FirstRow; row <= area.LastRow; row++)
            {
                if (skipHidden && area.Sheet.IsRowHidden(row))
                {
                    continue;
                }

                for (int column = area.FirstColumn; column <= area.LastColumn; column++)
                {
                    if (!skipHidden || !area.Sheet.IsColumnHidden(column))
                    {
                        cells.Add(area.Sheet[row, column]);
                    }
                }
            }
        }

        return new ReadOnlyCollection<Cell>(cells);
    }

    /// <summary>
    /// Adds a defined name (FR-CHM-277, spec 16 section 6.11.1). A name starts with a letter, <c>_</c> or <c>\</c>, goes on with letters, digits,
    /// <c>_</c>, <c>.</c> or <c>\</c>, has at most 255 characters, and does not read as a cell reference in A1 or R1C1 notation (so <c>R</c>,
    /// <c>C</c>, <c>R1C1</c> and <c>A1</c> are not names). It is unique in its scope, compared without regard to case. The formula is stored as
    /// given; it is not parsed.
    /// </summary>
    /// <param name="name">The name. A built-in name keeps its <c>_xlnm.</c> prefix.</param>
    /// <param name="formula">What the name stands for, such as <c>Sheet1!$B$2:$B$5</c> or a constant, without the leading <c>=</c> (one is removed when given).</param>
    /// <param name="localSheetIndex">The zero-based index of the worksheet that the name belongs to, or <see langword="null"/> for a workbook-scoped name.</param>
    /// <returns>The name, which is the last of <see cref="DefinedNames"/>. It is not hidden.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name breaks a rule above or is already defined in its scope, or the formula is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="localSheetIndex"/> is not the index of a worksheet.</exception>
    /// <exception cref="FormulaSyntaxException">The formula is longer than <see cref="ChartWorkbookOptions.MaxFormulaLength"/>.</exception>
    public DefinedName AddDefinedName(string name, string formula, int? localSheetIndex = null)
    {
        ThrowIfReadOnly();
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(formula);
        ValidateDefinedName(name, nameof(name));
        if (localSheetIndex is { } index && (uint)index >= (uint)_worksheets.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(localSheetIndex), index, "The value is not the index of a worksheet of the workbook.");
        }

        string text = formula.Length > 0 && formula[0] == '=' ? formula[1..] : formula;
        if (text.Trim().Length == 0)
        {
            throw new ArgumentException("The formula of a defined name is not empty.", nameof(formula));
        }

        if (text.Length > Options.MaxFormulaLength)
        {
            ThrowFormulaTooLong(Options.MaxFormulaLength);
        }

        if (FindDefinedName(name, localSheetIndex) is not null)
        {
            throw new ArgumentException(
                "The defined name '" + MessageText.Sanitize(name) + "' already exists in its scope, compared without regard to case.",
                nameof(name));
        }

        var definedName = new DefinedName(name, text, localSheetIndex, Hidden: false);
        AppendDefinedName(definedName);
        for (int i = 0; i < _listeners.Count; i++)
        {
            _listeners[i].OnDefinedNameChanged(definedName, added: true);
        }

        return definedName;
    }

    /// <summary>Removes a defined name (FR-CHM-277).</summary>
    /// <param name="name">A name of <see cref="DefinedNames"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a name of this workbook.</exception>
    public void RemoveDefinedName(DefinedName name)
    {
        ThrowIfReadOnly();
        ArgumentNullException.ThrowIfNull(name);
        int index = _definedNames.IndexOf(name);
        if (index < 0)
        {
            throw new ArgumentException("The defined name is not a name of this workbook.", nameof(name));
        }

        _definedNames.RemoveAt(index);
        for (int i = 0; i < _listeners.Count; i++)
        {
            _listeners[i].OnDefinedNameChanged(name, added: false);
        }
    }

    /// <summary>
    /// Removes every cell value, formula and number format of a worksheet (FR-CHM-277). The worksheet keeps its place, its name, its hidden rows and
    /// columns and its tables, and the chart references into it are marked stale.
    /// </summary>
    /// <param name="worksheetIndex">The zero-based index of the worksheet in <see cref="Worksheets"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="worksheetIndex"/> is not the index of a worksheet.</exception>
    public void Clear(int worksheetIndex)
    {
        ThrowIfReadOnly();
        Worksheet worksheet = GetWorksheet(worksheetIndex);
        worksheet.ClearCells();
        for (int i = 0; i < _listeners.Count; i++)
        {
            _listeners[i].OnWorksheetCleared(worksheet);
        }
    }

    /// <summary>Registers a listener for the edits of the workbook. A listener that is registered twice is called twice.</summary>
    /// <param name="listener">The listener.</param>
    internal void AddChangeListener(IWorkbookChangeListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        _listeners.Add(listener);
    }

    /// <summary>Unregisters a listener.</summary>
    /// <param name="listener">The listener.</param>
    /// <returns><see langword="true"/> when it was registered.</returns>
    internal bool RemoveChangeListener(IWorkbookChangeListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        return _listeners.Remove(listener);
    }

    /// <summary>Tells the listeners that a cell changed.</summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="change">What changed.</param>
    internal void NotifyCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
    {
        for (int i = 0; i < _listeners.Count; i++)
        {
            _listeners[i].OnCellChanged(worksheet, row, column, change);
        }
    }

    /// <summary>
    /// Renames a worksheet under the rules of <see cref="AddWorksheet(string)"/>, tells the listeners, and then rewrites the references that name it in
    /// formulas, defined names and the reference holders (FR-CHM-277).
    /// </summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <param name="name">The new name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> breaks a rule.</exception>
    internal void RenameWorksheet(Worksheet worksheet, string name)
    {
        ThrowIfReadOnly();
        WorksheetNames.Validate(this, name, worksheet, nameof(Worksheet.Name));
        string oldName = worksheet.Name;
        if (string.Equals(oldName, name, StringComparison.Ordinal))
        {
            return;
        }

        // Every formula is rewritten, so the worksheets still in the package are read first, before anything changes.
        EnsureAllLoaded();
        worksheet.SetNameCore(name);
        for (int i = 0; i < _listeners.Count; i++)
        {
            _listeners[i].OnWorksheetRenamed(worksheet, oldName);
        }

        RewriteReferencesForRename(worksheet, oldName);
    }

    [DoesNotReturn]
    private static void ThrowInvalidReference(string text, string reason)
    {
        // The text is the cell reference of the exception (FR-CHM-275), so it is kept raw there; the message sanitizes it. The workbook has no
        // operation to report to, so the diagnostic goes to a reporter without a sink, as it does in the reference reader (FR-DIA-112).
        var exception = new InvalidCellReferenceException(text, reason, text);
        new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(ErrorOf(exception), exception);
    }

    [DoesNotReturn]
    private static void ThrowFormulaTooLong(int maxLength)
    {
        var exception = new FormulaSyntaxException(maxLength, "the formula is longer than ChartWorkbookOptions.MaxFormulaLength");
        new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(ErrorOf(exception), exception);
    }

    private static Diagnostic ErrorOf(PowerSharpException exception)
    {
        return new Diagnostic
        {
            Code = exception.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
        };
    }
    private static void ValidateDefinedName(string name, string parameterName)
    {
        string? reason = null;
        if (name.Length == 0)
        {
            reason = "a name has at least 1 character";
        }
        else if (name.Length > CellReferenceReader.MaxNameLength)
        {
            reason = "a name has at most 255 characters";
        }
        else if (!CellReferenceReader.IsNameStart(name[0]))
        {
            reason = "a name starts with a letter, '_' or '\\'";
        }
        else if (!AllNameParts(name))
        {
            reason = "a name holds only letters, digits, '_', '.' and '\\'";
        }
        else if (CellReferenceReader.IsA1Cell(name) || CellReferenceReader.IsR1C1Reference(name))
        {
            reason = "a name does not read as a cell reference";
        }

        if (reason is not null)
        {
            throw new ArgumentException("The defined name '" + MessageText.Sanitize(name) + "' is not valid: " + reason + ".", parameterName);
        }
    }

    private static bool AllNameParts(string name)
    {
        foreach (char c in name)
        {
            if (!CellReferenceReader.IsNamePart(c))
            {
                return false;
            }
        }

        return true;
    }

    private static ParsedReference ParseReference(string text)
    {
        if (!CellReferenceReader.TryParse(text, out ParsedReference? parsed, out string? reason))
        {
            ThrowInvalidReference(text, reason);
        }

        return parsed;
    }

    private Worksheet GetWorksheet(int worksheetIndex)
    {
        if ((uint)worksheetIndex >= (uint)_worksheets.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(worksheetIndex), worksheetIndex, "The value is not the index of a worksheet of the workbook.");
        }

        return _worksheets[worksheetIndex];
    }

    private Worksheet? FirstWorksheet()
    {
        return _worksheets.Count > 0 ? _worksheets[0] : null;
    }

    private Worksheet ResolveSheet(string text, string? sheetName, Worksheet? defaultSheet)
    {
        if (sheetName is null)
        {
            if (defaultSheet is null)
            {
                ThrowInvalidReference(text, "the workbook has no worksheet");
            }

            return defaultSheet;
        }

        foreach (Worksheet worksheet in _worksheets)
        {
            if (string.Equals(worksheet.Name, sheetName, StringComparison.OrdinalIgnoreCase))
            {
                return worksheet;
            }
        }

        ThrowInvalidReference(text, "the workbook has no worksheet named '" + MessageText.Sanitize(sheetName) + "'");
        return null;
    }

    private DefinedName? FindDefinedName(string name, int? scope)
    {
        foreach (DefinedName candidate in _definedNames)
        {
            if (candidate.LocalSheetIndex == scope && string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Resolves what reference text addresses into areas on worksheets, following defined names.</summary>
    /// <param name="text">The text that the caller was given, for the exception.</param>
    /// <param name="parsed">What the text, or the formula of a defined name that it led to, is.</param>
    /// <param name="defaultSheet">The worksheet of the areas that name none, and the scope of the names that name none.</param>
    /// <param name="depth">How many defined names were followed.</param>
    /// <param name="areas">Receives the areas in order.</param>
    private void CollectAreas(string text, ParsedReference parsed, Worksheet? defaultSheet, int depth, List<ResolvedArea> areas)
    {
        switch (parsed.Kind)
        {
            case ReferenceKind.Area:
            case ReferenceKind.Union:
                foreach (ReferenceArea area in parsed.Areas)
                {
                    Worksheet sheet = ResolveSheet(text, area.Range.Start.Sheet ?? parsed.Sheet, defaultSheet);
                    areas.Add(new ResolvedArea(sheet, area.Kind, area.Range.Start.Row, area.Range.Start.Column, area.Range.End.Row, area.Range.End.Column));
                }

                break;

            case ReferenceKind.Name:
                CollectNamedAreas(text, parsed, defaultSheet, depth, areas);
                break;

            default:
                ThrowInvalidReference(text, "the reference was deleted (#REF!)");
                break;
        }
    }

    private void CollectNamedAreas(string text, ParsedReference parsed, Worksheet? defaultSheet, int depth, List<ResolvedArea> areas)
    {
        if (depth >= MaxNameChain)
        {
            ThrowInvalidReference(text, "defined names refer to each other more than 8 levels deep");
        }

        string name = parsed.Name!;
        Worksheet? scope = parsed.Sheet is null ? defaultSheet : ResolveSheet(text, parsed.Sheet, defaultSheet);
        DefinedName? definedName = null;
        if (!parsed.WorkbookQualified && scope is not null)
        {
            definedName = FindDefinedName(name, scope.Index);
        }

        definedName ??= FindDefinedName(name, null);
        if (definedName is null)
        {
            ThrowInvalidReference(text, "the workbook has no defined name '" + MessageText.Sanitize(name) + "'");
        }

        if (!CellReferenceReader.TryParse(definedName.Formula, out ParsedReference? inner, out _))
        {
            ThrowInvalidReference(text, "the defined name '" + MessageText.Sanitize(name) + "' does not refer to cells");
        }

        Worksheet? innerDefault = definedName.LocalSheetIndex is { } index && index < _worksheets.Count ? _worksheets[index] : defaultSheet;
        CollectAreas(text, inner, innerDefault, depth + 1, areas);
    }

    /// <summary>One area of a reference on the worksheet that it was resolved to, with zero-based inclusive bounds.</summary>
    private readonly record struct ResolvedArea(Worksheet Sheet, ReferenceAreaKind Kind, int FirstRow, int FirstColumn, int LastRow, int LastColumn)
    {
        /// <summary>Gets the number of cells of the area; 0 for an area that clipping emptied.</summary>
        internal long CellCount => LastRow < FirstRow || LastColumn < FirstColumn ? 0L : (long)(LastRow - FirstRow + 1) * (LastColumn - FirstColumn + 1);

        /// <summary>Limits whole rows and whole columns to the used range of the worksheet; the other areas are as they are.</summary>
        internal ResolvedArea ClipToUsedRange()
        {
            if (Kind is not (ReferenceAreaKind.Rows or ReferenceAreaKind.Columns))
            {
                return this;
            }

            CellRange? used = Sheet.UsedRange;
            if (used is null)
            {
                return this with { LastRow = FirstRow - 1 };
            }

            return this with
            {
                FirstRow = Math.Max(FirstRow, used.Value.Start.Row),
                FirstColumn = Math.Max(FirstColumn, used.Value.Start.Column),
                LastRow = Math.Min(LastRow, used.Value.End.Row),
                LastColumn = Math.Min(LastColumn, used.Value.End.Column),
            };
        }
    }
}
