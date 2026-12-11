// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes a number with a fraction section, such as <c># ?/?</c>, <c>?/???</c> or <c># ?/8</c> (spec 16 section 6.13.6, FR-CHM-364).
/// The value is the 15-digit decimal of section 6.13.8 and every step is exact integer arithmetic on it: a fixed denominator
/// rounds half away from zero, a variable denominator takes the closest fraction with a denominator below 10^d by the continued
/// fraction of the remainder (convergents and semiconvergents, the smaller denominator on a tie). Nothing allocates and nothing
/// reads the host culture.
/// </summary>
/// <remarks>
/// <para>
/// Without integer placeholders the value is an improper fraction. Its best approximation is the whole part plus the best
/// approximation of the remainder, with the same denominator: that has the same error, so the search runs on the remainder only.
/// </para>
/// <para>
/// Limits, all beyond what a worksheet shows: at most 9 denominator placeholders count (denominators below 10^9); a remainder
/// below 10^-10 is zero (no fraction with a denominator below 10^9 is closer to it than 0/1 is); a decimal point and the digits
/// after it have no meaning in a fraction section and show as the decimal separator and nothing.
/// </para>
/// </remarks>
internal static class FractionFormatter
{
    private const int MaxDenominatorPlaceholders = 9;

    // The mantissa has 15 digits and 10^L with L up to 24 is the denominator of the remainder.
    private const int MantissaDigits = 15;
    private const int MinRemainderExponent = -10;

    // A numerator has at most 39 digits followed by up to 294 zeros (a value up to 1.8e308 without whole part).
    private const int NumeratorBufferLength = 352;

    /// <summary>Writes the magnitude of a number. The caller has written the sign.</summary>
    /// <param name="section">The fraction section.</param>
    /// <param name="magnitude">The absolute value of the number, which is finite.</param>
    /// <param name="context">The context: the decimal separator.</param>
    /// <param name="writer">The destination.</param>
    public static void Write(NumberFormatSection section, double magnitude, NumberFormatContext context, ref CharWriter writer)
    {
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
        int wholePlaceholders = 0;
        int numeratorPlaceholders = 0;
        int denominatorPlaceholders = 0;
        int fixedDenominator = 0;
        int firstNumerator = -1;
        int firstDenominator = -1;
        bool wholeNeedsDigit = false;
        for (int i = 0; i < tokens.Length; i++)
        {
            NumberFormatToken token = tokens[i];
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Integer:
                    wholePlaceholders++;
                    wholeNeedsDigit |= token.Char != '#';
                    break;
                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Numerator:
                    numeratorPlaceholders++;
                    firstNumerator = firstNumerator < 0 ? i : firstNumerator;
                    break;
                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Denominator:
                    denominatorPlaceholders++;
                    firstDenominator = firstDenominator < 0 ? i : firstDenominator;
                    break;
                case NumberFormatTokenKind.FractionSlash:
                    fixedDenominator = token.Count;
                    break;
                default:
                    break;
            }
        }

        bool hasWhole = wholePlaceholders > 0;

        // Section 6.13.8: 15 significant digits, then the percent signs and scaling commas exactly.
        var digits = DecimalDigits.FromDouble(magnitude);
        int power = (2 * section.PercentCount) - (3 * section.ScalingCount);
        if (power != 0)
        {
            digits = digits.ScaleByPowerOfTen(power);
        }

        // The remainder r = remainder / scale (0 <= r < 1) and the whole part. A mantissa m with exponent e is m / 10^(14 - e).
        int e = digits.Exponent;
        UInt128 remainder = UInt128.Zero;
        UInt128 scale = UInt128.One;
        ulong whole = 0;
        if (!digits.IsZero && e >= MinRemainderExponent && e < MantissaDigits - 1)
        {
            int places = MantissaDigits - 1 - e;
            scale = DecimalMath.PowerOfTen(places);
            remainder = e < 0 ? (UInt128)digits.Mantissa : (UInt128)digits.Mantissa % scale;
            whole = e < 0 ? 0 : (ulong)(digits.Mantissa / (long)DecimalMath.PowerOfTen(places));
        }
        else if (!digits.IsZero && e == MantissaDigits - 1)
        {
            whole = (ulong)digits.Mantissa;
        }

        // Rules 2 and 3: the numerator and the denominator of the fraction closest to the remainder.
        UInt128 numerator;
        UInt128 denominator;
        if (fixedDenominator > 0)
        {
            denominator = (UInt128)fixedDenominator;
            numerator = ((remainder * denominator * 2) + scale) / (scale * 2);
        }
        else
        {
            int placeholders = Math.Min(denominatorPlaceholders, MaxDenominatorPlaceholders);
            BestApproximation(remainder, scale, DecimalMath.PowerOfTen(placeholders) - UInt128.One, out numerator, out denominator);
        }

