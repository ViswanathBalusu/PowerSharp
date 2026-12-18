// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 16 P0 functions of spec 16 section 6.11.8 (FR-CHM-304): <c>SUM</c>, <c>AVERAGE</c>, <c>MIN</c>, <c>MAX</c>, <c>COUNT</c>, <c>COUNTA</c>,
/// <c>IF</c>, <c>AND</c>, <c>OR</c>, <c>NOT</c>, <c>ROUND</c>, <c>ABS</c>, <c>CONCAT</c>, <c>CONCATENATE</c>, <c>TRUE</c> and <c>FALSE</c>.
/// <see cref="Register"/> binds them to <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// The aggregates read their arguments through <see cref="AggregateArguments"/>, so a value reached through a reference or an array and a value
/// passed directly are treated as the two tables of section 6.11.5 state. Numbers are added, compared and counted in the order the arguments and
/// cells are reached, and the result of a calculation goes through <see cref="Coercion.NumberResult(double)"/> (an infinite sum is <c>#NUM!</c>).
/// </para>
/// <para>
/// Decisions where the spec is silent. <c>IF</c> with one argument gives the coerced test (<c>IF(TRUE)</c> is TRUE, <c>IF(FALSE)</c> is FALSE), and
/// an empty branch gives 0. A branch that is a reference is returned as a reference, so <c>SUM(IF(TRUE,A1:A3))</c> reads the cells. <c>ROUND</c>
/// rounds the 15-significant-digit decimal value of its number (<see cref="DecimalDigits"/>) even when no digit is dropped, so <c>ROUND(0.1+0.2,20)</c>
/// is 0.3. <c>CONCAT</c> and <c>CONCATENATE</c> stop at the first error or at the value that makes the text longer than
/// <see cref="Coercion.MaxTextLength"/> code units, whichever comes first in argument order. <c>CONCATENATE</c> reduces a multi-cell range by implicit
/// intersection, which is the legacy semantics; the element-wise lifting of dynamic-array formulas is T16.21.08.
/// </para>
/// </remarks>
internal static class CoreFunctions
{
    // A mantissa of at most 15 digits, "E", a sign and at most three exponent digits.
    private const int MaxRoundedTextLength = 24;

