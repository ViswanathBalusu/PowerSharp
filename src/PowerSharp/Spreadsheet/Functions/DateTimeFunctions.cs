// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 13 P1 date and time functions of spec 16 section 6.11.8 (FR-CHM-309): <c>DATE</c>, <c>TIME</c>, <c>YEAR</c>, <c>MONTH</c>, <c>DAY</c>,
/// <c>HOUR</c>, <c>MINUTE</c>, <c>SECOND</c>, <c>EDATE</c>, <c>EOMONTH</c>, <c>WEEKDAY</c>, <c>TODAY</c> and <c>NOW</c>. <see cref="Register"/> binds
/// them to <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// The functions work on serials of the workbook's date system (spec 16 section 6.14, <see cref="DateSerial"/>): in the 1900 system serial 0 is
/// 1900-01-00 and serial 60 is 1900-02-29, and <c>DATE</c>, <c>EDATE</c> and <c>EOMONTH</c> count February 1900 as 29 days long. Calendar parts are
/// taken from the whole day of a serial and never carry a time of day that rounds to 24:00 into the date; <c>HOUR</c>, <c>MINUTE</c> and
/// <c>SECOND</c> round the day fraction to the nearest second, half away from zero. <c>TODAY</c> and <c>NOW</c> read
/// <see cref="FunctionContext.Time"/> through <see cref="TimeProvider.GetLocalNow"/>, use the clock components of the local time, and are volatile
/// (<see cref="FunctionFlags.Volatile"/>).
/// </para>
/// <para>
/// Decisions where the spec is silent. <c>DATE</c> and the month functions accept month and day arguments up to 10^9 and 10^12 in size and give
/// <c>#NUM!</c> beyond them, which no date inside either date system can need; a month that rolls the year out of 1 to 9999 gives <c>#NUM!</c>, but a
/// month that rolls into a year before 1900 is allowed as long as the day argument brings the result back into the date system, so
/// <c>DATE(1900,0,31)</c> is serial 0. A year argument of 1900 or more is used as given. <c>WEEKDAY</c> truncates its return type, an empty return type
/// is 0 and so <c>#NUM!</c>. A <c>TODAY</c> or <c>NOW</c> result before the start of the date system is <c>#NUM!</c>. <c>EDATE</c> and
/// <c>EOMONTH</c> of serial 0 (1900-01-00) count it as day 0 of January 1900.
/// </para>
/// </remarks>
internal static class DateTimeFunctions
{
    private const int MaxYear = 9999;
    private const double MaxMonthArgument = 1e9;
    private const double MaxDayArgument = 1e12;
    private const long SecondsPerDay = 86_400;

    // The day numbers of DateOnly (day 0 is 0001-01-01) of the anchors of the two systems (spec 16 section 6.14.3).
    private static readonly int s_dayNumber18991230 = new DateOnly(1899, 12, 30).DayNumber;
    private static readonly int s_dayNumber18991231 = new DateOnly(1899, 12, 31).DayNumber;
    private static readonly int s_dayNumber19000301 = new DateOnly(1900, 3, 1).DayNumber;
    private static readonly int s_dayNumber19040101 = new DateOnly(1904, 1, 1).DayNumber;

