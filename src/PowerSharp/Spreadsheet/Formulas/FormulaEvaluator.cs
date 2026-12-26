// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>What a <see cref="FormulaValue"/> holds.</summary>
internal enum FormulaValueKind : byte
{
    /// <summary>One value: a number, text, a Boolean, an error or empty (an empty cell or a missing argument).</summary>
    Scalar = 0,

    /// <summary>A reference: <see cref="FormulaValue.Reference"/>, which may also be a reference error or a reference into another workbook.</summary>
    Reference,

    /// <summary>An array: <see cref="FormulaValue.Array"/>.</summary>
    Array,
}

/// <summary>
/// The value of a formula expression before it is reduced to one value: a scalar, a reference (so that functions such as <c>SUM</c> and the
/// reference operators see the cells, spec 16 section 6.11.5) or an array.
/// </summary>
internal readonly struct FormulaValue
{
    private FormulaValue(FormulaValueKind kind, CellValue scalar, ReferenceValue? reference, FormulaArrayConstant? array)
    {
        Kind = kind;
        Scalar = scalar;
        Reference = reference;
        Array = array;
    }

    /// <summary>Gets what the value holds.</summary>
    internal FormulaValueKind Kind { get; }

    /// <summary>Gets the value of a <see cref="FormulaValueKind.Scalar"/>; empty for the other kinds.</summary>
    internal CellValue Scalar { get; }

    /// <summary>Gets the reference of a <see cref="FormulaValueKind.Reference"/>, or <see langword="null"/>.</summary>
    internal ReferenceValue? Reference { get; }

    /// <summary>Gets the array of a <see cref="FormulaValueKind.Array"/>, or <see langword="null"/>.</summary>
    internal FormulaArrayConstant? Array { get; }

    /// <summary>Gets a value that tells whether the value is an error: a scalar error or a reference error.</summary>
    internal bool IsError => (Kind == FormulaValueKind.Scalar && Scalar.Kind == CellValueKind.Error)
        || (Kind == FormulaValueKind.Reference && Reference!.Kind == ReferenceValueKind.Error);

    /// <summary>Gets the error of a value for which <see cref="IsError"/> is <see langword="true"/>.</summary>
    internal CellError Error => Kind == FormulaValueKind.Reference ? Reference!.Error : Scalar.Error;

    /// <summary>Makes a scalar value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The formula value.</returns>
    internal static FormulaValue FromScalar(CellValue value)
    {
        return new FormulaValue(FormulaValueKind.Scalar, value, null, null);
    }

    /// <summary>Makes an error value.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The formula value.</returns>
    internal static FormulaValue FromError(CellError error)
    {
        return FromScalar(CellValue.FromError(error));
    }

    /// <summary>Makes a reference value.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>The formula value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    internal static FormulaValue FromReference(ReferenceValue reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return new FormulaValue(FormulaValueKind.Reference, default, reference, null);
    }

    /// <summary>Makes an array value.</summary>
    /// <param name="array">The array.</param>
    /// <returns>The formula value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
    internal static FormulaValue FromArray(FormulaArrayConstant array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return new FormulaValue(FormulaValueKind.Array, default, null, array);
    }
}

/// <summary>Evaluates function calls for a <see cref="FormulaEvaluator"/>: the seam of the function library (S16.21).</summary>
internal interface IFormulaFunctions
{
    /// <summary>Evaluates a call. The function evaluates the arguments it needs, in order, through <paramref name="evaluator"/>.</summary>
    /// <param name="call">The call.</param>
    /// <param name="evaluator">The evaluator of the formula.</param>
    /// <returns>The result: a scalar, a reference (as <c>INDEX</c> gives) or an array.</returns>
    FormulaValue Call(FormulaFunctionCallExpression call, FormulaEvaluator evaluator);
}

/// <summary>Reads the values of the cells that references reach, for a <see cref="FormulaEvaluator"/>; a recalculation reads its pending values through it.</summary>
internal interface IFormulaCellValues
{
    /// <summary>Reads a cell.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The value of the cell; empty for a cell without a value.</returns>
    CellValue Read(Worksheet sheet, int row, int column);
}