    /// <summary>Binds the P0 functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.Sum, Sum);
        bindings.Set(FormulaFunctionId.Average, Average);
        bindings.Set(FormulaFunctionId.Min, Min);
        bindings.Set(FormulaFunctionId.Max, Max);
        bindings.Set(FormulaFunctionId.Count, Count);
        bindings.Set(FormulaFunctionId.CountA, CountA);
        bindings.Set(FormulaFunctionId.If, If);
        bindings.Set(FormulaFunctionId.And, static call => Logical(call, true));
        bindings.Set(FormulaFunctionId.Or, static call => Logical(call, false));
        bindings.Set(FormulaFunctionId.Not, Not);
        bindings.Set(FormulaFunctionId.Round, Round);
        bindings.Set(FormulaFunctionId.Abs, Abs);
        bindings.Set(FormulaFunctionId.Concat, Concat);
        bindings.Set(FormulaFunctionId.Concatenate, Concatenate);
        bindings.Set(FormulaFunctionId.True, static _ => FromBoolean(true));
        bindings.Set(FormulaFunctionId.False, static _ => FromBoolean(false));
    }

    /// <summary>
    /// Rounds a number, half away from zero, to a number of decimal places on its 15-significant-digit decimal value (spec 16 section 6.11.8): the
    /// exact decimal expansion of the binary64 value is rounded to 15 digits and then to the places, so 2.675 with two places is 2.68.
    /// </summary>
    /// <param name="number">The number, which is finite.</param>
    /// <param name="places">The number of places after the decimal point; negative rounds left of the point.</param>
    /// <returns>The rounded number; 0 (never negative zero) when the value rounds to zero, and infinite when the rounded value is beyond the range of binary64.</returns>
    internal static double RoundToPlaces(double number, int places)
    {
        if (number == 0d)
        {
            return 0d;
        }

        DecimalDigits rounded = DecimalDigits.FromDouble(number).RoundToDecimals(places);
        if (rounded.IsZero)
        {
            return 0d;
        }

        // The digits are an integer of at most 15 digits times a power of ten; parsing them is a correctly rounded conversion.
        Span<char> text = stackalloc char[MaxRoundedTextLength];
        if (!rounded.Mantissa.TryFormat(text, out int length, default, CultureInfo.InvariantCulture))
        {
            return number;
        }

        text[length++] = 'E';
        if (!(rounded.Exponent - (DecimalDigits.MaxSignificantDigits - 1)).TryFormat(text[length..], out int exponentLength, default, CultureInfo.InvariantCulture))
        {
            return number;
        }

        length += exponentLength;
        if (!double.TryParse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            return number;
        }

        return rounded.IsNegative ? -value : value;
    }

    private static FormulaValue FromBoolean(bool value)
    {
        return FormulaValue.FromScalar(CellValue.FromBoolean(value));
    }

    private static FormulaValue FromNumber(double value)
    {
        return FormulaValue.FromScalar(Coercion.NumberResult(value));
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The aggregates of the first table of section 6.11.5.

    private static FormulaValue Sum(FunctionCall call)
    {
        var numbers = new List<double>();
        CellValue error = AggregateArguments.CollectNumbers(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        double sum = 0d;
        foreach (double number in numbers)
        {
            sum += number;
        }

        return FromNumber(sum);
    }

    private static FormulaValue Average(FunctionCall call)
    {
        var numbers = new List<double>();
        CellValue error = AggregateArguments.CollectNumbers(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        if (numbers.Count == 0)
        {
            return FromError(CellError.Div0);
        }

        double sum = 0d;
        foreach (double number in numbers)
        {
            sum += number;
        }

        return FromNumber(sum / numbers.Count);
    }

    private static FormulaValue Min(FunctionCall call)
    {
        return Extreme(call, false);
    }

    private static FormulaValue Max(FunctionCall call)
    {
        return Extreme(call, true);
    }

    // The smallest or the largest number; 0 when there are none.
    private static FormulaValue Extreme(FunctionCall call, bool largest)
    {
        var numbers = new List<double>();
        CellValue error = AggregateArguments.CollectNumbers(call, 0, numbers);
        if (!error.IsEmpty)
        {
            return FormulaValue.FromScalar(error);
        }

        if (numbers.Count == 0)
        {
            return FromNumber(0d);
        }

        double result = numbers[0];
        for (int i = 1; i < numbers.Count; i++)
        {
            double number = numbers[i];
            if (largest ? number > result : number < result)
            {
                result = number;
            }
        }

        return FromNumber(result);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The counting and logical functions of the second table of section 6.11.5.

    private static FormulaValue Count(FunctionCall call)
    {
        long count = 0;
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            foreach (AggregateItem item in AggregateArguments.Items(call.Evaluator, call.Argument(i)))
            {
                if (AggregateArguments.CountsAsNumber(item, call.Evaluator))
                {
                    count++;
                }
            }
        }

        return FromNumber(count);
    }

    private static FormulaValue CountA(FunctionCall call)
    {
        long count = 0;
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            foreach (AggregateItem item in AggregateArguments.Items(call.Evaluator, call.Argument(i)))
            {
                if (AggregateArguments.CountsAsValue(item))
                {
                    count++;
                }
            }
        }

        return FromNumber(count);
    }

    // AND (isAnd) and OR over the values of every argument, which the dispatcher has evaluated; #VALUE! when no usable value remains.
    private static FormulaValue Logical(FunctionCall call, bool isAnd)
    {
        bool any = false;
        bool result = isAnd;
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            foreach (AggregateItem item in AggregateArguments.Items(call.Evaluator, call.Argument(i)))
            {
                switch (AggregateArguments.ReadLogical(item, out bool value, out CellError error))
                {
                    case AggregateOutcome.Error:
                        return FromError(error);
                    case AggregateOutcome.Use:
                        any = true;
                        result = isAnd ? result && value : result || value;
                        break;
                }
            }
        }

        return any ? FromBoolean(result) : FromError(CellError.Value);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Logical functions of one value.

    private static FormulaValue If(FunctionCall call)
    {
        CellValue test = call.Boolean(0);
        if (test.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(test);
        }

        // Only the chosen branch is evaluated: the branches are lazy arguments, and Argument(index) evaluates one on demand.
        if (test.Boolean)
        {
            if (call.ArgumentCount == 1)
            {
                return FormulaValue.FromScalar(test);
            }

            return call.IsMissing(1) ? FromNumber(0d) : call.Argument(1);
        }

        if (call.ArgumentCount < 3)
        {
            return FromBoolean(false);
        }

        return call.IsMissing(2) ? FromNumber(0d) : call.Argument(2);
    }

    private static FormulaValue Not(FunctionCall call)
    {
        CellValue value = call.Boolean(0);
        return value.Kind == CellValueKind.Error ? FormulaValue.FromScalar(value) : FromBoolean(!value.Boolean);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Math.

    private static FormulaValue Round(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        CellValue digits = call.Number(1);
        if (digits.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(digits);
        }

        // num_digits is truncated to an integer; a count beyond the range of int rounds nothing or everything, as the clamped count does.
        double truncated = Math.Truncate(digits.Number);
        int places = truncated >= int.MaxValue ? int.MaxValue : truncated <= int.MinValue ? int.MinValue : (int)truncated;
        return FromNumber(RoundToPlaces(number.Number, places));
    }

    private static FormulaValue Abs(FunctionCall call)
    {
        CellValue number = call.Number(0);
        return number.Kind == CellValueKind.Error ? FormulaValue.FromScalar(number) : FromNumber(Math.Abs(number.Number));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Text.

    // Every value of every argument, ranges and arrays row by row; empty cells are empty text and an error is the result.
    private static FormulaValue Concat(FunctionCall call)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            foreach (AggregateItem item in AggregateArguments.Items(call.Evaluator, call.Argument(i)))
            {
                CellValue text = Coercion.ToText(item.Value);
                if (text.Kind == CellValueKind.Error)
                {
                    return FormulaValue.FromScalar(text);
                }

                // The length is checked before the text is appended, so no result over the limit is built.
                if ((long)builder.Length + text.Text!.Length > Coercion.MaxTextLength)
                {
                    return FromError(CellError.Value);
                }

                builder.Append(text.Text);
            }
        }

        return FormulaValue.FromScalar(CellValue.FromText(builder.ToString()));
    }

    // The text of each argument reduced to one value (legacy semantics), in argument order.
    private static FormulaValue Concatenate(FunctionCall call)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            CellValue text = call.Text(i);
            if (text.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(text);
            }

            if ((long)builder.Length + text.Text!.Length > Coercion.MaxTextLength)
            {
                return FromError(CellError.Value);
            }

            builder.Append(text.Text);
        }

        return FormulaValue.FromScalar(CellValue.FromText(builder.ToString()));
    }
}
