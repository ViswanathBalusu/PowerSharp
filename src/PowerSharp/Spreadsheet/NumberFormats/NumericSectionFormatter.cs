// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes a number with one section of a format code (spec 16 section 6.13.4, FR-CHM-362): the placeholders <c>0</c>, <c>#</c> and
/// <c>?</c>, the decimal point, grouping, scaling commas, percent, literals, and the <c>General</c> and literal-only sections.
/// Rounding works on decimal digits (<see cref="DecimalDigits"/>, FR-CHM-367). Nothing allocates and nothing reads the host culture.
/// </summary>
/// <remarks>
/// The scientific, fraction and date sections belong to T16.24.04 and T16.24.06. Until they exist, a number selected into such a
/// section shows as <c>General</c> in the section's color (see <see cref="Write"/>).
/// </remarks>
internal static class NumericSectionFormatter
{
    /// <summary>Writes a number with a section.</summary>
    /// <param name="section">The section that the selection chose.</param>
    /// <param name="magnitude">The absolute value of the number, which is finite.</param>
    /// <param name="negative">Whether a minus sign is shown: the number is negative and the section does not show the sign itself.</param>
    /// <param name="context">The context: separators and the General mode.</param>
    /// <param name="writer">The destination.</param>
    public static void Write(NumberFormatSection section, double magnitude, bool negative, NumberFormatContext context, ref CharWriter writer)
    {
        switch (section.Kind)
        {
            case NumberFormatSectionKind.Numeric:
                WriteSign(negative, ref writer);
                WriteNumeric(section, magnitude, context, ref writer);
                break;
            case NumberFormatSectionKind.Literal:
            case NumberFormatSectionKind.General:
                WriteSign(negative, ref writer);
                WriteGeneralAndLiterals(section, magnitude, context, ref writer);
                break;
            case NumberFormatSectionKind.Text:
                // A number in a text section: the @ shows the number as General does, with its sign.
                WriteGeneralAndLiterals(section, magnitude, context, ref writer, negative);
                break;
            default:
                // Scientific, fraction and date sections (T16.24.04, T16.24.06) show as General until they exist.
                WriteSign(negative, ref writer);
                WriteGeneral(magnitude, negative: false, context, ref writer);
                break;
        }
    }

    /// <summary>Writes a number as <c>General</c> does in the mode of the context, with the decimal separator of the culture.</summary>
    /// <param name="magnitude">The absolute value of the number, which is finite.</param>
    /// <param name="negative">Whether to write a minus sign.</param>
    /// <param name="context">The context.</param>
    /// <param name="writer">The destination.</param>
    public static void WriteGeneral(double magnitude, bool negative, NumberFormatContext context, ref CharWriter writer)
    {
        Span<char> buffer = stackalloc char[GeneralFormatter.MaxLength];
        GeneralFormatter.TryFormat(magnitude, context.GeneralMode, buffer, out int length);
        WriteSign(negative, ref writer);
        string separator = context.Culture.DecimalSeparator;
        for (int i = 0; i < length; i++)
        {
            if (buffer[i] == '.')
            {
                writer.Write(separator);
            }
            else
            {
                writer.Write(buffer[i]);
            }
        }
    }

    private static void WriteSign(bool negative, ref CharWriter writer)
    {
        if (negative)
        {
            writer.Write('-');
        }
    }

    private static void WriteGeneralAndLiterals(NumberFormatSection section, double magnitude, NumberFormatContext context, ref CharWriter writer, bool signInside = false)
    {
        foreach (NumberFormatToken token in section.Tokens)
        {
            switch (token.Kind)
            {
                case NumberFormatTokenKind.General:
                case NumberFormatTokenKind.TextValue:
                    WriteGeneral(magnitude, signInside, context, ref writer);
                    break;
                default:
                    WriteLiteralToken(token, ref writer);
                    break;
            }
        }
    }

    private static void WriteLiteralToken(NumberFormatToken token, ref CharWriter writer)
    {
        switch (token.Kind)
        {
            case NumberFormatTokenKind.Literal:
                writer.Write(token.Text.AsSpan());
                break;
            case NumberFormatTokenKind.Locale when token.Char == '\0':
                // [$sym-LCID]: the currency symbol. A tag without a symbol emits nothing.
                writer.Write(token.Text.AsSpan());
                break;
            case NumberFormatTokenKind.Percent:
                writer.Write('%');
                break;
            default:
                // Fills (FR-CHM-361), ignored tags and era names emit nothing.
                break;
        }
    }

