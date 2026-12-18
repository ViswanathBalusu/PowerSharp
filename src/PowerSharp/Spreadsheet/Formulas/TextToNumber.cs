// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// Text to number (spec 16 section 6.11.7), as arithmetic on text, <c>VALUE</c> and criteria use it. The rules are tried in order, each with the
/// separators, currency symbol, designators, month names and short date pattern of a <see cref="NumberFormatCulture"/>
/// (<see cref="ChartWorkbookOptions.FormatCulture"/>):
/// <list type="number">
/// <item>Leading and trailing U+0020 spaces are removed.</item>
/// <item>A number: an optional sign or enclosing parentheses (negative), an optional currency symbol before or after the digits, digits with group
/// separators only between groups of three, an optional decimal separator with digits, an optional exponent and an optional trailing <c>%</c>.</item>
/// <item>A time <c>h:mm</c>, <c>h:mm:ss</c> or <c>h:mm:ss.fff</c>, optionally followed by a space and an AM or PM designator: a fraction of a day.</item>
/// <item>A date: ISO 8601 <c>yyyy-mm-dd</c>, the short date pattern, <c>d mmm yyyy</c>, <c>d-mmm-yyyy</c> or <c>mmm d, yyyy</c> with full or
/// abbreviated month names, optionally followed by a space and a time: a serial of the date system.</item>
/// </list>
/// Anything else is not a number, which the caller turns into <c>#VALUE!</c>.
/// </summary>
/// <remarks>
/// <para>
/// Decisions where the section is silent. A number needs at least one digit, before or after the decimal separator, so <c>.5</c> and <c>5.</c>
/// are numbers. A currency symbol and a sign may not follow each other in the other order (<c>$-5</c> is not a number), and no space may separate
/// the currency symbol from the digits. Numbers are converted from their decimal digits with one correct rounding, the percent sign included
/// (<c>1.1%</c> is the binary64 value nearest to 0.011). A result that overflows binary64 is not a number. Negative zero gives zero.
/// </para>
/// <para>
/// Times: the hour has one or two digits and is at most 23, or from 0 to 12 with a designator (<c>12 AM</c> is midnight); minutes and seconds have
/// two digits and are at most 59; the fraction has one to three digits after <c>.</c>. Dates: days and months have one or two digits; a
/// <c>yyyy</c> year has four digits and a <c>yy</c> year in a short date pattern has two, read as 2000 to 2029 for 00 to 29 and 1930 to 1999
/// for 30 to 99. Month names and designators match whatever their letter case. In the 1900 date system <c>1900-02-29</c> is serial 60. A date
/// without a serial in the date system (before its first day) is not a number. A short date pattern with other tokens than <c>d</c>, <c>m</c>,
/// <c>y</c> and literals is not used.
/// </para>
/// </remarks>
internal static class TextToNumber
{
    private const int MillisecondsPerSecond = 1_000;
    private const int MaxExponentMagnitude = 100_000;
    private const int StackDigitsLimit = 256;

    // The fixed date forms of rule 4 in the token language of short date patterns: "mmm" matches a full or an abbreviated month name.
    private const string IsoForm = "yyyy-m-d";
    private const string DayMonthYearForm = "d mmm yyyy";
    private const string DashedForm = "d-mmm-yyyy";
    private const string MonthDayYearForm = "mmm d, yyyy";

    /// <summary>Converts text to a number by spec 16 section 6.11.7.</summary>
    /// <param name="text">The text.</param>
    /// <param name="culture">The culture whose separators, symbols, names and short date pattern are read.</param>
    /// <param name="system">The date system of a date.</param>
    /// <param name="value">The number, a fraction of a day for a time or a serial for a date; 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a number, a time or a date.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="culture"/> is <see langword="null"/>.</exception>
    internal static bool TryConvert(string text, NumberFormatCulture culture, DateSystem system, out double value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(culture);
        ReadOnlySpan<char> span = text.AsSpan().Trim(' ');
        value = 0d;
        if (span.IsEmpty)
        {
            return false;
        }

        return TryNumber(span, culture, out value)
            || TryTime(span, culture, out value)
            || TryDateAndTime(span, culture, system, out value);
    }

