// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Conversion between workbook serial numbers and calendar dates and times in the two date systems (spec 16 section 6.14).
/// The integer part of a serial counts days and the fractional part is the time of day. The 1900 system reproduces Excel,
/// including serial 0 (1900-01-00) and the non-existent 1900-02-29 (serial 60). No member reads the host time zone or culture:
/// a <see cref="DateTime"/> is converted through its clock components whatever its <see cref="DateTime.Kind"/>.
/// </summary>
public static class DateSerial
{
    private const int Limit1900 = 2_958_466;
    private const int Limit1904 = 2_957_004;
    private const int MillisecondsPerDay = 86_400_000;
    private const ulong TicksPerDay = 864_000_000_000UL;

    // The day numbers of DateOnly (day 0 is 0001-01-01) of the anchors of the two systems.
    private static readonly int s_dayNumber18991230 = new DateOnly(1899, 12, 30).DayNumber;
    private static readonly int s_dayNumber18991231 = new DateOnly(1899, 12, 31).DayNumber;
    private static readonly int s_dayNumber19000301 = new DateOnly(1900, 3, 1).DayNumber;
    private static readonly int s_dayNumber19040101 = new DateOnly(1904, 1, 1).DayNumber;

    /// <summary>Converts a date and time to a serial number, using its clock components without any time-zone conversion.</summary>
    /// <param name="value">The date and time. Its <see cref="DateTime.Kind"/> is ignored.</param>
    /// <param name="system">The date system of the serial.</param>
    /// <returns>The serial number. The time of day is the nearest binary64 value to ticks divided by 864,000,000,000.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The date has no serial in <paramref name="system"/>, or <paramref name="system"/> is not defined.</exception>
    public static double FromDateTime(DateTime value, DateSystem system)
    {
        int day = GetDaySerialOrThrow(DateOnly.FromDateTime(value).DayNumber, system, nameof(value));
        ulong ticks = (ulong)value.TimeOfDay.Ticks;
        double serial = RatioToDouble(((ulong)day * TicksPerDay) + ticks, TicksPerDay);

        // The last tick of 9999-12-31 is nearer to the limit than to any smaller binary64 value. The date has a serial, so
        // the result stays the largest value below the limit instead of becoming an invalid serial.
        double limit = GetSerialLimit(system);
        return serial >= limit ? Math.BitDecrement(limit) : serial;
    }

    /// <summary>Converts a date to a serial number with no time of day.</summary>
    /// <param name="value">The date.</param>
    /// <param name="system">The date system of the serial.</param>
    /// <returns>The whole-number serial.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The date has no serial in <paramref name="system"/>, or <paramref name="system"/> is not defined.</exception>
    public static double FromDateOnly(DateOnly value, DateSystem system)
    {
        return GetDaySerialOrThrow(value.DayNumber, system, nameof(value));
    }

    /// <summary>Converts a time of day to its fraction of a day.</summary>
    /// <param name="value">The time of day.</param>
    /// <returns>A value in [0, 1): ticks divided by 864,000,000,000, rounded to the nearest binary64 value.</returns>
    public static double FromTimeOnly(TimeOnly value)
    {
        return RatioToDouble((ulong)value.Ticks, TicksPerDay);
    }

    /// <summary>Converts a serial number to a date and time.</summary>
    /// <param name="serial">The serial number.</param>
    /// <param name="system">The date system of the serial.</param>
    /// <param name="value">The date and time, with kind <see cref="DateTimeKind.Unspecified"/>, rounded to the millisecond; default when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> for a serial that is negative, not finite or at or above <see cref="GetSerialLimit(DateSystem)"/>, and in the 1900 system for 1900-01-00 and 1900-02-29, which have no .NET date.</returns>
    public static bool TryToDateTime(double serial, DateSystem system, out DateTime value)
    {
        value = default;
        if (!TrySplit(serial, system, out int day, out int milliseconds) || IsFictitious(day, system))
        {
            return false;
        }

        DateOnly date = ToDateOnly(day, system);
        value = new DateTime(date.Year, date.Month, date.Day, 0, 0, 0, DateTimeKind.Unspecified).AddMilliseconds(milliseconds);
        return true;
    }

