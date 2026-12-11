// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The result of <see cref="DecimalText.Scale(long, long)"/>: a decimal text multiplied by a unit factor and rounded
/// to an integer.
/// </summary>
/// <param name="Value">
/// The rounded result, ties away from zero. When <paramref name="IsOverflow"/> is <see langword="true"/> it is
/// <see cref="long.MaxValue"/> or <see cref="long.MinValue"/> by sign.
/// </param>
/// <param name="IsExact">
/// <see langword="true"/> when rounding did not change the value: the remainder is zero and no discarded fraction digit is non-zero.
/// <see langword="false"/> for an overflow.
/// </param>
/// <param name="IsOverflow"><see langword="true"/> when the result is outside the range of <see cref="long"/>.</param>
internal readonly record struct ScaledDecimal(long Value, bool IsExact, bool IsOverflow);

/// <summary>
/// The scanned form of a decimal number in text, and its exact conversion to an integer in a smaller unit (spec 04
/// section 6.2): universal measures ("2.54cm"), percent strings ("33.333%") and length literals never go through
/// binary floating point.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryScan"/> splits sign, integer digits, fraction digits and a suffix. It accepts the superset of the
/// forms that the callers allow: an optional '+' or '-', digits, an optional point, digits, with at least one digit
/// on either side ("5", "5.", ".5", "-0.0", "007"); the suffix is the rest of the text and is not validated. Callers
/// that accept less (the ECMA-376 <c>ST_UniversalMeasure</c> pattern has neither '+' nor ".5" nor "5.") use
/// <see cref="HasPlusSign"/>, <see cref="IntegerDigitCount"/> and <see cref="FractionDigitCount"/> to report
/// <see cref="ValueParseStatus.NonCanonical"/> or <see cref="ValueParseStatus.Invalid"/>. The scanner rejects exponents,
/// inner whitespace, Unicode digits and texts longer than 256 characters (FR-CORE-239), and runs in linear time.
/// </para>
/// <para>
/// The mantissa keeps all integer digits (saturating when they exceed 128 bits) and the first 30 fraction digits.
/// Discarded fraction digits are remembered only as a sticky bit: a non-zero discarded digit makes the conversion
/// inexact. A tie is rounded away from zero, so the sticky bit never changes a result except in one case: the first
/// 30 fraction digits place the product within <c>factor / 10^30</c> below a rounding tie, and the discarded digits
/// would lift it over. The spec accepts that contract (spec 04 section 6.2, steps 3 and 5).
/// </para>
/// </remarks>
internal readonly struct DecimalText
{
    /// <summary>The longest text that <see cref="TryScan"/> accepts (FR-CORE-239).</summary>
    internal const int MaxTextLength = 256;

    /// <summary>The number of fraction digits that are kept; further digits only feed the sticky bit.</summary>
    internal const int MaxKeptFractionDigits = 30;

    /// <summary>The largest numerator and denominator that <see cref="Scale(long, long)"/> accepts, which keeps every intermediate product inside 128 bits.</summary>
    internal const long MaxFactor = 100_000_000;

    private static readonly UInt128[] s_powersOfTen = CreatePowersOfTen();

    private readonly UInt128 _integer;
    private readonly UInt128 _fraction;
    private readonly int _keptFractionDigits;
    private readonly bool _integerOverflow;
    private readonly bool _sticky;

    private DecimalText(
        bool isNegative,
        bool hasPlusSign,
        bool hasPoint,
        int integerDigitCount,
        int fractionDigitCount,
        int suffixStart,
        UInt128 integer,
        bool integerOverflow,
        UInt128 fraction,
        int keptFractionDigits,
        bool sticky)
    {
        IsNegative = isNegative;
        HasPlusSign = hasPlusSign;
        HasPoint = hasPoint;
        IntegerDigitCount = integerDigitCount;
        FractionDigitCount = fractionDigitCount;
        SuffixStart = suffixStart;
        _integer = integer;
        _integerOverflow = integerOverflow;
        _fraction = fraction;
        _keptFractionDigits = keptFractionDigits;
        _sticky = sticky;
    }

    /// <summary>Gets a value that tells whether the text starts with '-', including "-0".</summary>
    internal bool IsNegative { get; }

    /// <summary>Gets a value that tells whether the text starts with '+'.</summary>
    internal bool HasPlusSign { get; }

    /// <summary>Gets a value that tells whether the number contains a decimal point, also when no digit follows it ("5.").</summary>
    internal bool HasPoint { get; }

    /// <summary>Gets the number of digits before the point, leading zeros included.</summary>
    internal int IntegerDigitCount { get; }

    /// <summary>Gets the number of digits after the point, trailing zeros included and also those beyond the 30 that are kept.</summary>
    internal int FractionDigitCount { get; }

    /// <summary>Gets the index in the scanned text where the suffix starts, which is the length of the text when there is none.</summary>
    internal int SuffixStart { get; }

    /// <summary>Gets a value that tells whether discarded fraction digits (those after the 30th) include a non-zero digit.</summary>
    internal bool HasDiscardedNonZeroDigits => _sticky;

    /// <summary>Scans the number at the start of <paramref name="text"/>.</summary>
    /// <param name="text">The text, without surrounding XML whitespace. At most 256 characters.</param>
    /// <param name="result">The scanned number; <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the text starts with a number (see the remarks of the type); the suffix starts at
    /// <see cref="SuffixStart"/>. <see langword="false"/> for a longer text, a text without a digit, or a sign or point not followed by one.
    /// </returns>
    internal static bool TryScan(ReadOnlySpan<char> text, out DecimalText result)
    {
        result = default;
        if (text.Length > MaxTextLength)
        {
            return false;
        }

        int index = 0;
        bool negative = false;
        bool plus = false;
        if (text.Length > 0 && (text[0] == '-' || text[0] == '+'))
        {
            negative = text[0] == '-';
            plus = !negative;
            index = 1;
        }

        UInt128 integer = UInt128.Zero;
        bool integerOverflow = false;
        int integerDigits = 0;
        while (index < text.Length && OoxmlValues.IsAsciiDigit(text[index]))
        {
            var digit = (UInt128)(uint)(text[index] - '0');
            if (!integerOverflow)
            {
                if (integer > (UInt128.MaxValue - digit) / 10)
                {
                    integerOverflow = true;
                }
                else
                {
                    integer = (integer * 10) + digit;
                }
            }

            integerDigits++;
            index++;
        }

        bool point = false;
        UInt128 fraction = UInt128.Zero;
        int kept = 0;
        int fractionDigits = 0;
        bool sticky = false;
        if (index < text.Length && text[index] == '.')
        {
            point = true;
            index++;
            while (index < text.Length && OoxmlValues.IsAsciiDigit(text[index]))
            {
                int digit = text[index] - '0';
                if (kept < MaxKeptFractionDigits)
                {
                    fraction = (fraction * 10) + (uint)digit;
                    kept++;
                }
                else if (digit != 0)
                {
                    sticky = true;
                }

                fractionDigits++;
                index++;
            }
        }

        if (integerDigits + fractionDigits == 0)
        {
            return false;
        }

        result = new DecimalText(negative, plus, point, integerDigits, fractionDigits, index, integer, integerOverflow, fraction, kept, sticky);
        return true;
    }

    /// <summary>
    /// Computes <c>value × numerator / denominator</c> exactly and rounds it to an integer, ties away from zero (spec 04
    /// section 6.2, steps 4 and 5).
    /// </summary>
    /// <param name="numerator">The numerator of the unit factor, 1 to <see cref="MaxFactor"/> (for example 914,400 EMU per inch, or 1,000 units per percent).</param>
    /// <param name="denominator">The denominator of the unit factor, 1 to <see cref="MaxFactor"/>.</param>
    /// <returns>The rounded result, whether it is exact, and whether it overflowed <see cref="long"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A factor part is outside 1 to <see cref="MaxFactor"/>.</exception>
    internal ScaledDecimal Scale(long numerator, long denominator)
    {
        if (numerator < 1 || numerator > MaxFactor)
        {
            throw new ArgumentOutOfRangeException(nameof(numerator), numerator, "The numerator must be between 1 and 100,000,000.");
        }

        if (denominator < 1 || denominator > MaxFactor)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), denominator, "The denominator must be between 1 and 100,000,000.");
        }

        var n = (UInt128)(ulong)numerator;
        var d = (UInt128)(ulong)denominator;
        if (_integerOverflow || _integer > UInt128.MaxValue / n)
        {
            return Saturate();
        }

        // value = (integer + fraction / 10^k) * n / d. The integer part and the fraction part are scaled apart so that
        // every product stays below 2^128: fraction < 10^30 and n <= 10^8 give 10^38; the remainder terms stay below 10^38.
        UInt128 pow = s_powersOfTen[_keptFractionDigits];
        UInt128 whole = _integer * n;
        UInt128 scaledFraction = _fraction * n;
        UInt128 carry = scaledFraction / pow;
        UInt128 fractionRemainder = scaledFraction % pow;
        if (whole > UInt128.MaxValue - carry)
        {
            return Saturate();
        }

        UInt128 total = whole + carry;
        UInt128 quotient = total / d;
        UInt128 wholeRemainder = total % d;

        // The discarded part, wholeRemainder / d + fractionRemainder / (d * 10^k), as one fraction over d * 10^k.
        UInt128 remainder = (wholeRemainder * pow) + fractionRemainder;
        UInt128 divisor = d * pow;
        bool roundAway = remainder * 2 >= divisor;
        bool exact = remainder == UInt128.Zero && !_sticky;

        if (quotient > ulong.MaxValue)
        {
            return Saturate();
        }

        ulong magnitude = (ulong)quotient;
        if (roundAway)
        {
            if (magnitude == ulong.MaxValue)
            {
                return Saturate();
            }

            magnitude++;
        }

        if (IsNegative)
        {
            if (magnitude > (ulong)long.MaxValue + 1)
            {
                return Saturate();
            }

            return new ScaledDecimal((long)(0UL - magnitude), exact, false);
        }

        if (magnitude > long.MaxValue)
        {
            return Saturate();
        }

        return new ScaledDecimal((long)magnitude, exact, false);
    }

    private static UInt128[] CreatePowersOfTen()
    {
        var powers = new UInt128[MaxKeptFractionDigits + 1];
        UInt128 power = UInt128.One;
        for (int i = 0; i < powers.Length; i++)
        {
            powers[i] = power;
            power *= 10;
        }

        return powers;
    }

    private ScaledDecimal Saturate()
    {
        return new ScaledDecimal(IsNegative ? long.MinValue : long.MaxValue, false, true);
    }
}