/// <summary>
/// Watches a <see cref="FormulaEvaluator"/> evaluate: every node except parentheses is entered before its operands and arguments are evaluated and left
/// with its value after, so the calls nest as the tree does (T16.22.07).
/// </summary>
internal interface IEvaluationObserver
{
    /// <summary>Called when the evaluation of a node starts.</summary>
    /// <param name="node">The node.</param>
    void Enter(FormulaExpression node);

    /// <summary>Called when the evaluation of a node ends.</summary>
    /// <param name="node">The node that was entered last and not left yet.</param>
    /// <param name="value">Its value, not reduced.</param>
    void Exit(FormulaExpression node, FormulaValue value);
}

/// <summary>
/// Evaluates a formula tree with the operators of spec 16 section 6.11.2 (FR-CHM-303): the reference operators <c>:</c>, intersection and union,
/// the prefix <c>-</c>, <c>+</c> and <c>@</c>, the postfix <c>%</c> and <c>#</c>, <c>^</c>, <c>*</c>, <c>/</c>, <c>+</c>, <c>-</c>, <c>&amp;</c>
/// and the six comparisons. Operands coerce by the table of section 6.11.3 (<see cref="Coercion"/>, text to number with
/// <see cref="ChartWorkbookOptions.FormatCulture"/>) and compare by section 6.11.4 (<see cref="ValueComparer"/>). Arithmetic is IEEE 754 binary64;
/// NaN and infinite results are <c>#NUM!</c> and negative zero is zero; an operator returns the first error among its operands in evaluation order,
/// left to right (FR-CHM-322, section 6.12.7).
/// </summary>
/// <remarks>
/// <para>
/// Legacy semantics (section 6.12.7): a multi-cell reference or an array where an operator expects one value is reduced by implicit intersection.
/// A one-column range gives its cell in the formula's row, a one-row range its cell in the formula's column, an array its top-left element;
/// anything else (several areas, a three-dimensional reference, a two-dimensional range, a range the formula cell does not line up with, or no
/// formula cell) is <c>#VALUE!</c>. The prefix <c>@</c> applies the same intersection and keeps a reference to the cell it finds. In array mode
/// (<see cref="IsArrayMode"/>: a dynamic-array formula, or an array argument of a P2 function) operators and scalar functions are lifted
/// element-wise by <see cref="ArrayEvaluation"/>, which calls <see cref="ApplyUnary"/> and <see cref="ApplyBinary"/> per element.
/// </para>
/// <para>
/// Rules beyond the text of the spec. An operator applies its coercions only when no operand is an error, so <c>"a"+NA()</c> is <c>#N/A</c>; then
/// the left operand coerces first. The prefix <c>+</c> is the identity and coerces nothing, so <c>+"a"</c> is <c>"a"</c>. <c>^</c> follows
/// <c>POWER</c> (section 6.11.8): <c>0^0</c> and a negative base with a non-integer exponent are <c>#NUM!</c>, zero to a negative power is
/// <c>#DIV/0!</c>. A reference into another workbook that no external-link resolver turned into cells is <c>#NAME?</c> as a value (FR-CHM-313); a
/// call without an <see cref="IFormulaFunctions"/> is <c>#NAME?</c>. A structured reference resolves through <see cref="StructuredReferences"/>; a
/// name without a worksheet prefix that a <c>LET</c> around it binds is the bound value. The reference operators accept references from any
/// operand, a function's included (<c>A1:INDEX(A:A,10)</c>); an operand that is no reference makes them <c>#VALUE!</c>.
/// </para>
/// <para>
/// The walk keeps an explicit stack, because a chain of binary operators is as long as the formula allows; only parentheses, prefix operators and
/// calls nest, which the parser bounds by <see cref="ChartWorkbookOptions.MaxEvaluationDepth"/>.
/// </para>
/// </remarks>
internal sealed class FormulaEvaluator
{
    // How many operators inside each other are evaluated by recursion.
    private const int MaxRecursion = 8;

    private readonly IFormulaFunctions? _functions;
    private readonly IFormulaCellValues? _cells;
    private readonly int _row;
    private readonly int _column;
    private List<KeyValuePair<string, FormulaValue>>? _bindings;
    private int _arrayContext;

