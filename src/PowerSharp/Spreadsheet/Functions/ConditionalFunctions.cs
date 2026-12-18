// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 7 P1 conditional functions of spec 16 section 6.11.8 (FR-CHM-306): <c>SUMIF</c>, <c>SUMIFS</c>, <c>COUNTIF</c>, <c>COUNTIFS</c>,
/// <c>AVERAGEIF</c>, <c>AVERAGEIFS</c> and <c>COUNTBLANK</c>. <see cref="Register"/> binds them to <see cref="FunctionBindings"/>. The P2 functions
/// <c>MAXIFS</c> and <c>MINIFS</c> (FR-CHM-311) share the matching of the <c>IFS</c> forms through <see cref="ExtremeIfs"/>, which
/// <see cref="ModernFunctions"/> binds: the largest or smallest matching number, 0 when no number matches, an error of a matching cell as the result.
/// </summary>
/// <remarks>
/// <para>
/// A cell meets a criterion by <see cref="Criteria"/> (section 6.11.6), and the ranges are read through <see cref="CriteriaRange"/>, which aligns
/// them by position from their top-left cells. <c>SUMIF</c> and <c>AVERAGEIF</c> size their sum or average range to the criteria range from its
/// top-left cell; the <c>IFS</c> forms need every range to have the shape of the first and give <c>#VALUE!</c> otherwise. Only numbers are
/// summed and averaged, as in Excel; a cell of the sum range that meets the criteria and holds an error gives that error. <c>AVERAGEIF</c> and
/// <c>AVERAGEIFS</c> give <c>#DIV/0!</c> when no number was reached.
/// </para>
/// <para>
/// Work is bounded by what a worksheet stores, not by the size of the references: a whole column or a rectangle of the whole grid reads the
/// stored cells of the range only, and the positions that hold nothing in any of the ranges are accounted for by arithmetic (they can meet every
/// criterion only when every criterion accepts an empty cell, which matters for <c>COUNTIF</c>, <c>COUNTIFS</c> and nothing else, as an empty
/// cell adds nothing to a sum or an average). So <c>COUNTIF(A:A,"")</c> is 1,048,576 less the cells of column A that hold something.
/// </para>
/// <para>
/// Decisions where the spec is silent. A criteria range, sum range or average range that is not exactly one area of one worksheet gives
/// <c>#VALUE!</c> (the argument's own error when it is one, <c>#NAME?</c> for an unresolved reference into another workbook). A criterion that
/// is a multi-cell reference is reduced to one value by implicit intersection, as every scalar argument is. An empty <c>sum_range</c> or
/// <c>average_range</c> argument (<c>SUMIF(A1:A3,1,)</c>) is as if omitted. <c>COUNTBLANK</c> accepts a reference only.
/// </para>
/// </remarks>
internal static class ConditionalFunctions
{
    // A rectangle is scanned cell by cell when it is not much larger than what its worksheet stores; otherwise the stored cells are listed.
    private const long ScanFactor = 4;
    private const long ScanSlack = 1024;

    private enum Aggregation : byte
    {
        Count,
        Sum,
        Average,
        Max,
        Min,
    }

