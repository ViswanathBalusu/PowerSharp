// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>One value that an aggregate reaches, and how it was reached.</summary>
/// <param name="Value">The value: a cell's, an array element or a scalar argument.</param>
/// <param name="IsDirect"><see langword="true"/> for a value passed directly as an argument (a constant, an expression, a missing argument); <see langword="false"/> for one reached through a reference or an array.</param>
internal readonly record struct AggregateItem(CellValue Value, bool IsDirect)
{
    /// <summary>Gets a value that tells whether the item is a missing argument, as in <c>SUM(1,)</c>: a direct empty value.</summary>
    internal bool IsMissing => IsDirect && Value.IsEmpty;
}

/// <summary>What an aggregate does with one <see cref="AggregateItem"/>.</summary>
internal enum AggregateOutcome : byte
{
    /// <summary>The item is not used.</summary>
    Ignore = 0,

    /// <summary>The item is used; its number or Boolean is in the out parameter.</summary>
    Use,

    /// <summary>The item makes the function return an error; the error is in the out parameter.</summary>
    Error,
}

/// <summary>
/// The aggregate-argument rules of spec 16 section 6.11.5 (FR-CHM-304): aggregates treat a value differently depending on whether it was reached
/// through a reference or an array or passed directly as an argument. <see cref="Items"/> walks an argument and tags each value; the methods
/// <see cref="ReadNumber"/> (the first table: SUM, PRODUCT, AVERAGE, MIN, MAX, MEDIAN, the STDEV and VAR families and the array arguments of LARGE, SMALL,
/// RANK, PERCENTILE and QUARTILE), <see cref="CountsAsNumber"/> (COUNT), <see cref="CountsAsValue"/> (COUNTA) and <see cref="ReadLogical"/> (AND and
/// OR) apply the rules of the second table.
/// </summary>
/// <remarks>
/// <para>
/// Rules beyond the text of the section. A scalar argument is direct; a reference, a multi-cell reference and an array constant are indirect, and so is
/// a reference that a function returns. A reference error (<c>#REF!</c>) and a reference into another workbook that no resolver turned into cells
/// (<c>#NAME?</c>) are direct errors. A direct empty value is a missing argument. A missing argument is used as 0 by the first table, and as FALSE by
/// AND and OR (Excel's coercion of an empty value); COUNT does not count it, as the table lists only numbers, Booleans and text that converts. A
/// direct error is ignored by COUNT, as in Excel, and counted by COUNTA. Cells are read row by row inside each area in the order of the areas, so a sum
/// adds in a fixed order. Empty cells are never visited by <see cref="Items"/>: only the part of each area inside the used range of its worksheet is
/// read, so <c>SUM(A:A)</c> reads the used rows and not 1,048,576, and every rule that ignores empty cells is unchanged by it.
/// </para>
/// <para>
/// The number of values that <see cref="CollectNumbers(FunctionCall, int, List{double})"/> collects is bounded by
/// <see cref="ChartWorkbookOptions.MaxCells"/>, so that a union of the same large area many times cannot allocate without limit; more values give
/// <c>#VALUE!</c>.
/// </para>
/// </remarks>
internal static class AggregateArguments
{
    /// <summary>Lists the values of an argument in order, each with how it was reached.</summary>
    /// <param name="evaluator">The evaluator, which reads the cells.</param>
    /// <param name="argument">The value of the argument, not reduced.</param>
    /// <returns>A scalar gives one direct item; a reference gives its cells that hold something, by area and row by row; an array gives its elements row by row; an error or an unresolved reference gives one direct error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal static IEnumerable<AggregateItem> Items(FormulaEvaluator evaluator, FormulaValue argument)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        return ItemsOf(evaluator, argument);
    }

    /// <summary>Applies the first table of section 6.11.5 to one item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="evaluator">The evaluator, which holds the culture and the date system that text converts with.</param>
    /// <param name="number">The number to use, when the result is <see cref="AggregateOutcome.Use"/>.</param>
    /// <param name="error">The error, when the result is <see cref="AggregateOutcome.Error"/>.</param>
    /// <returns>What to do with the item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal static AggregateOutcome ReadNumber(AggregateItem item, FormulaEvaluator evaluator, out double number, out CellError error)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        number = 0d;
        error = CellError.Null;
        CellValue value = item.Value;
        switch (value.Kind)
        {
            case CellValueKind.Number:
                number = value.Number;
                return AggregateOutcome.Use;
            case CellValueKind.Error:
                error = value.Error;
                return AggregateOutcome.Error;
            case CellValueKind.Boolean:
                if (!item.IsDirect)
                {
                    return AggregateOutcome.Ignore;
                }

                number = value.Boolean ? 1d : 0d;
                return AggregateOutcome.Use;
            case CellValueKind.Text:
                if (!item.IsDirect)
                {
                    return AggregateOutcome.Ignore;
                }

                CellValue converted = Coercion.ToNumber(value, evaluator.Culture, evaluator.DateSystem);
                if (converted.Kind == CellValueKind.Error)
                {
                    error = converted.Error;
                    return AggregateOutcome.Error;
                }

                number = converted.Number;
                return AggregateOutcome.Use;
            default:
                // An empty cell in a reference is ignored; a missing argument is used as 0.
                return item.IsDirect ? AggregateOutcome.Use : AggregateOutcome.Ignore;
        }
    }

    /// <summary>Applies the COUNT row of the second table of section 6.11.5 to one item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="evaluator">The evaluator, which holds the culture and the date system that text converts with.</param>
    /// <returns><see langword="true"/> when COUNT counts the item: a number anywhere, and, when passed directly, a Boolean or text that converts to a number. Errors are never counted and never propagate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal static bool CountsAsNumber(AggregateItem item, FormulaEvaluator evaluator)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        switch (item.Value.Kind)
        {
            case CellValueKind.Number:
                return true;
            case CellValueKind.Boolean:
                return item.IsDirect;
            case CellValueKind.Text:
                return item.IsDirect && TextToNumber.TryConvert(item.Value.Text!, evaluator.Culture, evaluator.DateSystem, out _);
            default:
                return false;
        }
    }

    /// <summary>Applies the COUNTA row of the second table of section 6.11.5 to one item.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> when COUNTA counts the item: every non-empty value of a reference or array, errors and empty text included, and every direct argument that is not missing.</returns>
    internal static bool CountsAsValue(AggregateItem item)
    {
        return !item.Value.IsEmpty;
    }

    /// <summary>Applies the AND and OR row of the second table of section 6.11.5 to one item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="value">The Boolean to use, when the result is <see cref="AggregateOutcome.Use"/>.</param>
    /// <param name="error">The error, when the result is <see cref="AggregateOutcome.Error"/>.</param>
    /// <returns>
    /// What to do with the item: a Boolean or a number is used (a number is TRUE when it is not 0); an error is returned; text and empty cells of a
    /// reference or array are ignored; a direct text is used when it is <c>TRUE</c> or <c>FALSE</c> in any case and is <c>#VALUE!</c> otherwise; a
    /// missing argument is used as FALSE.
    /// </returns>
    internal static AggregateOutcome ReadLogical(AggregateItem item, out bool value, out CellError error)
    {
        value = false;
        error = CellError.Null;
        CellValue cell = item.Value;
        switch (cell.Kind)
        {
            case CellValueKind.Boolean:
                value = cell.Boolean;
                return AggregateOutcome.Use;
            case CellValueKind.Number:
                value = cell.Number != 0d;
                return AggregateOutcome.Use;
            case CellValueKind.Error:
                error = cell.Error;
                return AggregateOutcome.Error;
            case CellValueKind.Text:
                if (!item.IsDirect)
                {
                    return AggregateOutcome.Ignore;
                }

                CellValue converted = Coercion.ToBoolean(cell);
                if (converted.Kind == CellValueKind.Error)
                {
                    error = converted.Error;
                    return AggregateOutcome.Error;
                }

                value = converted.Boolean;
                return AggregateOutcome.Use;
            default:
                return item.IsDirect ? AggregateOutcome.Use : AggregateOutcome.Ignore;
        }
    }

    /// <summary>Collects the numbers of the arguments of a call from <paramref name="first"/> on by the first table of section 6.11.5.</summary>
    /// <param name="call">The call.</param>
    /// <param name="first">The zero-based position of the first argument to read.</param>
    /// <param name="numbers">Receives the numbers in the order they are reached.</param>
    /// <returns><see cref="CellValue.Empty"/> when every argument was read; otherwise the first error in evaluation order (<c>#VALUE!</c> when more than <see cref="ChartWorkbookOptions.MaxCells"/> values were reached).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="numbers"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is negative.</exception>
    internal static CellValue CollectNumbers(FunctionCall call, int first, List<double> numbers)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(numbers);
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        int limit = call.Evaluator.References.Workbook.Options.MaxCells;
        for (int i = first; i < call.ArgumentCount; i++)
        {
            CellValue result = CollectNumbers(call.Evaluator, call.Argument(i), numbers, limit);
            if (!result.IsEmpty)
            {
                return result;
            }
        }

        return CellValue.Empty;
    }

    /// <summary>Collects the numbers of one argument by the first table of section 6.11.5, as the array arguments of LARGE and PERCENTILE read theirs.</summary>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="argument">The value of the argument, not reduced.</param>
    /// <param name="numbers">Receives the numbers.</param>
    /// <param name="limit">The most numbers that <paramref name="numbers"/> may hold; more give <c>#VALUE!</c>.</param>
    /// <returns><see cref="CellValue.Empty"/> on success, or the first error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> or <paramref name="numbers"/> is <see langword="null"/>.</exception>
    internal static CellValue CollectNumbers(FormulaEvaluator evaluator, FormulaValue argument, List<double> numbers, int limit)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(numbers);
        if (TryGetSingle(evaluator, argument, out AggregateItem single))
        {
            return CollectNumber(evaluator, single, numbers, limit);
        }

        foreach (AggregateItem item in ItemsOf(evaluator, argument))
        {
            CellValue result = CollectNumber(evaluator, item, numbers, limit);
            if (!result.IsEmpty)
            {
                return result;
            }
        }

        return CellValue.Empty;
    }

    private static CellValue CollectNumber(FormulaEvaluator evaluator, AggregateItem item, List<double> numbers, int limit)
    {
        switch (ReadNumber(item, evaluator, out double number, out CellError error))
        {
            case AggregateOutcome.Error:
                return CellValue.FromError(error);
            case AggregateOutcome.Use:
                if (numbers.Count >= limit)
                {
                    return CellValue.FromError(CellError.Value);
                }

                numbers.Add(number);
                break;
        }

        return CellValue.Empty;
    }

    // One value, or one cell of a worksheet: the arguments of most calls, which need no enumeration. The cell is the one that ItemsOf gives; an empty one is ignored.
    private static bool TryGetSingle(FormulaEvaluator evaluator, FormulaValue argument, out AggregateItem item)
    {
        if (argument.Kind == FormulaValueKind.Scalar)
        {
            item = new AggregateItem(argument.Scalar, true);
            return true;
        }

        if (argument is { Kind: FormulaValueKind.Reference, Reference: { Kind: ReferenceValueKind.Blocks, Blocks: [{ CellCount: 1 } block] } })
        {
            item = new AggregateItem(evaluator.ReadCell(block.Sheet, block.FirstRow, block.FirstColumn), false);
            return true;
        }

        item = default;
        return false;
    }

    private static IEnumerable<AggregateItem> ItemsOf(FormulaEvaluator evaluator, FormulaValue argument)
    {
        if (argument.IsError)
        {
            yield return new AggregateItem(CellValue.FromError(argument.Error), true);
            yield break;
        }

        switch (argument.Kind)
        {
            case FormulaValueKind.Scalar:
                yield return new AggregateItem(argument.Scalar, true);
                break;

            case FormulaValueKind.Array:
                foreach (CellValue element in argument.Array!.Values)
                {
                    yield return new AggregateItem(element, false);
                }

                break;

            default:
                ReferenceValue reference = argument.Reference!;
                if (reference.Kind == ReferenceValueKind.External)
                {
                    // A reference into another workbook that no external-link resolver turned into cells is #NAME? (FR-CHM-313).
                    yield return new AggregateItem(CellValue.FromError(CellError.Name), true);
                    yield break;
                }

                foreach (ReferenceBlock listed in reference.Blocks)
                {
                    ReferenceBlock block = ClipToStoredCells(listed.ClipToUsedRange());
                    for (int row = block.FirstRow; row <= block.LastRow; row++)
                    {
                        for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                        {
                            yield return new AggregateItem(evaluator.ReadCell(block.Sheet, row, column), false);
                        }
                    }
                }

                break;
        }
    }

    // The part of a block inside the bounds of the cells that its worksheet stores; an empty block when there is none.
    private static ReferenceBlock ClipToStoredCells(ReferenceBlock block)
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
}