    /// <summary>Initializes an evaluator.</summary>
    /// <param name="references">Resolves the references of the formula; its worksheet is the formula's worksheet.</param>
    /// <param name="formulaCell">The zero-based row and column of the formula cell, which implicit intersection lines up with; <see langword="null"/> for a formula outside a cell, such as a chart reference.</param>
    /// <param name="functions">Evaluates function calls, or <see langword="null"/> when every call is <c>#NAME?</c>.</param>
    /// <param name="cells">Reads the values of cells, or <see langword="null"/> to read the values the worksheets hold.</param>
    /// <exception cref="ArgumentNullException"><paramref name="references"/> is <see langword="null"/>.</exception>
    internal FormulaEvaluator(ReferenceResolver references, (int Row, int Column)? formulaCell = null, IFormulaFunctions? functions = null, IFormulaCellValues? cells = null)
    {
        ArgumentNullException.ThrowIfNull(references);
        References = references;
        _functions = functions;
        _cells = cells;
        _row = formulaCell?.Row ?? -1;
        _column = formulaCell?.Column ?? -1;
        Culture = references.Workbook.Options.FormatCulture;
        DateSystem = references.Workbook.DateSystem;
    }

    /// <summary>Gets the resolver of the references of the formula.</summary>
    internal ReferenceResolver References { get; }

    /// <summary>Gets the zero-based row and column of the formula cell, which <c>ROW()</c> and <c>COLUMN()</c> give; <see langword="null"/> for a formula outside a cell.</summary>
    internal (int Row, int Column)? FormulaCell => _row < 0 || _column < 0 ? null : (_row, _column);

    /// <summary>Gets the culture of text to number (<see cref="ChartWorkbookOptions.FormatCulture"/>).</summary>
    internal NumberFormatCulture Culture { get; }

    /// <summary>Gets the date system of the workbook, which a date in text converts to.</summary>
    internal DateSystem DateSystem { get; }

    /// <summary>
    /// Gets a value that tells whether the formula is a dynamic-array formula (spec 16 section 6.12.7): operators and scalar functions are lifted
    /// element-wise over arrays everywhere in it. Otherwise legacy semantics apply, except inside the array arguments of the P2 functions.
    /// </summary>
    internal bool DynamicArrays { get; init; }

    /// <summary>
    /// Gets the observer that is told when the evaluation of each node of the tree starts and ends, the arguments that functions evaluate included;
    /// <see langword="null"/> for none. <c>Cell.Explain</c> builds its trace through it (T16.22.07).
    /// </summary>
    internal IEvaluationObserver? Observer { get; init; }

    /// <summary>Gets a value that tells whether operands are lifted element-wise now: in a dynamic-array formula, or inside an array argument of a P2 function.</summary>
    internal bool IsArrayMode => DynamicArrays || _arrayContext > 0;

    /// <summary>Evaluates an expression in array mode (<see cref="IsArrayMode"/>) without reducing it, as the array arguments of the P2 functions are.</summary>
    /// <param name="expression">The tree, or a subtree such as an argument.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    internal FormulaValue EvaluateInArrayMode(FormulaExpression expression)
    {
        _arrayContext++;
        try
        {
            return Evaluate(expression);
        }
        finally
        {
            _arrayContext--;
        }
    }

    /// <summary>
    /// Evaluates a dynamic-array formula as the result of its anchor (spec 16 section 6.12.7): a scalar, or an array of more than one element that
    /// the spill algorithm writes; empty values read as 0.
    /// </summary>
    /// <param name="expression">The tree.</param>
    /// <returns>A scalar or an array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    internal FormulaValue EvaluateArrayResult(FormulaExpression expression)
    {
        return ArrayEvaluation.ToResult(this, Evaluate(expression));
    }

    /// <summary>Gets the number of names that <c>LET</c> calls being evaluated have bound.</summary>
    internal int BindingCount => _bindings?.Count ?? 0;

    /// <summary>Binds a <c>LET</c> name to its value; the binding hides defined names and earlier bindings of the same name until it is removed.</summary>
    /// <param name="name">The name, without <c>_xlpm.</c>.</param>
    /// <param name="value">The value, which is not reduced.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal void Bind(string name, FormulaValue value)
    {
        ArgumentNullException.ThrowIfNull(name);
        (_bindings ??= []).Add(new KeyValuePair<string, FormulaValue>(name, value));
    }