    private static bool TryNumber(ReadOnlySpan<char> span, NumberFormatCulture culture, out double value)
    {
        value = 0d;
        bool negative = false;
        if (span[0] == '(' && span.Length > 2 && span[^1] == ')')
        {
            negative = true;
            span = span[1..^1];
        }
        else if (span[0] is '+' or '-')
        {
            negative = span[0] == '-';
            span = span[1..];
        }

        string currency = culture.CurrencySymbol;
        bool hadCurrency = false;
        if (currency.Length > 0 && span.StartsWith(currency, StringComparison.Ordinal))
        {
            span = span[currency.Length..];
            hadCurrency = true;
        }

        bool percent = false;
        if (!span.IsEmpty && span[^1] == '%')
        {
            percent = true;
            span = span[..^1];
        }

        if (!hadCurrency && currency.Length > 0 && span.EndsWith(currency, StringComparison.Ordinal))
        {
            span = span[..^currency.Length];
        }

        return TryNumericCore(span, culture, negative, percent, out value);
    }

    // Digits with group separators between groups of three, a decimal separator with digits and an exponent, nothing else.
    private static bool TryNumericCore(ReadOnlySpan<char> span, NumberFormatCulture culture, bool negative, bool percent, out double value)
    {
        value = 0d;
        string group = culture.GroupSeparator;
        string point = culture.DecimalSeparator;
        Span<char> stackBuffer = stackalloc char[StackDigitsLimit];
        Span<char> digits = span.Length + 2 <= StackDigitsLimit ? stackBuffer : new char[span.Length + 2];
        int count = 0;
        int i = 0;

        int run = CountDigits(span, i);
        span.Slice(i, run).CopyTo(digits[count..]);
        count += run;
        i += run;
        int integerDigits = run;
        if (group.Length > 0 && run is > 0 and <= 3 && span[i..].StartsWith(group, StringComparison.Ordinal) && !IsDecimalAt(span, i, point))
        {
            while (i < span.Length && span[i..].StartsWith(group, StringComparison.Ordinal) && !IsDecimalAt(span, i, point))
            {
                int start = i + group.Length;
                if (CountDigits(span, start) != 3)
                {
                    return false;
                }

                span.Slice(start, 3).CopyTo(digits[count..]);
                count += 3;
                integerDigits += 3;
                i = start + 3;
            }
        }

        int fractionDigits = 0;
        if (point.Length > 0 && span[i..].StartsWith(point, StringComparison.Ordinal))
        {
            i += point.Length;
            fractionDigits = CountDigits(span, i);
            digits[count++] = '.';
            span.Slice(i, fractionDigits).CopyTo(digits[count..]);
            count += fractionDigits;
            i += fractionDigits;
        }

        if (integerDigits + fractionDigits == 0)
        {
            return false;
        }

        long exponent = 0;
        if (i < span.Length && span[i] is 'E' or 'e')
        {
            i++;
            bool exponentNegative = false;
            if (i < span.Length && span[i] is '+' or '-')
            {
                exponentNegative = span[i] == '-';
                i++;
            }

            int exponentDigits = CountDigits(span, i);
            if (exponentDigits == 0)
            {
                return false;
            }

            for (int k = 0; k < exponentDigits; k++)
            {
                exponent = Math.Min((exponent * 10) + (span[i + k] - '0'), MaxExponentMagnitude);
            }

            exponent = exponentNegative ? -exponent : exponent;
            i += exponentDigits;
        }

        if (i != span.Length)
        {
            return false;
        }

        if (percent)
        {
            exponent -= 2;
        }

        // The decimal digits and the exponent go to one correctly rounded conversion: "123.45" then "E-2".
        string invariant = exponent == 0
            ? new string(digits[..count])
            : string.Concat(digits[..count], "E", exponent.ToString(CultureInfo.InvariantCulture));
        if (!double.TryParse(invariant, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out double parsed)
            || !double.IsFinite(parsed))
        {
            return false;
        }

        value = parsed == 0d ? 0d : (negative ? -parsed : parsed);
        return true;
    }

    private static bool IsDecimalAt(ReadOnlySpan<char> span, int index, string point)
    {
        return point.Length > 0 && span[index..].StartsWith(point, StringComparison.Ordinal);
    }

    private static int CountDigits(ReadOnlySpan<char> span, int start)
    {
        int i = start;
        while (i < span.Length && char.IsAsciiDigit(span[i]))
        {
            i++;
        }

        return i - start;
    }

    // h:mm, h:mm:ss or h:mm:ss.fff, then optionally a space and a designator; the whole text.
    private static bool TryTime(ReadOnlySpan<char> span, NumberFormatCulture culture, out double value)
    {
        value = 0d;
        if (!TryTimeAt(span, culture, out int consumed, out double fraction) || consumed != span.Length)
        {
            return false;
        }

        value = fraction;
        return true;
    }