        // Rule 4: a fraction of 1 adds one to the whole part. Without a whole part the improper fraction is kept.
        bool wholeShown = hasWhole;
        DecimalDigits wholeDigits = digits;
        if (hasWhole && e < MantissaDigits - 1)
        {
            if (numerator == denominator)
            {
                whole++;
                numerator = UInt128.Zero;
                wholeDigits = DecimalDigits.FromDouble(whole);
            }

            wholeShown = wholeNeedsDigit || whole != 0;
        }

        // The numerator of an improper fraction: whole * denominator + numerator. A value of 10^15 or more is whole: remainder 0.
        Span<char> numeratorDigits = stackalloc char[NumeratorBufferLength];
        int numeratorLength = 0;
        bool zeroFraction;
        if (hasWhole)
        {
            zeroFraction = numerator == UInt128.Zero;
            numeratorLength = DecimalMath.WriteDigits(numerator, numeratorDigits);
        }
        else if (e < MantissaDigits)
        {
            UInt128 improper = ((UInt128)whole * denominator) + numerator;
            zeroFraction = improper == UInt128.Zero;
            numeratorLength = DecimalMath.WriteDigits(improper, numeratorDigits);
        }
        else
        {
            // 10^15 or more: the numerator is mantissa * denominator followed by e - 14 zeros.
            numeratorLength = DecimalMath.WriteDigits((UInt128)digits.Mantissa * denominator, numeratorDigits);
            for (int zeros = e - (MantissaDigits - 1); zeros > 0; zeros--)
            {
                numeratorDigits[numeratorLength++] = '0';
            }

            zeroFraction = false;
        }

        Span<char> denominatorDigits = stackalloc char[DecimalMath.MaxUInt128Digits];
        int denominatorLength = DecimalMath.WriteDigits(denominator, denominatorDigits);

