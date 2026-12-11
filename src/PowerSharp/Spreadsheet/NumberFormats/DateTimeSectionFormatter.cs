// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes a serial with a date and time section (spec 16 section 6.13.9, FR-CHM-365): years, months, days, hours, minutes,
/// seconds, fractional seconds, the 12-hour designators and the elapsed times <c>[h]</c>, <c>[m]</c> and <c>[s]</c>. The serial is
/// the 15-digit decimal of section 6.13.8 and is rounded, half away from zero, to the smallest unit the section shows (10^-k
/// seconds for k fractional-second digits, otherwise a second) with exact integer arithmetic; the carry runs into minutes,
/// hours and days. The calendar comes from <see cref="DateSerial"/> in the date system of the context. Names and designators
/// come from <see cref="NumberFormatCulture"/>. Nothing allocates and nothing reads the host culture or time zone.
/// </summary>
/// <remarks>
/// The locale tags <c>[$-407]</c> and <c>[$€-407]</c> select the month and day names and the AM and PM designators by LCID (<see cref="LocaleTags.NamesCulture"/>);
/// separators stay those of the context. The system tags <c>[$-F800]</c>, <c>[$-F400]</c>, <c>[$-x-sysdate]</c> and <c>[$-x-systime]</c> replace the rest of
/// their section with the long date or long time pattern of the context culture (spec 16 section 6.13.12, rule 6; <see cref="Resolve"/>).
/// A section with elapsed tokens and without calendar tokens accepts serials below 10^18; one with calendar tokens accepts only the
/// serials of the date system.
/// </remarks>
internal static class DateTimeSectionFormatter
{
    private const double ElapsedLimit = 1e18;
    private const int SecondsPerDay = 86_400;
    private const int MaxFractionDigits = 9;

