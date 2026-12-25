// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    // The number of significant digits and the largest scale of System.Decimal.
    private const int DecimalMaxDigits = 28;
    private const int DecimalMaxScale = 28;

    // System.Decimal.MaxValue, 2^96 - 1.
    private static readonly UInt128 s_decimalMaxMagnitude = (UInt128.One << 96) - UInt128.One;

    /// <summary>
    /// Parses an <c>xsd:double</c> (FR-CORE-237). The lexical space is validated here, character by character: an
    /// optional sign, digits with an optional point and at least one digit, and an optional exponent that has digits;
    /// or "INF", "+INF", "-INF" and "NaN". The conversion of the digits is then done by the runtime's invariant
    /// parser, which returns the correctly rounded IEEE 754 binary64 value for any number of digits.
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: a number inside the range of <see cref="double"/>, including subnormal results and negative zero, and "INF", "+INF", "-INF" and "NaN" (the value is an infinity or <see cref="double.NaN"/>).</description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/> (PS0413): a number with a non-zero digit whose correctly rounded value is an infinity (magnitude of at least 2^1024 less half an ulp) or zero (magnitude of at most half the smallest subnormal). The value is the infinity or the (signed) zero; digits dropped to fit a finite binary64 value do not count.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): anything else, including "inf", "Infinity", "-NaN", "1E", "E5", ".", "1e+", hexadecimal forms, thousands separators, Unicode digits, inner whitespace and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<double> ParseDouble(ReadOnlySpan<char> s)
    {
        return TryReadPlainDouble(s, out double plain) ? ValueParseResult<double>.Ok(plain) : ParseDoubleInAnyForm(s);
    }

    /// <summary>The general parser behind <see cref="ParseDouble"/>.</summary>
    internal static ValueParseResult<double> ParseDoubleInAnyForm(ReadOnlySpan<char> s)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<double>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<double>.Empty();
        }

        if (text.SequenceEqual("NaN"))
        {
            return ValueParseResult<double>.Ok(double.NaN);
        }

        if (text.SequenceEqual("INF") || text.SequenceEqual("+INF"))
        {
            return ValueParseResult<double>.Ok(double.PositiveInfinity);
        }

        if (text.SequenceEqual("-INF"))
        {
            return ValueParseResult<double>.Ok(double.NegativeInfinity);
        }

        if (!IsDoubleLexical(text, out bool hasNonZeroDigit))
        {
            return ValueParseResult<double>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        if (!double.TryParse(text, Styles, CultureInfo.InvariantCulture, out double value))
        {
            return ValueParseResult<double>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        // Overflow and underflow are what IEEE 754 rounding gives, but they are also the cases where the text
        // names a number that the model cannot hold, which readers want to report.
        if (double.IsInfinity(value) || (value == 0 && hasNonZeroDigit))
        {
            return new ValueParseResult<double>(value, ValueParseStatus.Rounded, ValueDiagnosticCodes.PrecisionReduced);
        }

        return ValueParseResult<double>.Ok(value);
    }

    /// <summary>
    /// Parses an <c>xsd:decimal</c> (FR-CORE-238): an optional sign, digits with an optional point and at least one digit
    /// ("5", "5.", ".5", "-0.0", "007"); no exponent.
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: the value is exact. Leading zeros, trailing zeros after the point and "+" or "-" before a zero do not matter; the value does not keep the scale of the text.</description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/> (PS0413): the text has more than 28 significant digits (counted from the first to the last non-zero digit) that <see cref="decimal"/> cannot hold exactly, or a non-zero digit beyond the 28th decimal place. The value is the nearest decimal, ties away from zero, found in one rounding step. A 29-digit text that fits below 2^96 (decimal.MaxValue has 29 digits) is exact and therefore <see cref="ValueParseStatus.Ok"/>, so that every decimal that <c>InvariantFormat</c> writes parses back unchanged.</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): the value is larger than <see cref="decimal.MaxValue"/> in magnitude; the value is the nearest bound.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): anything else, including exponents, "INF", "NaN", a lone sign or point, group separators, Unicode digits, inner whitespace and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<decimal> ParseDecimal(ReadOnlySpan<char> s)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<decimal>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<decimal>.Empty();
        }

        int index = 0;
        bool negative = false;
        if (text[0] == '-' || text[0] == '+')
        {
            negative = text[0] == '-';
            index = 1;
        }

        // The digits of the integer and fraction parts one after the other; the value is digits * 10^-fractionCount.
        Span<byte> digits = stackalloc byte[MaxNumericTextLength];
        int count = 0;
        while (index < text.Length && IsAsciiDigit(text[index]))
        {
            digits[count++] = (byte)(text[index++] - '0');
        }

        int fractionCount = 0;
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && IsAsciiDigit(text[index]))
            {
                digits[count++] = (byte)(text[index++] - '0');
                fractionCount++;
            }
        }

        if (count == 0 || index != text.Length)
        {
            return ValueParseResult<decimal>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        // Significant digits are digits[start..end); the value is that integer times 10^exponent.
        int start = 0;
        while (start < count && digits[start] == 0)
        {
            start++;
        }

        if (start == count)
        {
            return ValueParseResult<decimal>.Ok(0m);
        }

        int end = count;
        while (digits[end - 1] == 0)
        {
            end--;
        }

        int length = end - start;
        int exponent = (count - end) - fractionCount;

        // One rounding step to the nearest decimal: drop the fewest low digits that leave at most 28 decimals and a
        // mantissa below 2^96. Up to 29 digits fit (decimal.MaxValue has 29), so a 29-digit text is exact when it fits.
        ReadOnlySpan<byte> significant = digits.Slice(start, length);
        int drop = Math.Max(Math.Max(length - DecimalMaxDigits - 1, -exponent - DecimalMaxScale), 0);
        UInt128 mantissa = RoundedPrefix(significant, drop);
        if (mantissa > s_decimalMaxMagnitude)
        {
            drop++;
            mantissa = RoundedPrefix(significant, drop);
        }

        bool rounded = drop > 0;
        exponent += drop;
        if (mantissa == UInt128.Zero)
        {
            return new ValueParseResult<decimal>(0m, ValueParseStatus.Rounded, ValueDiagnosticCodes.PrecisionReduced);
        }

        if (exponent < 0)
        {
            decimal fraction = ToDecimal(mantissa, negative, -exponent);
            return rounded
                ? new ValueParseResult<decimal>(fraction, ValueParseStatus.Rounded, ValueDiagnosticCodes.PrecisionReduced)
                : ValueParseResult<decimal>.Ok(fraction);
        }

        for (int i = 0; i < exponent && mantissa <= s_decimalMaxMagnitude; i++)
        {
            mantissa *= 10;
        }

        if (mantissa > s_decimalMaxMagnitude)
        {
            decimal bound = negative ? decimal.MinValue : decimal.MaxValue;
            return new ValueParseResult<decimal>(bound, ValueParseStatus.Clamped, ValueDiagnosticCodes.ValueClamped);
        }

        decimal whole = ToDecimal(mantissa, negative, 0);
        return rounded
            ? new ValueParseResult<decimal>(whole, ValueParseStatus.Rounded, ValueDiagnosticCodes.PrecisionReduced)
            : ValueParseResult<decimal>.Ok(whole);
    }

    /// <summary>The digits without their last <paramref name="drop"/> places as an integer, rounded to nearest with ties away from zero.</summary>
    private static UInt128 RoundedPrefix(ReadOnlySpan<byte> digits, int drop)
    {
        int kept = Math.Max(digits.Length - drop, 0);
        UInt128 mantissa = UInt128.Zero;
        for (int i = 0; i < kept; i++)
        {
            mantissa = (mantissa * 10) + digits[i];
        }

        // The first dropped digit decides: 5 or more rounds the magnitude up, which is "ties away from zero".
        if (drop > 0 && drop <= digits.Length && digits[kept] >= 5)
        {
            mantissa += UInt128.One;
        }

        return mantissa;
    }

    private static decimal ToDecimal(UInt128 magnitude, bool negative, int scale)
    {
        return new decimal((int)(uint)magnitude, (int)(uint)(magnitude >> 32), (int)(uint)(magnitude >> 64), negative, (byte)scale);
    }

    /// <summary>Checks the number form of <c>xsd:double</c> and reports whether any mantissa digit is non-zero.</summary>
    private static bool IsDoubleLexical(ReadOnlySpan<char> text, out bool hasNonZeroDigit)
    {
        hasNonZeroDigit = false;
        int index = 0;
        if (text[0] == '-' || text[0] == '+')
        {
            index = 1;
        }

        int mantissaDigits = 0;
        while (index < text.Length && IsAsciiDigit(text[index]))
        {
            hasNonZeroDigit |= text[index] != '0';
            mantissaDigits++;
            index++;
        }

        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && IsAsciiDigit(text[index]))
            {
                hasNonZeroDigit |= text[index] != '0';
                mantissaDigits++;
                index++;
            }
        }

        if (mantissaDigits == 0)
        {
            return false;
        }

        if (index < text.Length && (text[index] == 'e' || text[index] == 'E'))
        {
            index++;
            if (index < text.Length && (text[index] == '-' || text[index] == '+'))
            {
                index++;
            }

            int exponentDigits = 0;
            while (index < text.Length && IsAsciiDigit(text[index]))
            {
                exponentDigits++;
                index++;
            }

            if (exponentDigits == 0)
            {
                return false;
            }
        }

        return index == text.Length;
    }
}