    /// <summary>Removes the bindings made after there were <paramref name="count"/> of them.</summary>
    /// <param name="count">The number of bindings to keep.</param>
    internal void Unbind(int count)
    {
        if (_bindings is not null && count < _bindings.Count)
        {
            _bindings.RemoveRange(Math.Max(0, count), _bindings.Count - Math.Max(0, count));
        }
    }

    /// <summary>Finds the innermost binding of a <c>LET</c> name.</summary>
    /// <param name="name">The name, in any case.</param>
    /// <param name="value">The bound value.</param>
    /// <returns><see langword="true"/> when the name is bound.</returns>
    internal bool TryGetBinding(string name, out FormulaValue value)
    {
        if (_bindings is not null)
        {
            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_bindings[i].Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = _bindings[i].Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    /// <summary>Applies a prefix or postfix operator to an unreduced value, as the formula would: <c>@</c> and the spill <c>#</c> included.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="operand">The operand.</param>
    /// <returns>The result.</returns>
    internal FormulaValue ApplyOperator(FormulaUnaryOperator op, FormulaValue operand)
    {
        return Unary(op, operand);
    }

    /// <summary>
    /// Evaluates a formula as the result of its cell: the value reduced to one value by implicit intersection, with an empty result read as 0, as a
    /// formula cell that refers to an empty cell shows.
    /// </summary>
    /// <param name="expression">The tree.</param>
    /// <returns>A number, text, a Boolean or an error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    internal CellValue EvaluateResult(FormulaExpression expression)
    {
        CellValue value = EvaluateScalar(expression);
        return value.IsEmpty ? CellValue.FromNumber(0d) : value;
    }

    /// <summary>Evaluates an expression and reduces it to one value by implicit intersection; an empty cell stays empty.</summary>
    /// <param name="expression">The tree, or a subtree such as an argument.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    internal CellValue EvaluateScalar(FormulaExpression expression)
    {
        return ToScalar(Evaluate(expression));
    }

    /// <summary>Evaluates an expression without reducing it: a reference stays a reference and an array an array.</summary>
    /// <param name="expression">The tree, or a subtree such as an argument.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    internal FormulaValue Evaluate(FormulaExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return Evaluate(expression, 0);
    }

    // Most formulas have few operators in each other, which need no stack of their own; only a deeper tree is walked with one.
    private FormulaValue Evaluate(FormulaExpression expression, int depth)
    {
        while (expression is FormulaParenthesesExpression group)
        {
            expression = group.Inner;
        }

        if (expression is not (FormulaUnaryExpression or FormulaBinaryExpression))
        {
            Observer?.Enter(expression);
            return Observed(expression, Leaf(expression));
        }

        if (depth == MaxRecursion)
        {
            return EvaluateDeep(expression);
        }

        Observer?.Enter(expression);
        if (expression is FormulaUnaryExpression unary)
        {
            return Observed(expression, Unary(unary.Operator, Evaluate(unary.Operand, depth + 1)));
        }

        var binary = (FormulaBinaryExpression)expression;
        FormulaValue left = Evaluate(binary.Left, depth + 1);
        return Observed(expression, Binary(binary.Operator, left, Evaluate(binary.Right, depth + 1)));
    }

    private FormulaValue EvaluateDeep(FormulaExpression expression)
    {
        var pending = new Stack<(FormulaExpression Node, bool Visited)>();
        var results = new Stack<FormulaValue>();
        pending.Push((expression, false));
        while (pending.Count > 0)
        {
            (FormulaExpression node, bool visited) = pending.Pop();
            switch (node)
            {
                case FormulaParenthesesExpression group:
                    pending.Push((group.Inner, false));
                    break;

                case FormulaUnaryExpression unary:
                    if (!visited)
                    {
                        Observer?.Enter(node);
                        pending.Push((node, true));
                        pending.Push((unary.Operand, false));
                        break;
                    }

                    results.Push(Observed(node, Unary(unary.Operator, results.Pop())));
                    break;

                case FormulaBinaryExpression binary:
                    if (!visited)
                    {
                        Observer?.Enter(node);
                        pending.Push((node, true));
                        pending.Push((binary.Right, false));
                        pending.Push((binary.Left, false));
                        break;
                    }

                    FormulaValue right = results.Pop();
                    FormulaValue left = results.Pop();
                    results.Push(Observed(node, Binary(binary.Operator, left, right)));
                    break;

                default:
                    Observer?.Enter(node);
                    results.Push(Observed(node, Leaf(node)));
                    break;
            }
        }

        return results.Pop();
    }

    private FormulaValue Observed(FormulaExpression node, FormulaValue value)
    {
        Observer?.Exit(node, value);
        return value;
    }

    /// <summary>
    /// Reduces a value to one value (section 6.12.7, legacy semantics): a scalar is itself, a reference gives its one cell or the cell that implicit
    /// intersection with the formula cell finds, an array gives its top-left element.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value of one cell or element, or <c>#VALUE!</c> when there is none; a reference error is its error.</returns>
    internal CellValue ToScalar(FormulaValue value)
    {
        switch (value.Kind)
        {
            case FormulaValueKind.Array:
                return value.Array!.Get(0, 0);
            case FormulaValueKind.Reference:
                ReferenceValue reference = Intersect(value.Reference!);
                if (reference.Kind == ReferenceValueKind.Error)
                {
                    return CellValue.FromError(reference.Error);
                }

                ReferenceBlock cell = reference.Blocks[0];
                return ReadCell(cell.Sheet, cell.FirstRow, cell.FirstColumn);
            default:
                return value.Scalar;
        }
    }

    /// <summary>Reads the value of a cell, through the <see cref="IFormulaCellValues"/> when there is one.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The value; empty for a cell without a value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    internal CellValue ReadCell(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (_cells is not null)
        {
            return _cells.Read(sheet, row, column);
        }

        return sheet.Store.TryGet(row, column, out CellRecord record) ? record.Value : default;
    }