    /// <summary>Tells whether a section holds a system date or time tag, which <see cref="Resolve"/> expands.</summary>
    /// <param name="section">The section.</param>
    /// <returns><see langword="true"/> for <c>[$-F800]</c>, <c>[$-F400]</c>, <c>[$-x-sysdate]</c> and <c>[$-x-systime]</c>.</returns>
    public static bool UsesSystemTag(NumberFormatSection section)
    {
        foreach (NumberFormatToken token in section.Tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Locale && token.Char != '\0')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Replaces the rest of a section, from its first system date or time tag, with the long date or long time pattern of the culture
    /// (section 6.13.12, rule 6). The tokens before the tag stay, so a literal or an LCID tag in front of it still applies. A section without
    /// a system tag is returned as it is.
    /// </summary>
    /// <param name="section">The date and time section.</param>
    /// <param name="culture">The culture of the context.</param>
    /// <returns>The section that formats the serial.</returns>
    public static NumberFormatSection Resolve(NumberFormatSection section, NumberFormatCulture culture)
    {
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
        for (int i = 0; i < tokens.Length; i++)
        {
            NumberFormatToken token = tokens[i];
            if (token.Kind != NumberFormatTokenKind.Locale || token.Char == '\0')
            {
                continue;
            }

            NumberFormatSection expansion = token.Char == LocaleTags.LongDateMarker ? culture.GetLongDateSection() : culture.GetLongTimeSection();
            if (i == 0)
            {
                return expansion;
            }

            ReadOnlySpan<NumberFormatToken> pattern = expansion.Tokens;
            var combined = new NumberFormatToken[i + pattern.Length];
            tokens[..i].CopyTo(combined);
            pattern.CopyTo(combined.AsSpan(i));
            return new NumberFormatSection(section.Text, combined, section.ColorNumber, section.Condition);
        }

        return section;
    }

    /// <summary>
    /// Tells whether the section can show a serial (section 6.13.9, step 1): the serial is 0 or more and below the limit of the date
    /// system. A section with elapsed tokens and no calendar tokens accepts any serial of 0 or more below 10^18.
    /// </summary>
    /// <param name="section">The date and time section.</param>
    /// <param name="serial">The serial, which is finite.</param>
    /// <param name="context">The context: the date system, and the culture whose long patterns the system tags expand to.</param>
    /// <returns><see langword="false"/> when the value shows as <c>General</c> with <c>Overflow</c> set.</returns>
    public static bool Accepts(NumberFormatSection section, double serial, NumberFormatContext context)
    {
        // The negated form rejects NaN; a negative zero compares as zero.
        if (!(serial >= 0))
        {
            return false;
        }

        var plan = Plan.Scan(Resolve(section, context.Culture));
        return plan.HasElapsed && !plan.HasCalendar ? serial < ElapsedLimit : serial < DateSerial.GetSerialLimit(context.DateSystem);
    }

    /// <summary>Writes a serial that <see cref="Accepts"/> has accepted.</summary>
    /// <param name="section">The date and time section.</param>
    /// <param name="serial">The serial.</param>
    /// <param name="context">The context: the date system and the culture.</param>
    /// <param name="writer">The destination.</param>
    public static void Write(NumberFormatSection section, double serial, NumberFormatContext context, ref CharWriter writer)
    {
        NumberFormatCulture culture = context.Culture;
        NumberFormatCulture names = LocaleTags.NamesCulture(section, culture);
        section = Resolve(section, culture);
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
        var plan = Plan.Scan(section);
        int digitsAfterPoint = plan.FractionDigits;
        UInt128 unit = DecimalMath.PowerOfTen(digitsAfterPoint);

        // Step 2: the serial in units of 10^-k second, rounded half away from zero on its 15-digit decimal expansion.
        UInt128 ticks = ToTicks(DecimalDigits.FromDouble(serial), digitsAfterPoint);
        UInt128 totalSeconds = ticks / unit;
        ulong fraction = (ulong)(ticks % unit);
        ulong day = (ulong)(totalSeconds / SecondsPerDay);
        int secondOfDay = (int)(totalSeconds % SecondsPerDay);

        // Step 3: the calendar day. A carry past the last day of the date system stays at the last instant of that day.
        int year = 0;
        int month = 0;
        int dayOfMonth = 0;
        int weekday = 0;
        if (plan.HasCalendar)
        {
            double limit = DateSerial.GetSerialLimit(context.DateSystem);
            if (day >= limit)
            {
                day = (ulong)limit - 1;
                secondOfDay = SecondsPerDay - 1;
                fraction = (ulong)unit - 1;
                totalSeconds = ((UInt128)day * SecondsPerDay) + (ulong)secondOfDay;
            }

            if (DateSerial.TryGetParts(day, context.DateSystem, out SerialDateParts parts))
            {
                year = parts.Year;
                month = parts.Month;
                dayOfMonth = parts.Day;
            }

            DateSerial.TryGetWeekday(day, context.DateSystem, out weekday);
        }

        bool twelveHour = section.Has12HourDesignator;
        for (int i = 0; i < tokens.Length; i++)
        {
            NumberFormatToken token = tokens[i];
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Year:
                    // y and yy are the two-digit year; yyy and longer the four-digit year.
                    if (token.Count <= 2)
                    {
                        WriteNumber(year % 100, 2, ref writer);
                    }
                    else
                    {
                        WriteNumber(year, 4, ref writer);
                    }

                    break;
                case NumberFormatTokenKind.Month:
                    WriteMonth(token.Count, month, plan.HasNumericDay, names, ref writer);
                    break;
                case NumberFormatTokenKind.Day:
                    WriteDay(token.Count, dayOfMonth, weekday, names, ref writer);
                    break;
                case NumberFormatTokenKind.Hour:
                    {
                        int hour = secondOfDay / 3600;
                        if (twelveHour)
                        {
                            hour %= 12;
                            hour = hour == 0 ? 12 : hour;
                        }

                        WriteNumber(hour, token.Count >= 2 ? 2 : 1, ref writer);
                        break;
                    }

                case NumberFormatTokenKind.Minute:
                    WriteNumber(secondOfDay / 60 % 60, token.Count >= 2 ? 2 : 1, ref writer);
                    break;
                case NumberFormatTokenKind.Second:
                    WriteNumber(secondOfDay % 60, token.Count >= 2 ? 2 : 1, ref writer);
                    break;
                case NumberFormatTokenKind.FractionalSeconds:
                    writer.Write(culture.DecimalSeparator);
                    WriteFraction(fraction, digitsAfterPoint, Math.Min(token.Count, MaxFractionDigits), ref writer);
                    break;
                case NumberFormatTokenKind.AmPm:
                    WriteDesignator(token, secondOfDay < 43_200, names, ref writer);
                    break;
                case NumberFormatTokenKind.Elapsed:
                    {
                        // [h], [m] and [s] show the total, truncated; the letter count is the least number of digits.
                        int seconds = token.Char == 'h' ? 3600 : token.Char == 'm' ? 60 : 1;
                        DecimalMath.WriteNumber(totalSeconds / (uint)seconds, token.Count, ref writer);
                        break;
                    }

                default:
                    NumericSectionFormatter.WriteLiteralToken(token, ref writer);
                    break;
            }
        }
    }

    /// <summary>
    /// The serial in units of 10^-<paramref name="fractionDigits"/> second: mantissa × 10^(exponent − 14) days × 86,400 × 10^k,
    /// rounded half away from zero (up, the serial is not negative).
    /// </summary>
    private static UInt128 ToTicks(DecimalDigits serial, int fractionDigits)
    {
        if (serial.IsZero)
        {
            return UInt128.Zero;
        }

        UInt128 scaled = (UInt128)serial.Mantissa * SecondsPerDay;
        int power = serial.Exponent - 14 + fractionDigits;
        if (power >= 0)
        {
            return scaled * DecimalMath.PowerOfTen(power);
        }

        int drop = -power;
        if (drop > DecimalMath.MaxPowerOfTen)
        {
            // The serial is below 10^-20 of a unit: it rounds to zero.
            return UInt128.Zero;
        }

        UInt128 divisor = DecimalMath.PowerOfTen(drop);
        return (scaled + (divisor / 2)) / divisor;
    }

