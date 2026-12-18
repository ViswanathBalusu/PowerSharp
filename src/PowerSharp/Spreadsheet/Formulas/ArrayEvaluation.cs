// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Functions;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// A rectangle of values that array evaluation reads (spec 16 section 6.12.7): one area of one worksheet, an array or a scalar seen as an array of
/// one element. A worksheet area is read in place, through its used part, and never copied, so a whole column costs only the rows that hold
/// something until an element is asked for.
/// </summary>
internal sealed class ArrayView
{
    private readonly CriteriaRange? _range;
    private readonly FormulaArrayConstant? _array;
    private readonly CellValue _scalar;

    private ArrayView(CriteriaRange? range, FormulaArrayConstant? array, CellValue scalar)
    {
        _range = range;
        _array = array;
        _scalar = scalar;
    }

    /// <summary>Gets the number of rows, as the reference or the array is written.</summary>
    internal int Rows => _range?.Rows ?? _array?.Rows ?? 1;

    /// <summary>Gets the number of columns, as the reference or the array is written.</summary>
    internal int Columns => _range?.Columns ?? _array?.Columns ?? 1;

    /// <summary>Gets the number of leading rows that can hold a value; the rows after them are empty.</summary>
    internal int UsedRows => _range?.UsedRows ?? Rows;

    /// <summary>Gets the number of leading columns that can hold a value; the columns after them are empty.</summary>
    internal int UsedColumns => _range?.UsedColumns ?? Columns;

    /// <summary>Gets the number of elements.</summary>
    internal long Count => (long)Rows * Columns;

    /// <summary>Gets a value that tells whether the view reads a worksheet area.</summary>
    internal bool IsRange => _range is not null;

    /// <summary>Gets the worksheet area, or <see langword="null"/> for an array or a scalar.</summary>
    internal CriteriaRange? Range => _range;

    /// <summary>Makes the view of a value that is used as an array; a value that cannot be one gives its error instead.</summary>
    /// <param name="evaluator">The evaluator, which reads the cells.</param>
    /// <param name="value">The value, not reduced.</param>
    /// <param name="view">The view, when the method returns <see langword="true"/>.</param>
    /// <param name="error">The error, when it returns <see langword="false"/>: the value's own error, <c>#NAME?</c> for an unresolved reference into another workbook, <c>#VALUE!</c> for a reference of several areas.</param>
    /// <returns><see langword="true"/> for a scalar, an array or a reference to one area.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(FormulaEvaluator evaluator, FormulaValue value, out ArrayView? view, out CellError error)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        view = null;
        error = CellError.Value;
        if (value.IsError)
        {
            error = value.Error;
            return false;
        }

        switch (value.Kind)
        {
            case FormulaValueKind.Scalar:
                view = new ArrayView(null, null, value.Scalar);
                return true;
            case FormulaValueKind.Array:
                view = new ArrayView(null, value.Array, default);
                return true;
            default:
                if (!CriteriaRange.TryCreate(evaluator, value, out CriteriaRange? range, out error))
                {
                    return false;
                }

                view = new ArrayView(range, null, default);
                return true;
        }
    }

    /// <summary>Makes the view of an operand of element-wise evaluation, which never fails: a value that cannot be an array is a scalar of its error.</summary>
    /// <param name="evaluator">The evaluator, which reads the cells.</param>
    /// <param name="value">The value, not reduced.</param>
    /// <returns>The view.</returns>
    internal static ArrayView Of(FormulaEvaluator evaluator, FormulaValue value)
    {
        return TryCreate(evaluator, value, out ArrayView? view, out CellError error) ? view! : Scalar(CellValue.FromError(error));
    }

    /// <summary>Makes the view of one value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The view of one row and one column.</returns>
    internal static ArrayView Scalar(CellValue value)
    {
        return new ArrayView(null, null, value);
    }

    /// <summary>Reads an element.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The value; empty for a cell that holds nothing.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the view.</exception>
    internal CellValue Get(int row, int column)
    {
        if (_range is not null)
        {
            return _range.Get(row, column);
        }

        if (_array is not null)
        {
            return _array.Get(row, column);
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(row, 0);
        ArgumentOutOfRangeException.ThrowIfNotEqual(column, 0);
        return _scalar;
    }

    /// <summary>
    /// Reads the element at a position of a larger result (section 6.12.7): a view of one row is the same in every row, a view of one column the same
    /// in every column, and a position outside the view is <c>#N/A</c>.
    /// </summary>
    /// <param name="row">The zero-based row of the result.</param>
    /// <param name="column">The zero-based column of the result.</param>
    /// <returns>The value.</returns>
    internal CellValue GetBroadcast(int row, int column)
    {
        int r = Rows == 1 ? 0 : row;
        int c = Columns == 1 ? 0 : column;
        if (r >= Rows || c >= Columns)
        {
            return CellValue.FromError(CellError.NA);
        }

        return Get(r, c);
    }
}

