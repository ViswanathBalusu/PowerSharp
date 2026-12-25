// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The source of the numbers that <c>RAND</c> and <c>RANDBETWEEN</c> draw (spec 16 section 6.12.6): the seam between the function library and the
/// counter-based generator of the recalculation (T16.22.05). A source belongs to one evaluation of one formula cell, so it knows the seed, the cell
/// and the position k of the call; <see cref="FunctionContext.RandomSource"/> holds it.
/// </summary>
internal interface IFormulaRandomSource
{
    /// <summary>
    /// Draws the number u for the next <c>RAND</c> or <c>RANDBETWEEN</c> call of the formula in evaluation order: the call position k is the count of
    /// draws made so far. Every call draws exactly once, including a call that gives an error, so that the position of later calls does not depend
    /// on the values of earlier ones.
    /// </summary>
    /// <returns>A number in [0, 1).</returns>
    double Next();
}

/// <summary>
/// The 17 P1 math functions of spec 16 section 6.11.8 (FR-CHM-305): <c>ROUNDUP</c>, <c>ROUNDDOWN</c>, <c>INT</c>, <c>TRUNC</c>, <c>SIGN</c>, <c>MOD</c>,
/// <c>POWER</c>, <c>SQRT</c>, <c>EXP</c>, <c>LN</c>, <c>LOG</c>, <c>LOG10</c>, <c>PI</c>, <c>PRODUCT</c>, <c>SUMPRODUCT</c>, <c>RAND</c> and
/// <c>RANDBETWEEN</c>. <see cref="Register"/> binds them to <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// Invalid domains give <c>#NUM!</c> and a division by zero gives <c>#DIV/0!</c>; a result that is not finite is <c>#NUM!</c> through
/// <see cref="Coercion.NumberResult(double)"/>. <c>ROUNDUP</c>, <c>ROUNDDOWN</c> and <c>TRUNC</c> work on the 15-significant-digit decimal value of the
/// number (<see cref="DecimalDigits"/>), as <c>ROUND</c> does, so <c>ROUNDUP(0.1+0.2,1)</c> is 0.3 and not 0.4.
/// </para>
/// <para>
/// Decisions where the spec is silent. <c>INT</c> floors the binary64 value without the decimal rounding. <c>MOD</c> takes the remainder of the
/// exact quotient (<c>number % divisor</c>, which is exact in binary64) and moves it by the divisor when its sign differs, which is the formula of
/// the table without the rounding error of <c>number ÷ divisor</c>. <c>LOG</c> with the default base uses <see cref="DeterministicMath.Log10(double)"/> and any
/// other base the quotient of natural logarithms; a base of 1 gives <c>#DIV/0!</c> only after the domain of number and base was checked. <c>POWER</c>
/// is the <c>^</c> operator of <see cref="FormulaEvaluator"/>. <c>SUMPRODUCT</c> pairs entries by position inside a single area of each argument;
/// an argument of several areas or worksheets, or of differing dimensions, is <c>#VALUE!</c>; a Boolean, text or an empty entry counts as 0, also
/// when the argument is a scalar; an error is the result, the first one met argument by argument and row by row; only the part of each reference
/// inside the stored cells is read (so whole columns cost the used range), and a calculation over more than
/// <see cref="ChartWorkbookOptions.MaxCells"/> positions is <c>#VALUE!</c>. <c>RAND</c> and <c>RANDBETWEEN</c> without a
/// <see cref="FunctionContext.RandomSource"/> are handled as unsupported functions (<see cref="UnsupportedFunctions.Handle"/>): the cell keeps its
/// cached value, or is <c>#NAME?</c>, and nothing reads entropy or a clock.
/// </para>
/// </remarks>
internal static class MathFunctions
{
    // A rounded value is a 15-digit integer times a power of ten.
    private const int MaxDigits = DecimalDigits.MaxSignificantDigits;
    private const long UnitMantissa = 100_000_000_000_000L;
    private const int MaxRoundedTextLength = 40;

    // Decimal exponents past these bounds are infinite or zero as binary64; the clamp keeps the parsed text short.
    private const long ExponentLimit = 1_000;

