// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>Resolves a defined name to what it refers to, for the <see cref="ReferenceResolver"/> (T16.20.04).</summary>
internal interface IReferenceNameResolver
{
    /// <summary>Resolves a name.</summary>
    /// <param name="name">The name as written, with its worksheet or workbook prefix.</param>
    /// <param name="resolver">The resolver that asked, whose worksheet is the context of the formula.</param>
    /// <returns>What the name refers to, or <see langword="null"/> when the name is not defined (the resolver then gives <c>#NAME?</c>).</returns>
    ReferenceValue? Resolve(FormulaNameExpression name, ReferenceResolver resolver);
}

/// <summary>Resolves a reference into another workbook from the cached values of its external-link part (T16.23.06).</summary>
internal interface IExternalReferenceResolver
{
    /// <summary>Resolves a reference into another workbook.</summary>
    /// <param name="reference">The reference as written.</param>
    /// <returns>What the reference resolves to; the <see cref="ReferenceValueKind.External"/> value of the reference itself when it stays external.</returns>
    ReferenceValue Resolve(ExternalReference reference);
}

/// <summary>
/// Gives the spill ranges that a recalculation has decided but not committed yet (spec 16 section 6.12.8, T16.22.06). The
/// <see cref="IFormulaCellValues"/> of a recalculation implements it, so that a spill reference <c>A1#</c> read later in the same recalculation
/// addresses the anchor's new spill range.
/// </summary>
internal interface ISpillRangeSource
{
    /// <summary>Finds the spill range that the recalculation decided for a dynamic-array anchor.</summary>
    /// <param name="sheet">The worksheet of the anchor.</param>
    /// <param name="row">The zero-based row of the anchor.</param>
    /// <param name="column">The zero-based column of the anchor.</param>
    /// <param name="range">The decided range: the anchor alone when its result is one value or its spill is blocked.</param>
    /// <returns><see langword="true"/> when the recalculation evaluated the cell as a dynamic-array anchor.</returns>
    bool TryGetSpillRange(Worksheet sheet, int row, int column, out GridRange range);
}

/// <summary>
/// Resolves the references of a formula tree to the cells and areas they cover (spec 16 section 6.11, FR-CHM-301): A1 cells and ranges with or
/// without <c>$</c>, whole columns and rows, worksheet-qualified references and three-dimensional references over consecutive worksheets,
/// intersections, unions, the range operator, <c>#REF!</c>, spill references and the chart reference forms of section 6.11.10. A name goes to the
/// <see cref="IReferenceNameResolver"/> and a reference into another workbook to the <see cref="IExternalReferenceResolver"/>.
/// </summary>
/// <remarks>
/// <para>
/// Rules beyond the text of the spec. A reference to a worksheet that the workbook does not have is <c>#REF!</c>. A three-dimensional reference
/// covers the worksheets from the first to the last named in the order the workbook has now, whichever of the two comes first; a worksheet moved
/// into or out of the span changes what the reference covers. The range operator <c>:</c> needs references on one worksheet and gives
/// <c>#VALUE!</c> otherwise, and so does a union. An intersection of references that share no cell, on one worksheet or on two, is
/// <c>#NULL!</c>. An operand of an operator that is not a reference (a number, a call) makes the whole expression no reference, which
/// <see cref="TryResolve"/> reports with <see langword="false"/>. An error operand is the result, the left one first. A reference into another
/// workbook combined by an operator gives <c>#VALUE!</c>. A spill reference <c>A1#</c> resolves to the range that the anchor's <c>x:f@ref</c>
/// holds when the anchor is a dynamic-array formula (or the range a recalculation decided), <c>#SPILL!</c> when the anchor's spill is blocked, and
/// <c>#REF!</c> otherwise. Structured references and the references that a function
/// returns are not resolved here.
/// </para>
/// <para>
/// The walk keeps an explicit stack, because a chain of unions or ranges is as long as the formula allows; only the depth of the parentheses is
/// bounded by the parser.
/// </para>
/// </remarks>
internal sealed class ReferenceResolver
{
    private readonly Worksheet? _sheet;
    private readonly IReferenceNameResolver? _names;
    private readonly IExternalReferenceResolver? _externalLinks;
    private readonly bool _relativeToOrigin;
    private readonly int _originRow;
    private readonly int _originColumn;

