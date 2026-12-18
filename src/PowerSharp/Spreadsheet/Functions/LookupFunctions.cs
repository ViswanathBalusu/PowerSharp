// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The nine P1 lookup and reference functions of spec 16 section 6.11.8 (FR-CHM-310): <c>INDEX</c>, <c>MATCH</c>, <c>VLOOKUP</c>, <c>HLOOKUP</c>,
/// <c>CHOOSE</c>, <c>ROW</c>, <c>COLUMN</c>, <c>ROWS</c> and <c>COLUMNS</c>. <see cref="Register"/> binds them to <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// <c>INDEX</c> returns a reference when its first argument is a reference (a rectangle of the chosen area), so that <c>A1:INDEX(A:A,10)</c> and
/// <c>SUM(INDEX(A1:C3,0,2))</c> read cells, and an array or a scalar when its first argument is an array or a value. <c>CHOOSE</c> evaluates only the
/// chosen value and returns it as it is, a reference included. The functions read a table or a lookup array through its used part, so a whole column
/// costs the rows that hold something and not 1,048,576; the positions they report and the sizes <c>ROWS</c> and <c>COLUMNS</c> give are those of the
/// reference as written.
/// </para>
/// <para>
/// Approximate matching (<c>MATCH</c> with a type other than 0 and <c>VLOOKUP</c> or <c>HLOOKUP</c> with <c>TRUE</c>) is a binary search over the
/// cells that have the type of the lookup value; the definition is the algorithm, so that unsorted data gives a deterministic result. Each step
/// takes the middle position of the remaining span, or, when the cell there has another type (an empty cell, text where a number is looked up, an
/// error), the nearest cell of the lookup value's type at or before it and then after it. A cell that is at most the lookup value (at least, for
/// descending order) is a candidate and the search goes right of it; any other cell sends it left. The result is the last candidate, so equal values
/// give the last of them, and no candidate is <c>#N/A</c>. For data that is sorted, with empty cells and cells of other types anywhere, this is the
/// largest value not above the lookup value; for other data it is whatever the steps reach, the same every time.
/// </para>
/// <para>
/// Decisions where the spec is silent. An empty lookup value (a blank cell or a missing argument) looks up the number 0, and an error lookup value is
/// the result. Exact matching compares numbers by section 6.11.4 (15 significant digits) and text without regard to case; a text that holds
/// <c>*</c>, <c>?</c> or <c>~</c> is a pattern (<see cref="Criteria.WildcardMatch"/>); numbers never match text that looks like them. A lookup array
/// that is no one-row or one-column range, a table or lookup array of several areas, and a match type that is no number are errors: <c>#N/A</c> for
/// the first, <c>#VALUE!</c> for the others. The match type is read by its sign (positive 1, zero 0, negative -1); an empty match type is 0. An
/// empty <c>range_lookup</c> is <c>FALSE</c>. <c>VLOOKUP</c> and <c>HLOOKUP</c> check the index before they search, so a bad index is an error even
/// when nothing matches. A scalar where an array is expected is an array of one element. <c>INDEX</c> truncates its indexes; a negative index is
/// <c>#VALUE!</c> and one that is too large is <c>#REF!</c>; with one index, a one-row range reads it as the column and any other range as the
/// row, an index of 0 selects the whole row or column, and <c>area_num</c> outside the areas is <c>#REF!</c>. <c>ROW</c> and
/// <c>COLUMN</c> read the first area of a reference and give <c>#VALUE!</c> for anything that is not a reference, and for no argument when the
/// formula has no cell (a chart reference). <c>ROWS</c> and <c>COLUMNS</c> read the first area of a reference too. The element-wise results that
/// <c>ROW(A1:A3)</c> gives in dynamic-array Excel are T16.21.08.
/// </para>
/// </remarks>
internal static class LookupFunctions
{
    /// <summary>Binds the P1 lookup and reference functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.Index, Index);
        bindings.Set(FormulaFunctionId.Match, Match);
        bindings.Set(FormulaFunctionId.VLookup, static call => TableLookup(call, true));
        bindings.Set(FormulaFunctionId.HLookup, static call => TableLookup(call, false));
        bindings.Set(FormulaFunctionId.Choose, Choose);
        bindings.Set(FormulaFunctionId.Row, static call => RowOrColumn(call, true));
        bindings.Set(FormulaFunctionId.Column, static call => RowOrColumn(call, false));
        bindings.Set(FormulaFunctionId.Rows, static call => Size(call, true));
        bindings.Set(FormulaFunctionId.Columns, static call => Size(call, false));
    }

    private static FormulaValue FromNumber(double value)
    {
        return FormulaValue.FromScalar(CellValue.FromNumber(value));
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // INDEX.

    private static FormulaValue Index(FunctionCall call)
    {
        FormulaValue source = call.Argument(0);
        if (source.IsError)
        {
            return FromError(source.Error);
        }

        if (!TryIndexNumber(call, 1, out long row, out CellError error))
        {
            return FromError(error);
        }

        // With one index, a one-row source reads it as the column and any other source as the row.
        long column = 0;
        bool hasColumn = call.ArgumentCount > 2;
        if (hasColumn && !TryIndexNumber(call, 2, out column, out error))
        {
            return FromError(error);
        }

        long area = 1;
        if (call.ArgumentCount > 3)
        {
            CellValue areaNumber = call.Number(3);
            if (areaNumber.Kind == CellValueKind.Error)
            {
                return FromError(areaNumber.Error);
            }

            double truncated = Math.Truncate(areaNumber.Number);
            area = truncated > int.MaxValue ? int.MaxValue : truncated < 1d ? 0 : (long)truncated;
        }

        if (source.Kind == FormulaValueKind.Reference)
        {
            return IndexOfReference(source.Reference!, row, column, hasColumn, area);
        }

        if (area != 1)
        {
            return FromError(CellError.Ref);
        }

        FormulaArrayConstant array = source.Kind == FormulaValueKind.Array
            ? source.Array!
            : new FormulaArrayConstant(1, 1, [source.Scalar]);
        if (!ChooseSpan(array.Rows, array.Columns, row, column, hasColumn, out int firstRow, out int rows, out int firstColumn, out int columns))
        {
            return FromError(CellError.Ref);
        }

        if (rows == 1 && columns == 1)
        {
            return FormulaValue.FromScalar(array.Get(firstRow, firstColumn));
        }

        var values = new CellValue[checked(rows * columns)];
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                values[(r * columns) + c] = array.Get(firstRow + r, firstColumn + c);
            }
        }

        return FormulaValue.FromArray(new FormulaArrayConstant(rows, columns, values));
    }

    private static FormulaValue IndexOfReference(ReferenceValue reference, long row, long column, bool hasColumn, long area)
    {
        if (reference.Kind == ReferenceValueKind.External)
        {
            return FromError(CellError.Name);
        }

        if (area < 1 || area > reference.Blocks.Count)
        {
            return FromError(CellError.Ref);
        }

        ReferenceBlock block = reference.Blocks[(int)area - 1];
        int blockRows = Math.Max(0, block.LastRow - block.FirstRow + 1);
        int blockColumns = Math.Max(0, block.LastColumn - block.FirstColumn + 1);
        if (!ChooseSpan(blockRows, blockColumns, row, column, hasColumn, out int firstRow, out int rows, out int firstColumn, out int columns))
        {
            return FromError(CellError.Ref);
        }

        var chosen = new ReferenceBlock(
            block.Sheet,
            block.FirstRow + firstRow,
            block.FirstColumn + firstColumn,
            block.FirstRow + firstRow + rows - 1,
            block.FirstColumn + firstColumn + columns - 1);
        return FormulaValue.FromReference(ReferenceValue.ForBlocks([chosen]));
    }

    // Maps the indexes of INDEX to a span of a source of the given size: false when an index is beyond the source. An index of 0 selects every
    // row or column; with no column index, a one-row source takes the row index as the column.
    private static bool ChooseSpan(int sourceRows, int sourceColumns, long row, long column, bool hasColumn, out int firstRow, out int rows, out int firstColumn, out int columns)
    {
        firstRow = 0;
        rows = sourceRows;
        firstColumn = 0;
        columns = sourceColumns;
        if (!hasColumn && sourceRows == 1)
        {
            column = row;
            row = 0;
        }

        if (row > sourceRows || column > sourceColumns || sourceRows == 0 || sourceColumns == 0)
        {
            return false;
        }

        if (row > 0)
        {
            firstRow = (int)row - 1;
            rows = 1;
        }

        if (column > 0)
        {
            firstColumn = (int)column - 1;
            columns = 1;
        }

        return true;
    }

    // An index argument: truncated; negative is #VALUE!; larger than an int is clamped (it is beyond every source).
    private static bool TryIndexNumber(FunctionCall call, int index, out long value, out CellError error)
    {
        value = 0;
        error = CellError.Value;
        CellValue number = call.Number(index);
        if (number.Kind == CellValueKind.Error)
        {
            error = number.Error;
            return false;
        }

        double truncated = Math.Truncate(number.Number);
        if (truncated < 0d)
        {
            return false;
        }

        value = truncated > int.MaxValue ? int.MaxValue : (long)truncated;
        return true;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MATCH, VLOOKUP and HLOOKUP.

    private static FormulaValue Match(FunctionCall call)
    {
        CellValue key = LookupKey(call, 0);
        if (key.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(key);
        }

        if (!LookupArea.TryCreate(call.Evaluator, call.Argument(1), out LookupArea? area, out CellError error))
        {
            return FromError(error);
        }

        int matchType = 1;
        if (call.ArgumentCount > 2)
        {
            CellValue type = call.Number(2);
            if (type.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(type);
            }

            matchType = Math.Sign(type.Number);
        }

        LookupLine line;
        if (area!.Rows == 1)
        {
            line = new LookupLine(area, 0, false);
        }
        else if (area.Columns == 1)
        {
            line = new LookupLine(area, 0, true);
        }
        else
        {
            return FromError(CellError.NA);
        }

        int position = matchType == 0 ? line.FindExact(key) : line.FindApproximate(key, matchType < 0);
        return position < 0 ? FromError(CellError.NA) : FromNumber(position + 1);
    }

    // VLOOKUP (vertical) and HLOOKUP: the lookup runs along the first column or the first row of the table, and the result is the cell of the
    // match in the column or row that the index names.
    private static FormulaValue TableLookup(FunctionCall call, bool vertical)
    {
        CellValue key = LookupKey(call, 0);
        if (key.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(key);
        }

        if (!LookupArea.TryCreate(call.Evaluator, call.Argument(1), out LookupArea? table, out CellError error))
        {
            return FromError(error);
        }

        CellValue indexNumber = call.Number(2);
        if (indexNumber.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(indexNumber);
        }

        bool approximate = true;
        if (call.ArgumentCount > 3)
        {
            CellValue flag = call.Boolean(3);
            if (flag.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(flag);
            }

            approximate = flag.Boolean;
        }

        double index = Math.Truncate(indexNumber.Number);
        if (index < 1d)
        {
            return FromError(CellError.Value);
        }

        if (index > (vertical ? table!.Columns : table!.Rows))
        {
            return FromError(CellError.Ref);
        }

        var line = new LookupLine(table, 0, vertical);
        int position = approximate ? line.FindApproximate(key, false) : line.FindExact(key);
        if (position < 0)
        {
            return FromError(CellError.NA);
        }

        int offset = (int)index - 1;
        return FormulaValue.FromScalar(vertical ? table.Get(position, offset) : table.Get(offset, position));
    }

    // The lookup value of argument index: an empty value looks up 0; an error is returned as it is.
    private static CellValue LookupKey(FunctionCall call, int index)
    {
        CellValue key = call.Scalar(index);
        return key.IsEmpty ? CellValue.FromNumber(0d) : key;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // CHOOSE, ROW, COLUMN, ROWS and COLUMNS.

    private static FormulaValue Choose(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        double index = Math.Truncate(number.Number);
        if (index < 1d || index >= call.ArgumentCount)
        {
            return FromError(CellError.Value);
        }

        // Only the chosen argument is evaluated; it is returned as it is, so that a reference stays a reference.
        return call.Argument((int)index);
    }

    private static FormulaValue RowOrColumn(FunctionCall call, bool row)
    {
        if (call.ArgumentCount == 0 || call.IsMissing(0))
        {
            (int Row, int Column)? cell = call.Evaluator.FormulaCell;
            if (cell is null)
            {
                return FromError(CellError.Value);
            }

            return FromNumber((row ? cell.Value.Row : cell.Value.Column) + 1);
        }

        FormulaValue argument = call.Argument(0);
        if (argument.IsError)
        {
            return FromError(argument.Error);
        }

        if (argument.Kind != FormulaValueKind.Reference)
        {
            return FromError(CellError.Value);
        }

        ReferenceValue reference = argument.Reference!;
        if (reference.Kind == ReferenceValueKind.External)
        {
            return FromError(CellError.Name);
        }

        if (reference.Blocks.Count == 0)
        {
            return FromError(CellError.Ref);
        }

        ReferenceBlock first = reference.Blocks[0];
        return FromNumber((row ? first.FirstRow : first.FirstColumn) + 1);
    }

    private static FormulaValue Size(FunctionCall call, bool rows)
    {
        FormulaValue argument = call.Argument(0);
        if (argument.IsError)
        {
            return FromError(argument.Error);
        }

        switch (argument.Kind)
        {
            case FormulaValueKind.Array:
                return FromNumber(rows ? argument.Array!.Rows : argument.Array!.Columns);
            case FormulaValueKind.Reference:
                ReferenceValue reference = argument.Reference!;
                if (reference.Kind == ReferenceValueKind.External)
                {
                    return FromError(CellError.Name);
                }

                if (reference.Blocks.Count == 0)
                {
                    return FromError(CellError.Ref);
                }

                ReferenceBlock first = reference.Blocks[0];
                return FromNumber(rows ? first.LastRow - first.FirstRow + 1 : first.LastColumn - first.FirstColumn + 1);
            default:
                return FromNumber(1d);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The grid that a lookup reads.

    // A rectangle of values that a lookup reads: one area of a worksheet or an array. Searching covers the part that can hold something.
    private sealed class LookupArea
    {
        private readonly CriteriaRange? _range;
        private readonly FormulaArrayConstant? _array;

        private LookupArea(CriteriaRange? range, FormulaArrayConstant? array)
        {
            _range = range;
            _array = array;
        }

        // The size as written, whole columns and rows included.
        internal int Rows => _range?.Rows ?? _array!.Rows;

        internal int Columns => _range?.Columns ?? _array!.Columns;

        // The leading rows and columns that can hold a value; the positions after them are empty.
        internal int SearchRows => _range?.UsedRows ?? _array!.Rows;

        internal int SearchColumns => _range?.UsedColumns ?? _array!.Columns;

        internal static bool TryCreate(FormulaEvaluator evaluator, FormulaValue argument, out LookupArea? area, out CellError error)
        {
            area = null;
            error = CellError.Value;
            if (argument.IsError)
            {
                error = argument.Error;
                return false;
            }

            switch (argument.Kind)
            {
                case FormulaValueKind.Scalar:
                    area = new LookupArea(null, new FormulaArrayConstant(1, 1, [argument.Scalar]));
                    return true;
                case FormulaValueKind.Array:
                    area = new LookupArea(null, argument.Array);
                    return true;
                default:
                    if (!CriteriaRange.TryCreate(evaluator, argument, out CriteriaRange? range, out error))
                    {
                        return false;
                    }

                    area = new LookupArea(range, null);
                    return true;
            }
        }

        internal CellValue Get(int row, int column)
        {
            return _range is not null ? _range.Get(row, column) : _array!.Get(row, column);
        }
    }

    // One row or one column of a lookup area, searched in the part that can hold a value.
    private readonly struct LookupLine
    {
        private readonly LookupArea _area;
        private readonly int _fixed;
        private readonly bool _isColumn;

        internal LookupLine(LookupArea area, int fixedIndex, bool isColumn)
        {
            _area = area;
            _fixed = fixedIndex;
            _isColumn = isColumn;
        }

        private int Length => _isColumn ? _area.SearchRows : _area.SearchColumns;

        private CellValue Get(int position)
        {
            return _isColumn ? _area.Get(position, _fixed) : _area.Get(_fixed, position);
        }

        // The zero-based position of the first cell equal to the key, or -1. Text with * or ? or ~ is a pattern.
        internal int FindExact(CellValue key)
        {
            int length = Length;
            bool pattern = key.Kind == CellValueKind.Text && key.Text!.AsSpan().IndexOfAny('*', '?', '~') >= 0;
            for (int i = 0; i < length; i++)
            {
                CellValue cell = Get(i);
                if (cell.Kind != key.Kind)
                {
                    continue;
                }

                bool equal = key.Kind switch
                {
                    CellValueKind.Number => ValueComparer.CompareNumbers(cell.Number, key.Number) == 0,
                    CellValueKind.Text => pattern ? Criteria.WildcardMatch(key.Text!, cell.Text!) : ValueComparer.CompareText(cell.Text!, key.Text!) == 0,
                    _ => cell.Boolean == key.Boolean,
                };
                if (equal)
                {
                    return i;
                }
            }

            return -1;
        }

        // The binary search described on LookupFunctions: the last candidate (a cell at most the key, or at least it for descending data), or -1.
        internal int FindApproximate(CellValue key, bool descending)
        {
            int low = 0;
            int high = Length - 1;
            int best = -1;
            while (low <= high)
            {
                int middle = low + ((high - low) / 2);
                int probe = middle;
                while (probe >= low && Get(probe).Kind != key.Kind)
                {
                    probe--;
                }

                if (probe < low)
                {
                    probe = middle + 1;
                    while (probe <= high && Get(probe).Kind != key.Kind)
                    {
                        probe++;
                    }

                    if (probe > high)
                    {
                        break;
                    }
                }

                int order = ValueComparer.Compare(Get(probe), key);
                if (descending ? order >= 0 : order <= 0)
                {
                    best = probe;
                    low = probe + 1;
                }
                else
                {
                    high = probe - 1;
                }
            }

            return best;
        }
    }
}
