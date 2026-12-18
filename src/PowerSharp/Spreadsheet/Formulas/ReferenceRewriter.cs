// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>A cell whose formula text a rewrite changed.</summary>
/// <param name="Sheet">The worksheet of the cell.</param>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
internal readonly record struct RewrittenCell(Worksheet Sheet, int Row, int Column);

/// <summary>
/// Rewrites the reference text of a workbook after a structural edit of one worksheet or a worksheet rename (spec 16 FR-CHM-278, FR-CHM-277,
/// FR-CHM-273, section 6.11.10): cell formulas, defined names and the texts that reference holders keep, such as the owning chart's <c>c:f</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Text is spliced, not printed.</b> A text is tokenized (section 6.11.1) and only the tokens of the references that the edit touches are
/// replaced; white space, case, prefixes, string constants and everything else stay as written, and a text that the edit does not touch is
/// returned as the same instance. A text that does not tokenize is kept as it is (FR-CHM-273).
/// </para>
/// <para>
/// <b>Structural edits.</b> A reference is on the edited worksheet when its prefix names that worksheet (in any case; a workbook index of
/// <c>[0]</c>, the workbook itself, may precede it) or when it has no prefix and the text's own worksheet is the edited one: the worksheet of a
/// cell formula, the first worksheet for a chart reference, none for a defined name, whose unqualified references are relative to the cell that
/// uses the name. On a row edit, cells and the row spans of ranges and of whole rows (<c>2:5</c>) move as
/// <see cref="WorksheetStructureEdit.Map(int)"/> and <see cref="WorksheetStructureEdit.TryMapSpan(ref int, ref int)"/> say; whole columns do
/// not change; a column edit is the same with the axes swapped. A cell, <c>:</c> and a cell with nothing between them, as the parser reads them, is
/// one range. Both ends of a reference move whether or not they carry <c>$</c>, and the markers are kept. A reference whose cells are all gone
/// becomes <c>#REF!</c>, after its worksheet prefix when it has one (<c>Sheet1!#REF!</c>), and takes a spill <c>#</c> that followed it with it.
/// </para>
/// <para>
/// Choices beyond the text of the spec. A three-dimensional reference (<c>Sheet1:Sheet3!A1</c>) is not adjusted by an edit of one of its
/// worksheets, because the edit does not happen on the others; references into other workbooks (<c>[1]Sheet1!A1</c>) are never adjusted;
/// structured references and names are left to their tables and definitions.
/// </para>
/// <para>
/// <b>Renames.</b> Every worksheet prefix that names the old name, alone or as an end of a three-dimensional prefix, in this workbook, is written
/// again with the new name, quoted when the name needs it (<see cref="SheetNameQuoting"/>); the reference after it is kept as written.
/// </para>
/// </remarks>
internal sealed class ReferenceRewriter
{
    private const string RefError = "#REF!";

    private readonly ChartWorkbook _workbook;
    private readonly Worksheet _sheet;
    private readonly string _sheetName;
    private readonly WorksheetStructureEdit? _edit;
    private readonly string? _oldName;

    private ReferenceRewriter(Worksheet sheet, WorksheetStructureEdit? edit, string? oldName)
    {
        _workbook = sheet.Workbook;
        _sheet = sheet;
        _sheetName = sheet.Name;
        _edit = edit;
        _oldName = oldName;
    }

    /// <summary>Gets the worksheet that was edited or renamed.</summary>
    internal Worksheet Worksheet => _sheet;

    /// <summary>Gets the structural edit, or <see langword="null"/> for a rename.</summary>
    internal WorksheetStructureEdit? Edit => _edit;

    /// <summary>Gets the name that the worksheet had before a rename, or <see langword="null"/> for a structural edit.</summary>
    internal string? OldName => _oldName;

