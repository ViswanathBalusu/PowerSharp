// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>
/// Circled and East Asian counting (spec 11 section 6.3, FR-TXT-069): the circled digits of Unicode and the longhand East Asian
/// styles of W3C CSS Counter Styles Level 3 (<c>simp-chinese-informal</c>, <c>trad-chinese-informal</c>, <c>japanese-informal</c>).
/// </summary>
/// <remarks>Where PowerPoint leaves these styles is in <see cref="NumberingDeviations"/>.</remarks>
internal static class EastAsianCounters
{
    private const string Digits = "\u3007\u4E00\u4E8C\u4E09\u56DB\u4E94\u516D\u4E03\u516B\u4E5D";
    private const char ChineseZero = '\u96F6';
    private const char Ten = '\u5341';
    private const char Hundred = '\u767E';
    private const char Thousand = '\u5343';

    /// <summary>Writes a circled number of the <c>circleNumDbPlain</c> scheme up to <see cref="NumberingDeviations.CircledDigitLast"/>, then decimal.</summary>
    internal static int WriteCircled(Span<char> destination, int value)
    {
        int code = value > NumberingDeviations.CircledDigitLast ? 0 : value switch
        {
            <= 20 => 0x2460 + value - 1,
            <= 35 => 0x3251 + value - 21,
            <= 50 => 0x32B1 + value - 36,
            _ => 0,
        };
        return WriteSymbol(destination, value, code);
    }

    /// <summary>Writes a negative circled number: 1 to 20, then decimal.</summary>
    internal static int WriteCircledBlack(Span<char> destination, int value)
    {
        return WriteSymbol(destination, value, value <= 10 ? 0x2776 + value - 1 : value <= 20 ? 0x24EB + value - 11 : 0);
    }

    /// <summary>Writes a circled sans-serif number: 1 to 10, then decimal.</summary>
    internal static int WriteCircledSansSerif(Span<char> destination, int value)
    {
        return WriteSymbol(destination, value, value <= 10 ? 0x2780 + value - 1 : 0);
    }

    /// <summary>
    /// Writes <c>simp-chinese-informal</c>; <c>trad-chinese-informal</c> has the same characters for positive numbers. From
    /// <paramref name="positionalFrom"/> (at most 10000) on, one digit is written for each decimal place.
    /// </summary>
    internal static int WriteChinese(Span<char> destination, int value, int positionalFrom)
    {
        if (value >= positionalFrom)
        {
            return WritePositional(destination, value);
        }

        int length = 0;
        bool zero = false;
        for (int unit = 1000; unit > 0; unit /= 10)
        {
            int digit = value / unit % 10;
            if (digit == 0)
            {
                zero = length > 0;
                continue;
            }

            // A run of zeros inside the number is one zero sign; trailing zeros are not written.
            if (zero)
            {
                destination[length++] = ChineseZero;
                zero = false;
            }

            // 10 to 19 are written without the digit one before the ten.
            if (!(unit == 10 && value is >= 10 and <= 19))
            {
                destination[length++] = Digits[digit];
            }

            if (unit > 1)
            {
                destination[length++] = Marker(unit);
            }
        }

        return length;
    }

    /// <summary>
    /// Writes <c>japanese-informal</c>: additive, without the digit one before ten, hundred and thousand. From
    /// <paramref name="positionalFrom"/> (at most 10000) on, one digit is written for each decimal place.
    /// </summary>
    internal static int WriteJapanese(Span<char> destination, int value, int positionalFrom)
    {
        if (value >= positionalFrom)
        {
            return WritePositional(destination, value);
        }

        int length = 0;
        for (int unit = 1000; unit > 0; unit /= 10)
        {
            int digit = value / unit % 10;
            if (digit == 0)
            {
                continue;
            }

            if (digit > 1 || unit == 1)
            {
                destination[length++] = Digits[digit];
            }

            if (unit > 1)
            {
                destination[length++] = Marker(unit);
            }
        }

        return length;
    }

    private static char Marker(int unit)
    {
        return unit == 1000 ? Thousand : unit == 100 ? Hundred : Ten;
    }

    // One ideographic digit for each decimal digit, as cjk-decimal does.
    private static int WritePositional(Span<char> destination, int value)
    {
        int length = LatinCounters.WriteDecimal(destination, value);
        for (int i = 0; i < length; i++)
        {
            destination[i] = destination[i] == '0' ? NumberingDeviations.PositionalZero : Digits[destination[i] - '0'];
        }

        return length;
    }

    private static int WriteSymbol(Span<char> destination, int value, int code)
    {
        if (code == 0)
        {
            return LatinCounters.WriteDecimal(destination, value);
        }

        destination[0] = (char)code;
        return 1;
    }
}