/// <summary>
/// The array evaluation of dynamic-array formulas (spec 16 section 6.12.7, FR-CHM-312): operators and scalar functions lifted element-wise over arrays
/// with broadcasting and <c>#N/A</c> padding, the result of a formula as an array, <c>ROW</c> and <c>COLUMN</c> of a multi-cell reference as arrays,
/// and the stored forms of <c>@</c> (<c>_xlfn.SINGLE</c>) and of the spill operator (<c>_xlfn.ANCHORARRAY</c>).
/// </summary>
/// <remarks>
/// <para>
/// An evaluator is in array mode when it evaluates a dynamic-array formula (<see cref="FormulaEvaluator.DynamicArrays"/>) and, in any formula, while it
/// evaluates an argument that a P2 function takes as an array (<see cref="IsArrayParameter"/>: the lookup and return arrays of <c>XLOOKUP</c>, the
/// lookup array of <c>XMATCH</c>, the arguments of <c>FILTER</c>, the arrays of <c>SORT</c> and <c>UNIQUE</c> and the texts of <c>TEXTJOIN</c>), as
/// these functions exist only in dynamic-array Excel. In array mode an operand that is an array or a reference to more than one cell of one area is
/// lifted; a reference of several areas or worksheets is reduced as in legacy formulas, which gives <c>#VALUE!</c>. A result has as many rows and
/// columns as its largest operand; an operand of one row or column is broadcast, and the positions outside a smaller operand are <c>#N/A</c>.
/// </para>
/// <para>
/// A function is lifted over the arguments that take one value (<see cref="IsScalarParameter"/>), when one of them that the dispatcher evaluated is an
/// array: the function runs once per element with those arguments replaced by the element, and its other arguments shared, so a lazy argument is
/// still evaluated once and only when an element asks for it. An element result that is itself an array is a nested array, <c>#CALC!</c>, except for
/// the functions that select one of their arguments (<c>IF</c>, <c>IFERROR</c>, <c>IFNA</c>, <c>CHOOSE</c>, <c>SWITCH</c>), whose selected array gives
/// its element at the same position, so <c>IF({TRUE;FALSE},{1;2},{3;4})</c> is <c>{1;4}</c>.
/// </para>
/// <para>
/// Every array that evaluation builds holds at most <see cref="ChartWorkbookOptions.MaxCells"/> elements; a larger one is <c>#VALUE!</c>, as an
/// aggregate that reaches more values is. Decisions where the spec is silent: the result of a function lifted over some arguments has the shape of
/// those arguments only, not of a selected argument; names that hold formulas are evaluated with legacy semantics; and the result of a formula
/// reads an empty cell or element as 0, as a cell that refers to an empty cell shows.
/// </para>
/// </remarks>
internal static class ArrayEvaluation
{
    /// <summary>Tells whether a value is lifted in array mode: an array, or a reference to more than one cell of one area of one worksheet.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for an array operand.</returns>
    internal static bool IsArrayLike(FormulaValue value)
    {
        switch (value.Kind)
        {
            case FormulaValueKind.Array:
                return true;
            case FormulaValueKind.Reference:
                ReferenceValue reference = value.Reference!;
                return reference.Kind == ReferenceValueKind.Blocks && reference.Blocks.Count == 1 && reference.Blocks[0].CellCount > 1;
            default:
                return false;
        }
    }