    /// <summary>Binds the conditional functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.SumIf, static call => SingleCriterion(call, Aggregation.Sum));
        bindings.Set(FormulaFunctionId.SumIfs, static call => MultipleCriteria(call, Aggregation.Sum));
        bindings.Set(FormulaFunctionId.CountIf, static call => SingleCriterion(call, Aggregation.Count));
        bindings.Set(FormulaFunctionId.CountIfs, static call => MultipleCriteria(call, Aggregation.Count));
        bindings.Set(FormulaFunctionId.AverageIf, static call => SingleCriterion(call, Aggregation.Average));
        bindings.Set(FormulaFunctionId.AverageIfs, static call => MultipleCriteria(call, Aggregation.Average));
        bindings.Set(FormulaFunctionId.CountBlank, CountBlank);
    }

    /// <summary>Evaluates <c>MAXIFS</c> or <c>MINIFS</c>: a range of values, then pairs of a criteria range and a criterion, every range of one shape.</summary>
    /// <param name="call">The call.</param>
    /// <param name="largest"><see langword="true"/> for <c>MAXIFS</c>, <see langword="false"/> for <c>MINIFS</c>.</param>
    /// <returns>The largest or smallest number at the positions that meet every criterion; 0 when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> is <see langword="null"/>.</exception>
    internal static FormulaValue ExtremeIfs(FunctionCall call, bool largest)
    {
        ArgumentNullException.ThrowIfNull(call);
        return MultipleCriteria(call, largest ? Aggregation.Max : Aggregation.Min);
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // SUMIF, COUNTIF and AVERAGEIF: range, criteria and, for the sum and the average, an optional range of the values.
    private static FormulaValue SingleCriterion(FunctionCall call, Aggregation aggregation)
    {
        if (!CriteriaRange.TryCreate(call.Evaluator, call.Argument(0), out CriteriaRange? range, out CellError error))
        {
            return FromError(error);
        }

        var criteria = Criteria.Create(call.Scalar(1), call.Evaluator.Culture, call.Evaluator.DateSystem);
        CriteriaRange? values = null;
        if (aggregation != Aggregation.Count)
        {
            values = range;
            if (call.ArgumentCount > 2 && !call.IsMissing(2))
            {
                if (!CriteriaRange.TryCreate(call.Evaluator, call.Argument(2), out CriteriaRange? given, out error))
                {
                    return FromError(error);
                }

                // The values are aligned from their top-left cell and sized to the criteria range.
                values = given!.Resize(range!.Rows, range.Columns);
            }
        }

        return Aggregate(aggregation, values, [range!], [criteria]);
    }

    // SUMIFS and AVERAGEIFS (a range of values, then pairs of a criteria range and a criterion) and COUNTIFS (pairs only).
    private static FormulaValue MultipleCriteria(FunctionCall call, Aggregation aggregation)
    {
        int first = aggregation == Aggregation.Count ? 0 : 1;
        CriteriaRange? values = null;
        if (first == 1 && !CriteriaRange.TryCreate(call.Evaluator, call.Argument(0), out values, out CellError error))
        {
            return FromError(error);
        }

        int pairs = (call.ArgumentCount - first) / 2;
        var ranges = new CriteriaRange[pairs];
        for (int i = 0; i < pairs; i++)
        {
            if (!CriteriaRange.TryCreate(call.Evaluator, call.Argument(first + (2 * i)), out CriteriaRange? range, out CellError rangeError))
            {
                return FromError(rangeError);
            }

            ranges[i] = range!;
        }

        // Every range must have the shape of the first one.
        CriteriaRange shape = values ?? ranges[0];
        foreach (CriteriaRange range in ranges)
        {
            if (!shape.HasSameShape(range))
            {
                return FromError(CellError.Value);
            }
        }

        var criteria = new Criteria[pairs];
        for (int i = 0; i < pairs; i++)
        {
            criteria[i] = Criteria.Create(call.Scalar(first + (2 * i) + 1), call.Evaluator.Culture, call.Evaluator.DateSystem);
        }

        return Aggregate(aggregation, values, ranges, criteria);
    }

    // The number of empty cells and cells that hold empty text in a range.
    private static FormulaValue CountBlank(FunctionCall call)
    {
        if (!CriteriaRange.TryCreate(call.Evaluator, call.Argument(0), out CriteriaRange? range, out CellError error))
        {
            return FromError(error);
        }

        var stored = new HashSet<long>();
        AddNonEmptyPositions(range!, range!.Columns, stored);
        long blank = range.CellCount;
        foreach (long key in stored)
        {
            CellValue value = range.Get((int)(key / range.Columns), (int)(key % range.Columns));
            if (!(value.Kind == CellValueKind.Text && value.Text!.Length == 0))
            {
                blank--;
            }
        }

        return FormulaValue.FromScalar(Coercion.NumberResult(blank));
    }

    // The positions (relative to the top-left cell of the first range, row-major) at which every criterion is met, aggregated.
    private static FormulaValue Aggregate(Aggregation aggregation, CriteriaRange? values, CriteriaRange[] ranges, Criteria[] criteria)
    {
        int columns = ranges[0].Columns;
        var candidates = new HashSet<long>();
        foreach (CriteriaRange range in ranges)
        {
            AddNonEmptyPositions(range, columns, candidates);
        }

        if (values is not null)
        {
            AddNonEmptyPositions(values, columns, candidates);
        }

        long[] keys = new long[candidates.Count];
        candidates.CopyTo(keys);
        Array.Sort(keys);

        long matched = 0;
        long numbers = 0;
        double sum = 0d;
        double extreme = 0d;
        foreach (long key in keys)
        {
            int row = (int)(key / columns);
            int column = (int)(key % columns);
            if (!MeetsEvery(ranges, criteria, row, column))
            {
                continue;
            }

            matched++;
            if (values is null)
            {
                continue;
            }

            CellValue value = ValueAt(values, row, column);
            if (value.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(value);
            }

            if (value.Kind == CellValueKind.Number)
            {
                if (numbers == 0 || (aggregation == Aggregation.Max ? value.Number > extreme : value.Number < extreme))
                {
                    extreme = value.Number;
                }

                sum += value.Number;
                numbers++;
            }
        }

        switch (aggregation)
        {
            case Aggregation.Sum:
                return FormulaValue.FromScalar(Coercion.NumberResult(sum));
            case Aggregation.Average:
                return numbers == 0 ? FromError(CellError.Div0) : FormulaValue.FromScalar(Coercion.NumberResult(sum / numbers));
            case Aggregation.Max or Aggregation.Min:
                return FormulaValue.FromScalar(Coercion.NumberResult(extreme));
            default:
                // A position that holds nothing in any range meets the criteria when every criterion accepts an empty cell.
                if (AcceptsEmpty(criteria))
                {
                    matched += ranges[0].CellCount - keys.Length;
                }

                return FormulaValue.FromScalar(Coercion.NumberResult(matched));
        }
    }

    private static bool MeetsEvery(CriteriaRange[] ranges, Criteria[] criteria, int row, int column)
    {
        for (int i = 0; i < ranges.Length; i++)
        {
            if (!criteria[i].IsMatch(ValueAt(ranges[i], row, column)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AcceptsEmpty(Criteria[] criteria)
    {
        foreach (Criteria one in criteria)
        {
            if (!one.MatchesEmptyCell)
            {
                return false;
            }
        }

        return true;
    }

    // A range that was cut at the edge of the grid is empty beyond its size.
    private static CellValue ValueAt(CriteriaRange range, int row, int column)
    {
        return row < range.Rows && column < range.Columns ? range.Get(row, column) : CellValue.Empty;
    }

    // Adds the positions of the cells of a range that hold a value, as row * columns + column relative to the top-left cell of the range.
    private static void AddNonEmptyPositions(CriteriaRange range, int columns, HashSet<long> positions)
    {
        long area = (long)range.UsedRows * range.UsedColumns;
        if (area == 0)
        {
            return;
        }

        if (area <= (ScanFactor * range.Sheet.Store.Count) + ScanSlack)
        {
            for (int row = 0; row < range.UsedRows; row++)
            {
                for (int column = 0; column < range.UsedColumns; column++)
                {
                    if (!range.Get(row, column).IsEmpty)
                    {
                        positions.Add(((long)row * columns) + column);
                    }
                }
            }

            return;
        }

        foreach (StoredCell cell in range.Sheet.Store.GetOrdered())
        {
            int row = cell.Row - range.FirstRow;
            int column = cell.Column - range.FirstColumn;
            if ((uint)row < (uint)range.UsedRows && (uint)column < (uint)range.UsedColumns && !range.Get(row, column).IsEmpty)
            {
                positions.Add(((long)row * columns) + column);
            }
        }

        // The cells of spill ranges that a recalculation is filling are not stored yet.
        foreach (GridRange pending in range.Sheet.Store.PendingRanges)
        {
            int firstRow = Math.Max(pending.FirstRow - range.FirstRow, 0);
            int lastRow = Math.Min(pending.LastRow - range.FirstRow, range.UsedRows - 1);
            int firstColumn = Math.Max(pending.FirstColumn - range.FirstColumn, 0);
            int lastColumn = Math.Min(pending.LastColumn - range.FirstColumn, range.UsedColumns - 1);
            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    if (!range.Get(row, column).IsEmpty)
                    {
                        positions.Add(((long)row * columns) + column);
                    }
                }
            }
        }
    }
}
