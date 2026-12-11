// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    private const long MaxDateTimeTicks = 3_155_378_975_999_999_999;

    private const int MaxOffsetMinutes = 14 * 60;

    /// <summary>
    /// Parses a <c>dcterms:W3CDTF</c> date-time, the value of <c>dcterms:created</c> and <c>dcterms:modified</c>
    /// (FR-CORE-282, SR-CORE-047). The result keeps the precision, whether a time zone designator was present, whether it
    /// was "Z" and the number of fraction digits, so that <see cref="W3cDateTime.TryFormat(Span{char}, out int)"/> writes the text back unchanged.
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description>
    /// <see cref="ValueParseStatus.Ok"/>: "YYYY", "YYYY-MM", "YYYY-MM-DD", "YYYY-MM-DDThh:mm", "YYYY-MM-DDThh:mm:ss" or
    /// "YYYY-MM-DDThh:mm:ss.s" (one or more digits), each optionally followed by "Z" or "+hh:mm" or "-hh:mm". The time zone
    /// designator is optional (XML Schema <c>dateTime</c> allows a floating time) and is accepted after date-only forms as XML Schema
    /// <c>gYear</c>, <c>gYearMonth</c> and <c>date</c> allow. The year has four digits and is 0001 or later; the day exists in its month;
    /// the hour is 00 to 23, the minute and second 00 to 59 (no leap second, no 24:00); the offset is at most 14:00 and
    /// must be representable, so that the UTC instant lies between 0001-01-01 and 9999-12-31.
    /// </description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/> (PS0413): more than seven fraction digits with a non-zero digit beyond the seventh; the value is rounded to 100 ns, ties away from zero.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0416): anything else, including lowercase "t" and "z", a space instead of "T", a missing leading zero, a missing time zone minute, and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<W3cDateTime> ParseW3cDateTime(ReadOnlySpan<char> s)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<W3cDateTime>.Invalid(ValueDiagnosticCodes.InvalidDateTime);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<W3cDateTime>.Empty();
        }

        if (!TryScanW3cDateTime(text, out W3cScan scan))
        {
            return ValueParseResult<W3cDateTime>.Invalid(ValueDiagnosticCodes.InvalidDateTime);
        }

        long localTicks = new DateTime(scan.Year, scan.Month, scan.Day, scan.Hour, scan.Minute, scan.Second).Ticks + scan.FractionTicks;
        long offsetTicks = scan.OffsetMinutes * TimeSpan.TicksPerMinute;
        if (localTicks > MaxDateTimeTicks || localTicks - offsetTicks < 0 || localTicks - offsetTicks > MaxDateTimeTicks)
        {
            return ValueParseResult<W3cDateTime>.Invalid(ValueDiagnosticCodes.InvalidDateTime);
        }

        var value = new W3cDateTime(new DateTimeOffset(localTicks, new TimeSpan(offsetTicks)), scan.Precision, scan.HasOffset)
        {
            FractionDigits = scan.FractionDigits,
            IsZulu = scan.IsZulu,
        };
        return scan.Rounded
            ? new ValueParseResult<W3cDateTime>(value, ValueParseStatus.Rounded, ValueDiagnosticCodes.PrecisionReduced)
            : ValueParseResult<W3cDateTime>.Ok(value);
    }

    private static bool TryScanW3cDateTime(ReadOnlySpan<char> text, out W3cScan scan)
    {
        scan = default;
        scan.Month = 1;
        scan.Day = 1;
        int pos = 0;
        if (!TryReadDigits(text, ref pos, 4, out int year) || year < 1)
        {
            return false;
        }

        scan.Year = year;
        scan.Precision = W3cPrecision.Year;
        if (!AtEndOrDateOffset(text, pos))
        {
            if (text[pos] != '-')
            {
                return false;
            }

            pos++;
            if (!TryReadDigits(text, ref pos, 2, out int month) || month < 1 || month > 12)
            {
                return false;
            }

            scan.Month = month;
            scan.Precision = W3cPrecision.YearMonth;
            if (!AtEndOrDateOffset(text, pos))
            {
                if (text[pos] != '-')
                {
                    return false;
                }

                pos++;
                if (!TryReadDigits(text, ref pos, 2, out int day) || day < 1 || day > DateTime.DaysInMonth(year, month))
                {
                    return false;
                }

                scan.Day = day;
                scan.Precision = W3cPrecision.Date;
                if (!AtEndOrDateOffset(text, pos) && !TryScanTime(text, ref pos, ref scan))
                {
                    return false;
                }
            }
        }

        if (pos == text.Length)
        {
            return true;
        }

        return TryScanOffset(text, pos, ref scan);
    }

    private static bool TryScanTime(ReadOnlySpan<char> text, ref int pos, ref W3cScan scan)
    {
        if (text[pos] != 'T')
        {
            return false;
        }

        pos++;
        if (!TryReadDigits(text, ref pos, 2, out int hour) || hour > 23 || pos >= text.Length || text[pos] != ':')
        {
            return false;
        }

        pos++;
        if (!TryReadDigits(text, ref pos, 2, out int minute) || minute > 59)
        {
            return false;
        }

        scan.Hour = hour;
        scan.Minute = minute;
        scan.Precision = W3cPrecision.Minutes;
        if (pos >= text.Length || text[pos] != ':')
        {
            return true;
        }

        pos++;
        if (!TryReadDigits(text, ref pos, 2, out int second) || second > 59)
        {
            return false;
        }

        scan.Second = second;
        scan.Precision = W3cPrecision.Seconds;
        if (pos >= text.Length || text[pos] != '.')
        {
            return true;
        }

        pos++;
        int digitsStart = pos;
        while (pos < text.Length && char.IsAsciiDigit(text[pos]))
        {
            pos++;
        }

        int digitCount = pos - digitsStart;
        if (digitCount == 0)
        {
            return false;
        }

        long ticks = 0;
        for (int i = 0; i < 7; i++)
        {
            ticks = (ticks * 10) + (i < digitCount ? text[digitsStart + i] - '0' : 0);
        }

        if (digitCount > 7)
        {
            bool anyDropped = false;
            for (int i = 7; i < digitCount; i++)
            {
                anyDropped |= text[digitsStart + i] != '0';
            }

            if (anyDropped)
            {
                scan.Rounded = true;
                if (text[digitsStart + 7] >= '5')
                {
                    ticks++;
                }
            }
        }

        scan.FractionTicks = ticks;
        scan.FractionDigits = digitCount;
        scan.Precision = W3cPrecision.FractionalSeconds;
        return true;
    }

    private static bool TryScanOffset(ReadOnlySpan<char> text, int pos, ref W3cScan scan)
    {
        if (text[pos] == 'Z')
        {
            if (pos + 1 != text.Length)
            {
                return false;
            }

            scan.HasOffset = true;
            scan.IsZulu = true;
            return true;
        }

        char sign = text[pos];
        if (sign != '+' && sign != '-')
        {
            return false;
        }

        pos++;
        if (!TryReadDigits(text, ref pos, 2, out int hours) || pos >= text.Length || text[pos] != ':')
        {
            return false;
        }

        pos++;
        if (!TryReadDigits(text, ref pos, 2, out int minutes) || pos != text.Length || minutes > 59)
        {
            return false;
        }

        int total = (hours * 60) + minutes;
        if (total > MaxOffsetMinutes)
        {
            return false;
        }

        scan.HasOffset = true;
        scan.OffsetMinutes = sign == '-' ? -total : total;
        return true;
    }

    // After a date part: the end of the text, or the start of a time zone designator. A '-' starts a designator only
    // when it is followed by "hh:", because a month or day is never followed by a colon.
    private static bool AtEndOrDateOffset(ReadOnlySpan<char> text, int pos)
    {
        if (pos >= text.Length)
        {
            return true;
        }

        char c = text[pos];
        return c == 'Z' || c == '+' || (c == '-' && pos + 3 < text.Length && text[pos + 3] == ':');
    }

    private static bool TryReadDigits(ReadOnlySpan<char> text, ref int pos, int count, out int value)
    {
        value = 0;
        if (pos + count > text.Length)
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            char c = text[pos + i];
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            value = (value * 10) + (c - '0');
        }

        pos += count;
        return true;
    }

    private struct W3cScan
    {
        public int Year;
        public int Month;
        public int Day;
        public int Hour;
        public int Minute;
        public int Second;
        public long FractionTicks;
        public int FractionDigits;
        public int OffsetMinutes;
        public W3cPrecision Precision;
        public bool HasOffset;
        public bool IsZulu;
        public bool Rounded;
    }
}