    /// <summary>Applies a prefix or postfix value operator (<c>-</c>, <c>+</c>, <c>%</c>) to one value.</summary>
    /// <param name="op">The operator; <see cref="FormulaUnaryOperator.ImplicitIntersection"/> and <see cref="FormulaUnaryOperator.Spill"/> return the operand.</param>
    /// <param name="operand">The operand.</param>
    /// <returns>The result.</returns>
    internal CellValue ApplyUnary(FormulaUnaryOperator op, CellValue operand)
    {
        if (op is not (FormulaUnaryOperator.Negate or FormulaUnaryOperator.Percent))
        {
            return operand;
        }

        CellValue number = Coercion.ToNumber(operand, Culture, DateSystem);
        if (number.Kind == CellValueKind.Error)
        {
            return number;
        }

        return Coercion.NumberResult(op == FormulaUnaryOperator.Negate ? -number.Number : number.Number / 100d);
    }

    /// <summary>Applies a binary value operator (<c>^</c>, <c>*</c>, <c>/</c>, <c>+</c>, <c>-</c>, <c>&amp;</c>, a comparison) to two values.</summary>
    /// <param name="op">The operator; the reference operators give <c>#VALUE!</c>, since values are no references.</param>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The result: the left operand's error, else the right operand's error, else the result of the operator.</returns>
    internal CellValue ApplyBinary(FormulaBinaryOperator op, CellValue left, CellValue right)
    {
        if (left.Kind == CellValueKind.Error)
        {
            return left;
        }

        if (right.Kind == CellValueKind.Error)
        {
            return right;
        }

        switch (op)
        {
            case FormulaBinaryOperator.Concatenate:
                return Concatenate(Coercion.ToText(left).Text!, Coercion.ToText(right).Text!);
            case FormulaBinaryOperator.Equal:
                return CellValue.FromBoolean(ValueComparer.Compare(left, right) == 0);
            case FormulaBinaryOperator.NotEqual:
                return CellValue.FromBoolean(ValueComparer.Compare(left, right) != 0);
            case FormulaBinaryOperator.Less:
                return CellValue.FromBoolean(ValueComparer.Compare(left, right) < 0);
            case FormulaBinaryOperator.LessOrEqual:
                return CellValue.FromBoolean(ValueComparer.Compare(left, right) <= 0);
            case FormulaBinaryOperator.Greater:
                return CellValue.FromBoolean(ValueComparer.Compare(left, right) > 0);
            case FormulaBinaryOperator.GreaterOrEqual:
                return CellValue.FromBoolean(ValueComparer.Compare(left, right) >= 0);
            case FormulaBinaryOperator.Range or FormulaBinaryOperator.Intersection or FormulaBinaryOperator.Union:
                return CellValue.FromError(CellError.Value);
        }

        CellValue a = Coercion.ToNumber(left, Culture, DateSystem);
        if (a.Kind == CellValueKind.Error)
        {
            return a;
        }

        CellValue b = Coercion.ToNumber(right, Culture, DateSystem);
        if (b.Kind == CellValueKind.Error)
        {
            return b;
        }

        double x = a.Number;
        double y = b.Number;
        return op switch
        {
            FormulaBinaryOperator.Power => Power(x, y),
            FormulaBinaryOperator.Multiply => Coercion.NumberResult(x * y),
            FormulaBinaryOperator.Divide => y == 0d ? CellValue.FromError(CellError.Div0) : Coercion.NumberResult(x / y),
            FormulaBinaryOperator.Add => Coercion.NumberResult(x + y),
            _ => Coercion.NumberResult(x - y),
        };
    }