    private static bool TryTimeAt(ReadOnlySpan<char> span, NumberFormatCulture culture, out int consumed, out double fraction)
    {
        consumed = 0;
        fraction = 0d;
        int i = 0;
        int hourDigits = CountDigits(span, i);
        if (hourDigits is < 1 or > 2)
        {
            return false;
        }

        int hour = ReadNumber(span.Slice(i, hourDigits));
        i += hourDigits;
        if (!TryTwoDigitsAfter(span, ref i, ':', out int minute))
        {
            return false;
        }

        int second = 0;
        int millisecond = 0;
        if (i < span.Length && span[i] == ':')
        {
            if (!TryTwoDigitsAfter(span, ref i, ':', out second))
            {
                return false;
            }

            if (i < span.Length && span[i] == '.')
            {
                int fractionDigits = CountDigits(span, i + 1);
                if (fractionDigits is < 1 or > 3)
                {
                    return false;
                }

                millisecond = ReadNumber(span.Slice(i + 1, fractionDigits));
                for (int k = fractionDigits; k < 3; k++)
                {
                    millisecond *= 10;
                }

                i += 1 + fractionDigits;
            }
        }

        if (minute > 59 || second > 59)
        {
            return false;
        }

        int designator = MatchDesignator(span, i, culture, out int designatorLength);
        if (designator != 0)
        {
            if (hour > 12)
            {
                return false;
            }

            hour = (hour % 12) + (designator > 0 ? 12 : 0);
            i += designatorLength;
        }
        else if (hour > 23)
        {
            return false;
        }

        consumed = i;
        fraction = DateSerial.FromTimeOnly(new TimeOnly(hour, minute, second, millisecond));
        return true;
    }

    private static bool TryTwoDigitsAfter(ReadOnlySpan<char> span, ref int i, char separator, out int number)
    {
        number = 0;
        if (i >= span.Length || span[i] != separator || CountDigits(span, i + 1) != 2)
        {
            return false;
        }

        number = ReadNumber(span.Slice(i + 1, 2));
        i += 3;
        return true;
    }

    // A space and AM (-1) or PM (+1) at the index, or 0 when there is none.
    private static int MatchDesignator(ReadOnlySpan<char> span, int index, NumberFormatCulture culture, out int length)
    {
        length = 0;
        if (index >= span.Length || span[index] != ' ')
        {
            return 0;
        }

        ReadOnlySpan<char> rest = span[(index + 1)..];
        string am = culture.AMDesignator;
        string pm = culture.PMDesignator;
        bool isAm = am.Length > 0 && rest.StartsWith(am, StringComparison.OrdinalIgnoreCase);
        bool isPm = pm.Length > 0 && rest.StartsWith(pm, StringComparison.OrdinalIgnoreCase);
        if (isAm && (!isPm || am.Length >= pm.Length))
        {
            length = 1 + am.Length;
            return -1;
        }

        if (isPm)
        {
            length = 1 + pm.Length;
            return 1;
        }

        return 0;
    }

    private static bool TryDateAndTime(ReadOnlySpan<char> span, NumberFormatCulture culture, DateSystem system, out double value)
    {
        value = 0d;
        if (!TryDateAt(span, IsoForm, culture, out int consumed, out int year, out int month, out int day)
            && !TryDateAt(span, culture.ShortDatePattern, culture, out consumed, out year, out month, out day)
            && !TryDateAt(span, DayMonthYearForm, culture, out consumed, out year, out month, out day)
            && !TryDateAt(span, DashedForm, culture, out consumed, out year, out month, out day)
            && !TryDateAt(span, MonthDayYearForm, culture, out consumed, out year, out month, out day))
        {
            return false;
        }

        if (!TryGetSerial(year, month, day, system, out double serial))
        {
            return false;
        }

        if (consumed == span.Length)
        {
            value = serial;
            return true;
        }

        if (span[consumed] != ' ' || !TryTimeAt(span[(consumed + 1)..], culture, out int timeLength, out double fraction) || consumed + 1 + timeLength != span.Length)
        {
            return false;
        }

        value = serial + fraction;
        return true;
    }

