// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 12 P2 modern-Excel functions of spec 16 section 6.11.8 (FR-CHM-311): <c>XLOOKUP</c>, <c>XMATCH</c>, <c>IFS</c>, <c>SWITCH</c>, <c>MAXIFS</c>,
/// <c>MINIFS</c>, <c>TEXTJOIN</c>, <c>LET</c>, <c>SEQUENCE</c>, <c>FILTER</c>, <c>SORT</c> and <c>UNIQUE</c>. <see cref="Register"/> binds them to
/// <see cref="FunctionBindings"/>; <c>MAXIFS</c> and <c>MINIFS</c> are the criteria aggregation of <see cref="ConditionalFunctions"/>.
/// </summary>
/// <remarks>
/// <para>
/// The functions that build arrays (<c>SEQUENCE</c>, <c>FILTER</c>, <c>SORT</c>, <c>UNIQUE</c>, and <c>XLOOKUP</c> with a return array of several cells)
/// return them unreduced, for the spill of the formula (T16.22.06); an array of one element is returned as its element. Every array they build holds at
/// most <see cref="ChartWorkbookOptions.MaxCells"/> elements, and <c>SORT</c> and <c>UNIQUE</c> copy at most that many from their argument; more is
/// <c>#VALUE!</c>. An empty result is <c>#CALC!</c> (spec 16 section 6.12.7). <c>XLOOKUP</c> returns a reference when its return array is one, so
/// <c>SUM(XLOOKUP(…):XLOOKUP(…))</c> reads cells.
/// </para>
/// <para>
/// <c>XLOOKUP</c> and <c>XMATCH</c> compare a cell with the lookup value only when both have the same type: numbers by the 15-significant-digit equality
/// of section 6.11.4, text without regard to case, Booleans by value. Match mode 2 makes <c>*</c>, <c>?</c> and <c>~</c> in a text lookup value wildcards
/// (<see cref="Criteria.WildcardMatch"/>); in the other modes they are literal. Modes -1 and 1 take the largest smaller or the smallest larger value of the
/// lookup value's type when there is no exact match; in a linear search the first of equal candidates in search order wins. The binary searches (search
/// modes 2 and -2) take the first position whose value is not below the lookup value (not above it, for descending data), over the part of the lookup array
/// that holds something, comparing by section 6.11.4; their result is defined for sorted data and deterministic for any data.
/// </para>
/// <para>
/// Decisions where the spec is silent. An empty lookup value looks up 0, as in <c>MATCH</c>; an error lookup value is the result. A lookup array that is
/// not one row or one column, a return array whose rows (columns, for a lookup row) differ from the lookup array, a match mode outside -1 to 2, a search
/// mode other than 1, -1, 2 and -2, and wildcards with a binary search are <c>#VALUE!</c>. <c>IFS</c> and <c>SWITCH</c> evaluate only the arguments they
/// reach; <c>IFS</c> with a test that is an array in array mode evaluates every later test and the values it selects, element by element. <c>SWITCH</c>
/// matches values of the expression's type only (1 does not match "1"), and an error value of a case is the result when it is reached. <c>TEXTJOIN</c>
/// cycles through the values of a delimiter range or array, and reads a range of texts cell by cell, empty cells included unless
/// <c>ignore_empty</c> is TRUE; with <c>ignore_empty</c> FALSE a range of more than <see cref="ChartWorkbookOptions.MaxCells"/> cells is <c>#VALUE!</c>.
/// <c>LET</c> names are names without a worksheet prefix, with or without <c>_xlpm.</c>; another argument where a name belongs, or a name declared twice in
/// one call, is <c>#VALUE!</c>. <c>SEQUENCE</c> truncates its sizes. <c>FILTER</c> reads an include value as a Boolean (numbers are TRUE when not 0, empty
/// is FALSE, text is <c>#VALUE!</c>, an error is the result) and filters rows when include has one column and as many rows as the array (a one-row
/// array with one include value included), columns when it has one row and as many columns. <c>SORT</c> needs an order of 1 or -1 and an index within
/// the array; descending order reverses the order of the types too, but empty cells stay last. <c>UNIQUE</c> compares numbers to 15 significant digits
/// and text without regard to case; an empty cell equals only an empty cell.
/// </para>
/// </remarks>
internal static class ModernFunctions
{
    /// <summary>Binds the P2 functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.XLookup, XLookup);
        bindings.Set(FormulaFunctionId.XMatch, XMatch);
        bindings.Set(FormulaFunctionId.Ifs, Ifs);
        bindings.Set(FormulaFunctionId.Switch, Switch);
        bindings.Set(FormulaFunctionId.MaxIfs, static call => ConditionalFunctions.ExtremeIfs(call, true));
        bindings.Set(FormulaFunctionId.MinIfs, static call => ConditionalFunctions.ExtremeIfs(call, false));
        bindings.Set(FormulaFunctionId.TextJoin, TextJoin);
        bindings.Set(FormulaFunctionId.Let, Let);
        bindings.Set(FormulaFunctionId.Sequence, Sequence);
        bindings.Set(FormulaFunctionId.Filter, Filter);
        bindings.Set(FormulaFunctionId.Sort, Sort);
        bindings.Set(FormulaFunctionId.Unique, Unique);
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // An optional whole-number argument: its default when it is absent or empty, else the truncated number (clamped to the range of int).
    private static bool TryOptionalInteger(FunctionCall call, int index, int defaultValue, out int value, out CellError error)
    {
        value = defaultValue;
        error = CellError.Value;
        if (call.ArgumentCount <= index || call.IsMissing(index))
        {
            return true;
        }

        CellValue number = call.Number(index);
        if (number.Kind == CellValueKind.Error)
        {
            error = number.Error;
            return false;
        }

        double truncated = Math.Truncate(number.Number);
        value = truncated >= int.MaxValue ? int.MaxValue : truncated <= int.MinValue ? int.MinValue : (int)truncated;
        return true;
    }