    /// <summary>Converts a serial number to a date, ignoring the time of day.</summary>
    /// <param name="serial">The serial number.</param>
    /// <param name="system">The date system of the serial.</param>
    /// <param name="value">The date, or default when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> for an invalid serial and, in the 1900 system, for the two days without a .NET date.</returns>
    public static bool TryToDateOnly(double serial, DateSystem system, out DateOnly value)
    {
        value = default;
        if (!IsValidSerial(serial, system))
        {
            return false;
        }

        int day = (int)Math.Floor(serial);
        if (IsFictitious(day, system))
        {
            return false;
        }

        value = ToDateOnly(day, system);
        return true;
    }

    /// <summary>
    /// Splits a serial number into calendar and time parts. Unlike <see cref="TryToDateTime(double, DateSystem, out DateTime)"/>,
    /// it also describes 1900-01-00 and 1900-02-29, which formatting and the date functions need.
    /// </summary>
    /// <param name="serial">The serial number.</param>
    /// <param name="system">The date system of the serial.</param>
    /// <param name="parts">The parts. The time of day is rounded to the millisecond, half away from zero, and a result of 24 hours advances the date.</param>
    /// <returns><see langword="false"/> for a serial that is negative, not finite or at or above <see cref="GetSerialLimit(DateSystem)"/>.</returns>
    public static bool TryGetParts(double serial, DateSystem system, out SerialDateParts parts)
    {
        parts = default;
        if (!TrySplit(serial, system, out int day, out int milliseconds))
        {
            return false;
        }

        int year;
        int month;
        int dayOfMonth;
        if (system == DateSystem.Excel1900 && day == 0)
        {
            year = 1900;
            month = 1;
            dayOfMonth = 0;
        }
        else if (system == DateSystem.Excel1900 && day == 60)
        {
            year = 1900;
            month = 2;
            dayOfMonth = 29;
        }
        else
        {
            DateOnly date = ToDateOnly(day, system);
            year = date.Year;
            month = date.Month;
            dayOfMonth = date.Day;
        }

        parts = new SerialDateParts(
            year,
            month,
            dayOfMonth,
            milliseconds / 3_600_000,
            (milliseconds / 60_000) % 60,
            (milliseconds / 1000) % 60,
            milliseconds % 1000);
        return true;
    }

    /// <summary>Gets the exclusive upper limit of the serials of a date system.</summary>
    /// <param name="system">The date system.</param>
    /// <returns>2,958,466 for <see cref="DateSystem.Excel1900"/> (serial 2,958,465 is 9999-12-31) and 2,957,004 for <see cref="DateSystem.Excel1904"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="system"/> is not defined.</exception>
    public static double GetSerialLimit(DateSystem system)
    {
        return system switch
        {
            DateSystem.Excel1900 => Limit1900,
            DateSystem.Excel1904 => Limit1904,
            _ => throw new ArgumentOutOfRangeException(nameof(system), system, "The date system is not defined."),
        };
    }

    /// <summary>
    /// Gets the weekday number of a serial as Excel numbers it, Sunday as 1 to Saturday as 7 (spec 16 section 6.14.5). The
    /// calculation takes the integer part of the serial. For the 1900 system it reproduces Excel's calendar, in which every date
    /// before 1900-03-01 is one weekday off from the real calendar.
    /// </summary>
    /// <param name="serial">The serial number.</param>
    /// <param name="system">The date system of the serial.</param>
    /// <param name="weekday">The weekday number, 1 to 7, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> for a serial that is negative, not finite or at or above the limit of the date system.</returns>
    internal static bool TryGetWeekday(double serial, DateSystem system, out int weekday)
    {
        weekday = 0;
        if (!IsValidSerial(serial, system))
        {
            return false;
        }

        int day = (int)Math.Floor(serial);
        int serial1900 = system == DateSystem.Excel1904 ? day + 1462 : day;
        weekday = ((serial1900 + 6) % 7) + 1;
        return true;
    }

    private static bool IsValidSerial(double serial, DateSystem system)
    {
        double limit = system switch
        {
            DateSystem.Excel1900 => Limit1900,
            DateSystem.Excel1904 => Limit1904,
            _ => double.NaN,
        };

        // The negated comparisons reject NaN, and a negative zero compares as zero.
        return serial >= 0 && serial < limit;
    }