    private static readonly long[] s_powersOfTen =
    [
        1L, 10L, 100L, 1_000L, 10_000L, 100_000L, 1_000_000L, 10_000_000L, 100_000_000L, 1_000_000_000L, 10_000_000_000L,
        100_000_000_000L, 1_000_000_000_000L, 10_000_000_000_000L, 100_000_000_000_000L, 1_000_000_000_000_000L,
    ];

    /// <summary>Binds the P1 math functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.RoundUp, static call => RoundDigits(call, true));
        bindings.Set(FormulaFunctionId.RoundDown, static call => RoundDigits(call, false));
        bindings.Set(FormulaFunctionId.Int, Int);
        bindings.Set(FormulaFunctionId.Trunc, Trunc);
        bindings.Set(FormulaFunctionId.Sign, Sign);
        bindings.Set(FormulaFunctionId.Mod, Mod);
        bindings.Set(FormulaFunctionId.Power, Power);
        bindings.Set(FormulaFunctionId.Sqrt, Sqrt);
        bindings.Set(FormulaFunctionId.Exp, Exp);
        bindings.Set(FormulaFunctionId.Ln, Ln);
        bindings.Set(FormulaFunctionId.Log, Log);
        bindings.Set(FormulaFunctionId.Log10, Log10);
        bindings.Set(FormulaFunctionId.Pi, static _ => FromNumber(Math.PI));
        bindings.Set(FormulaFunctionId.Product, Product);
        bindings.Set(FormulaFunctionId.SumProduct, SumProduct);
        bindings.Set(FormulaFunctionId.Rand, Rand);
        bindings.Set(FormulaFunctionId.RandBetween, RandBetween);
    }

    /// <summary>
    /// Rounds a number to a number of decimal places on its 15-significant-digit decimal value, either away from zero (<c>ROUNDUP</c>) or toward zero
    /// (<c>ROUNDDOWN</c>, <c>TRUNC</c>).
    /// </summary>
    /// <param name="number">The number, which is finite.</param>
    /// <param name="places">The number of places after the decimal point; negative rounds left of the point.</param>
    /// <param name="awayFromZero"><see langword="true"/> to round away from zero, <see langword="false"/> toward zero.</param>
    /// <returns>The rounded number; 0 (never negative zero) when the value rounds to zero, and infinite when the rounded value is beyond the range of binary64.</returns>
    internal static double RoundDirected(double number, int places, bool awayFromZero)
    {
        if (number == 0d)
        {
            return 0d;
        }

        var digits = DecimalDigits.FromDouble(number);
        long kept = (long)digits.Exponent + places + 1;
        long mantissa;
        long exponent = digits.Exponent;
        if (kept >= MaxDigits)
        {
            mantissa = digits.Mantissa;
        }
        else if (kept <= 0)
        {
            // The whole value lies below one unit of the last kept place: it goes to zero, or up to that unit.
            if (!awayFromZero)
            {
                return 0d;
            }

            mantissa = UnitMantissa;
            exponent = -(long)places;
        }
        else
        {
            long divisor = s_powersOfTen[MaxDigits - (int)kept];
            long quotient = digits.Mantissa / divisor;
            if (awayFromZero && digits.Mantissa % divisor != 0)
            {
                quotient++;
            }

            if (quotient == s_powersOfTen[(int)kept])
            {
                mantissa = UnitMantissa;
                exponent++;
            }
            else
            {
                mantissa = quotient * divisor;
            }
        }

        return Assemble(digits.IsNegative, mantissa, exponent);
    }

    // The value of a 15-digit mantissa from 10^14 to 10^15 - 1 at a decimal exponent; the parse is a correctly rounded conversion.
    private static double Assemble(bool negative, long mantissa, long exponent)
    {
        long scale = exponent - (MaxDigits - 1);
        if (scale > ExponentLimit)
        {
            return negative ? double.NegativeInfinity : double.PositiveInfinity;
        }

        if (scale < -ExponentLimit)
        {
            return 0d;
        }

        Span<char> text = stackalloc char[MaxRoundedTextLength];
        if (!mantissa.TryFormat(text, out int length, default, CultureInfo.InvariantCulture))
        {
            return 0d;
        }

        text[length++] = 'E';
        if (!scale.TryFormat(text[length..], out int scaleLength, default, CultureInfo.InvariantCulture))
        {
            return 0d;
        }

        length += scaleLength;
        if (!double.TryParse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            return 0d;
        }

        return negative ? -value : value;
    }

    private static FormulaValue FromNumber(double value)
    {
        return FormulaValue.FromScalar(Coercion.NumberResult(value));
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // num_digits is truncated to an integer; a count beyond the range of int rounds nothing or everything, as the clamped count does.
    private static int ToPlaces(double digits)
    {
        double truncated = Math.Truncate(digits);
        return truncated >= int.MaxValue ? int.MaxValue : truncated <= int.MinValue ? int.MinValue : (int)truncated;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Rounding, integers and signs.

    private static FormulaValue RoundDigits(FunctionCall call, bool awayFromZero)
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

        return FromNumber(RoundDirected(number.Number, ToPlaces(digits.Number), awayFromZero));
    }

    private static FormulaValue Trunc(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        // A missing num_digits is 0.
        CellValue digits = call.ArgumentCount > 1 ? call.Number(1) : CellValue.FromNumber(0d);
        if (digits.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(digits);
        }

        return FromNumber(RoundDirected(number.Number, ToPlaces(digits.Number), false));
    }

    private static FormulaValue Int(FunctionCall call)
    {
        CellValue number = call.Number(0);
        return number.Kind == CellValueKind.Error ? FormulaValue.FromScalar(number) : FromNumber(Math.Floor(number.Number));
    }

    private static FormulaValue Sign(FunctionCall call)
    {
        CellValue number = call.Number(0);
        return number.Kind == CellValueKind.Error ? FormulaValue.FromScalar(number) : FromNumber(Math.Sign(number.Number));
    }

    private static FormulaValue Mod(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        CellValue divisor = call.Number(1);
        if (divisor.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(divisor);
        }

        double d = divisor.Number;
        if (d == 0d)
        {
            return FromError(CellError.Div0);
        }

        // number - divisor * INT(number / divisor): the remainder of the truncated quotient, moved to the sign of the divisor.
        double remainder = number.Number % d;
        if (remainder != 0d && (remainder < 0d) != (d < 0d))
        {
            remainder += d;
        }

        return FromNumber(remainder);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Powers and logarithms.

    private static FormulaValue Power(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        CellValue power = call.Number(1);
        if (power.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(power);
        }

        return FormulaValue.FromScalar(call.Evaluator.ApplyBinary(FormulaBinaryOperator.Power, number, power));
    }

    private static FormulaValue Sqrt(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        return number.Number < 0d ? FromError(CellError.Num) : FromNumber(Math.Sqrt(number.Number));
    }

    private static FormulaValue Exp(FunctionCall call)
    {
        CellValue number = call.Number(0);
        return number.Kind == CellValueKind.Error ? FormulaValue.FromScalar(number) : FromNumber(DeterministicMath.Exp(number.Number));
    }

    private static FormulaValue Ln(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        return number.Number <= 0d ? FromError(CellError.Num) : FromNumber(DeterministicMath.Log(number.Number));
    }

    private static FormulaValue Log10(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        return number.Number <= 0d ? FromError(CellError.Num) : FromNumber(DeterministicMath.Log10(number.Number));
    }

    private static FormulaValue Log(FunctionCall call)
    {
        CellValue number = call.Number(0);
        if (number.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(number);
        }

        // An omitted base is 10; an empty one (LOG(8,)) is 0 by the coercion table, so it is outside the domain.
        CellValue logBase = call.ArgumentCount > 1 ? call.Number(1) : CellValue.FromNumber(10d);
        if (logBase.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(logBase);
        }

        double x = number.Number;
        double b = logBase.Number;
        if (x <= 0d || b <= 0d)
        {
            return FromError(CellError.Num);
        }

        if (b == 1d)
        {
            return FromError(CellError.Div0);
        }

        return FromNumber(b == 10d ? DeterministicMath.Log10(x) : DeterministicMath.Log(x) / DeterministicMath.Log(b));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // PRODUCT and SUMPRODUCT.

    private static FormulaValue Product(FunctionCall call)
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

        double product = 1d;
        foreach (double number in numbers)
        {
            product *= number;
        }

        return FromNumber(product);
    }

    private static FormulaValue SumProduct(FunctionCall call)
    {
        var operands = new List<ProductOperand>(call.ArgumentCount);
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            var operand = ProductOperand.Create(call.Argument(i), out CellError error);
            if (operand is null)
            {
                return FromError(error);
            }

            operands.Add(operand);
        }

        ProductOperand first = operands[0];
        foreach (ProductOperand operand in operands)
        {
            if (operand.Rows != first.Rows || operand.Columns != first.Columns)
            {
                return FromError(CellError.Value);
            }
        }

        // An error in any entry is the result, argument by argument and row by row. Entries outside the stored cells are empty and cannot be errors.
        foreach (ProductOperand operand in operands)
        {
            for (int row = operand.FirstRow; row <= operand.LastRow; row++)
            {
                for (int column = operand.FirstColumn; column <= operand.LastColumn; column++)
                {
                    CellValue entry = operand.Get(call.Evaluator, row, column);
                    if (entry.Kind == CellValueKind.Error)
                    {
                        return FormulaValue.FromScalar(entry);
                    }
                }
            }
        }

        // The products are summed over the smallest rectangle that holds every operand's stored entries; the rest multiplies by empty entries, which are 0.
        int firstRow = int.MaxValue;
        int firstColumn = int.MaxValue;
        int lastRow = int.MinValue;
        int lastColumn = int.MinValue;
        foreach (ProductOperand operand in operands)
        {
            if (operand.IsEmptyRegion)
            {
                continue;
            }

            firstRow = Math.Min(firstRow, operand.FirstRow);
            firstColumn = Math.Min(firstColumn, operand.FirstColumn);
            lastRow = Math.Max(lastRow, operand.LastRow);
            lastColumn = Math.Max(lastColumn, operand.LastColumn);
        }

        if (lastRow < firstRow)
        {
            return FromNumber(0d);
        }

        long cells = (long)(lastRow - firstRow + 1) * (lastColumn - firstColumn + 1);
        if (cells > call.Evaluator.References.Workbook.Options.MaxCells)
        {
            return FromError(CellError.Value);
        }

        double sum = 0d;
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                double product = 1d;
                foreach (ProductOperand operand in operands)
                {
                    CellValue entry = operand.Get(call.Evaluator, row, column);
                    product *= entry.Kind == CellValueKind.Number ? entry.Number : 0d;
                }

                sum += product;
            }
        }

        return FromNumber(sum);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // RAND and RANDBETWEEN.

    private static FormulaValue Rand(FunctionCall call)
    {
        IFormulaRandomSource? source = call.Context.RandomSource;
        return source is null ? Unavailable(call) : FromNumber(source.Next());
    }

    private static FormulaValue RandBetween(FunctionCall call)
    {
        IFormulaRandomSource? source = call.Context.RandomSource;
        if (source is null)
        {
            return Unavailable(call);
        }

        // Every call draws once, also when it gives an error (section 6.12.6: k counts the calls before it).
        double u = source.Next();
        CellValue bottom = call.Number(0);
        if (bottom.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(bottom);
        }

        CellValue top = call.Number(1);
        if (top.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(top);
        }

        double low = Math.Ceiling(bottom.Number);
        double high = Math.Floor(top.Number);
        if (low > high)
        {
            return FromError(CellError.Num);
        }

        // b + floor(u * (t - b + 1)); the clamp only matters when the span passes 2^53 and the product rounds up to the span.
        double result = low + Math.Floor(u * (high - low + 1d));
        return FromNumber(Math.Min(result, high));
    }

    // Without a random source the generator of the recalculation is not available: the call is handled as an unsupported function.
    private static FormulaValue Unavailable(FunctionCall call)
    {
        UnsupportedFunctions.Handle(call.Context, call.Expression);
        return FromError(CellError.Name);
    }

    /// <summary>One argument of SUMPRODUCT as a grid of entries: a scalar, an array or a single area of a reference.</summary>
    private sealed class ProductOperand
    {
        private readonly ReferenceBlock _block;
        private readonly FormulaArrayConstant? _array;
        private readonly CellValue _scalar;

        private ProductOperand(int rows, int columns, ReferenceBlock block, FormulaArrayConstant? array, CellValue scalar)
        {
            Rows = rows;
            Columns = columns;
            _block = block;
            _array = array;
            _scalar = scalar;
            FirstRow = 0;
            FirstColumn = 0;
            LastRow = rows - 1;
            LastColumn = columns - 1;
        }

        /// <summary>Gets the number of rows.</summary>
        internal int Rows { get; }

        /// <summary>Gets the number of columns.</summary>
        internal int Columns { get; }

        /// <summary>Gets the first row, relative to the top left of the operand, that can hold a value.</summary>
        internal int FirstRow { get; private set; }

        /// <summary>Gets the first column, relative to the top left of the operand, that can hold a value.</summary>
        internal int FirstColumn { get; private set; }

        /// <summary>Gets the last row, relative to the top left of the operand, that can hold a value.</summary>
        internal int LastRow { get; private set; }

        /// <summary>Gets the last column, relative to the top left of the operand, that can hold a value.</summary>
        internal int LastColumn { get; private set; }

        /// <summary>Gets a value that tells whether no entry of the operand can hold a value, as a reference to cells that are all empty.</summary>
        internal bool IsEmptyRegion => LastRow < FirstRow || LastColumn < FirstColumn;

        /// <summary>Makes the operand of an argument.</summary>
        /// <param name="argument">The value of the argument, not reduced.</param>
        /// <param name="error">The error that the argument gives, when the result is <see langword="null"/>.</param>
        /// <returns>The operand, or <see langword="null"/> for an error argument or an argument that is no single area.</returns>
        internal static ProductOperand? Create(FormulaValue argument, out CellError error)
        {
            error = CellError.Null;
            if (argument.IsError)
            {
                error = argument.Error;
                return null;
            }

            switch (argument.Kind)
            {
                case FormulaValueKind.Scalar:
                    return new ProductOperand(1, 1, default, null, argument.Scalar);

                case FormulaValueKind.Array:
                    FormulaArrayConstant array = argument.Array!;
                    return new ProductOperand(array.Rows, array.Columns, default, array, default);

                default:
                    ReferenceValue reference = argument.Reference!;
                    if (reference.Kind == ReferenceValueKind.External)
                    {
                        error = CellError.Name;
                        return null;
                    }

                    if (reference.Blocks.Count != 1 || reference.Blocks[0].IsEmpty)
                    {
                        error = CellError.Value;
                        return null;
                    }

                    ReferenceBlock block = reference.Blocks[0];
                    var operand = new ProductOperand(block.LastRow - block.FirstRow + 1, block.LastColumn - block.FirstColumn + 1, block, null, default);
                    operand.ClipToStoredCells();
                    return operand;
            }
        }

        /// <summary>Reads an entry.</summary>
        /// <param name="evaluator">The evaluator, which reads cells.</param>
        /// <param name="row">The row, relative to the top left of the operand.</param>
        /// <param name="column">The column, relative to the top left of the operand.</param>
        /// <returns>The value; empty outside the stored cells.</returns>
        internal CellValue Get(FormulaEvaluator evaluator, int row, int column)
        {
            if (_array is not null)
            {
                return _array.Get(row, column);
            }

            if (_block.Sheet is null)
            {
                return _scalar;
            }

            if (row < FirstRow || row > LastRow || column < FirstColumn || column > LastColumn)
            {
                return default;
            }

            return evaluator.ReadCell(_block.Sheet, _block.FirstRow + row, _block.FirstColumn + column);
        }

        private void ClipToStoredCells()
        {
            if (!_block.Sheet.Store.TryGetBounds(out int firstRow, out int firstColumn, out int lastRow, out int lastColumn))
            {
                LastRow = -1;
                return;
            }

            FirstRow = Math.Max(0, firstRow - _block.FirstRow);
            FirstColumn = Math.Max(0, firstColumn - _block.FirstColumn);
            LastRow = Math.Min(Rows - 1, lastRow - _block.FirstRow);
            LastColumn = Math.Min(Columns - 1, lastColumn - _block.FirstColumn);
        }
    }
}