    private static CellValue Concatenate(string left, string right)
    {
        // The length is checked before the text is built, so no result over the limit is allocated.
        if ((long)left.Length + right.Length > Coercion.MaxTextLength)
        {
            return CellValue.FromError(CellError.Value);
        }

        return CellValue.FromText(string.Concat(left, right));
    }

    // ^ as POWER defines it (section 6.11.8).
    private static CellValue Power(double x, double y)
    {
        if (x == 0d)
        {
            if (y == 0d)
            {
                return CellValue.FromError(CellError.Num);
            }

            if (y < 0d)
            {
                return CellValue.FromError(CellError.Div0);
            }
        }

        if (x < 0d && Math.Floor(y) != y)
        {
            return CellValue.FromError(CellError.Num);
        }

        return Coercion.NumberResult(DeterministicMath.Pow(x, y));
    }

    private FormulaValue Leaf(FormulaExpression node)
    {
        switch (node)
        {
            case FormulaNumberExpression number:
                return FormulaValue.FromScalar(CellValue.FromNumber(number.Value));
            case FormulaTextExpression text:
                return FormulaValue.FromScalar(CellValue.FromText(text.Value));
            case FormulaBooleanExpression boolean:
                return FormulaValue.FromScalar(CellValue.FromBoolean(boolean.Value));
            case FormulaErrorExpression error:
                return FormulaValue.FromError(error.Error);
            case FormulaArrayExpression array:
                return FormulaValue.FromArray(array.Value);
            case FormulaMissingArgumentExpression:
                return FormulaValue.FromScalar(CellValue.Empty);
            case FormulaFunctionCallExpression call:
                if (ArrayEvaluation.TryCallOperator(call, this, out FormulaValue operatorValue))
                {
                    return operatorValue;
                }

                return _functions?.Call(call, this) ?? FormulaValue.FromError(CellError.Name);
            case FormulaNameExpression { Sheet: null, Prefix: FormulaPrefix.None or FormulaPrefix.Parameter } bound when TryGetBinding(bound.Name, out FormulaValue boundValue):
                // A name that an enclosing LET binds, with or without _xlpm., hides a defined name of the same text.
                return boundValue;
            case FormulaStructuredReferenceExpression structured:
                ReferenceValue table = StructuredReferences.Resolve(References, structured.Reference, FormulaCell);
                return table.Kind == ReferenceValueKind.Error ? FormulaValue.FromError(table.Error) : FormulaValue.FromReference(table);
            case FormulaNameExpression { Prefix: not FormulaPrefix.Parameter, Sheet: not { WorkbookIndex: > 0 } } name when References.Names is DefinedNameResolver names:
                // A defined name is evaluated, not only resolved: a constant or a formula gives its value, a name of references its
                // references, and a cycle through names gives #REF! (FR-CHM-302). A name of another workbook goes to the reference resolver.
                return names.EvaluateName(name, References, _functions, _cells);
            case FormulaCellExpression or FormulaAreaExpression or FormulaLineRangeExpression or FormulaNameExpression:
                return References.TryResolve(node, out ReferenceValue? reference)
                    ? FormulaValue.FromReference(reference)
                    : FormulaValue.FromError(CellError.Name);
            default:
                return FormulaValue.FromError(CellError.Name);
        }
    }

