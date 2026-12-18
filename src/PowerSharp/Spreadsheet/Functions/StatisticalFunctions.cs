// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 15 P1 statistical functions of spec 16 section 6.11.8 (FR-CHM-307): <c>MEDIAN</c>, <c>STDEV</c>, <c>STDEV.S</c>, <c>STDEV.P</c>, <c>VAR</c>,
/// <c>VAR.S</c>, <c>VAR.P</c>, <c>LARGE</c>, <c>SMALL</c>, <c>RANK</c>, <c>RANK.EQ</c>, <c>PERCENTILE</c>, <c>PERCENTILE.INC</c>, <c>QUARTILE</c> and
/// <c>QUARTILE.INC</c>. <see cref="Register"/> binds them to <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every function reads its numbers through <see cref="AggregateArguments"/> by the first table of spec 16 section 6.11.5, so a Boolean, text or an
/// empty cell inside a reference or an array is ignored and the same value passed directly is used or is <c>#VALUE!</c>. Variances are computed in two
/// passes, the mean first and then the squared deviations, so a large common offset does not cancel the result. Too few values give <c>#DIV/0!</c>
/// and arguments out of range give <c>#NUM!</c>; the result of a calculation goes through <see cref="Coercion.NumberResult(double)"/>.
/// </para>
/// <para>
/// Decisions where the spec is silent. A non-integer <c>k</c> of <c>LARGE</c> and <c>SMALL</c> is rounded up, so <c>LARGE(x,1.5)</c> is
/// <c>LARGE(x,2)</c>, while a <c>k</c> below 1 is <c>#NUM!</c> as the table says (the rounding is <see cref="RoundK(double)"/>, the one place to change
/// when the observed Excel behaviour differs). The array argument is read before <c>k</c>, so an error in the array wins over an error in <c>k</c>.
/// <c>RANK</c> compares by exact binary64 equality and takes the array argument from a reference, an array or a direct number alike (the table of
/// section 6.11.5 lists it among the array arguments). <c>order</c> is any number: 0 ranks descending and anything else ascending. <c>QUARTILE</c>
/// truncates <c>quart</c> before the range check, so 4.9 is the fourth quartile and -0.5 is the zeroth.
/// </para>
/// </remarks>
internal static class StatisticalFunctions
{
    private const int MaxQuartile = 4;

