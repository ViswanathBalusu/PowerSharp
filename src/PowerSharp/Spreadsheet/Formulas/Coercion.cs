// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// The coercion table of spec 16 section 6.11.3 for one value: to a number, to text and to a Boolean, with the number-to-text rule of section
/// 6.11.3.1 and the text-to-number rules of section 6.11.7 (<see cref="TextToNumber"/>). Every result is a <see cref="CellValue"/> of the wanted
/// kind or the error that the coercion gives; an error operand is its own result. A reference or an array is reduced to one value by the
/// evaluator before it reaches this class (section 6.12.7).
/// </summary>
/// <remarks>
/// Numbers that leave a calculation go through <see cref="NumberResult(double)"/>: NaN and the infinities become <c>#NUM!</c> and negative zero
/// becomes zero (FR-CHM-322). No member reads the host culture; text to number uses the <see cref="NumberFormatCulture"/> it is given.
/// </remarks>
internal static class Coercion
{
    /// <summary>The most UTF-16 code units of a text value; a longer text result is <c>#VALUE!</c> (spec 16 section 6.11.2, level 9).</summary>
    internal const int MaxTextLength = 32_767;

    // The decimal exponents e of the rounded value that number-to-text writes in fixed notation: -10 < e < 15 (section 6.11.3.1).
    private const int LowestFixedExponent = -9;
    private const int HighestFixedExponent = 14;

    // A sign, 15 digits, a point, "E", a sign and three exponent digits; fixed notation needs at most 1 + 9 zeros + 15 digits + 2.
    private const int MaxNumberTextLength = 32;

    /// <summary>Makes the value of a calculated number: NaN and infinities give <c>#NUM!</c>, negative zero gives zero (FR-CHM-322).</summary>
    /// <param name="number">The IEEE 754 binary64 result.</param>
    /// <returns>A number value or <c>#NUM!</c>.</returns>
    internal static CellValue NumberResult(double number)
    {
        if (!double.IsFinite(number))
        {
            return CellValue.FromError(CellError.Num);
        }

        return CellValue.FromNumber(number == 0d ? 0d : number);
    }

    /// <summary>Coerces a value to a number: a number is itself, text converts by section 6.11.7 or gives <c>#VALUE!</c>, a Boolean is 1 or 0, empty is 0.</summary>
    /// <param name="value">The value.</param>
    /// <param name="culture">The culture of text to number (<see cref="ChartWorkbookOptions.FormatCulture"/>).</param>
    /// <param name="system">The date system that a date in text converts to.</param>
    /// <returns>A number value, or the error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
    internal static CellValue ToNumber(CellValue value, NumberFormatCulture culture, DateSystem system)
    {
        ArgumentNullException.ThrowIfNull(culture);
        switch (value.Kind)
        {
            case CellValueKind.Number:
                return value;
            case CellValueKind.Text:
                return TextToNumber.TryConvert(value.Text!, culture, system, out double number)
                    ? CellValue.FromNumber(number)
                    : CellValue.FromError(CellError.Value);
            case CellValueKind.Boolean:
                return CellValue.FromNumber(value.Boolean ? 1d : 0d);
            case CellValueKind.Error:
                return value;
            default:
                return CellValue.FromNumber(0d);
        }
    }

    /// <summary>Coerces a value to text: a number by section 6.11.3.1, a Boolean as <c>TRUE</c> or <c>FALSE</c>, empty as empty text.</summary>
    /// <param name="value">The value.</param>
    /// <returns>A text value, or the error of an error value.</returns>
    internal static CellValue ToText(CellValue value)
    {
        return value.Kind switch
        {
            CellValueKind.Number => CellValue.FromText(NumberToText(value.Number)),
            CellValueKind.Text => value,
            CellValueKind.Boolean => CellValue.FromText(value.Boolean ? "TRUE" : "FALSE"),
            CellValueKind.Error => value,
            _ => CellValue.FromText(string.Empty),
        };
    }

    /// <summary>Coerces a value to a Boolean: a number is TRUE when it is not 0, text must be <c>TRUE</c> or <c>FALSE</c> in any case, empty is FALSE.</summary>
    /// <param name="value">The value.</param>
    /// <returns>A Boolean value, or the error (<c>#VALUE!</c> for other text).</returns>
    internal static CellValue ToBoolean(CellValue value)
    {
        switch (value.Kind)
        {
            case CellValueKind.Number:
                return CellValue.FromBoolean(value.Number != 0d);
            case CellValueKind.Text:
                if (string.Equals(value.Text, "TRUE", StringComparison.OrdinalIgnoreCase))
                {
                    return CellValue.FromBoolean(true);
                }

                return string.Equals(value.Text, "FALSE", StringComparison.OrdinalIgnoreCase)
                    ? CellValue.FromBoolean(false)
                    : CellValue.FromError(CellError.Value);
            case CellValueKind.Boolean:
            case CellValueKind.Error:
                return value;
            default:
                return CellValue.FromBoolean(false);
        }
    }

    /// <summary>
    /// Writes a number as text by spec 16 section 6.11.3.1: the shortest text that shows it rounded to 15 significant digits, without trailing
    /// zeros, a trailing decimal point or group separators; fixed notation when the decimal exponent e of the rounded value satisfies −10 &lt; e
    /// &lt; 15, otherwise <c>d.ddddddddddddddE+dd</c> with the mantissa's trailing zeros removed. The decimal point is <c>.</c> whatever the culture.
    /// </summary>
    /// <param name="number">The number. A value that is not finite, which no cell holds, is written as <c>#NUM!</c>.</param>
    /// <returns>The text, such as <c>0.333333333333333</c> for 1/3 and <c>1E+15</c> for 10^15.</returns>
    internal static string NumberToText(double number)
    {
        if (!double.IsFinite(number))
        {
            return "#NUM!";
        }

        var digits = DecimalDigits.FromDouble(number);
        if (digits.IsZero)
        {
            return "0";
        }

        Span<char> buffer = stackalloc char[MaxNumberTextLength];
        int length = 0;
        if (digits.IsNegative)
        {
            buffer[length++] = '-';
        }

        if (digits.Exponent >= LowestFixedExponent && digits.Exponent <= HighestFixedExponent)
        {
            int lowest = Math.Min(digits.LowestPosition, 0);
            for (int position = Math.Max(digits.Exponent, 0); position >= lowest; position--)
            {
                if (position == -1)
                {
                    buffer[length++] = '.';
                }

                buffer[length++] = (char)('0' + digits.DigitAt(position));
            }
        }
        else
        {
            buffer[length++] = (char)('0' + digits.DigitAt(digits.Exponent));
            if (digits.TrimmedDigitCount > 1)
            {
                buffer[length++] = '.';
                for (int position = digits.Exponent - 1; position >= digits.LowestPosition; position--)
                {
                    buffer[length++] = (char)('0' + digits.DigitAt(position));
                }
            }

            buffer[length++] = 'E';
            buffer[length++] = digits.Exponent < 0 ? '-' : '+';
            int exponent = Math.Abs(digits.Exponent);
            if (exponent >= 100)
            {
                buffer[length++] = (char)('0' + (exponent / 100));
            }

            buffer[length++] = (char)('0' + (exponent / 10 % 10));
            buffer[length++] = (char)('0' + (exponent % 10));
        }

        return new string(buffer[..length]);
    }
}