    private static bool TryGetSerial(int year, int month, int day, DateSystem system, out double serial)
    {
        serial = 0d;
        if (month is < 1 or > 12 || year is < 1 or > 9999 || day < 1)
        {
            return false;
        }

        if (system == DateSystem.Excel1900 && year == 1900 && month == 2 && day == 29)
        {
            // The day that did not exist, kept by the 1900 system (spec 16 section 6.14.1).
            serial = 60d;
            return true;
        }

        if (day > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        var date = new DateOnly(year, month, day);
        DateOnly first = system == DateSystem.Excel1904 ? new DateOnly(1904, 1, 1) : new DateOnly(1900, 1, 1);
        if (date < first)
        {
            return false;
        }

        serial = DateSerial.FromDateOnly(date, system);
        return true;
    }

    /// <summary>
    /// Matches a date pattern against the start of the text. Tokens: <c>d</c> or <c>dd</c> (one or two digits), <c>m</c> or <c>mm</c> (one or two
    /// digits), <c>mmm</c> or longer (a full or abbreviated month name), <c>yyyy</c> (four digits), <c>yy</c> (two digits), quoted text and
    /// <c>\</c>-escaped characters, and any other character that is not a letter as a literal. A pattern without exactly one day, one month and one
    /// year, or with another letter, matches nothing.
    /// </summary>
    private static bool TryDateAt(ReadOnlySpan<char> span, string pattern, NumberFormatCulture culture, out int consumed, out int year, out int month, out int day)
    {
        consumed = 0;
        year = 0;
        month = 0;
        day = 0;
        bool sawYear = false;
        bool sawMonth = false;
        bool sawDay = false;
        int i = 0;
        int p = 0;
        while (p < pattern.Length)
        {
            char c = pattern[p];
            char lower = char.ToLowerInvariant(c);
            if (lower is 'd' or 'm' or 'y')
            {
                int letters = 1;
                while (p + letters < pattern.Length && char.ToLowerInvariant(pattern[p + letters]) == lower)
                {
                    letters++;
                }

                p += letters;
                bool matched;
                switch (lower)
                {
                    case 'd':
                        matched = !sawDay && letters <= 2 && TryDigits(span, ref i, 1, 2, out day);
                        sawDay = true;
                        break;
                    case 'm' when letters <= 2:
                        matched = !sawMonth && TryDigits(span, ref i, 1, 2, out month);
                        sawMonth = true;
                        break;
                    case 'm':
                        matched = !sawMonth && TryMonthName(span, ref i, culture, out month);
                        sawMonth = true;
                        break;
                    default:
                        matched = !sawYear && TryYear(span, ref i, letters, out year);
                        sawYear = true;
                        break;
                }

                if (!matched)
                {
                    return false;
                }

                continue;
            }

            if (char.IsLetter(c))
            {
                return false;
            }

            if (c == '"')
            {
                int close = pattern.IndexOf('"', p + 1);
                if (close < 0 || !span[i..].StartsWith(pattern.AsSpan(p + 1, close - p - 1), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                i += close - p - 1;
                p = close + 1;
                continue;
            }

            if (c == '\\' && p + 1 < pattern.Length)
            {
                p++;
                c = pattern[p];
            }

            if (i >= span.Length || span[i] != c)
            {
                return false;
            }

            i++;
            p++;
        }

        consumed = i;
        return sawYear && sawMonth && sawDay;
    }

    private static bool TryDigits(ReadOnlySpan<char> span, ref int i, int min, int max, out int number)
    {
        number = 0;
        int available = CountDigits(span, i);
        if (available < min || available > max)
        {
            return false;
        }

        number = ReadNumber(span.Slice(i, available));
        i += available;
        return true;
    }

    private static bool TryYear(ReadOnlySpan<char> span, ref int i, int letters, out int year)
    {
        year = 0;
        if (letters == 4)
        {
            return TryDigits(span, ref i, 4, 4, out year);
        }

        if (letters != 2 || !TryDigits(span, ref i, 2, 2, out int twoDigits))
        {
            return false;
        }

        year = twoDigits < 30 ? 2000 + twoDigits : 1900 + twoDigits;
        return true;
    }

    // The longest full or abbreviated month name of the culture at the index, whatever its letter case.
    private static bool TryMonthName(ReadOnlySpan<char> span, ref int i, NumberFormatCulture culture, out int month)
    {
        month = 0;
        int best = 0;
        ReadOnlySpan<char> rest = span[i..];
        for (int m = 0; m < 12; m++)
        {
            for (int form = 0; form < 2; form++)
            {
                string name = form == 0 ? culture.MonthNames[m] : culture.AbbreviatedMonthNames[m];
                if (name.Length > best && rest.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    best = name.Length;
                    month = m + 1;
                }
            }
        }

        if (best == 0)
        {
            return false;
        }

        i += best;
        return true;
    }

    private static int ReadNumber(ReadOnlySpan<char> digits)
    {
        int number = 0;
        foreach (char digit in digits)
        {
            number = (number * 10) + (digit - '0');
        }

        return number;
    }
}