        int wholeDigitCount = wholeDigits.IsZero || wholeDigits.Exponent < 0 ? 0 : wholeDigits.Exponent + 1;
        bool grouping = section.HasGrouping;
        int wholeIndex = 0;
        bool numeratorDone = false;
        bool denominatorDone = false;
        for (int i = 0; i < tokens.Length; i++)
        {
            NumberFormatToken token = tokens[i];
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Integer:
                    {
                        int position = wholePlaceholders - 1 - wholeIndex;
                        if (wholeIndex == 0)
                        {
                            if (zeroFraction && !wholeShown)
                            {
                                // Rule 7: no whole part is shown and the fraction is zero, so the result is 0 and the blanks of the fraction.
                                writer.Write('0');
                            }

                            for (int extra = wholeDigitCount - 1; extra > position; extra--)
                            {
                                NumericSectionFormatter.WriteIntegerDigit(wholeDigits, extra, '#', wholeDigitCount, wholePlaceholders, tokens, grouping, context, ref writer);
                            }
                        }

                        NumericSectionFormatter.WriteIntegerDigit(wholeDigits, position, token.Char, wholeDigitCount, wholePlaceholders, tokens, grouping, context, ref writer);
                        wholeIndex++;
                        break;
                    }

                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Numerator:
                    if (!numeratorDone)
                    {
                        numeratorDone = true;
                        if (zeroFraction)
                        {
                            if (!hasWhole)
                            {
                                writer.Write('0');
                            }

                            WriteSpaces(numeratorPlaceholders, ref writer);
                        }
                        else
                        {
                            NumericSectionFormatter.WriteRightAligned(numeratorDigits[..numeratorLength], tokens.Slice(firstNumerator, numeratorPlaceholders), ref writer);
                        }
                    }

                    break;
                case NumberFormatTokenKind.FractionSlash:
                    if (zeroFraction)
                    {
                        WriteSpaces(1 + (fixedDenominator > 0 ? denominatorLength : 0), ref writer);
                    }
                    else
                    {
                        writer.Write('/');
                        if (fixedDenominator > 0)
                        {
                            for (int d = 0; d < denominatorLength; d++)
                            {
                                writer.Write(denominatorDigits[d]);
                            }
                        }
                    }

                    break;
                case NumberFormatTokenKind.Digit when token.Part == NumberFormatDigitPart.Denominator:
                    if (!denominatorDone)
                    {
                        denominatorDone = true;
                        if (zeroFraction)
                        {
                            WriteSpaces(denominatorPlaceholders, ref writer);
                        }
                        else
                        {
                            WriteDenominator(denominatorDigits[..denominatorLength], tokens.Slice(firstDenominator, denominatorPlaceholders), ref writer);
                        }
                    }

                    break;
                case NumberFormatTokenKind.DecimalPoint:
                    writer.Write(context.Culture.DecimalSeparator);
                    break;
                default:
                    NumericSectionFormatter.WriteLiteralToken(token, ref writer);
                    break;
            }
        }

    }

    /// <summary>
    /// Finds the fraction p/q with 1 ≤ q ≤ <paramref name="maxDenominator"/> that is closest to a/b, for 0 ≤ a &lt; b: the last
    /// convergent of the continued fraction of a/b with a denominator in range, or the semiconvergent after it, whichever is
    /// nearer. On a tie the smaller denominator wins. When a/b itself has a denominator in range it is returned.
    /// </summary>
    /// <param name="a">The numerator of the remainder.</param>
    /// <param name="b">The denominator of the remainder, at most 10^24.</param>
    /// <param name="maxDenominator">The largest denominator, at most 10^9 - 1.</param>
    /// <param name="p">The numerator of the result (0 to q).</param>
    /// <param name="q">The denominator of the result.</param>
    internal static void BestApproximation(UInt128 a, UInt128 b, UInt128 maxDenominator, out UInt128 p, out UInt128 q)
    {
        if (a == UInt128.Zero)
        {
            p = UInt128.Zero;
            q = UInt128.One;
            return;
        }

        // Convergents h/k of a/b = [0; c1, c2, ...]: (previous, current) start as (1/0, 0/1).
        UInt128 previousP = UInt128.One;
        UInt128 previousQ = UInt128.Zero;
        UInt128 currentP = UInt128.Zero;
        UInt128 currentQ = UInt128.One;
        UInt128 x = b;
        UInt128 y = a;
        while (y != UInt128.Zero)
        {
            UInt128 quotient = x / y;
            UInt128 rest = x % y;
            x = y;
            y = rest;
            UInt128 nextP = (quotient * currentP) + previousP;
            UInt128 nextQ = (quotient * currentQ) + previousQ;
            if (nextQ > maxDenominator)
            {
                // The semiconvergent with the most steps that still fits lies on the other side of a/b than the convergent.
                UInt128 steps = (maxDenominator - previousQ) / currentQ;
                if (steps == UInt128.Zero)
                {
                    break;
                }

                UInt128 semiP = previousP + (steps * currentP);
                UInt128 semiQ = previousQ + (steps * currentQ);

                // |a/b - p/q| = |a q - p b| / (b q): compare the two distances by cross multiplication.
                UInt128 errorCurrent = AbsoluteDifference(a * currentQ, currentP * b);
                UInt128 errorSemi = AbsoluteDifference(a * semiQ, semiP * b);
                UInt128 left = errorCurrent * semiQ;
                UInt128 right = errorSemi * currentQ;
                if (right < left || (right == left && semiQ < currentQ))
                {
                    currentP = semiP;
                    currentQ = semiQ;
                }

                break;
            }

            previousP = currentP;
            previousQ = currentQ;
            currentP = nextP;
            currentQ = nextQ;
        }

        p = currentP;
        q = currentQ;
    }

    private static UInt128 AbsoluteDifference(UInt128 left, UInt128 right)
    {
        return left >= right ? left - right : right - left;
    }

    private static void WriteSpaces(int count, ref CharWriter writer)
    {
        for (int i = 0; i < count; i++)
        {
            writer.Write(' ');
        }
    }

    /// <summary>
    /// Writes a variable denominator against its placeholders. The digits come first. A <c>0</c> placeholder pads with zeros in front
    /// of them; a <c>?</c> placeholder pads with spaces after them; a <c>#</c> placeholder pads nothing.
    /// </summary>
    private static void WriteDenominator(scoped ReadOnlySpan<char> digits, ReadOnlySpan<NumberFormatToken> placeholders, ref CharWriter writer)
    {
        int zeros = 0;
        foreach (NumberFormatToken placeholder in placeholders)
        {
            if (placeholder.Char == '0')
            {
                zeros++;
            }
        }

        int zeroPad = Math.Max(0, zeros - digits.Length);
        for (int i = 0; i < zeroPad; i++)
        {
            writer.Write('0');
        }

        for (int i = 0; i < digits.Length; i++)
        {
            writer.Write(digits[i]);
        }
        for (int slot = digits.Length + zeroPad; slot < placeholders.Length; slot++)
        {
            if (placeholders[slot].Char == '?')
            {
                writer.Write(' ');
            }
        }
    }
}