    private static void WriteNumeric(NumberFormatSection section, double magnitude, NumberFormatContext context, ref CharWriter writer)
    {
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
        int integerPlaceholders = 0;
        int fractionPlaceholders = 0;
        foreach (NumberFormatToken token in tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Digit)
            {
                if (token.Part == NumberFormatDigitPart.Integer)
                {
                    integerPlaceholders++;
                }
                else if (token.Part == NumberFormatDigitPart.Fraction)
                {
                    fractionPlaceholders++;
                }
            }
        }

        // Steps 2 and 3: each percent sign multiplies by 100 and each scaling comma divides by 1,000, exactly on the digits.
        var digits = DecimalDigits.FromDouble(magnitude);
        int power = (2 * section.PercentCount) - (3 * section.ScalingCount);
        if (power != 0)
        {
            digits = digits.ScaleByPowerOfTen(power);
        }

        // Step 5: round to the fraction placeholders; the integer digits are positions 0 and up, the fraction digits -1 and down.
        DecimalDigits rounded = digits.RoundToDecimals(fractionPlaceholders);
        int integerDigits = rounded.IsZero || rounded.Exponent < 0 ? 0 : rounded.Exponent + 1;
        int lastNonZeroFraction = 0;
        for (int place = fractionPlaceholders; place >= 1; place--)
        {
            if (rounded.DigitAt(-place) != 0)
            {
                lastNonZeroFraction = place;
                break;
            }
        }

        bool grouping = section.HasGrouping;
        int integerIndex = 0;
        int fractionIndex = 0;
        foreach (NumberFormatToken token in tokens)
        {
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Integer:
                    {
                        int position = integerPlaceholders - 1 - integerIndex;
                        if (integerIndex == 0)
                        {
                            // Digits beyond the leftmost placeholder are all shown in front of it.
                            for (int extra = integerDigits - 1; extra > position; extra--)
                            {
                                WriteIntegerDigit(rounded, extra, '#', integerDigits, integerPlaceholders, tokens, grouping, context, ref writer);
                            }
                        }

                        WriteIntegerDigit(rounded, position, token.Char, integerDigits, integerPlaceholders, tokens, grouping, context, ref writer);
                        integerIndex++;
                        break;
                    }

                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Fraction:
                    {
                        int place = fractionIndex + 1;
                        int digit = rounded.DigitAt(-place);
                        if (digit != 0 || place <= lastNonZeroFraction || token.Char == '0')
                        {
                            writer.Write((char)('0' + digit));
                        }
                        else if (token.Char == '?')
                        {
                            writer.Write(' ');
                        }

                        fractionIndex++;
                        break;
                    }

                case NumberFormatTokenKind.DecimalPoint:
                    if (integerPlaceholders == 0)
                    {
                        // No integer placeholder: the integer digits stand in front of the decimal point (.00 formats 12.5 as 12.50).
                        for (int extra = integerDigits - 1; extra >= 0; extra--)
                        {
                            writer.Write((char)('0' + rounded.DigitAt(extra)));
                        }
                    }

                    writer.Write(context.Culture.DecimalSeparator);
                    break;
                default:
                    WriteLiteralToken(token, ref writer);
                    break;
            }
        }
    }

    /// <summary>Writes the digit at a decimal position for the placeholder at it, and the group separator after it when one belongs there.</summary>
    private static void WriteIntegerDigit(
        DecimalDigits rounded,
        int position,
        char placeholder,
        int integerDigits,
        int integerPlaceholders,
        ReadOnlySpan<NumberFormatToken> tokens,
        bool grouping,
        NumberFormatContext context,
        ref CharWriter writer)
    {
        if (position < integerDigits)
        {
            writer.Write((char)('0' + rounded.DigitAt(position)));
        }
        else if (placeholder == '0')
        {
            writer.Write('0');
        }
        else if (placeholder == '?')
        {
            writer.Write(' ');
        }
        else
        {
            return;
        }

        // Thousands grouping: a separator between two shown digits, after the digit at a multiple of three positions.
        if (grouping && position > 0 && position % 3 == 0 && IsShown(position - 1, integerDigits, integerPlaceholders, tokens))
        {
            writer.Write(context.Culture.GroupSeparator);
        }
    }

    /// <summary>Tells whether the integer position shows a digit or a zero or space placeholder (a <c>#</c> without a digit shows nothing).</summary>
    private static bool IsShown(int position, int integerDigits, int integerPlaceholders, ReadOnlySpan<NumberFormatToken> tokens)
    {
        if (position < integerDigits)
        {
            return true;
        }

        if (position >= integerPlaceholders)
        {
            return false;
        }

        int wanted = integerPlaceholders - 1 - position;
        int index = 0;
        foreach (NumberFormatToken token in tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Digit && token.Part == NumberFormatDigitPart.Integer)
            {
                if (index == wanted)
                {
                    return token.Char != '#';
                }

                index++;
            }
        }

        return false;
    }
}
