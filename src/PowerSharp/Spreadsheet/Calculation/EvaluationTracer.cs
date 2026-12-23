// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// Builds the <see cref="EvaluationTrace"/> of <see cref="Cell.Explain"/> (spec 16 section 6.12.9, FR-CHM-327): it evaluates the cell's formula on
/// the committed values as a recalculation would, watching the evaluator (<see cref="IEvaluationObserver"/>), and writes nothing.
/// </summary>
/// <remarks>
/// <para>
/// Steps. Each node of the syntax tree that the evaluation reaches is one step, in evaluation order: the operands of an operator and the arguments a
/// function evaluates, so <c>IF</c> shows only the branch it took. Parentheses are not steps. A reference step holds the value of its cell; a range
/// step holds the empty value and lists its first <see cref="EvaluationTraceOptions.MaxRangeValues"/> cells as reference steps. A step whose value
/// is an error that none of its operands had is <see cref="EvaluationStepKind.ErrorOrigin"/>, except a reference that read the error from its cell;
/// the call of an unsupported function is <see cref="EvaluationStepKind.CachedValueKept"/>; a spill reference is
/// <see cref="EvaluationStepKind.Spill"/>. A step past <see cref="EvaluationTraceOptions.MaxSteps"/> or deeper than
/// <see cref="EvaluationTraceOptions.MaxDepth"/> is left out with its subtree and the trace is <see cref="EvaluationTrace.Truncated"/>.
/// </para>
/// <para>
/// Snapshot. References read the committed values: a formula cell without a cached value reads as empty and is not evaluated, and spill references
/// address the committed spill ranges. A cell without a formula is one step: <see cref="EvaluationStepKind.Spill"/> with the anchor's spill range
/// when a dynamic array spilled into it, <see cref="EvaluationStepKind.Constant"/> otherwise. Unparsed text and a data-table formula are one
/// <see cref="EvaluationStepKind.CachedValueKept"/> step. So is a formula that calls <c>TODAY</c>, <c>NOW</c>, <c>RAND</c> or <c>RANDBETWEEN</c>
/// and has a cached value while volatile recalculation is off, because a recalculation keeps that value (section 6.12.1) and no clock is read;
/// otherwise the clock is the workbook's and the random seed 0, as for <c>Cell.Calculate</c>. Unsupported functions are not reported as diagnostics.
/// </para>
/// </remarks>
internal sealed class EvaluationTracer : IEvaluationObserver
{
    private static readonly string[] s_volatileFunctions = ["TODAY", "NOW", "RAND", "RANDBETWEEN"];

    private readonly string _formula;
    private readonly EvaluationTraceOptions _options;
    private readonly FunctionContext _context;
    private readonly List<Frame> _frames = [];
    private EvaluationStep? _root;
    private int _steps;
    private bool _truncated;

    private EvaluationTracer(string formula, EvaluationTraceOptions options, FunctionContext context)
    {
        _formula = formula;
        _options = options;
        _context = context;
    }