    private static void WriteNumber(int value, int minimumDigits, ref CharWriter writer)
    {
        DecimalMath.WriteNumber((uint)value, minimumDigits, ref writer);
    }

    private static void WriteMonth(int letters, int month, bool numericDay, NumberFormatCulture culture, ref CharWriter writer)
    {
        switch (letters)
        {
            case 1:
            case 2:
                WriteNumber(month, letters, ref writer);
                break;
            case 3:
                writer.Write(culture.AbbreviatedMonthNames[month - 1]);
                break;
            case 5:
                {
                    // The first letter of the full name; a name that starts with a surrogate pair gives the pair.
                    string name = FullMonthName(culture, month, numericDay);
                    int length = name.Length > 1 && char.IsHighSurrogate(name[0]) ? 2 : Math.Min(1, name.Length);
                    writer.Write(name.AsSpan(0, length));
                    break;
                }

            default:
                writer.Write(FullMonthName(culture, month, numericDay));
                break;
        }
    }

    /// <summary>The full month name: the form of a date with a numeric day (the genitive of ru, pl, cs, uk and fi) in a section that has one, and the stand-alone name otherwise.</summary>
    private static string FullMonthName(NumberFormatCulture culture, int month, bool numericDay)
    {
        return numericDay && culture.GenitiveMonthNames is { } genitive ? genitive[month - 1] : culture.MonthNames[month - 1];
    }

    private static void WriteDay(int letters, int dayOfMonth, int weekday, NumberFormatCulture culture, ref CharWriter writer)
    {
        switch (letters)
        {
            case 1:
            case 2:
                WriteNumber(dayOfMonth, letters, ref writer);
                break;
            case 3:
                writer.Write(culture.AbbreviatedDayNames[weekday - 1]);
                break;
            default:
                writer.Write(culture.DayNames[weekday - 1]);
                break;
        }
    }

    /// <summary>Writes the fractional-second digits: the rounded fraction has <paramref name="available"/> digits and a token shows the first <paramref name="shown"/> of them.</summary>
    private static void WriteFraction(ulong fraction, int available, int shown, ref CharWriter writer)
    {
        Span<char> digits = stackalloc char[MaxFractionDigits];
        for (int i = available - 1; i >= 0; i--)
        {
            digits[i] = (char)('0' + (int)(fraction % 10));
            fraction /= 10;
        }

        for (int i = 0; i < Math.Min(shown, available); i++)
        {
            writer.Write(digits[i]);
        }
    }

    private static void WriteDesignator(NumberFormatToken token, bool morning, NumberFormatCulture culture, ref CharWriter writer)
    {
        bool lower = token.Char == 'a';
        if (token.Count == 1)
        {
            // A/P and a/p
            writer.Write(morning ? (lower ? 'a' : 'A') : (lower ? 'p' : 'P'));
        }
        else if (lower)
        {
            // am/pm
            writer.Write(morning ? "am" : "pm");
        }
        else
        {
            writer.Write(morning ? culture.AMDesignator : culture.PMDesignator);
        }
    }

    /// <summary>What a pass over the tokens of a section tells: the displayed precision and the parts it needs.</summary>
    private readonly struct Plan
    {
        private Plan(int fractionDigits, bool hasElapsed, bool hasCalendar, bool hasNumericDay)
        {
            FractionDigits = fractionDigits;
            HasElapsed = hasElapsed;
            HasCalendar = hasCalendar;
            HasNumericDay = hasNumericDay;
        }

        /// <summary>Gets the greatest number of fractional-second digits any token shows: the section is rounded to that unit.</summary>
        public int FractionDigits { get; }

        /// <summary>Gets a value indicating whether the section has an elapsed token.</summary>
        public bool HasElapsed { get; }

        /// <summary>Gets a value indicating whether the section has a day token of one or two letters (the day of the month as a number).</summary>
        public bool HasNumericDay { get; }

        /// <summary>Gets a value indicating whether the section has a year, month or day token, which needs the calendar day.</summary>
        public bool HasCalendar { get; }

        public static Plan Scan(NumberFormatSection section)
        {
            int fractionDigits = 0;
            bool hasElapsed = false;
            bool hasCalendar = false;
            bool hasNumericDay = false;
            foreach (NumberFormatToken token in section.Tokens)
            {
                switch (token.Kind)
                {
                    case NumberFormatTokenKind.FractionalSeconds:
                        fractionDigits = Math.Max(fractionDigits, Math.Min(token.Count, MaxFractionDigits));
                        break;
                    case NumberFormatTokenKind.Elapsed:
                        hasElapsed = true;
                        break;
                    case NumberFormatTokenKind.Day:
                        hasCalendar = true;
                        hasNumericDay |= token.Count <= 2;
                        break;
                    case NumberFormatTokenKind.Year:
                    case NumberFormatTokenKind.Month:
                        hasCalendar = true;
                        break;
                    default:
                        break;
                }
            }

            return new Plan(fractionDigits, hasElapsed, hasCalendar, hasNumericDay);
        }
    }
}
