// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes a number with a scientific section, <c>E+</c>, <c>E-</c>, <c>e+</c> or <c>e-</c> followed by digit placeholders (spec 16
/// section 6.13.5, FR-CHM-363). The exponent follows the integer placeholders of the mantissa; the mantissa is rounded on decimal
/// digits (section 6.13.8) and written like a numeric section (<see cref="NumericSectionFormatter.WriteRounded"/>). Nothing
/// allocates and nothing reads the host culture.
/// </summary>
internal static class ScientificFormatter
{
    // An exponent of a binary64 value has at most three digits; the buffer holds any int.
    private const int ExponentBufferLength = 11;

    /// <summary>Writes the magnitude of a number. The caller has written the sign.</summary>
    /// <param name="section">The scientific section.</param>
    /// <param name="magnitude">The absolute value of the number, which is finite.</param>
    /// <param name="context">The context: separators.</param>
    /// <param name="writer">The destination.</param>
    public static void Write(NumberFormatSection section, double magnitude, NumberFormatContext context, ref CharWriter writer)
    {
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
        NumericSectionFormatter.CountPlaceholders(tokens, out int integerPlaceholders, out int fractionPlaceholders);
        bool allZeros = true;
        foreach (NumberFormatToken token in tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Digit && token.Part == NumberFormatDigitPart.Integer && token.Char != '0')
            {
                allZeros = false;
            }
        }

        // Percent signs and scaling commas change the value before the exponent is chosen, as in a numeric section.
        var digits = DecimalDigits.FromDouble(magnitude);
        int power = (2 * section.PercentCount) - (3 * section.ScalingCount);
        if (power != 0)
        {
            digits = digits.ScaleByPowerOfTen(power);
        }

        // Rule 7: zero is a zero mantissa with exponent 0.
        int exponent = 0;
        DecimalDigits mantissa = digits;
        if (!digits.IsZero)
        {
            int e = digits.Exponent;
            exponent = ChooseExponent(e, integerPlaceholders, allZeros);
            mantissa = digits.ScaleByPowerOfTen(-exponent).RoundToDecimals(fractionPlaceholders);

            // Rule 5: when rounding carries into a new digit (9.99 becoming 10.0) the exponent is chosen once more, from the new
            // magnitude, and the mantissa is rounded again from the original digits.
            int rounded = mantissa.IsZero ? e : mantissa.Exponent + exponent;
            if (rounded > e)
            {
                exponent = ChooseExponent(rounded, integerPlaceholders, allZeros);
                mantissa = digits.ScaleByPowerOfTen(-exponent).RoundToDecimals(fractionPlaceholders);
            }
        }

        NumericSectionFormatter.WriteRounded(section, mantissa, integerPlaceholders, fractionPlaceholders, context, exponent, ref writer);
    }

    /// <summary>
    /// Writes the exponent token at <paramref name="index"/> and the exponent placeholders after it: the letter in the case written,
    /// the sign, and the digits of the exponent with the placeholders distributed from the right.
    /// </summary>
    /// <param name="tokens">The tokens of the section.</param>
    /// <param name="index">The index of the <see cref="NumberFormatTokenKind.Exponent"/> token.</param>
    /// <param name="exponent">The exponent.</param>
    /// <param name="writer">The destination.</param>
    public static void WriteExponent(ReadOnlySpan<NumberFormatToken> tokens, int index, int exponent, ref CharWriter writer)
    {
        NumberFormatToken sign = tokens[index];
        writer.Write(sign.Char);
        if (exponent < 0)
        {
            writer.Write('-');
        }
        else if (sign.Count == 1)
        {
            writer.Write('+');
        }

        int placeholders = 0;
        for (int i = index + 1; i < tokens.Length && tokens[i].Kind == NumberFormatTokenKind.Digit && tokens[i].Part == NumberFormatDigitPart.Exponent; i++)
        {
            placeholders++;
        }

        // The digits of the magnitude, most significant first. The magnitude is computed in long: -int.MinValue overflows int.
        Span<char> buffer = stackalloc char[ExponentBufferLength];
        int length = 0;
        long magnitude = Math.Abs((long)exponent);
        do
        {
            buffer[ExponentBufferLength - 1 - length] = (char)('0' + (int)(magnitude % 10));
            magnitude /= 10;
            length++;
        }
        while (magnitude != 0);

        NumericSectionFormatter.WriteRightAligned(buffer[(ExponentBufferLength - length)..], tokens.Slice(index + 1, placeholders), ref writer);
    }

    /// <summary>Chooses the exponent for a value whose first digit is at decimal position <paramref name="e"/> (rules 2 to 4).</summary>
    private static int ChooseExponent(int e, int integerPlaceholders, bool allZeros)
    {
        if (integerPlaceholders == 0)
        {
            // Rule 4: no integer placeholders, the mantissa is below 1.
            return e + 1;
        }

        if (allZeros)
        {
            // Rule 2: the mantissa has exactly k integer digits.
            return e - (integerPlaceholders - 1);
        }

        // Rule 3: the largest multiple of k that is not greater than e (a floor division, also for negative e).
        int quotient = e / integerPlaceholders;
        if (e % integerPlaceholders < 0)
        {
            quotient--;
        }

        return quotient * integerPlaceholders;
    }
}