    /// <summary>Explains the value of a cell (<see cref="Cell.Explain"/>).</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="options">The bounds of the trace.</param>
    /// <returns>The trace.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A bound of <paramref name="options"/> is below its minimum.</exception>
    internal static EvaluationTrace Explain(Cell cell, EvaluationTraceOptions options)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxSteps, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxDepth, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxRangeValues, nameof(options));

        Worksheet sheet = cell.Worksheet;
        ChartWorkbook workbook = sheet.Workbook;
        int row = cell.Row;
        int column = cell.Column;
        string cellText = Format(sheet, row, column);
        CellRecord record = sheet.Store.TryGet(row, column, out CellRecord stored) ? stored : default;
        CellValue cached = record.Value;
        string? storedText = Recalculator.FormulaTextOf(sheet, row, column, in record);
        if (storedText is null)
        {
            return new EvaluationTrace(cellText, cached, ValueStep(workbook, sheet, row, column, cached), Truncated: false);
        }

        string text = FutureFunctionPrefixes.ToApiText(storedText);
        if (record.FormulaDetails is { Kind: CellFormulaKind.DataTable }
            || !FormulaParser.TryParse(text, FormulaParseContext.CellFormula, workbook.Options, null, out FormulaExpression? tree, out _, out _)
            || (!workbook.Options.RecalculateVolatileFunctions && !cached.IsEmpty && CallsVolatile(tree)))
        {
            return new EvaluationTrace(cellText, cached, new EvaluationStep(text, cached, null, null, EvaluationStepKind.CachedValueKept, []), Truncated: false);
        }

        FunctionContext context = VolatileContext.For(workbook, new RecalculationOptions())
            .CreateFunctionContext(new UnsupportedFunctionLog(null), cached, sheet, row, column);
        var tracer = new EvaluationTracer(text, options, context);
        CellFormulaDetails? details = record.FormulaDetails;
        bool dynamicAnchor = details is { Kind: CellFormulaKind.Array, IsDynamicArray: true };
        bool legacyArray = details is { Kind: CellFormulaKind.Array, IsDynamicArray: false };
        bool arrayMode = dynamicAnchor || legacyArray || details is { IsDynamicEntry: true };
        var evaluator = new FormulaEvaluator(
            new DefinedNameResolver(workbook, sheet, row, column).CreateReferenceResolver(workbook.ExternalValues),
            (row, column),
            new FunctionDispatcher(context))
        {
            DynamicArrays = arrayMode,
            Observer = tracer,
        };

        CellValue value;
        if (!arrayMode)
        {
            value = context.ResolveResult(evaluator.EvaluateResult(tree));
        }
        else
        {
            FormulaValue result = evaluator.EvaluateArrayResult(tree);
            FormulaArrayConstant? array = result.Kind == FormulaValueKind.Array ? result.Array : null;
            if (context.UnsupportedMet && !cached.IsEmpty)
            {
                value = cached;
            }
            else if (array is null)
            {
                value = result.Scalar;
            }
            else if (legacyArray || (array.Rows == 1 && array.Columns == 1))
            {
                value = array.Get(0, 0);
            }
            else
            {
                // The spill of the committed state: blocked, the anchor is #SPILL!.
                var anchor = new CellKey(sheet, row, column);
                GridRange current = details is { IsDynamicArray: true, Range: { } range } ? range : SpillEngine.Single(anchor);
                bool spills = workbook.Recalculator.Spill.TryPlace(anchor, array.Rows, array.Columns, current, null, new Dictionary<CellKey, GridRange>(), out _);
                value = spills ? array.Get(0, 0) : CellValue.FromError(CellError.Spill);
            }
        }

        EvaluationStep root = tracer._root ?? new EvaluationStep(text, value, null, null, EvaluationStepKind.Constant, []);
        return new EvaluationTrace(cellText, value, root, tracer._truncated);
    }

    /// <inheritdoc/>
    public void Enter(FormulaExpression node)
    {
        Frame? parent = _frames.Count > 0 ? _frames[^1] : null;
        bool recorded = parent is null || parent.Recorded;
        if (recorded && (_frames.Count + 1 > _options.MaxDepth || _steps >= _options.MaxSteps || (parent is null && _root is not null)))
        {
            recorded = false;
            _truncated = true;
        }

        if (recorded)
        {
            _steps++;
        }

        _frames.Add(new Frame(node, recorded, _context.UnsupportedMet));
    }

    /// <inheritdoc/>
    public void Exit(FormulaExpression node, FormulaValue value)
    {
        Frame frame = _frames[^1];
        _frames.RemoveAt(_frames.Count - 1);
        Frame? parent = _frames.Count > 0 ? _frames[^1] : null;
        CellValue shown = ValueOf(value);
        bool isError = value.IsError || shown.Kind == CellValueKind.Error || HoldsError(value);
        bool unsupportedHere = node is FormulaFunctionCallExpression && !frame.UnsupportedBefore && _context.UnsupportedMet && !frame.ChildUnsupported;
        if (parent is not null)
        {
            parent.ChildError |= isError;
            parent.ChildUnsupported |= unsupportedHere || frame.ChildUnsupported;
        }

        if (!frame.Recorded)
        {
            return;
        }

        EvaluationStepKind kind = KindOf(node, value);
        if (unsupportedHere)
        {
            kind = EvaluationStepKind.CachedValueKept;
        }
        else if (isError && !frame.ChildError && !(value.Kind == FormulaValueKind.Reference && value.Reference!.Kind == ReferenceValueKind.Blocks))
        {
            kind = EvaluationStepKind.ErrorOrigin;
        }

        string? reference = value.Kind == FormulaValueKind.Reference && value.Reference!.Kind == ReferenceValueKind.Blocks ? Format(value.Reference) : null;
        string? function = node is FormulaFunctionCallExpression call ? call.Name.ToUpperInvariant() : null;
        List<EvaluationStep> children = frame.Children;
        if (value.Kind == FormulaValueKind.Reference && value.Reference!.Kind == ReferenceValueKind.Blocks && value.Reference.GetCellCount(clipToUsedRange: false) > 1)
        {
            AddRangeValues(value.Reference, children);
        }

        var step = new EvaluationStep(node.Slice(_formula).ToString().Trim(), shown, reference, function, kind, children.AsReadOnly());
        if (parent is null)
        {
            _root ??= step;
        }
        else
        {
            parent.Children.Add(step);
        }
    }

    // A cell without a formula: its value, spilled from an anchor or constant.
    private static EvaluationStep ValueStep(ChartWorkbook workbook, Worksheet sheet, int row, int column, CellValue value)
    {
        if (!value.IsEmpty && workbook.Recalculator.Spill.TryFindAnchor(sheet, row, column, out CellKey anchor, out GridRange range))
        {
            string reference = Format(new ReferenceBlock(sheet, range.FirstRow, range.FirstColumn, range.LastRow, range.LastColumn));
            return new EvaluationStep(Format(sheet, anchor.Row, anchor.Column) + "#", value, reference, null, EvaluationStepKind.Spill, []);
        }

        return new EvaluationStep(ConstantText(value), value, null, null, EvaluationStepKind.Constant, []);
    }

    private static string ConstantText(CellValue value)
    {
        return value.Kind switch
        {
            CellValueKind.Number => value.Number.ToString("R", CultureInfo.InvariantCulture),
            CellValueKind.Text => "\"" + value.Text!.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
            CellValueKind.Boolean => value.Boolean ? "TRUE" : "FALSE",
            CellValueKind.Error => WorkbookPackageWriter.ErrorLiteral(value),
            _ => string.Empty,
        };
    }

    private static EvaluationStepKind KindOf(FormulaExpression node, FormulaValue value)
    {
        bool oneCell = value.Kind == FormulaValueKind.Reference && value.Reference!.Kind == ReferenceValueKind.Blocks
            && value.Reference.GetCellCount(clipToUsedRange: false) == 1;
        return node switch
        {
            FormulaCellExpression => EvaluationStepKind.Reference,
            FormulaAreaExpression or FormulaLineRangeExpression or FormulaStructuredReferenceExpression
                => oneCell ? EvaluationStepKind.Reference : EvaluationStepKind.Range,
            FormulaNameExpression => EvaluationStepKind.Name,
            FormulaUnaryExpression { Operator: FormulaUnaryOperator.Spill } => EvaluationStepKind.Spill,
            FormulaUnaryExpression or FormulaBinaryExpression => EvaluationStepKind.Operator,
            FormulaFunctionCallExpression { Prefix: FormulaPrefix.Future, Workbook: null } call when string.Equals(call.Name, "ANCHORARRAY", StringComparison.OrdinalIgnoreCase)
                => EvaluationStepKind.Spill,
            FormulaFunctionCallExpression { Prefix: FormulaPrefix.Future, Workbook: null } call when string.Equals(call.Name, "SINGLE", StringComparison.OrdinalIgnoreCase)
                => EvaluationStepKind.Operator,
            FormulaFunctionCallExpression => EvaluationStepKind.Function,
            _ => EvaluationStepKind.Constant,
        };
    }

    // The value of a step: a scalar, the value of the one cell of a reference, the empty value for more cells, the first element of an array.
    private static CellValue ValueOf(FormulaValue value)
    {
        switch (value.Kind)
        {
            case FormulaValueKind.Array:
                return value.Array!.Get(0, 0);
            case FormulaValueKind.Reference:
                ReferenceValue reference = value.Reference!;
                if (reference.Kind == ReferenceValueKind.Error)
                {
                    return CellValue.FromError(reference.Error);
                }

                if (reference.Kind != ReferenceValueKind.Blocks)
                {
                    return CellValue.FromError(CellError.Name);
                }

                if (reference.GetCellCount(clipToUsedRange: false) != 1)
                {
                    return CellValue.Empty;
                }

                ReferenceBlock cell = reference.Blocks[0];
                return Read(cell.Sheet, cell.FirstRow, cell.FirstColumn);
            default:
                return value.Scalar;
        }
    }

    // A range whose used cells hold an error passes that error on: what reads it is not where the error came from.
    private static bool HoldsError(FormulaValue value)
    {
        if (value.Kind == FormulaValueKind.Array)
        {
            FormulaArrayConstant array = value.Array!;
            for (int row = 0; row < array.Rows; row++)
            {
                for (int column = 0; column < array.Columns; column++)
                {
                    if (array.Get(row, column).Kind == CellValueKind.Error)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        if (value.Kind != FormulaValueKind.Reference || value.Reference!.Kind != ReferenceValueKind.Blocks)
        {
            return false;
        }

        foreach (ReferenceCell cell in value.Reference.EnumerateCells(clipToUsedRange: true))
        {
            if (Read(cell.Sheet, cell.Row, cell.Column).Kind == CellValueKind.Error)
            {
                return true;
            }
        }

        return false;
    }

    private static CellValue Read(Worksheet sheet, int row, int column)
    {
        return sheet.Store.TryGet(row, column, out CellRecord record) ? record.Value : default;
    }

    private static bool CallsVolatile(FormulaExpression tree)
    {
        var pending = new Stack<FormulaExpression>();
        pending.Push(tree);
        while (pending.Count > 0)
        {
            FormulaExpression node = pending.Pop();
            if (node is FormulaFunctionCallExpression { Workbook: null } call && Array.Exists(s_volatileFunctions, name => string.Equals(name, call.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            foreach (FormulaExpression child in node.Children)
            {
                pending.Push(child);
            }
        }

        return false;
    }

    private static string Format(Worksheet sheet, int row, int column)
    {
        return CellReferenceFormatter.Format(new CellReference(row, column, RowAbsolute: false, ColumnAbsolute: false, sheet.Name));
    }

    private static string Format(ReferenceBlock block)
    {
        var first = new CellReference(block.FirstRow, block.FirstColumn, RowAbsolute: false, ColumnAbsolute: false, block.Sheet.Name);
        if (block.FirstRow == block.LastRow && block.FirstColumn == block.LastColumn)
        {
            return CellReferenceFormatter.Format(first);
        }

        var last = new CellReference(block.LastRow, block.LastColumn, RowAbsolute: false, ColumnAbsolute: false, block.Sheet.Name);
        return CellReferenceFormatter.Format(new CellRange(first, last));
    }

    private static string Format(ReferenceValue reference)
    {
        var builder = new StringBuilder();
        foreach (ReferenceBlock block in reference.Blocks)
        {
            if (builder.Length > 0)
            {
                builder.Append(',');
            }

            builder.Append(Format(block));
        }

        return builder.ToString();
    }

    // The first cells of a range as reference steps, one level below the range, within the bounds.
    private void AddRangeValues(ReferenceValue reference, List<EvaluationStep> children)
    {
        long count = reference.GetCellCount(clipToUsedRange: false);
        if (_frames.Count + 2 > _options.MaxDepth)
        {
            _truncated = true;
            return;
        }

        int listed = 0;
        foreach (ReferenceCell cell in reference.EnumerateCells(clipToUsedRange: false))
        {
            if (listed >= _options.MaxRangeValues || _steps >= _options.MaxSteps)
            {
                break;
            }

            string text = Format(cell.Sheet, cell.Row, cell.Column);
            children.Add(new EvaluationStep(text, Read(cell.Sheet, cell.Row, cell.Column), text, null, EvaluationStepKind.Reference, []));
            listed++;
            _steps++;
        }

        if (listed < count)
        {
            _truncated = true;
        }
    }

    /// <summary>A node being evaluated: whether it is recorded, the steps of its operands and what they had.</summary>
    private sealed class Frame(FormulaExpression node, bool recorded, bool unsupportedBefore)
    {
        internal FormulaExpression Node { get; } = node;

        internal bool Recorded { get; } = recorded;

        internal bool UnsupportedBefore { get; } = unsupportedBefore;

        internal List<EvaluationStep> Children { get; } = [];

        internal bool ChildError { get; set; }

        internal bool ChildUnsupported { get; set; }
    }
}