    private static bool IsFictitious(int day, DateSystem system)
    {
        return system == DateSystem.Excel1900 && (day == 0 || day == 60);
    }

    /// <summary>
    /// Splits a serial into its whole day and the milliseconds of the day, carrying 24 hours into the day. A carry past the
    /// last day of the date system stays at 23:59:59.999 of that day, so every serial below the limit has parts.
    /// </summary>
    private static bool TrySplit(double serial, DateSystem system, out int day, out int milliseconds)
    {
        day = 0;
        milliseconds = 0;
        if (!IsValidSerial(serial, system))
        {
            return false;
        }

        double whole = Math.Floor(serial);
        double fraction = serial - whole;
        long millis = (long)Math.Round(fraction * MillisecondsPerDay, MidpointRounding.AwayFromZero);
        if (millis >= MillisecondsPerDay)
        {
            whole += 1;
            millis = 0;
        }

        if (whole >= GetSerialLimit(system))
        {
            // The last instant below the limit that rounds up to 24:00 stays on the last day, as 23:59:59.999.
            whole = GetSerialLimit(system) - 1;
            millis = MillisecondsPerDay - 1;
        }

        day = (int)whole;
        milliseconds = (int)millis;
        return true;
    }

    private static DateOnly ToDateOnly(int day, DateSystem system)
    {
        if (system == DateSystem.Excel1904)
        {
            return DateOnly.FromDayNumber(s_dayNumber19040101 + day);
        }

        // 1 to 59 count from 1899-12-31. From 61 the missing 1900-02-29 is behind us, so the count starts one day earlier.
        return day < 60
            ? DateOnly.FromDayNumber(s_dayNumber18991231 + day)
            : DateOnly.FromDayNumber(s_dayNumber18991230 + day);
    }

    private static int GetDaySerialOrThrow(int dayNumber, DateSystem system, string parameterName)
    {
        int serial;
        switch (system)
        {
            case DateSystem.Excel1900:
                // 1900-01-01 to 1900-02-28 count from 1899-12-31 and 1900-03-01 on from 1899-12-30 (the 1900-02-29 bug).
                if (dayNumber >= s_dayNumber19000301)
                {
                    serial = dayNumber - s_dayNumber18991230;
                }
                else
                {
                    serial = dayNumber - s_dayNumber18991231;
                    if (serial < 1)
                    {
                        throw new ArgumentOutOfRangeException(parameterName, "The date is before 1900-01-01, which has no serial in the 1900 date system.");
                    }
                }

                break;
            case DateSystem.Excel1904:
                serial = dayNumber - s_dayNumber19040101;
                if (serial < 0)
                {
                    throw new ArgumentOutOfRangeException(parameterName, "The date is before 1904-01-01, which has no serial in the 1904 date system.");
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(system), system, "The date system is not defined.");
        }

        return serial;
    }

    /// <summary>
    /// Divides two integers and rounds the exact quotient to the nearest binary64 value (ties to even), with integer
    /// arithmetic only, so the result does not depend on a double rounding of the numerator.
    /// </summary>
    private static double RatioToDouble(ulong numerator, ulong denominator)
    {
        if (numerator == 0)
        {
            return 0;
        }

        if (numerator % denominator == 0)
        {
            return numerator / denominator;
        }

        UInt128 min = UInt128.One << 52;
        UInt128 max = UInt128.One << 53;
        int shift = 52 - (BitLength(numerator) - BitLength(denominator));
        UInt128 quotient;
        UInt128 remainder;
        UInt128 divisor;
        while (true)
        {
            UInt128 dividend = numerator;
            divisor = denominator;
            if (shift >= 0)
            {
                dividend <<= shift;
            }
            else
            {
                divisor <<= -shift;
            }

            quotient = dividend / divisor;
            remainder = dividend % divisor;
            if (quotient >= max)
            {
                shift--;
            }
            else if (quotient < min)
            {
                shift++;
            }
            else
            {
                break;
            }
        }

        UInt128 twice = remainder << 1;
        if (twice > divisor || (twice == divisor && (quotient & UInt128.One) == UInt128.One))
        {
            quotient++;
        }

        return Math.ScaleB((double)quotient, -shift);
    }

    private static int BitLength(ulong value)
    {
        return 64 - BitOperations.LeadingZeroCount(value);
    }
}