    private FormulaValue Unary(FormulaUnaryOperator op, FormulaValue operand)
    {
        switch (op)
        {
            case FormulaUnaryOperator.Plus:
                return operand;
            case FormulaUnaryOperator.Spill:
                if (operand.IsError)
                {
                    return FormulaValue.FromError(operand.Error);
                }

                return operand.Kind == FormulaValueKind.Reference
                    ? FormulaValue.FromReference(ReferenceResolver.SpillOf(operand.Reference!, _cells))
                    : FormulaValue.FromError(CellError.Ref);
            case FormulaUnaryOperator.ImplicitIntersection:
                if (operand.Kind == FormulaValueKind.Reference)
                {
                    ReferenceValue cell = Intersect(operand.Reference!);
                    return cell.Kind == ReferenceValueKind.Error ? FormulaValue.FromError(cell.Error) : FormulaValue.FromReference(cell);
                }

                return FormulaValue.FromScalar(ToScalar(operand));
            default:
                if (IsArrayMode && ArrayEvaluation.IsArrayLike(operand))
                {
                    return ArrayEvaluation.LiftUnary(this, op, operand);
                }

                return FormulaValue.FromScalar(ApplyUnary(op, ToScalar(operand)));
        }
    }

    private FormulaValue Binary(FormulaBinaryOperator op, FormulaValue left, FormulaValue right)
    {
        if (op is not (FormulaBinaryOperator.Range or FormulaBinaryOperator.Intersection or FormulaBinaryOperator.Union))
        {
            if (IsArrayMode && (ArrayEvaluation.IsArrayLike(left) || ArrayEvaluation.IsArrayLike(right)))
            {
                return ArrayEvaluation.LiftBinary(this, op, left, right);
            }

            return FormulaValue.FromScalar(ApplyBinary(op, ToScalar(left), ToScalar(right)));
        }

        // The reference operators: the first error among the operands, then references only.
        if (left.IsError)
        {
            return FormulaValue.FromError(left.Error);
        }

        if (right.IsError)
        {
            return FormulaValue.FromError(right.Error);
        }

        if (left.Kind != FormulaValueKind.Reference || right.Kind != FormulaValueKind.Reference)
        {
            return FormulaValue.FromError(CellError.Value);
        }

        ReferenceValue combined = ReferenceResolver.Combine(op, left.Reference!, right.Reference!);
        return combined.Kind == ReferenceValueKind.Error ? FormulaValue.FromError(combined.Error) : FormulaValue.FromReference(combined);
    }

    // Implicit intersection of a reference with the formula cell: a reference to one cell, or an error.
    private ReferenceValue Intersect(ReferenceValue reference)
    {
        switch (reference.Kind)
        {
            case ReferenceValueKind.Error:
                return reference;
            case ReferenceValueKind.External:
                return ReferenceValue.ForError(CellError.Name);
        }

        if (reference.Blocks.Count != 1)
        {
            return ReferenceValue.ForError(CellError.Value);
        }

        ReferenceBlock block = reference.Blocks[0];
        if (block.IsEmpty)
        {
            return ReferenceValue.ForError(CellError.Value);
        }

        int row;
        int column;
        if (block.FirstRow == block.LastRow && block.FirstColumn == block.LastColumn)
        {
            return reference;
        }
        else if (block.FirstColumn == block.LastColumn && _row >= block.FirstRow && _row <= block.LastRow)
        {
            row = _row;
            column = block.FirstColumn;
        }
        else if (block.FirstRow == block.LastRow && _column >= block.FirstColumn && _column <= block.LastColumn)
        {
            row = block.FirstRow;
            column = _column;
        }
        else
        {
            return ReferenceValue.ForError(CellError.Value);
        }

        return ReferenceValue.ForBlocks([new ReferenceBlock(block.Sheet, row, column, row, column)]);
    }
}