    // An optional Boolean argument: FALSE when it is absent or empty.
    private static bool TryOptionalBoolean(FunctionCall call, int index, out bool value, out CellError error)
    {
        value = false;
        error = CellError.Value;
        if (call.ArgumentCount <= index || call.IsMissing(index))
        {
            return true;
        }

        CellValue flag = call.Boolean(index);
        if (flag.Kind == CellValueKind.Error)
        {
            error = flag.Error;
            return false;
        }

        value = flag.Boolean;
        return true;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // XLOOKUP and XMATCH.

    private static FormulaValue XLookup(FunctionCall call)
    {
        CellValue key = call.Scalar(0);
        if (key.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(key);
        }

        if (!ArrayView.TryCreate(call.Evaluator, call.Argument(1), out ArrayView? lookup, out CellError error))
        {
            return FromError(error);
        }

        FormulaValue returned = call.Argument(2);
        if (!ArrayView.TryCreate(call.Evaluator, returned, out ArrayView? results, out error))
        {
            return FromError(error);
        }

        if (!TryModes(call, 4, out int matchMode, out int searchMode, out error))
        {
            return FromError(error);
        }

        if (!TryLine(lookup!, out bool vertical))
        {
            return FromError(CellError.Value);
        }

        int length = vertical ? lookup!.Rows : lookup!.Columns;
        if ((vertical ? results!.Rows : results!.Columns) != length)
        {
            return FromError(CellError.Value);
        }

        int position = Search(lookup, vertical, key.IsEmpty ? CellValue.FromNumber(0d) : key, matchMode, searchMode);
        if (position < 0)
        {
            return call.ArgumentCount > 3 && !call.IsMissing(3) ? call.Argument(3) : FromError(CellError.NA);
        }

        return Slice(call.Evaluator, returned, results, vertical, position);
    }

    private static FormulaValue XMatch(FunctionCall call)
    {
        CellValue key = call.Scalar(0);
        if (key.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(key);
        }

        if (!ArrayView.TryCreate(call.Evaluator, call.Argument(1), out ArrayView? lookup, out CellError error))
        {
            return FromError(error);
        }

        if (!TryModes(call, 2, out int matchMode, out int searchMode, out error))
        {
            return FromError(error);
        }

        if (!TryLine(lookup!, out bool vertical))
        {
            return FromError(CellError.Value);
        }

        int position = Search(lookup!, vertical, key.IsEmpty ? CellValue.FromNumber(0d) : key, matchMode, searchMode);
        return position < 0 ? FromError(CellError.NA) : FormulaValue.FromScalar(CellValue.FromNumber(position + 1));
    }

    // The match mode at index and the search mode after it, checked.
    private static bool TryModes(FunctionCall call, int index, out int matchMode, out int searchMode, out CellError error)
    {
        searchMode = 1;
        if (!TryOptionalInteger(call, index, 0, out matchMode, out error) || !TryOptionalInteger(call, index + 1, 1, out searchMode, out error))
        {
            return false;
        }

        error = CellError.Value;
        if (matchMode is < -1 or > 2 || searchMode is not (1 or -1 or 2 or -2))
        {
            return false;
        }

        return !(matchMode == 2 && searchMode is 2 or -2);
    }

    // A lookup array is one column (vertical, which a single cell also is) or one row.
    private static bool TryLine(ArrayView lookup, out bool vertical)
    {
        vertical = lookup.Columns == 1;
        return vertical || lookup.Rows == 1;
    }

    // The zero-based position of the match by the modes of XLOOKUP, or -1.
    private static int Search(ArrayView lookup, bool vertical, CellValue key, int matchMode, int searchMode)
    {
        int used = vertical ? lookup.UsedRows : lookup.UsedColumns;
        CellValue At(int i)
        {
            return vertical ? lookup.Get(i, 0) : lookup.Get(0, i);
        }

        bool wildcard = matchMode == 2 && key.Kind == CellValueKind.Text && key.Text!.AsSpan().IndexOfAny('*', '?', '~') >= 0;

        if (searchMode is 2 or -2)
        {
            return BinarySearch(At, used, key, matchMode, searchMode == -2);
        }

        int best = -1;
        CellValue bestValue = default;
        for (int step = 0; step < used; step++)
        {
            int i = searchMode == 1 ? step : used - 1 - step;
            CellValue cell = At(i);
            if (cell.Kind != key.Kind)
            {
                continue;
            }

            int order = ValueComparer.Compare(cell, key);
            bool equal = wildcard ? Criteria.WildcardMatch(key.Text!, cell.Text!) : order == 0;
            if (equal)
            {
                return i;
            }

            bool candidate = matchMode == -1 ? order < 0 : matchMode == 1 && order > 0;
            if (candidate && (best < 0 || (matchMode == -1 ? ValueComparer.Compare(cell, bestValue) > 0 : ValueComparer.Compare(cell, bestValue) < 0)))
            {
                best = i;
                bestValue = cell;
            }
        }

        return best;
    }

    // The binary searches of search modes 2 (ascending) and -2 (descending) over the first length positions.
    private static int BinarySearch(Func<int, CellValue> at, int length, CellValue key, int matchMode, bool descending)
    {
        // The first position whose value is not before the key in the order of the data.
        int low = 0;
        int high = length;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            int order = ValueComparer.Compare(at(middle), key);
            if (descending ? order <= 0 : order >= 0)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        bool exact = low < length && at(low).Kind == key.Kind && ValueComparer.Compare(at(low), key) == 0;
        int position = exact ? low : matchMode switch
        {
            -1 => descending ? low : low - 1,
            1 => descending ? low - 1 : low,
            _ => -1,
        };
        return position >= 0 && position < length && at(position).Kind == key.Kind ? position : -1;
    }

    // The row (vertical) or column of the return array at a position: a reference stays a reference.
    private static FormulaValue Slice(FormulaEvaluator evaluator, FormulaValue returned, ArrayView results, bool vertical, int position)
    {
        if (results.Range is { } range)
        {
            ReferenceBlock block = vertical
                ? new ReferenceBlock(range.Sheet, range.FirstRow + position, range.FirstColumn, range.FirstRow + position, range.FirstColumn + range.Columns - 1)
                : new ReferenceBlock(range.Sheet, range.FirstRow, range.FirstColumn + position, range.FirstRow + range.Rows - 1, range.FirstColumn + position);
            return FormulaValue.FromReference(ReferenceValue.ForBlocks([block]));
        }

        if (returned.Kind == FormulaValueKind.Scalar)
        {
            return returned;
        }

        int rows = vertical ? 1 : results.Rows;
        int columns = vertical ? results.Columns : 1;
        if (!ArrayEvaluation.FitsLimit(evaluator, rows, columns))
        {
            return FromError(CellError.Value);
        }

        var values = new CellValue[rows * columns];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = vertical ? results.Get(position, i) : results.Get(i, position);
        }

        return ArrayEvaluation.FromValues(rows, columns, values);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // IFS and SWITCH.

    private static FormulaValue Ifs(FunctionCall call)
    {
        int pairs = call.ArgumentCount / 2;
        for (int i = 0; i < pairs; i++)
        {
            FormulaValue test = call.Argument(2 * i);
            if (call.Evaluator.IsArrayMode && ArrayEvaluation.IsArrayLike(test))
            {
                return IfsByElement(call, i);
            }

            CellValue condition = Coercion.ToBoolean(call.Evaluator.ToScalar(test));
            if (condition.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(condition);
            }

            if (condition.Boolean)
            {
                return ValueOf(call, (2 * i) + 1);
            }
        }

        return FromError(CellError.NA);
    }

    // IFS from the pair `first` on, whose test is an array: every later test is evaluated, and each element takes the value of its first TRUE test.
    private static FormulaValue IfsByElement(FunctionCall call, int first)
    {
        int pairs = call.ArgumentCount / 2;
        var tests = new ArrayView[pairs - first];
        int rows = 1;
        int columns = 1;
        for (int i = first; i < pairs; i++)
        {
            var view = ArrayView.Of(call.Evaluator, call.Argument(2 * i));
            tests[i - first] = view;
            rows = Math.Max(rows, view.Rows);
            columns = Math.Max(columns, view.Columns);
        }

        if (!ArrayEvaluation.FitsLimit(call.Evaluator, rows, columns))
        {
            return FromError(CellError.Value);
        }

        var values = new ArrayView?[pairs - first];
        var result = new CellValue[rows * columns];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                var element = CellValue.FromError(CellError.NA);
                for (int i = 0; i < tests.Length; i++)
                {
                    CellValue condition = Coercion.ToBoolean(tests[i].GetBroadcast(row, column));
                    if (condition.Kind == CellValueKind.Error)
                    {
                        element = condition;
                        break;
                    }

                    if (condition.Boolean)
                    {
                        values[i] ??= ArrayView.Of(call.Evaluator, ValueOf(call, (2 * (first + i)) + 1));
                        element = values[i]!.GetBroadcast(row, column);
                        break;
                    }
                }

                result[(row * columns) + column] = element;
            }
        }

