// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <content>
/// The short canonical forms that nearly every value of a file has: "12700000", "-5400000", "50%", "33.333%", "2.54cm" (NFR-CORE-001). A form that
/// is not read here goes through the general parser, which gives the same result for the forms that are.
/// </content>
public static partial class OoxmlValues
{
    // 10^18 - 1 fits into a long, whatever the digits are.
    private const int MaxPlainIntegerDigits = 18;

    // 10^12 times the largest factor of a unit (914,400) stays below 2^63.
    private const int MaxPlainDecimalDigits = 12;

    // Integers up to 2^53 and powers of ten up to 10^22 are doubles without an error, so that one division rounds once.
    private const long MaxExactDoubleInteger = 1L << 53;

    private static ReadOnlySpan<ulong> PowersOfTen =>
    [
        1, 10, 100, 1_000, 10_000, 100_000, 1_000_000, 10_000_000, 100_000_000, 1_000_000_000, 10_000_000_000, 100_000_000_000,
    ];

    private static ReadOnlySpan<double> ExactPowersOfTen =>
    [
        1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18,
    ];

    /// <summary>Reads a text that is an optional '-' and 1 to 18 digits, and nothing else.</summary>
    private static bool TryReadPlainInteger(ReadOnlySpan<char> text, out long value)
    {
        value = 0;
        int index = text.Length > 0 && text[0] == '-' ? 1 : 0;
        if ((uint)(text.Length - index - 1) >= MaxPlainIntegerDigits)
        {
            return false;
        }

        bool isNegative = index != 0;
        long magnitude = 0;
        for (; index < text.Length; index++)
        {
            uint digit = (uint)(text[index] - '0');
            if (digit > 9)
            {
                return false;
            }

            magnitude = (magnitude * 10) + digit;
        }

        value = isNegative ? -magnitude : magnitude;
        return true;
    }

    /// <summary>
    /// Reads an optional '-', digits, and a point with more digits or none, as the ECMA-376 patterns of measures and percentages have them, with at most
    /// 12 digits in all.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="digits">The digits as one number, without the point.</param>
    /// <param name="scale">The number of digits after the point.</param>
    /// <param name="suffixStart">Where the rest of the text begins, which is not looked at.</param>
    private static bool TryReadPlainDecimal(ReadOnlySpan<char> text, out ulong digits, out int scale, out int suffixStart)
    {
        digits = 0;
        scale = 0;
        int first = text.Length > 0 && text[0] == '-' ? 1 : 0;
        int index = first;
        int point = -1;
        for (; index < text.Length; index++)
        {
            uint digit = (uint)(text[index] - '0');
            if (digit <= 9)
            {
                if (index - first > MaxPlainDecimalDigits)
                {
                    suffixStart = 0;
                    return false;
                }

                digits = (digits * 10) + digit;
            }
            else if (text[index] == '.' && point < 0)
            {
                point = index;
            }
            else
            {
                break;
            }
        }

        suffixStart = index;
        if (point < 0)
        {
            return index > first && index - first <= MaxPlainDecimalDigits;
        }

        scale = index - point - 1;
        return point > first && scale > 0;
    }

    /// <summary>Multiplies what <see cref="TryReadPlainDecimal"/> read with a factor of at most 1,000,000 and rounds it, ties away from zero.</summary>
    private static ulong ScalePlainDecimal(ulong digits, int scale, ulong factor, out bool isExact)
    {
        ulong product = digits * factor;
        isExact = true;
        if (scale == 0)
        {
            return product;
        }

        ulong power = PowersOfTen[scale];
        ulong quotient = product / power;
        ulong remainder = product - (quotient * power);
        isExact = remainder == 0;
        return remainder * 2 >= power ? quotient + 1 : quotient;
    }

    /// <summary>Reads an optional '-' and up to 18 digits with a point or none, when the number is one division of two exact doubles.</summary>
    private static bool TryReadPlainDouble(ReadOnlySpan<char> text, out double value)
    {
        value = 0;
        int first = text.Length > 0 && text[0] == '-' ? 1 : 0;

        // 18 digits and a point.
        if ((uint)(text.Length - first - 1) > MaxPlainIntegerDigits)
        {
            return false;
        }

        long digits = 0;
        int point = -1;
        for (int i = first; i < text.Length; i++)
        {
            uint digit = (uint)(text[i] - '0');
            if (digit <= 9)
            {
                digits = (digits * 10) + digit;
            }
            else if (text[i] == '.' && point < 0)
            {
                point = i;
            }
            else
            {
                return false;
            }
        }

        int count = text.Length - first - (point < 0 ? 0 : 1);
        if ((uint)(count - 1) >= MaxPlainIntegerDigits || digits > MaxExactDoubleInteger)
        {
            return false;
        }

        double magnitude = point < 0 ? digits : digits / ExactPowersOfTen[text.Length - point - 1];
        value = first != 0 ? -magnitude : magnitude;
        return true;
    }
}