    /// <summary>Tells whether an array of a size may be built: at most <see cref="ChartWorkbookOptions.MaxCells"/> elements.</summary>
    /// <param name="evaluator">The evaluator, whose workbook holds the limit.</param>
    /// <param name="rows">The number of rows.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns><see langword="true"/> when the array is within the limit.</returns>
    internal static bool FitsLimit(FormulaEvaluator evaluator, long rows, long columns)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        return rows >= 1 && columns >= 1 && rows * columns <= evaluator.References.Workbook.Options.MaxCells;
    }

    /// <summary>Makes the value of an array that a function built, or of its only element.</summary>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <param name="values">The values in row-major order.</param>
    /// <returns>A scalar for one element, an array otherwise.</returns>
    internal static FormulaValue FromValues(int rows, int columns, CellValue[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return rows == 1 && columns == 1 ? FormulaValue.FromScalar(values[0]) : FormulaValue.FromArray(new FormulaArrayConstant(rows, columns, values));
    }

    /// <summary>Lifts a prefix or postfix value operator (<c>-</c>, <c>%</c>) over an array operand.</summary>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="op">The operator.</param>
    /// <param name="operand">The operand, an array or a multi-cell reference.</param>
    /// <returns>The array of the results.</returns>
    internal static FormulaValue LiftUnary(FormulaEvaluator evaluator, FormulaUnaryOperator op, FormulaValue operand)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        var view = ArrayView.Of(evaluator, operand);
        if (!FitsLimit(evaluator, view.Rows, view.Columns))
        {
            return FormulaValue.FromError(CellError.Value);
        }

        var values = new CellValue[view.Rows * view.Columns];
        for (int row = 0; row < view.Rows; row++)
        {
            for (int column = 0; column < view.Columns; column++)
            {
                values[(row * view.Columns) + column] = evaluator.ApplyUnary(op, view.Get(row, column));
            }
        }

        return FromValues(view.Rows, view.Columns, values);
    }

    /// <summary>Lifts a binary value operator over its operands with broadcasting; an error operand is the result, the left one first.</summary>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="op">The operator.</param>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The array of the results.</returns>
    internal static FormulaValue LiftBinary(FormulaEvaluator evaluator, FormulaBinaryOperator op, FormulaValue left, FormulaValue right)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        if (left.IsError)
        {
            return FormulaValue.FromError(left.Error);
        }

        if (right.IsError)
        {
            return FormulaValue.FromError(right.Error);
        }

        var a = ArrayView.Of(evaluator, left);
        var b = ArrayView.Of(evaluator, right);
        int rows = Math.Max(a.Rows, b.Rows);
        int columns = Math.Max(a.Columns, b.Columns);
        if (!FitsLimit(evaluator, rows, columns))
        {
            return FormulaValue.FromError(CellError.Value);
        }

        var values = new CellValue[rows * columns];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                values[(row * columns) + column] = evaluator.ApplyBinary(op, a.GetBroadcast(row, column), b.GetBroadcast(row, column));
            }
        }

        return FromValues(rows, columns, values);
    }

    /// <summary>
    /// Reduces the value of a dynamic-array formula to what its cell and its spill range show: a scalar, or an array of more than one element read
    /// from an array or a reference. An empty value or element is 0; a reference of several areas is <c>#VALUE!</c>.
    /// </summary>
    /// <param name="evaluator">The evaluator, which reads the cells.</param>
    /// <param name="value">The value of the formula.</param>
    /// <returns>A scalar or an array, without empty elements.</returns>
    internal static FormulaValue ToResult(FormulaEvaluator evaluator, FormulaValue value)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        if (value.Kind == FormulaValueKind.Scalar || !IsArrayLike(value))
        {
            CellValue scalar = evaluator.ToScalar(value);
            return FormulaValue.FromScalar(scalar.IsEmpty ? CellValue.FromNumber(0d) : scalar);
        }

        var view = ArrayView.Of(evaluator, value);
        if (!FitsLimit(evaluator, view.Rows, view.Columns))
        {
            return FormulaValue.FromError(CellError.Value);
        }

        var values = new CellValue[view.Rows * view.Columns];
        for (int row = 0; row < view.Rows; row++)
        {
            for (int column = 0; column < view.Columns; column++)
            {
                CellValue element = view.Get(row, column);
                values[(row * view.Columns) + column] = element.IsEmpty ? CellValue.FromNumber(0d) : element;
            }
        }

        return FromValues(view.Rows, view.Columns, values);
    }

    /// <summary>
    /// Evaluates the stored forms of two operators that are written as calls: <c>_xlfn.SINGLE(x)</c>, which is <c>@x</c>, and
    /// <c>_xlfn.ANCHORARRAY(x)</c>, which is <c>x#</c>.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="value">The value, when the method returns <see langword="true"/>; <c>#VALUE!</c> for a call that does not have one argument.</param>
    /// <returns><see langword="true"/> when the call is one of the two.</returns>
    internal static bool TryCallOperator(FormulaFunctionCallExpression call, FormulaEvaluator evaluator, out FormulaValue value)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(evaluator);
        value = default;
        if (call.Workbook is not null || call.Prefix != FormulaPrefix.Future)
        {
            return false;
        }

        FormulaUnaryOperator op;
        if (string.Equals(call.Name, "SINGLE", StringComparison.OrdinalIgnoreCase))
        {
            op = FormulaUnaryOperator.ImplicitIntersection;
        }
        else if (string.Equals(call.Name, "ANCHORARRAY", StringComparison.OrdinalIgnoreCase))
        {
            op = FormulaUnaryOperator.Spill;
        }
        else
        {
            return false;
        }

        value = call.Arguments.Count != 1 || call.Arguments[0] is FormulaMissingArgumentExpression
            ? FormulaValue.FromError(CellError.Value)
            : evaluator.ApplyOperator(op, evaluator.Evaluate(call.Arguments[0]));
        return true;
    }

    /// <summary>
    /// Runs a function in array mode: <c>ROW</c> and <c>COLUMN</c> of a reference of several rows or columns give the array of their numbers, and a
    /// function whose evaluated scalar arguments include an array is lifted over them; any other call runs as it is.
    /// </summary>
    /// <param name="call">The call, whose arguments that are not lazy are evaluated.</param>
    /// <param name="implementation">The implementation of the function.</param>
    /// <returns>The result.</returns>
    internal static FormulaValue Call(FunctionCall call, FunctionImplementation implementation)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(implementation);
        FormulaFunctionId id = call.Descriptor.Id;
        if (id is FormulaFunctionId.Row or FormulaFunctionId.Column && TryRowOrColumn(call, id == FormulaFunctionId.Row, out FormulaValue numbers))
        {
            return numbers;
        }

        int count = 0;
        int[] indexes = new int[call.ArgumentCount];
        var views = new ArrayView[call.ArgumentCount];
        int rows = 1;
        int columns = 1;
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            if (call.Descriptor.IsLazy(i) || !IsScalarParameter(id, i))
            {
                continue;
            }

            FormulaValue argument = call.Argument(i);
            if (!IsArrayLike(argument))
            {
                continue;
            }

            var view = ArrayView.Of(call.Evaluator, argument);
            indexes[count] = i;
            views[count] = view;
            count++;
            rows = Math.Max(rows, view.Rows);
            columns = Math.Max(columns, view.Columns);
        }

        if (count == 0)
        {
            return implementation(call);
        }

        if (!FitsLimit(call.Evaluator, rows, columns))
        {
            return FormulaValue.FromError(CellError.Value);
        }

        bool selecting = IsSelecting(id);
        var values = new CellValue[rows * columns];
        var element = new CellValue[count];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                for (int j = 0; j < count; j++)
                {
                    element[j] = views[j].GetBroadcast(row, column);
                }

                FunctionCall elementCall = call.ForElement(indexes.AsSpan(0, count), element);
                values[(row * columns) + column] = ElementOf(call.Evaluator, implementation(elementCall), row, column, selecting);
            }
        }

        return FromValues(rows, columns, values);
    }

    /// <summary>Tells whether a function takes one value at an argument position, so that an array there lifts the function in array mode.</summary>
    /// <param name="id">The function.</param>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns><see langword="true"/> for a scalar parameter.</returns>
    internal static bool IsScalarParameter(FormulaFunctionId id, int index)
    {
        switch (id)
        {
            case FormulaFunctionId.If or FormulaFunctionId.Not or FormulaFunctionId.Round or FormulaFunctionId.Abs or FormulaFunctionId.Concatenate:
            case FormulaFunctionId.RoundUp or FormulaFunctionId.RoundDown or FormulaFunctionId.Int or FormulaFunctionId.Trunc or FormulaFunctionId.Sign:
            case FormulaFunctionId.Mod or FormulaFunctionId.Power or FormulaFunctionId.Sqrt or FormulaFunctionId.Exp or FormulaFunctionId.Ln:
            case FormulaFunctionId.Log or FormulaFunctionId.Log10 or FormulaFunctionId.RandBetween:
            case FormulaFunctionId.IsBlank or FormulaFunctionId.IsNumber or FormulaFunctionId.IsText or FormulaFunctionId.IsLogical:
            case FormulaFunctionId.IsError or FormulaFunctionId.IsErr or FormulaFunctionId.IsNa:
            case FormulaFunctionId.Text or FormulaFunctionId.Value or FormulaFunctionId.Left or FormulaFunctionId.Right or FormulaFunctionId.Mid:
            case FormulaFunctionId.Len or FormulaFunctionId.Find or FormulaFunctionId.Search or FormulaFunctionId.Upper or FormulaFunctionId.Lower:
            case FormulaFunctionId.Trim or FormulaFunctionId.Substitute or FormulaFunctionId.Rept:
            case FormulaFunctionId.Date or FormulaFunctionId.Time or FormulaFunctionId.Year or FormulaFunctionId.Month or FormulaFunctionId.Day:
            case FormulaFunctionId.Hour or FormulaFunctionId.Minute or FormulaFunctionId.Second or FormulaFunctionId.EDate or FormulaFunctionId.EoMonth:
            case FormulaFunctionId.Weekday:
                return true;
            case FormulaFunctionId.IfError or FormulaFunctionId.IfNa or FormulaFunctionId.Choose or FormulaFunctionId.Switch:
            case FormulaFunctionId.XLookup or FormulaFunctionId.XMatch:
                return index == 0;
            case FormulaFunctionId.SumIf or FormulaFunctionId.CountIf or FormulaFunctionId.AverageIf:
            case FormulaFunctionId.Large or FormulaFunctionId.Small or FormulaFunctionId.Percentile or FormulaFunctionId.PercentileInc:
            case FormulaFunctionId.Quartile or FormulaFunctionId.QuartileInc:
                return index == 1;
            case FormulaFunctionId.SumIfs or FormulaFunctionId.AverageIfs or FormulaFunctionId.MaxIfs or FormulaFunctionId.MinIfs:
                return index >= 2 && (index & 1) == 0;
            case FormulaFunctionId.CountIfs:
                return (index & 1) == 1;
            case FormulaFunctionId.Rank or FormulaFunctionId.RankEq:
                return index is 0 or 2;
            case FormulaFunctionId.Index:
                return index is 1 or 2;
            case FormulaFunctionId.Match:
                return index is 0 or 2;
            case FormulaFunctionId.VLookup or FormulaFunctionId.HLookup:
                return index is 0 or 2 or 3;
            default:
                return false;
        }
    }

    /// <summary>Tells whether a function takes an array at an argument position, which is then evaluated in array mode even in a legacy formula.</summary>
    /// <param name="id">The function.</param>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns><see langword="true"/> for an array parameter of a P2 function.</returns>
    internal static bool IsArrayParameter(FormulaFunctionId id, int index)
    {
        return id switch
        {
            FormulaFunctionId.XLookup => index is 1 or 2,
            FormulaFunctionId.XMatch => index == 1,
            FormulaFunctionId.Filter => index is 0 or 1,
            FormulaFunctionId.Sort or FormulaFunctionId.Unique => index == 0,
            FormulaFunctionId.TextJoin => index >= 2,
            _ => false,
        };
    }

    // The functions that return one of their arguments as it is.
    private static bool IsSelecting(FormulaFunctionId id)
    {
        return id is FormulaFunctionId.If or FormulaFunctionId.IfError or FormulaFunctionId.IfNa or FormulaFunctionId.Choose or FormulaFunctionId.Switch;
    }

    // The value at one position of a lifted call from the result of the call for that position.
    private static CellValue ElementOf(FormulaEvaluator evaluator, FormulaValue result, int row, int column, bool selecting)
    {
        if (result.IsError)
        {
            return CellValue.FromError(result.Error);
        }

        if (!IsArrayLike(result))
        {
            return evaluator.ToScalar(result);
        }

        if (!selecting)
        {
            return CellValue.FromError(CellError.Calc);
        }

        return ArrayView.Of(evaluator, result).GetBroadcast(row, column);
    }

    // ROW and COLUMN of one argument that is a reference of several rows (ROW) or columns (COLUMN): the column or row of their numbers.
    private static bool TryRowOrColumn(FunctionCall call, bool row, out FormulaValue value)
    {
        value = default;
        if (call.ArgumentCount != 1 || call.IsMissing(0))
        {
            return false;
        }

        FormulaValue argument = call.Argument(0);
        if (argument.Kind != FormulaValueKind.Reference || argument.Reference!.Kind != ReferenceValueKind.Blocks || argument.Reference.Blocks.Count == 0)
        {
            return false;
        }

        ReferenceBlock block = argument.Reference.Blocks[0];
        int first = row ? block.FirstRow : block.FirstColumn;
        int length = row ? block.LastRow - block.FirstRow + 1 : block.LastColumn - block.FirstColumn + 1;
        if (length <= 1)
        {
            return false;
        }

        if (!FitsLimit(call.Evaluator, length, 1))
        {
            value = FormulaValue.FromError(CellError.Value);
            return true;
        }

        var values = new CellValue[length];
        for (int i = 0; i < length; i++)
        {
            values[i] = CellValue.FromNumber(first + i + 1);
        }

        value = FormulaValue.FromArray(row ? new FormulaArrayConstant(length, 1, values) : new FormulaArrayConstant(1, length, values));
        return true;
    }
}
