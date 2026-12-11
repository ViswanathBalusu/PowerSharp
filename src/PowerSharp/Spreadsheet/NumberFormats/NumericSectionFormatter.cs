// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes a number with one section of a format code (spec 16 section 6.13.4, FR-CHM-362): the placeholders <c>0</c>, <c>#</c> and
/// <c>?</c>, the decimal point, grouping, scaling commas, percent, literals, and the <c>General</c> and literal-only sections.
/// Rounding works on decimal digits (<see cref="DecimalDigits"/>, FR-CHM-367). Nothing allocates and nothing reads the host culture.
/// </summary>
/// <remarks>
/// The scientific, fraction and date sections are written by <see cref="ScientificFormatter"/> (T16.24.04), <see cref="FractionFormatter"/>
/// (T16.24.04) and <see cref="DateTimeSectionFormatter"/> (T16.24.06); the digit placeholders of the first two are written by
/// <see cref="WriteRounded"/> and <see cref="WriteIntegerDigit"/> of this class.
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
            case NumberFormatSectionKind.Scientific:
                WriteSign(negative, ref writer);
                ScientificFormatter.Write(section, magnitude, context, ref writer);
                break;
            case NumberFormatSectionKind.Fraction:
                WriteSign(negative, ref writer);
                FractionFormatter.Write(section, magnitude, context, ref writer);
                break;
            case NumberFormatSectionKind.DateTime:
                // The caller has checked DateTimeSectionFormatter.Accepts: a serial that the section cannot show never gets here.
                // The writer expands the system date and time tags ([$-F800], [$-F400]) and selects the names of an LCID tag.
                DateTimeSectionFormatter.Write(section, magnitude, context, ref writer);
                break;
            default:
                // Every kind has a case above; the General text is the defensive answer to a kind added later.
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

    internal static void WriteSign(bool negative, ref CharWriter writer)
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

    internal static void WriteLiteralToken(NumberFormatToken token, ref CharWriter writer)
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
        CountPlaceholders(section.Tokens, out int integerPlaceholders, out int fractionPlaceholders);

        // Steps 2 and 3: each percent sign multiplies by 100 and each scaling comma divides by 1,000, exactly on the digits.
        var digits = DecimalDigits.FromDouble(magnitude);
        int power = (2 * section.PercentCount) - (3 * section.ScalingCount);
        if (power != 0)
        {
            digits = digits.ScaleByPowerOfTen(power);
        }

        // Step 5: round to the fraction placeholders; the integer digits are positions 0 and up, the fraction digits -1 and down.
        WriteRounded(section, digits.RoundToDecimals(fractionPlaceholders), integerPlaceholders, fractionPlaceholders, context, 0, ref writer);
    }

    /// <summary>
    /// Writes digits against a run of placeholders, aligned to the right: digits beyond the leftmost placeholder come first, and a
    /// placeholder without a digit shows <c>0</c> for <c>0</c>, a space for <c>?</c> and nothing for <c>#</c>.
    /// </summary>
    /// <param name="digits">The digits, most significant first.</param>
    /// <param name="placeholders">The digit placeholder tokens, left to right.</param>
    /// <param name="writer">The destination.</param>
    internal static void WriteRightAligned(scoped ReadOnlySpan<char> digits, ReadOnlySpan<NumberFormatToken> placeholders, ref CharWriter writer)
    {
        int length = digits.Length;
        int count = placeholders.Length;
        for (int extra = 0; extra < length - count; extra++)
        {
            writer.Write(digits[extra]);
        }

        for (int slot = 0; slot < count; slot++)
        {
            int position = count - 1 - slot;
            if (position < length)
            {
                writer.Write(digits[length - 1 - position]);
            }
            else if (placeholders[slot].Char == '0')
            {
                writer.Write('0');
            }
            else if (placeholders[slot].Char == '?')
            {
                writer.Write(' ');
            }
        }
    }

    /// <summary>Counts the digit placeholders before and after the decimal point; the exponent, numerator and denominator placeholders are not counted.</summary>
    /// <param name="tokens">The tokens of the section.</param>
    /// <param name="integerPlaceholders">The number of placeholders before the decimal point.</param>
    /// <param name="fractionPlaceholders">The number of placeholders after the decimal point.</param>
    internal static void CountPlaceholders(ReadOnlySpan<NumberFormatToken> tokens, out int integerPlaceholders, out int fractionPlaceholders)
    {
        integerPlaceholders = 0;
        fractionPlaceholders = 0;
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
    }

    /// <summary>
    /// Steps 6 to 10 of section 6.13.4 for a number that is already scaled and rounded: distributes the digits over the integer and
    /// fraction placeholders with the grouping, the decimal point and the literals of the section. The mantissa of scientific
    /// notation uses the same steps, and its exponent is written where the <c>E+</c> or <c>E-</c> token stands.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="rounded">The number, rounded to the fraction placeholders.</param>
    /// <param name="integerPlaceholders">The number of integer placeholders of the section.</param>
    /// <param name="fractionPlaceholders">The number of fraction placeholders of the section.</param>
    /// <param name="context">The context.</param>
    /// <param name="exponent">The exponent that an <c>E+</c> or <c>E-</c> token of the section shows.</param>
    /// <param name="writer">The destination.</param>
    internal static void WriteRounded(
        NumberFormatSection section,
        DecimalDigits rounded,
        int integerPlaceholders,
        int fractionPlaceholders,
        NumberFormatContext context,
        int exponent,
        ref CharWriter writer)
    {
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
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
        for (int tokenIndex = 0; tokenIndex < tokens.Length; tokenIndex++)
        {
            NumberFormatToken token = tokens[tokenIndex];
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
                case NumberFormatTokenKind.Exponent:
                    // The exponent placeholders that follow the sign emit nothing of their own: this call writes them.
                    ScientificFormatter.WriteExponent(tokens, tokenIndex, exponent, ref writer);
                    break;
                default:
                    WriteLiteralToken(token, ref writer);
                    break;
            }
        }
    }

    /// <summary>Writes the digit at a decimal position for the placeholder at it, and the group separator after it when one belongs there.</summary>
    internal static void WriteIntegerDigit(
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