    /// <summary>Initializes a resolver.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="sheet">The worksheet of the formula, which a reference without a worksheet prefix addresses, or <see langword="null"/> for the first worksheet (a chart reference).</param>
    /// <param name="names">Resolves defined names, or <see langword="null"/> when every name is undefined.</param>
    /// <param name="externalLinks">Resolves references into other workbooks, or <see langword="null"/> to keep them as <see cref="ReferenceValueKind.External"/> values.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    internal ReferenceResolver(ChartWorkbook workbook, Worksheet? sheet = null, IReferenceNameResolver? names = null, IExternalReferenceResolver? externalLinks = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        Workbook = workbook;
        _sheet = sheet;
        _names = names;
        _externalLinks = externalLinks;
    }

    private ReferenceResolver(ReferenceResolver source, Worksheet? sheet, int originRow, int originColumn)
    {
        Workbook = source.Workbook;
        _sheet = sheet;
        _names = source._names;
        _externalLinks = source._externalLinks;
        _relativeToOrigin = true;
        _originRow = originRow;
        _originColumn = originColumn;
    }

    /// <summary>Gets the workbook.</summary>
    internal ChartWorkbook Workbook { get; }

    /// <summary>Gets the worksheet that a reference without a worksheet prefix addresses, or <see langword="null"/> when the workbook has none.</summary>
    internal Worksheet? CurrentSheet => _sheet ?? (Workbook.Worksheets.Count > 0 ? Workbook.Worksheets[0] : null);

    /// <summary>Gets the resolver of defined names, or <see langword="null"/> when every name is undefined; the evaluator asks it for names that hold constants and formulas.</summary>
    internal IReferenceNameResolver? Names => _names;

    /// <summary>
    /// Makes the resolver of a defined name that is used in a formula cell (FR-CHM-302): the relative references of the name are offsets from
    /// <c>A1</c>, so each one is moved by the row and the column of the cell, and a result beyond the grid wraps around its far edge, as Excel
    /// stores a reference above or to the left of the cell. A coordinate with a <c>$</c> is kept. The hooks for names and for other workbooks are
    /// those of this resolver.
    /// </summary>
    /// <param name="sheet">The worksheet that a reference without a worksheet prefix addresses, or <see langword="null"/> for the first worksheet.</param>
    /// <param name="row">The zero-based row of the formula cell; 0 for a chart reference, which has no cell.</param>
    /// <param name="column">The zero-based column of the formula cell; 0 for a chart reference.</param>
    /// <returns>The resolver.</returns>
    internal ReferenceResolver ForName(Worksheet? sheet, int row, int column)
    {
        return new ReferenceResolver(this, sheet, row, column);
    }

    /// <summary>Resolves the references of an expression.</summary>
    /// <param name="expression">The tree, or a subtree.</param>
    /// <param name="value">What the expression refers to, when it is a reference.</param>
    /// <param name="cells">
    /// The values of a recalculation, whose spill ranges and anchor values spill references read (<see cref="SpillOf"/>), or <see langword="null"/> for
    /// the committed ones.
    /// </param>
    /// <returns><see langword="true"/> when the expression is a reference (or a reference error); <see langword="false"/> for anything else.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    internal bool TryResolve(FormulaExpression expression, [NotNullWhen(true)] out ReferenceValue? value, IFormulaCellValues? cells = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (expression is not (FormulaParenthesesExpression or FormulaBinaryExpression or FormulaUnaryExpression))
        {
            // Most formulas refer to cells without an operator, which needs no stack.
            return TryResolveLeaf(expression, out value);
        }

        value = null;
        var pending = new Stack<(FormulaExpression Node, bool Visited)>();
        var results = new Stack<ReferenceValue>();
        pending.Push((expression, false));
        while (pending.Count > 0)
        {
            (FormulaExpression node, bool visited) = pending.Pop();
            switch (node)
            {
                case FormulaParenthesesExpression group:
                    pending.Push((group.Inner, false));
                    break;

                case FormulaBinaryExpression { Operator: FormulaBinaryOperator.Range or FormulaBinaryOperator.Intersection or FormulaBinaryOperator.Union } binary:
                    if (!visited)
                    {
                        pending.Push((node, true));
                        pending.Push((binary.Right, false));
                        pending.Push((binary.Left, false));
                        break;
                    }

                    ReferenceValue right = results.Pop();
                    ReferenceValue left = results.Pop();
                    results.Push(Combine(binary.Operator, left, right));
                    break;

                case FormulaUnaryExpression { Operator: FormulaUnaryOperator.Spill } spill:
                    if (!visited)
                    {
                        pending.Push((node, true));
                        pending.Push((spill.Operand, false));
                        break;
                    }

                    results.Push(SpillOf(results.Pop(), cells));
                    break;

                default:
                    if (!TryResolveLeaf(node, out ReferenceValue? leaf))
                    {
                        return false;
                    }

                    results.Push(leaf);
                    break;
            }
        }

        value = results.Pop();
        return true;
    }

    /// <summary>
    /// Resolves the text of a chart reference (<c>c:f</c>, <c>cx:f</c>, spec 16 section 6.11.10): a cell, a range, whole columns or rows (on the
    /// worksheet named, or on the first worksheet), a union of such references in parentheses, a defined name, or a spill reference. Its cells come
    /// in area order from <see cref="ReferenceValue.EnumerateCells"/>.
    /// </summary>
    /// <param name="text">The reference text without <c>=</c>.</param>
    /// <param name="value">What the text refers to, when it has one of the forms.</param>
    /// <returns><see langword="false"/> for any other text, which the chart keeps verbatim with no cells.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal bool TryResolveChartReference(string text, [NotNullWhen(true)] out ReferenceValue? value)
    {
        ArgumentNullException.ThrowIfNull(text);
        value = null;
        if (!FormulaParser.TryParse(text, FormulaParseContext.ChartReference, Workbook.Options, null, out FormulaExpression? tree, out _, out _)
            || !IsChartForm(tree))
        {
            return false;
        }

        return TryResolve(tree, out value);
    }

    // The four forms: a reference, a union of references (parenthesized or at the top level), a name, a spill reference; no 3-D reference.
    private static bool IsChartForm(FormulaExpression tree)
    {
        var pending = new Stack<FormulaExpression>();
        pending.Push(tree);
        while (pending.Count > 0)
        {
            FormulaExpression node = pending.Pop();
            switch (node)
            {
                case FormulaParenthesesExpression group:
                    pending.Push(group.Inner);
                    break;
                case FormulaBinaryExpression { Operator: FormulaBinaryOperator.Union } union:
                    pending.Push(union.Right);
                    pending.Push(union.Left);
                    break;
                case FormulaUnaryExpression { Operator: FormulaUnaryOperator.Spill, Operand: FormulaCellExpression or FormulaNameExpression }:
                    break;
                case FormulaCellExpression { Sheet.LastSheet: null }:
                case FormulaAreaExpression { Sheet.LastSheet: null }:
                case FormulaLineRangeExpression { Sheet.LastSheet: null }:
                case FormulaCellExpression { Sheet: null }:
                case FormulaAreaExpression { Sheet: null }:
                case FormulaLineRangeExpression { Sheet: null }:
                case FormulaNameExpression:
                case FormulaErrorExpression { Error: CellError.Ref }:
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private bool TryResolveLeaf(FormulaExpression node, [NotNullWhen(true)] out ReferenceValue? value)
    {
        switch (node)
        {
            case FormulaCellExpression cell:
                int cellRow = ShiftRow(cell.Cell.Row, cell.Cell.RowAbsolute);
                int cellColumn = ShiftColumn(cell.Cell.Column, cell.Cell.ColumnAbsolute);
                value = Resolve(cell.Sheet, cellRow, cellColumn, cellRow, cellColumn);
                return true;
            case FormulaAreaExpression area:
                int firstRow = ShiftRow(area.First.Row, area.First.RowAbsolute);
                int firstColumn = ShiftColumn(area.First.Column, area.First.ColumnAbsolute);
                int lastRow = ShiftRow(area.Last.Row, area.Last.RowAbsolute);
                int lastColumn = ShiftColumn(area.Last.Column, area.Last.ColumnAbsolute);
                value = Resolve(
                    area.Sheet,
                    Math.Min(firstRow, lastRow),
                    Math.Min(firstColumn, lastColumn),
                    Math.Max(firstRow, lastRow),
                    Math.Max(firstColumn, lastColumn));
                return true;
            case FormulaLineRangeExpression line:
                int first = line.IsColumns ? ShiftColumn(line.First, line.FirstAbsolute) : ShiftRow(line.First, line.FirstAbsolute);
                int last = line.IsColumns ? ShiftColumn(line.Last, line.LastAbsolute) : ShiftRow(line.Last, line.LastAbsolute);
                int low = Math.Min(first, last);
                int high = Math.Max(first, last);
                value = line.IsColumns
                    ? Resolve(line.Sheet, 0, low, SpreadsheetGrid.MaxRows - 1, high)
                    : Resolve(line.Sheet, low, 0, high, SpreadsheetGrid.MaxColumns - 1);
                return true;
            case FormulaErrorExpression { Error: CellError.Ref }:
                value = ReferenceValue.ForError(CellError.Ref);
                return true;
            case FormulaNameExpression { Prefix: not FormulaPrefix.Parameter } name:
                // A parameter of LET is bound by the evaluation, not by the workbook.
                value = ResolveName(name);
                return true;
            default:
                value = null;
                return false;
        }
    }

    // A relative coordinate of a defined name is an offset from A1 (FR-CHM-302): it is moved by the formula cell and wraps at the edge of the grid.
    private int ShiftRow(int row, bool absolute)
    {
        return absolute || !_relativeToOrigin ? row : (row + _originRow) % SpreadsheetGrid.MaxRows;
    }

    private int ShiftColumn(int column, bool absolute)
    {
        return absolute || !_relativeToOrigin ? column : (column + _originColumn) % SpreadsheetGrid.MaxColumns;
    }

    private ReferenceValue ResolveName(FormulaNameExpression name)
    {
        if (name.Sheet is { WorkbookIndex: > 0 } external)
        {
            return Hand(new ExternalReference(external.WorkbookIndex!.Value, external.FirstSheet, external.LastSheet, name.Name, []));
        }

        return _names?.Resolve(name, this) ?? ReferenceValue.ForError(CellError.Name);
    }

    // One rectangle on the worksheets that the prefix names: the worksheet of the formula, one worksheet, a span of worksheets or another workbook.
    private ReferenceValue Resolve(FormulaSheetPrefix? prefix, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        if (prefix is { WorkbookIndex: > 0 })
        {
            var area = new GridRange(firstRow, firstColumn, lastRow, lastColumn);
            return Hand(new ExternalReference(prefix.WorkbookIndex.Value, prefix.FirstSheet, prefix.LastSheet, null, [area]));
        }

        IReadOnlyList<Worksheet> sheets = Workbook.Worksheets;
        int first;
        int last;
        if (prefix?.FirstSheet is null)
        {
            Worksheet? current = CurrentSheet;
            first = current is null ? -1 : IndexOf(sheets, current);
            last = first;
        }
        else
        {
            first = IndexOf(sheets, prefix.FirstSheet);
            last = prefix.LastSheet is null ? first : IndexOf(sheets, prefix.LastSheet);
        }

        if (first < 0 || last < 0)
        {
            return ReferenceValue.ForError(CellError.Ref);
        }

        int low = Math.Min(first, last);
        int high = Math.Max(first, last);
        var blocks = new ReferenceBlock[high - low + 1];
        for (int i = low; i <= high; i++)
        {
            blocks[i - low] = new ReferenceBlock(sheets[i], firstRow, firstColumn, lastRow, lastColumn);
        }

        return ReferenceValue.ForBlocks(blocks);
    }

    private ReferenceValue Hand(ExternalReference reference)
    {
        return _externalLinks is null ? ReferenceValue.ForExternal(reference) : _externalLinks.Resolve(reference);
    }

    private static int IndexOf(IReadOnlyList<Worksheet> sheets, Worksheet sheet)
    {
        for (int i = 0; i < sheets.Count; i++)
        {
            if (ReferenceEquals(sheets[i], sheet))
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOf(IReadOnlyList<Worksheet> sheets, string name)
    {
        for (int i = 0; i < sheets.Count; i++)
        {
            if (string.Equals(sheets[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Applies a reference operator to two resolved operands: the range operator, the intersection or the union. The evaluator calls it for operands
    /// that are not written as references, such as a function that returns one (<c>A1:INDEX(A:A,10)</c>).
    /// </summary>
    /// <param name="op">The operator: <see cref="FormulaBinaryOperator.Range"/>, <see cref="FormulaBinaryOperator.Intersection"/> or <see cref="FormulaBinaryOperator.Union"/>.</param>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The combined reference, or the error: the left operand's error first.</returns>
    internal static ReferenceValue Combine(FormulaBinaryOperator op, ReferenceValue left, ReferenceValue right)
    {
        if (left.Kind == ReferenceValueKind.Error)
        {
            return left;
        }

        if (right.Kind == ReferenceValueKind.Error)
        {
            return right;
        }

        if (left.Kind != ReferenceValueKind.Blocks || right.Kind != ReferenceValueKind.Blocks)
        {
            return ReferenceValue.ForError(CellError.Value);
        }

        return op switch
        {
            FormulaBinaryOperator.Intersection => Intersect(left, right),
            FormulaBinaryOperator.Union => Join(left, right),
            _ => Span(left, right),
        };
    }

    // The smallest rectangle that holds both operands, which must lie on one worksheet.
    private static ReferenceValue Span(ReferenceValue left, ReferenceValue right)
    {
        Worksheet? sheet = SingleSheet(left, right);
        if (sheet is null)
        {
            return ReferenceValue.ForError(CellError.Value);
        }

        int firstRow = int.MaxValue;
        int firstColumn = int.MaxValue;
        int lastRow = int.MinValue;
        int lastColumn = int.MinValue;
        foreach (ReferenceValue operand in new[] { left, right })
        {
            foreach (ReferenceBlock block in operand.Blocks)
            {
                firstRow = Math.Min(firstRow, block.FirstRow);
                firstColumn = Math.Min(firstColumn, block.FirstColumn);
                lastRow = Math.Max(lastRow, block.LastRow);
                lastColumn = Math.Max(lastColumn, block.LastColumn);
            }
        }

        return ReferenceValue.ForBlocks([new ReferenceBlock(sheet, firstRow, firstColumn, lastRow, lastColumn)]);
    }

    // The areas of both operands in order, on one worksheet.
    private static ReferenceValue Join(ReferenceValue left, ReferenceValue right)
    {
        if (SingleSheet(left, right) is null)
        {
            return ReferenceValue.ForError(CellError.Value);
        }

        var blocks = new ReferenceBlock[left.Blocks.Count + right.Blocks.Count];
        for (int i = 0; i < left.Blocks.Count; i++)
        {
            blocks[i] = left.Blocks[i];
        }

        for (int i = 0; i < right.Blocks.Count; i++)
        {
            blocks[left.Blocks.Count + i] = right.Blocks[i];
        }

        return ReferenceValue.ForBlocks(blocks);
    }

    // The cells that both operands cover, area by area: the areas of the left operand in order, each cut by the areas of the right one in order.
    private static ReferenceValue Intersect(ReferenceValue left, ReferenceValue right)
    {
        var blocks = new List<ReferenceBlock>();
        foreach (ReferenceBlock a in left.Blocks)
        {
            foreach (ReferenceBlock b in right.Blocks)
            {
                if (!ReferenceEquals(a.Sheet, b.Sheet))
                {
                    continue;
                }

                var common = new ReferenceBlock(
                    a.Sheet,
                    Math.Max(a.FirstRow, b.FirstRow),
                    Math.Max(a.FirstColumn, b.FirstColumn),
                    Math.Min(a.LastRow, b.LastRow),
                    Math.Min(a.LastColumn, b.LastColumn));
                if (!common.IsEmpty)
                {
                    blocks.Add(common);
                }
            }
        }

        return blocks.Count == 0 ? ReferenceValue.ForError(CellError.Null) : ReferenceValue.ForBlocks(blocks);
    }

    // The one worksheet that all the areas of both operands lie on, or null when there are several (or none).
    private static Worksheet? SingleSheet(ReferenceValue left, ReferenceValue right)
    {
        Worksheet? sheet = null;
        foreach (ReferenceValue operand in new[] { left, right })
        {
            foreach (ReferenceBlock block in operand.Blocks)
            {
                if (sheet is null)
                {
                    sheet = block.Sheet;
                }
                else if (!ReferenceEquals(sheet, block.Sheet))
                {
                    return null;
                }
            }
        }

        return sheet;
    }

    /// <summary>
    /// Resolves the spill operator <c>A1#</c> (spec 16 section 6.12.8, step 6): the current spill range of the anchor cell, <c>#SPILL!</c> when the
    /// anchor's spill is blocked (its value is <c>#SPILL!</c>), or <c>#REF!</c> when the anchor is no dynamic-array formula.
    /// </summary>
    /// <param name="anchor">The resolved operand.</param>
    /// <param name="cells">
    /// The values of a recalculation: when it is an <see cref="ISpillRangeSource"/>, the spill ranges it decided come before the committed ones, and
    /// the anchor's value is read through it. <see langword="null"/> reads the committed state.
    /// </param>
    /// <returns>The spill range, or the error.</returns>
    internal static ReferenceValue SpillOf(ReferenceValue anchor, IFormulaCellValues? cells = null)
    {
        if (anchor.Kind == ReferenceValueKind.Error)
        {
            return anchor;
        }

        if (anchor.Kind == ReferenceValueKind.Blocks && anchor.Blocks.Count == 1 && anchor.Blocks[0] is { CellCount: 1 } cell)
        {
            bool stored = cell.Sheet.Store.TryGet(cell.FirstRow, cell.FirstColumn, out CellRecord record);
            GridRange? range = null;
            if (cells is ISpillRangeSource pending && pending.TryGetSpillRange(cell.Sheet, cell.FirstRow, cell.FirstColumn, out GridRange decided))
            {
                range = decided;
            }
            else if (stored && record.FormulaDetails is { IsDynamicArray: true, Range: { } committed })
            {
                range = committed;
            }

            if (range is { } spill)
            {
                CellValue value = cells is null ? record.Value : cells.Read(cell.Sheet, cell.FirstRow, cell.FirstColumn);
                return value is { Kind: CellValueKind.Error, Error: CellError.Spill }
                    ? ReferenceValue.ForError(CellError.Spill)
                    : ReferenceValue.ForBlocks([new ReferenceBlock(cell.Sheet, spill.FirstRow, spill.FirstColumn, spill.LastRow, spill.LastColumn)]);
            }
        }

        return ReferenceValue.ForError(anchor.Kind == ReferenceValueKind.External ? CellError.Value : CellError.Ref);
    }
}