    /// <summary>Binds the P1 date and time functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.Date, Date);
        bindings.Set(FormulaFunctionId.Time, Time);
        bindings.Set(FormulaFunctionId.Year, static call => DatePart(call, DatePartKind.Year));
        bindings.Set(FormulaFunctionId.Month, static call => DatePart(call, DatePartKind.Month));
        bindings.Set(FormulaFunctionId.Day, static call => DatePart(call, DatePartKind.Day));
        bindings.Set(FormulaFunctionId.Hour, static call => TimePart(call, 3_600L));
        bindings.Set(FormulaFunctionId.Minute, static call => TimePart(call, 60L));
        bindings.Set(FormulaFunctionId.Second, static call => TimePart(call, 1L));
        bindings.Set(FormulaFunctionId.EDate, static call => ShiftMonths(call, false));
        bindings.Set(FormulaFunctionId.EoMonth, static call => ShiftMonths(call, true));
        bindings.Set(FormulaFunctionId.Weekday, Weekday);
        bindings.Set(FormulaFunctionId.Today, static call => Clock(call, false));
        bindings.Set(FormulaFunctionId.Now, static call => Clock(call, true));
    }

    private enum DatePartKind
    {
        Year,
        Month,
        Day,
    }

    private static FormulaValue FromNumber(double value)
    {
        return FormulaValue.FromScalar(Coercion.NumberResult(value));
    }

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Calendar arithmetic on the serials of the two date systems.

    // The serial of a day, counted from its DateOnly day number. It is negative for the days before the start of the date system.
    private static long ToSerial(int dayNumber, DateSystem system)
    {
        if (system == DateSystem.Excel1904)
        {
            return dayNumber - s_dayNumber19040101;
        }

        // 1900-01-01 to 1900-02-28 count from 1899-12-31 and 1900-03-01 on from 1899-12-30 (the 1900-02-29 bug).
        return dayNumber >= s_dayNumber19000301 ? dayNumber - s_dayNumber18991230 : dayNumber - s_dayNumber18991231;
    }

    // The serial of the first day of a month of the Excel calendar, in which February 1900 has 29 days.
    private static long MonthStart(long year, int month, DateSystem system)
    {
        return ToSerial(new DateOnly((int)year, month, 1).DayNumber, system);
    }

    private static int DaysInMonth(long year, int month, DateSystem system)
    {
        return system == DateSystem.Excel1900 && year == 1900 && month == 2 ? 29 : DateTime.DaysInMonth((int)year, month);
    }

    private static bool IsInSystem(long serial, DateSystem system)
    {
        return serial >= 0 && serial < DateSerial.GetSerialLimit(system);
    }

    // Splits a month index (year x 12 + month - 1, any sign) into a year and a month 1 to 12; false when the year is outside 1 to 9999.
    private static bool TrySplitMonthIndex(long monthIndex, out long year, out int month)
    {
        year = Math.DivRem(monthIndex, 12L, out long remainder);
        if (remainder < 0)
        {
            remainder += 12;
            year--;
        }

        month = (int)remainder + 1;
        return year >= 1 && year <= MaxYear;
    }

    // The calendar parts of the whole day of a serial; false for a negative serial and one at or past the limit of the date system.
    private static bool TryGetDate(double serial, DateSystem system, out SerialDateParts parts)
    {
        return DateSerial.TryGetParts(Math.Floor(serial), system, out parts);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // DATE and TIME.

    private static FormulaValue Date(FunctionCall call)
    {
        CellValue year = call.Number(0);
        if (year.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(year);
        }

        CellValue month = call.Number(1);
        if (month.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(month);
        }

        CellValue day = call.Number(2);
        if (day.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(day);
        }

        double yearNumber = Math.Truncate(year.Number);
        double monthNumber = Math.Truncate(month.Number);
        double dayNumber = Math.Truncate(day.Number);
        if (yearNumber < 0d || yearNumber > MaxYear || Math.Abs(monthNumber) > MaxMonthArgument || Math.Abs(dayNumber) > MaxDayArgument)
        {
            return FromError(CellError.Num);
        }

        // A year from 0 to 1899 has 1900 added (spec 16 section 6.14.7, rule 1).
        long fullYear = (long)yearNumber;
        if (fullYear < 1900)
        {
            fullYear += 1900;
        }

        if (!TrySplitMonthIndex((fullYear * 12) + ((long)monthNumber - 1), out long rolledYear, out int rolledMonth))
        {
            return FromError(CellError.Num);
        }

        DateSystem system = call.Evaluator.DateSystem;
        long serial = MonthStart(rolledYear, rolledMonth, system) + ((long)dayNumber - 1);
        return IsInSystem(serial, system) ? FromNumber(serial) : FromError(CellError.Num);
    }

    private static FormulaValue Time(FunctionCall call)
    {
        double total = 0d;
        for (int i = 0; i < 3; i++)
        {
            CellValue part = call.Number(i);
            if (part.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(part);
            }

            double seconds = Math.Truncate(part.Number);
            total += i == 0 ? seconds * 3_600d : i == 1 ? seconds * 60d : seconds;
        }

        if (total < 0d)
        {
            return FromError(CellError.Num);
        }

        // The modulo of a double is exact, so a large total loses nothing before the division.
        return FromNumber(total % SecondsPerDay / SecondsPerDay);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The parts of a serial.

    private static FormulaValue DatePart(FunctionCall call, DatePartKind kind)
    {
        CellValue serial = call.Number(0);
        if (serial.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(serial);
        }

        if (!TryGetDate(serial.Number, call.Evaluator.DateSystem, out SerialDateParts parts))
        {
            return FromError(CellError.Num);
        }

        return FromNumber(kind switch
        {
            DatePartKind.Year => parts.Year,
            DatePartKind.Month => parts.Month,
            _ => parts.Day,
        });
    }

    // HOUR (3,600), MINUTE (60) and SECOND (1): the day fraction rounded to the nearest second, half away from zero; 24:00:00 is 0:00:00.
    private static FormulaValue TimePart(FunctionCall call, long secondsPerUnit)
    {
        CellValue serial = call.Number(0);
        if (serial.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(serial);
        }

        double value = serial.Number;
        if (!(value >= 0d && value < DateSerial.GetSerialLimit(call.Evaluator.DateSystem)))
        {
            return FromError(CellError.Num);
        }

        double fraction = value - Math.Floor(value);
        long secondOfDay = (long)Math.Round(fraction * SecondsPerDay, MidpointRounding.AwayFromZero) % SecondsPerDay;
        long result = secondsPerUnit switch
        {
            3_600L => secondOfDay / 3_600L,
            60L => secondOfDay / 60L % 60L,
            _ => secondOfDay % 60L,
        };
        return FromNumber(result);
    }

    private static FormulaValue Weekday(FunctionCall call)
    {
        CellValue serial = call.Number(0);
        if (serial.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(serial);
        }

        double returnType = 1d;
        if (call.ArgumentCount > 1)
        {
            CellValue type = call.Number(1);
            if (type.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(type);
            }

            returnType = Math.Truncate(type.Number);
        }

        // Sunday is 1 and Saturday is 7 (spec 16 section 6.14.5); the other return types renumber that.
        if (!DateSerial.TryGetWeekday(serial.Number, call.Evaluator.DateSystem, out int weekday))
        {
            return FromError(CellError.Num);
        }

        // For the types 11 to 17 the week starts on Monday to Sunday: the Sunday-based number of the first day of the week.
        int firstDay;
        switch (returnType)
        {
            case 1d:
                return FromNumber(weekday);
            case 2d:
                return FromNumber(((weekday + 5) % 7) + 1);
            case 3d:
                return FromNumber((weekday + 5) % 7);
            case >= 11d and <= 16d:
                firstDay = (int)returnType - 9;
                break;
            case 17d:
                firstDay = 1;
                break;
            default:
                return FromError(CellError.Num);
        }

        return FromNumber(((weekday - firstDay + 7) % 7) + 1);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // EDATE and EOMONTH.

    private static FormulaValue ShiftMonths(FunctionCall call, bool endOfMonth)
    {
        CellValue start = call.Number(0);
        if (start.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(start);
        }

        CellValue months = call.Number(1);
        if (months.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(months);
        }

        DateSystem system = call.Evaluator.DateSystem;
        double shift = Math.Truncate(months.Number);
        if (!TryGetDate(start.Number, system, out SerialDateParts parts) || Math.Abs(shift) > MaxMonthArgument)
        {
            return FromError(CellError.Num);
        }

        if (!TrySplitMonthIndex((parts.Year * 12L) + (parts.Month - 1) + (long)shift, out long year, out int month))
        {
            return FromError(CellError.Num);
        }

        // The day is kept and clipped to the length of the target month; the time of day is dropped (spec 16 section 6.14.7, rules 5 and 6).
        int length = DaysInMonth(year, month, system);
        int day = endOfMonth ? length : Math.Min(parts.Day, length);
        long serial = MonthStart(year, month, system) + (day - 1);
        return IsInSystem(serial, system) ? FromNumber(serial) : FromError(CellError.Num);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TODAY and NOW.

    private static FormulaValue Clock(FunctionCall call, bool withTime)
    {
        // The clock components of the local time, whatever its offset (constraint C7): no time-zone conversion beyond the provider's local zone.
        DateTime local = call.Context.Time.GetLocalNow().DateTime;
        DateSystem system = call.Evaluator.DateSystem;
        long day = ToSerial(DateOnly.FromDateTime(local).DayNumber, system);
        if (!IsInSystem(day, system))
        {
            return FromError(CellError.Num);
        }

        return FromNumber(withTime ? DateSerial.FromDateTime(local, system) : day);
    }
}