    /// <summary>Creates the rewriter of a structural edit. It must be created before the edit, while the worksheet still has the name that references use.</summary>
    /// <param name="sheet">The worksheet whose rows or columns are inserted or deleted.</param>
    /// <param name="edit">The edit.</param>
    /// <returns>The rewriter.</returns>
    internal static ReferenceRewriter ForStructure(Worksheet sheet, WorksheetStructureEdit edit)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new ReferenceRewriter(sheet, edit, null);
    }

    /// <summary>Creates the rewriter of a rename, after the worksheet took its new name.</summary>
    /// <param name="sheet">The worksheet, which has its new name.</param>
    /// <param name="oldName">The name that it had.</param>
    /// <returns>The rewriter.</returns>
    internal static ReferenceRewriter ForRename(Worksheet sheet, string oldName)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(oldName);
        return new ReferenceRewriter(sheet, null, oldName);
    }

    /// <summary>Rewrites the text of a chart reference (section 6.11.10), in which a reference without a worksheet addresses the first worksheet.</summary>
    /// <param name="text">The reference text.</param>
    /// <returns>The rewritten text, or <paramref name="text"/> itself when the edit does not touch it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal string RewriteChartReference(string text)
    {
        IReadOnlyList<Worksheet> sheets = _workbook.Worksheets;
        return RewriteFormula(text, sheets.Count > 0 ? sheets[0] : null);
    }

    /// <summary>Rewrites formula text: the formula of a cell, a defined name, a chart reference or the formula of a range rule.</summary>
    /// <param name="formula">The text without the leading <c>=</c>.</param>
    /// <param name="defaultSheet">The worksheet of the references that name none, or <see langword="null"/> when they float (defined names).</param>
    /// <returns>The rewritten text, or <paramref name="formula"/> itself when the edit does not touch it or the text does not tokenize.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    internal string RewriteFormula(string formula, Worksheet? defaultSheet)
    {
        ArgumentNullException.ThrowIfNull(formula);
        if (formula.Length == 0 || !FormulaTokenizer.TryTokenize(formula, _workbook.Options, null, out FormulaToken[]? tokens, out _, out _))
        {
            return formula;
        }

        var splicer = new Splicer(formula);
        bool defaultIsEdited = defaultSheet is not null && ReferenceEquals(defaultSheet, _sheet);
        for (int i = 0; i < tokens.Length; i++)
        {
            FormulaToken token = tokens[i];
            if (token.Kind == FormulaTokenKind.SheetPrefix)
            {
                if (_oldName is not null && RenamedPrefix(token.SheetPrefix!) is { } renamed)
                {
                    splicer.Replace(token.Start, token.End, renamed);
                }

                continue;
            }

            if (_edit is not { } edit || token.Kind is not (FormulaTokenKind.Cell or FormulaTokenKind.RowRange or FormulaTokenKind.ColumnRange))
            {
                continue;
            }

            bool onEdited = i > 0 && tokens[i - 1].Kind == FormulaTokenKind.SheetPrefix ? TargetsEditedSheet(tokens[i - 1].SheetPrefix!) : defaultIsEdited;
            int last = i;
            string? replacement = null;
            if (token.Kind == FormulaTokenKind.Cell && i + 2 < tokens.Length && tokens[i + 1].Kind == FormulaTokenKind.Colon && tokens[i + 2].Kind == FormulaTokenKind.Cell)
            {
                last = i + 2;
                if (onEdited)
                {
                    replacement = MoveArea(formula, token, tokens[last], edit);
                }
            }
            else if (onEdited)
            {
                replacement = token.Kind == FormulaTokenKind.Cell ? MoveCell(token, edit) : MoveLines(token, edit);
            }

            if (replacement is not null)
            {
                int end = tokens[last].End;
                if (ReferenceEquals(replacement, RefError) && last + 1 < tokens.Length && tokens[last + 1].Kind == FormulaTokenKind.Spill)
                {
                    end = tokens[last + 1].End;
                    last++;
                }

                splicer.Replace(token.Start, end, replacement);
            }

            i = last;
        }

        return splicer.Finish();
    }

    /// <summary>
    /// Rewrites the cell formulas of every worksheet and the defined names of the workbook. The cells of the edited worksheet are rewritten where
    /// they are; moving them is the caller's. Shared-formula groups are expanded first (FR-CHM-278): on the edited worksheet every group, and on
    /// the others each group of which the formula of a cell changes, becomes normal formulas with the anchor's text moved to each cell.
    /// </summary>
    /// <param name="changedCells">Receives the cells whose formula changed, on worksheets other than the edited one for a structural edit, on all for a rename.</param>
    /// <param name="changedNames">Receives the defined names that were replaced, with the names that replaced them.</param>
    internal void RewriteWorkbook(List<RewrittenCell> changedCells, List<(DefinedName Old, DefinedName New)> changedNames)
    {
        ArgumentNullException.ThrowIfNull(changedCells);
        ArgumentNullException.ThrowIfNull(changedNames);
        foreach (Worksheet sheet in _workbook.Worksheets)
        {
            bool isEdited = _edit is not null && ReferenceEquals(sheet, _sheet);
            RewriteCells(sheet, expandAllGroups: isEdited, isEdited ? null : changedCells);
        }

        IReadOnlyList<DefinedName> names = _workbook.DefinedNames;
        for (int i = 0; i < names.Count; i++)
        {
            DefinedName name = names[i];
            string formula = RewriteFormula(name.Formula, null);
            if (!ReferenceEquals(formula, name.Formula))
            {
                DefinedName replaced = name with { Formula = formula };
                _workbook.ReplaceDefinedName(i, replaced);
                changedNames.Add((name, replaced));
            }
        }
    }

    /// <summary>
    /// Moves a list of rectangles as <c>x:mergeCell@ref</c>, <c>x:hyperlink@ref</c> and <c>sqref</c> hold them (cells and ranges without
    /// <c>$</c> or worksheet, separated by spaces) through structural edits in order. A part that is not a cell or a range is kept as it is.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="edits">The edits of the worksheet, oldest first.</param>
    /// <returns>The moved text, <paramref name="text"/> itself when nothing moves, or <see langword="null"/> when every rectangle is gone.</returns>
    internal static string? MapRangeList(string text, IReadOnlyList<WorksheetStructureEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(edits);
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var builder = new StringBuilder(text.Length);
        bool changed = false;
        foreach (string part in parts)
        {
            string? moved = part;
            if (WorksheetReader.TryParseRange(part, out GridRange range))
            {
                GridRange original = range;
                bool kept = true;
                foreach (WorksheetStructureEdit edit in edits)
                {
                    if (!edit.TryMapRange(ref range))
                    {
                        kept = false;
                        break;
                    }
                }

                moved = !kept ? null : range == original ? part : FormatRange(range);
            }

            if (!ReferenceEquals(moved, part))
            {
                changed = true;
            }

            if (moved is not null)
            {
                if (builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(moved);
            }
        }

        if (!changed)
        {
            return text;
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    /// <summary>Writes a rectangle as <c>A1</c> or <c>A1:B2</c>, without <c>$</c> markers.</summary>
    /// <param name="range">The rectangle.</param>
    /// <returns>The text.</returns>
    internal static string FormatRange(GridRange range)
    {
        string first = WorksheetWriter.Address(range.FirstRow, range.FirstColumn);
        return range.FirstRow == range.LastRow && range.FirstColumn == range.LastColumn
            ? first
            : first + ":" + WorksheetWriter.Address(range.LastRow, range.LastColumn);
    }

    // Expands shared groups as needed and rewrites the formulas of one worksheet where the cells are.
    private void RewriteCells(Worksheet sheet, bool expandAllGroups, List<RewrittenCell>? changed)
    {
        CellStore store = sheet.Store;
        if (store.Count == 0)
        {
            return;
        }

        StoredCell[] cells = store.GetOrdered();
        Dictionary<int, (int Row, int Column, string Text)>? anchors = null;
        foreach (StoredCell cell in cells)
        {
            if (cell.Record.FormulaDetails is { IsSharedAnchor: true, SharedIndex: { } group } && cell.Record.Formula is { } text)
            {
                anchors ??= [];
                anchors[group] = (cell.Row, cell.Column, text);
            }
        }

        // The text of each formula cell as it reads now, and as the edit leaves it.
        var texts = new (string? Current, string? Rewritten)[cells.Length];
        HashSet<int>? expand = null;
        for (int k = 0; k < cells.Length; k++)
        {
            ref readonly StoredCell cell = ref cells[k];
            string? current = cell.Record.Formula;
            int? group = cell.Record.FormulaDetails is { Kind: CellFormulaKind.Shared, SharedIndex: { } index } ? index : null;
            (int Row, int Column, string Text) anchor = default;
            bool member = group is not null && anchors is not null && anchors.TryGetValue(group.Value, out anchor);
            if (current is null && member)
            {
                current = FormulaReferenceShifter.Shift(anchor.Text!, cell.Row - anchor.Row, cell.Column - anchor.Column);
            }

            if (current is null)
            {
                continue;
            }

            string rewritten = RewriteFormula(current, sheet);
            texts[k] = (current, rewritten);
            if (member && (expandAllGroups || !ReferenceEquals(rewritten, current)))
            {
                expand ??= [];
                _ = expand.Add(group!.Value);
            }
        }

        for (int k = 0; k < cells.Length; k++)
        {
            ref readonly StoredCell cell = ref cells[k];
            (string? current, string? rewritten) = texts[k];
            if (current is null)
            {
                continue;
            }

            CellRecord record = cell.Record;
            bool expanded = record.FormulaDetails is { Kind: CellFormulaKind.Shared, SharedIndex: { } group } && expand is not null && expand.Contains(group);
            if (!expanded && (record.FormulaDetails is { Kind: CellFormulaKind.Shared } || ReferenceEquals(rewritten, current)))
            {
                continue;
            }

            record.Formula = rewritten;
            if (expanded)
            {
                record.FormulaDetails = Unshare(record.FormulaDetails!);
            }

            store.Put(cell.Row, cell.Column, in record);
            changed?.Add(new RewrittenCell(sheet, cell.Row, cell.Column));
        }
    }

    // The details of a member of an expanded group: a normal formula that keeps ca and the other attributes.
    private static CellFormulaDetails? Unshare(CellFormulaDetails details)
    {
        return details.CalculateAlways || details.OtherAttributes.Count > 0
            ? new CellFormulaDetails { Kind = CellFormulaKind.Normal, CalculateAlways = details.CalculateAlways, OtherAttributes = details.OtherAttributes }
            : null;
    }

    private bool TargetsEditedSheet(FormulaSheetPrefix prefix)
    {
        return prefix.WorkbookIndex is null or 0
            && prefix.FirstSheet is { } first
            && string.Equals(first, _sheetName, StringComparison.OrdinalIgnoreCase)
            && (prefix.LastSheet is null || string.Equals(prefix.LastSheet, first, StringComparison.OrdinalIgnoreCase));
    }

    private string? RenamedPrefix(FormulaSheetPrefix prefix)
    {
        if (prefix.WorkbookIndex is not (null or 0) || prefix.FirstSheet is null)
        {
            return null;
        }

        bool first = string.Equals(prefix.FirstSheet, _oldName, StringComparison.OrdinalIgnoreCase);
        bool last = prefix.LastSheet is not null && string.Equals(prefix.LastSheet, _oldName, StringComparison.OrdinalIgnoreCase);
        if (!first && !last)
        {
            return null;
        }

        string newFirst = first ? _sheetName : prefix.FirstSheet;
        string? newLast = last ? _sheetName : prefix.LastSheet;
        bool quote = SheetNameQuoting.RequiresQuotes(newFirst) || (newLast is not null && SheetNameQuoting.RequiresQuotes(newLast));
        var builder = new StringBuilder();
        if (prefix.WorkbookIndex is { } index)
        {
            builder.Append('[').Append(index.ToString(CultureInfo.InvariantCulture)).Append(']');
        }

        builder.Append(newFirst);
        if (newLast is not null)
        {
            builder.Append(':').Append(newLast);
        }

        string body = builder.ToString();
        return (quote ? SheetNameQuoting.Quote(body) : body) + "!";
    }

    // One cell: null when it does not move, #REF! when it is gone.
    private static string? MoveCell(FormulaToken cell, WorksheetStructureEdit edit)
    {
        int index = edit.IsColumns ? cell.Column : cell.Row;
        int moved = edit.Map(index);
        if (moved < 0)
        {
            return RefError;
        }

        if (moved == index)
        {
            return null;
        }

        var builder = new StringBuilder(10);
        AppendCell(builder, edit.IsColumns ? cell.Row : moved, edit.IsColumns ? moved : cell.Column, cell.RowAbsolute, cell.ColumnAbsolute);
        return builder.ToString();
    }

    // A range of two cells, either corner first.
    private static string? MoveArea(string formula, FormulaToken start, FormulaToken end, WorksheetStructureEdit edit)
    {
        int a = edit.IsColumns ? start.Column : start.Row;
        int b = edit.IsColumns ? end.Column : end.Row;
        int first = Math.Min(a, b);
        int last = Math.Max(a, b);
        if (!edit.TryMapSpan(ref first, ref last))
        {
            return RefError;
        }

        int newA = a <= b ? first : last;
        int newB = a <= b ? last : first;
        if (newA == a && newB == b)
        {
            return null;
        }

        var builder = new StringBuilder(24);
        AppendMovedCell(builder, formula, start, newA, a, edit.IsColumns);
        builder.Append(':');
        AppendMovedCell(builder, formula, end, newB, b, edit.IsColumns);
        return builder.ToString();
    }

    // Whole rows on a row edit, whole columns on a column edit; the other kind spans the axis and does not move.
    private static string? MoveLines(FormulaToken lines, WorksheetStructureEdit edit)
    {
        if ((lines.Kind == FormulaTokenKind.ColumnRange) != edit.IsColumns)
        {
            return null;
        }

        int a = lines.RangeStart;
        int b = lines.RangeEnd;
        int first = Math.Min(a, b);
        int last = Math.Max(a, b);
        if (!edit.TryMapSpan(ref first, ref last))
        {
            return RefError;
        }

        int newA = a <= b ? first : last;
        int newB = a <= b ? last : first;
        if (newA == a && newB == b)
        {
            return null;
        }

        var builder = new StringBuilder(16);
        AppendLine(builder, newA, lines.RangeStartAbsolute, edit.IsColumns);
        builder.Append(':');
        AppendLine(builder, newB, lines.RangeEndAbsolute, edit.IsColumns);
        return builder.ToString();
    }

    // A corner of a range: as written when its coordinate on the axis does not move.
    private static void AppendMovedCell(StringBuilder builder, string formula, FormulaToken cell, int moved, int original, bool columns)
    {
        if (moved == original)
        {
            builder.Append(cell.Slice(formula));
            return;
        }

        AppendCell(builder, columns ? cell.Row : moved, columns ? moved : cell.Column, cell.RowAbsolute, cell.ColumnAbsolute);
    }

    private static void AppendCell(StringBuilder builder, int row, int column, bool rowAbsolute, bool columnAbsolute)
    {
        if (columnAbsolute)
        {
            builder.Append('$');
        }

        builder.Append(CellReferenceFormatter.ColumnName(column));
        if (rowAbsolute)
        {
            builder.Append('$');
        }

        builder.Append((row + 1).ToString(CultureInfo.InvariantCulture));
    }

    private static void AppendLine(StringBuilder builder, int index, bool absolute, bool columns)
    {
        if (absolute)
        {
            builder.Append('$');
        }

        builder.Append(columns ? CellReferenceFormatter.ColumnName(index) : (index + 1).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Builds the rewritten text from the original and the replaced spans, in order; nothing is allocated when nothing is replaced.</summary>
    private struct Splicer(string text)
    {
        private StringBuilder? _builder;
        private int _copied;

        internal void Replace(int start, int end, string replacement)
        {
            _builder ??= new StringBuilder(text.Length + 16);
            _builder.Append(text, _copied, start - _copied).Append(replacement);
            _copied = end;
        }

        internal readonly string Finish()
        {
            return _builder is null ? text : _builder.Append(text, _copied, text.Length - _copied).ToString();
        }
    }
}