        return ArrayEvaluation.FromValues(rows, columns, result);
    }

    // A selected value: an empty argument is 0, as an empty branch of IF is.
    private static FormulaValue ValueOf(FunctionCall call, int index)
    {
        return call.IsMissing(index) ? FormulaValue.FromScalar(CellValue.FromNumber(0d)) : call.Argument(index);
    }

    private static FormulaValue Switch(FunctionCall call)
    {
        CellValue expression = call.Scalar(0);
        if (expression.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(expression);
        }

        int cases = (call.ArgumentCount - 1) / 2;
        for (int i = 0; i < cases; i++)
        {
            CellValue value = call.Scalar(1 + (2 * i));
            if (value.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(value);
            }

            bool sameType = value.Kind == expression.Kind || value.IsEmpty || expression.IsEmpty;
            if (sameType && ValueComparer.Compare(expression, value) == 0)
            {
                return ValueOf(call, 2 + (2 * i));
            }
        }

        bool hasDefault = (call.ArgumentCount - 1) % 2 == 1;
        return hasDefault ? ValueOf(call, call.ArgumentCount - 1) : FromError(CellError.NA);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TEXTJOIN.

    private static FormulaValue TextJoin(FunctionCall call)
    {
        int limit = call.Evaluator.References.Workbook.Options.MaxCells;
        if (!ArrayView.TryCreate(call.Evaluator, call.Argument(0), out ArrayView? delimiterView, out CellError error))
        {
            return FromError(error);
        }

        if (delimiterView!.Count > limit)
        {
            return FromError(CellError.Value);
        }

        var delimiters = new List<string>();
        for (int row = 0; row < delimiterView.Rows; row++)
        {
            for (int column = 0; column < delimiterView.Columns; column++)
            {
                CellValue text = Coercion.ToText(delimiterView.Get(row, column));
                if (text.Kind == CellValueKind.Error)
                {
                    return FormulaValue.FromScalar(text);
                }

                delimiters.Add(text.Text!);
            }
        }

        if (!TryOptionalBoolean(call, 1, out bool ignoreEmpty, out error))
        {
            return FromError(error);
        }

        var joiner = new TextJoiner(delimiters, ignoreEmpty);
        for (int i = 2; i < call.ArgumentCount; i++)
        {
            CellValue failure = AppendArgument(call.Evaluator, call.Argument(i), joiner, ignoreEmpty, limit);
            if (!failure.IsEmpty)
            {
                return FormulaValue.FromScalar(failure);
            }
        }

        return FormulaValue.FromScalar(CellValue.FromText(joiner.ToString()));
    }

    // Appends every value of one text argument; returns the error that ends the join, or empty.
    private static CellValue AppendArgument(FormulaEvaluator evaluator, FormulaValue argument, TextJoiner joiner, bool ignoreEmpty, int limit)
    {
        if (argument.IsError)
        {
            return CellValue.FromError(argument.Error);
        }

        switch (argument.Kind)
        {
            case FormulaValueKind.Scalar:
                return joiner.Append(argument.Scalar);
            case FormulaValueKind.Array:
                foreach (CellValue element in argument.Array!.Values)
                {
                    CellValue failure = joiner.Append(element);
                    if (!failure.IsEmpty)
                    {
                        return failure;
                    }
                }

                return CellValue.Empty;
            default:
                ReferenceValue reference = argument.Reference!;
                if (reference.Kind == ReferenceValueKind.External)
                {
                    return CellValue.FromError(CellError.Name);
                }

                if (!ignoreEmpty && reference.GetCellCount(false) > limit)
                {
                    return CellValue.FromError(CellError.Value);
                }

                foreach (ReferenceBlock listed in reference.Blocks)
                {
                    // With ignore_empty only the part of the block where its worksheet stores cells can add anything.
                    ReferenceBlock block = ignoreEmpty ? ClipToStored(listed) : listed;
                    for (int row = block.FirstRow; row <= block.LastRow; row++)
                    {
                        for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                        {
                            CellValue failure = joiner.Append(evaluator.ReadCell(block.Sheet, row, column));
                            if (!failure.IsEmpty)
                            {
                                return failure;
                            }
                        }
                    }
                }

                return CellValue.Empty;
        }
    }

    private static ReferenceBlock ClipToStored(ReferenceBlock block)
    {
        if (block.IsEmpty || !block.Sheet.Store.TryGetBounds(out int firstRow, out int firstColumn, out int lastRow, out int lastColumn))
        {
            return block with { LastRow = block.FirstRow - 1 };
        }

        return block with
        {
            FirstRow = Math.Max(block.FirstRow, firstRow),
            FirstColumn = Math.Max(block.FirstColumn, firstColumn),
            LastRow = Math.Min(block.LastRow, lastRow),
            LastColumn = Math.Min(block.LastColumn, lastColumn),
        };
    }

    // The text of TEXTJOIN as it grows: the delimiters are used in turn between values, and the length is checked before each append.
    private sealed class TextJoiner
    {
        private readonly List<string> _delimiters;
        private readonly bool _ignoreEmpty;
        private readonly StringBuilder _builder = new();
        private int _count;

        internal TextJoiner(List<string> delimiters, bool ignoreEmpty)
        {
            _delimiters = delimiters;
            _ignoreEmpty = ignoreEmpty;
        }

        internal CellValue Append(CellValue value)
        {
            CellValue text = Coercion.ToText(value);
            if (text.Kind == CellValueKind.Error)
            {
                return text;
            }

            if (_ignoreEmpty && text.Text!.Length == 0)
            {
                return CellValue.Empty;
            }

            string delimiter = _count == 0 || _delimiters.Count == 0 ? string.Empty : _delimiters[(_count - 1) % _delimiters.Count];
            if ((long)_builder.Length + delimiter.Length + text.Text!.Length > Coercion.MaxTextLength)
            {
                return CellValue.FromError(CellError.Value);
            }

            _builder.Append(delimiter).Append(text.Text);
            _count++;
            return CellValue.Empty;
        }

        public override string ToString()
        {
            return _builder.ToString();
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // LET.

    private static FormulaValue Let(FunctionCall call)
    {
        FormulaEvaluator evaluator = call.Evaluator;
        int kept = evaluator.BindingCount;
        int pairs = (call.ArgumentCount - 1) / 2;
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (int i = 0; i < pairs; i++)
            {
                if (call.Expression.Arguments[2 * i] is not FormulaNameExpression { Sheet: null, Prefix: FormulaPrefix.None or FormulaPrefix.Parameter } name
                    || !declared.Add(name.Name))
                {
                    return FromError(CellError.Value);
                }

                // Each value is evaluated once, seeing the names bound before it.
                evaluator.Bind(name.Name, call.Argument((2 * i) + 1));
            }

            return call.Argument(call.ArgumentCount - 1);
        }
        finally
        {
            evaluator.Unbind(kept);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SEQUENCE.

    private static FormulaValue Sequence(FunctionCall call)
    {
        if (!TryOptionalInteger(call, 0, 1, out int rows, out CellError error) || !TryOptionalInteger(call, 1, 1, out int columns, out error))
        {
            return FromError(error);
        }

        double start = 1d;
        double step = 1d;
        if (call.ArgumentCount > 2 && !call.IsMissing(2))
        {
            CellValue value = call.Number(2);
            if (value.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(value);
            }

            start = value.Number;
        }

        if (call.ArgumentCount > 3 && !call.IsMissing(3))
        {
            CellValue value = call.Number(3);
            if (value.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(value);
            }

            step = value.Number;
        }

        if (rows < 1 || columns < 1)
        {
            return FromError(CellError.Calc);
        }

        if (!ArrayEvaluation.FitsLimit(call.Evaluator, rows, columns))
        {
            return FromError(CellError.Value);
        }

        var values = new CellValue[rows * columns];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Coercion.NumberResult(start + (step * i));
        }

        return ArrayEvaluation.FromValues(rows, columns, values);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // FILTER.

    private static FormulaValue Filter(FunctionCall call)
    {
        if (!ArrayView.TryCreate(call.Evaluator, call.Argument(0), out ArrayView? array, out CellError error)
            || !ArrayView.TryCreate(call.Evaluator, call.Argument(1), out ArrayView? include, out error))
        {
            return FromError(error);
        }

        ArrayView source = array!;
        bool byRows;
        int length;
        if (include!.Columns == 1 && include.Rows == source.Rows)
        {
            byRows = true;
            length = source.Rows;
        }
        else if (include.Rows == 1 && include.Columns == source.Columns)
        {
            byRows = false;
            length = source.Columns;
        }
        else
        {
            return FromError(CellError.Value);
        }

        var kept = new List<int>();
        for (int i = 0; i < length; i++)
        {
            CellValue flag = byRows ? include.Get(i, 0) : include.Get(0, i);
            switch (flag.Kind)
            {
                case CellValueKind.Error:
                    return FormulaValue.FromScalar(flag);
                case CellValueKind.Text:
                    return FromError(CellError.Value);
                case CellValueKind.Number when flag.Number != 0d:
                case CellValueKind.Boolean when flag.Boolean:
                    kept.Add(i);
                    break;
            }
        }

        if (kept.Count == 0)
        {
            return call.ArgumentCount > 2 && !call.IsMissing(2) ? call.Argument(2) : FromError(CellError.Calc);
        }

        int rows = byRows ? kept.Count : source.Rows;
        int columns = byRows ? source.Columns : kept.Count;
        if (!ArrayEvaluation.FitsLimit(call.Evaluator, rows, columns))
        {
            return FromError(CellError.Value);
        }

        var values = new CellValue[rows * columns];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                values[(row * columns) + column] = byRows ? source.Get(kept[row], column) : source.Get(row, kept[column]);
            }
        }

        return ArrayEvaluation.FromValues(rows, columns, values);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SORT and UNIQUE.

    // Copies the values of an array argument, at most MaxCells of them.
    private static bool TryCopy(FunctionCall call, int index, out CellValue[,]? values, out CellError error)
    {
        values = null;
        if (!ArrayView.TryCreate(call.Evaluator, call.Argument(index), out ArrayView? view, out error))
        {
            return false;
        }

        if (!ArrayEvaluation.FitsLimit(call.Evaluator, view!.Rows, view.Columns))
        {
            error = CellError.Value;
            return false;
        }

        values = new CellValue[view.Rows, view.Columns];
        for (int row = 0; row < view.UsedRows; row++)
        {
            for (int column = 0; column < view.UsedColumns; column++)
            {
                values[row, column] = view.Get(row, column);
            }
        }

        return true;
    }

    private static FormulaValue Sort(FunctionCall call)
    {
        if (!TryCopy(call, 0, out CellValue[,]? values, out CellError error)
            || !TryOptionalInteger(call, 1, 1, out int sortIndex, out error)
            || !TryOptionalInteger(call, 2, 1, out int sortOrder, out error)
            || !TryOptionalBoolean(call, 3, out bool byColumn, out error))
        {
            return FromError(error);
        }

        int rows = values!.GetLength(0);
        int columns = values.GetLength(1);
        int lines = byColumn ? columns : rows;
        int keys = byColumn ? rows : columns;
        if (sortIndex < 1 || sortIndex > keys || sortOrder is not (1 or -1))
        {
            return FromError(CellError.Value);
        }

        bool descending = sortOrder == -1;
        int key = sortIndex - 1;
        int[] order = new int[lines];
        for (int i = 0; i < lines; i++)
        {
            order[i] = i;
        }

        // A stable sort: equal keys keep their order.
        Array.Sort(order, (a, b) =>
        {
            CellValue left = byColumn ? values[key, a] : values[a, key];
            CellValue right = byColumn ? values[key, b] : values[b, key];
            int compared = CompareForSort(left, right, descending);
            return compared != 0 ? compared : a.CompareTo(b);
        });

        var result = new CellValue[rows * columns];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                result[(row * columns) + column] = byColumn ? values[row, order[column]] : values[order[row], column];
            }
        }

        return ArrayEvaluation.FromValues(rows, columns, result);
    }

    // Numbers, then text, then Booleans, then errors, each in its own order, reversed for descending order; empty cells last in both orders.
    private static int CompareForSort(CellValue left, CellValue right, bool descending)
    {
        if (left.IsEmpty || right.IsEmpty)
        {
            return left.IsEmpty == right.IsEmpty ? 0 : left.IsEmpty ? 1 : -1;
        }

        int compared = ValueComparer.Compare(left, right);
        return descending ? -compared : compared;
    }

    private static FormulaValue Unique(FunctionCall call)
    {
        if (!TryCopy(call, 0, out CellValue[,]? values, out CellError error)
            || !TryOptionalBoolean(call, 1, out bool byColumn, out error)
            || !TryOptionalBoolean(call, 2, out bool exactlyOnce, out error))
        {
            return FromError(error);
        }

        int rows = values!.GetLength(0);
        int columns = values.GetLength(1);
        int lines = byColumn ? columns : rows;
        var comparer = new LineComparer(values, byColumn);
        var counts = new Dictionary<int, int>(comparer);
        var firsts = new List<int>();
        for (int i = 0; i < lines; i++)
        {
            if (counts.TryGetValue(i, out int count))
            {
                // The key in the dictionary is the first line of its kind; the count goes on it.
                counts[i] = count + 1;
            }
            else
            {
                counts.Add(i, 1);
                firsts.Add(i);
            }
        }

        var chosen = new List<int>();
        foreach (int first in firsts)
        {
            if (!exactlyOnce || counts[first] == 1)
            {
                chosen.Add(first);
            }
        }

        if (chosen.Count == 0)
        {
            return FromError(CellError.Calc);
        }

        int resultRows = byColumn ? rows : chosen.Count;
        int resultColumns = byColumn ? chosen.Count : columns;
        var result = new CellValue[resultRows * resultColumns];
        for (int row = 0; row < resultRows; row++)
        {
            for (int column = 0; column < resultColumns; column++)
            {
                result[(row * resultColumns) + column] = byColumn ? values[row, chosen[column]] : values[chosen[row], column];
            }
        }

        return ArrayEvaluation.FromValues(resultRows, resultColumns, result);
    }

    // Compares the rows (or columns) of a copied array by their positions: element by element, empty only with empty, numbers to 15 significant digits
    // and text without regard to case, with a hash that agrees.
    private sealed class LineComparer : IEqualityComparer<int>
    {
        private readonly CellValue[,] _values;
        private readonly bool _byColumn;

        internal LineComparer(CellValue[,] values, bool byColumn)
        {
            _values = values;
            _byColumn = byColumn;
        }

        private int Width => _byColumn ? _values.GetLength(0) : _values.GetLength(1);

        public bool Equals(int x, int y)
        {
            for (int i = 0; i < Width; i++)
            {
                CellValue a = At(x, i);
                CellValue b = At(y, i);
                if (a.Kind != b.Kind || (!a.IsEmpty && ValueComparer.Compare(a, b) != 0))
                {
                    return false;
                }
            }

            return true;
        }

        public int GetHashCode(int obj)
        {
            var hash = default(HashCode);
            for (int i = 0; i < Width; i++)
            {
                CellValue value = At(obj, i);
                hash.Add(value.Kind);
                switch (value.Kind)
                {
                    case CellValueKind.Number:
                        hash.Add(DecimalDigits.FromDouble(value.Number));
                        break;
                    case CellValueKind.Text:
                        foreach (char c in value.Text!)
                        {
                            hash.Add(char.ToUpperInvariant(c));
                        }

                        break;
                    case CellValueKind.Boolean:
                        hash.Add(value.Boolean);
                        break;
                    case CellValueKind.Error:
                        hash.Add(value.Error);
                        break;
                }
            }

            return hash.ToHashCode();
        }

        private CellValue At(int line, int index)
        {
            return _byColumn ? _values[index, line] : _values[line, index];
        }
    }
}