    /// <summary>Binds the P1 statistical functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.Median, Median);
        bindings.Set(FormulaFunctionId.Stdev, static call => Deviation(call, true, true));
        bindings.Set(FormulaFunctionId.StdevS, static call => Deviation(call, true, true));
        bindings.Set(FormulaFunctionId.StdevP, static call => Deviation(call, false, true));
        bindings.Set(FormulaFunctionId.Var, static call => Deviation(call, true, false));
        bindings.Set(FormulaFunctionId.VarS, static call => Deviation(call, true, false));
        bindings.Set(FormulaFunctionId.VarP, static call => Deviation(call, false, false));
        bindings.Set(FormulaFunctionId.Large, static call => KthValue(call, true));
        bindings.Set(FormulaFunctionId.Small, static call => KthValue(call, false));
        bindings.Set(FormulaFunctionId.Rank, Rank);
        bindings.Set(FormulaFunctionId.RankEq, Rank);
        bindings.Set(FormulaFunctionId.Percentile, Percentile);
        bindings.Set(FormulaFunctionId.PercentileInc, Percentile);
        bindings.Set(FormulaFunctionId.Quartile, Quartile);
        bindings.Set(FormulaFunctionId.QuartileInc, Quartile);
    }

    /// <summary>Gets the variance of numbers by the two-pass algorithm: the mean first, then the squared deviations from it.</summary>
    /// <param name="numbers">The numbers.</param>
    /// <param name="sample"><see langword="true"/> to divide by n - 1 (the sample variance), <see langword="false"/> to divide by n.</param>
    /// <returns>The variance; <see cref="double.NaN"/> when there are too few numbers (fewer than 2 for the sample, none for the population).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="numbers"/> is <see langword="null"/>.</exception>
    internal static double Variance(IReadOnlyList<double> numbers, bool sample)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        int count = numbers.Count;
        if (count < (sample ? 2 : 1))
        {
            return double.NaN;
        }

        double sum = 0d;
        for (int i = 0; i < count; i++)
        {
            sum += numbers[i];
        }

        double mean = sum / count;
        double squares = 0d;
        for (int i = 0; i < count; i++)
        {
            double deviation = numbers[i] - mean;
            squares += deviation * deviation;
        }

        return squares / (sample ? count - 1 : count);
    }

    /// <summary>Gets the k-th percentile of sorted numbers by the inclusive interpolation of the table of section 6.11.8.</summary>
    /// <param name="sorted">The numbers in ascending order; at least one.</param>
    /// <param name="k">A fraction from 0 to 1.</param>
    /// <returns>x[i] + (h - i) × (x[i+1] - x[i]) with h = (n - 1) × k and i = ⌊h⌋.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sorted"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sorted"/> is empty, or <paramref name="k"/> is outside 0 to 1.</exception>
    internal static double PercentileInclusive(IReadOnlyList<double> sorted, double k)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        ArgumentOutOfRangeException.ThrowIfZero(sorted.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(k, 0d);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(k, 1d);
        int last = sorted.Count - 1;
        double h = last * k;
        int i = (int)Math.Floor(h);
        if (i >= last)
        {
            return sorted[last];
        }

        return sorted[i] + ((h - i) * (sorted[i + 1] - sorted[i]));
    }

    /// <summary>Rounds the position k of <c>LARGE</c> and <c>SMALL</c> to the whole position that is read: a non-integer rounds up.</summary>
    /// <param name="k">The position, 1 or more.</param>
    /// <returns>The smallest whole number that is not below <paramref name="k"/>.</returns>
    internal static double RoundK(double k)
    {
        return Math.Ceiling(k);
    }

    private static FormulaValue FromNumber(double value)
    {
        return FormulaValue.FromScalar(Coercion.NumberResult(value));
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // Reads the numbers of an argument as an array argument (the first table of section 6.11.5); the error, if any, is returned.
    private static CellValue CollectArray(FunctionCall call, int index, List<double> numbers)
    {
        return AggregateArguments.CollectNumbers(call.Evaluator, call.Argument(index), numbers, call.Evaluator.References.Workbook.Options.MaxCells);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MEDIAN and the variances.

    private static FormulaValue Median(FunctionCall call)
    {
        var numbers = new List<double>();
        CellValue error = AggregateArguments.CollectNumbers(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        if (numbers.Count == 0)
        {
            return FromError(CellError.Num);
        }

        numbers.Sort();
        int middle = numbers.Count / 2;
        return (numbers.Count & 1) != 0 ? FromNumber(numbers[middle]) : FromNumber((numbers[middle - 1] + numbers[middle]) / 2d);
    }

    // STDEV, STDEV.S, STDEV.P (root = true) and VAR, VAR.S, VAR.P: too few values are #DIV/0!.
    private static FormulaValue Deviation(FunctionCall call, bool sample, bool root)
    {
        var numbers = new List<double>();
        CellValue error = AggregateArguments.CollectNumbers(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        double variance = Variance(numbers, sample);
        if (double.IsNaN(variance))
        {
            return FromError(CellError.Div0);
        }

        return FromNumber(root ? Math.Sqrt(variance) : variance);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // LARGE, SMALL and RANK.

    private static FormulaValue KthValue(FunctionCall call, bool largest)
    {
        var numbers = new List<double>();
        CellValue error = CollectArray(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        CellValue k = call.Number(1);
        if (k.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(k);
        }

        if (k.Number < 1d)
        {
            return FromError(CellError.Num);
        }

        double position = RoundK(k.Number);
        if (position > numbers.Count)
        {
            return FromError(CellError.Num);
        }

        numbers.Sort();
        int index = (int)position - 1;
        return FromNumber(largest ? numbers[numbers.Count - 1 - index] : numbers[index]);
    }

    private static FormulaValue Rank(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        var numbers = new List<double>();
        CellValue error = CollectArray(call, 1, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        CellValue order = call.ArgumentCount > 2 ? call.Number(2) : CellValue.FromNumber(0d);
        if (order.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(order);
        }

        // Ties share the best rank: one more than the count of numbers that come before the value in the ranking.
        bool ascending = order.Number != 0d;
        double target = number.Number;
        bool found = false;
        int rank = 1;
        foreach (double value in numbers)
        {
            if (value == target)
            {
                found = true;
            }
            else if (ascending ? value < target : value > target)
            {
                rank++;
            }
        }

        return found ? FromNumber(rank) : FromError(CellError.NA);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // PERCENTILE and QUARTILE.

    private static FormulaValue Percentile(FunctionCall call)
    {
        var numbers = new List<double>();
        CellValue error = CollectArray(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        CellValue k = call.Number(1);
        if (k.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(k);
        }

        return InterpolatedPercentile(numbers, k.Number);
    }

    private static FormulaValue Quartile(FunctionCall call)
    {
        var numbers = new List<double>();
        CellValue error = CollectArray(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        CellValue quart = call.Number(1);
        if (quart.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(quart);
        }

        double whole = Math.Truncate(quart.Number);
        if (whole < 0d || whole > MaxQuartile)
        {
            return FromError(CellError.Num);
        }

        return InterpolatedPercentile(numbers, whole / MaxQuartile);
    }

    // #NUM! for a fraction outside 0 to 1 or when there are no numbers; the numbers are sorted here.
    private static FormulaValue InterpolatedPercentile(List<double> numbers, double k)
    {
        if (k < 0d || k > 1d || numbers.Count == 0)
        {
            return FromError(CellError.Num);
        }

        numbers.Sort();
        return FromNumber(PercentileInclusive(numbers, k));
    }
}
