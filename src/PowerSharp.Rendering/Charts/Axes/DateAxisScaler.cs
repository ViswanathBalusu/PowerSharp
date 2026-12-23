// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The scale of a date axis (spec 17 section 6.3.6). Dates are serial numbers of the date system of the chart.</summary>
internal static class DateAxisScaler
{
    private const double DaysPerYear = 365.25;

    /// <summary>Gets a value indicating whether a category axis is laid out as a date axis (FR-CHR-043).</summary>
    /// <param name="auto">Whether the axis takes its kind from its categories (<c>c:auto</c>).</param>
    /// <param name="categoryCount">The number of categories.</param>
    /// <param name="allDates">Whether every category is a date.</param>
    internal static bool IsDateAxis(bool auto, int categoryCount, bool allDates)
    {
        return auto && allDates && categoryCount > 0;
    }

    /// <summary>Scales an axis.</summary>
    /// <param name="dates">The dates of the categories, in any order. NaN is a blank.</param>
    /// <param name="options">What the chart fixes.</param>
    /// <param name="extent">The room of the axis.</param>
    /// <param name="calendar">The date system.</param>
    /// <param name="parameters">The constants.</param>
    /// <param name="trace">Gets what led to the scale, or <see langword="null"/>.</param>
    internal static AxisScale Scale(ReadOnlySpan<double> dates, AxisScaleOptions options, AxisExtent extent, DateSerialCalendar calendar, AxisScalingParameters parameters, AxisScaleTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(parameters);
        int[] days = DistinctDays(dates, calendar);
        TimeUnit baseUnit = options.BaseTimeUnit ?? BaseUnitOf(days, options, parameters);
        double? fixedMinimum = options.HasInconsistentBounds ? null : options.Minimum;
        double? fixedMaximum = options.HasInconsistentBounds ? null : options.Maximum;
        int first = calendar.Truncate(fixedMinimum ?? (days.Length > 0 ? days[0] : 1), baseUnit);
        int last = calendar.Truncate(fixedMaximum ?? (days.Length > 0 ? days[^1] : first), baseUnit);
        if (last < first)
        {
            first = fixedMinimum is null ? last : first;
            last = first;
        }

        (int major, TimeUnit majorUnit) = options.MajorUnit is >= 1 and <= int.MaxValue
            ? ((int)options.MajorUnit.Value, Coarser(options.MajorTimeUnit ?? baseUnit, baseUnit))
            : AutomaticMajor(first, last, baseUnit, extent, calendar, parameters);
        if (trace is not null)
        {
            // Labels that do not fit side by side are rotated, and as many of them have room.
            trace.Data = days.Length > 0 ? new DataRange(days[0], days[^1]) : null;
            trace.LabelExtent = parameters.MinDateSpacingEm * extent.FontSize;
            trace.Budget = GetMostLabels(extent, parameters);
            trace.RawStep = (last - first) / trace.Budget;
        }

        bool hasMinor = options.MinorUnit is >= 1 and <= int.MaxValue;
        return new AxisScale(first, last, major, hasMinor ? Math.Floor(options.MinorUnit!.Value) : 1)
        {
            IsReversed = options.IsReversed,
            BaseTimeUnit = baseUnit,
            MajorTimeUnit = majorUnit,
            MinorTimeUnit = hasMinor ? Coarser(options.MinorTimeUnit ?? baseUnit, baseUnit) : majorUnit,
            DisplayUnitDivisor = options.DisplayUnitDivisor,
            MinimumIsAuto = fixedMinimum is null,
            MaximumIsAuto = fixedMaximum is null,
            MajorUnitIsAuto = options.MajorUnit is not (>= 1 and <= int.MaxValue),
            MinorUnitIsAuto = !hasMinor,
        };
    }

    /// <summary>Gets the dates of the major ticks.</summary>
    internal static double[] MajorTicks(AxisScale scale, DateSerialCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return Ticks(scale, (int)scale.MajorUnit, scale.MajorTimeUnit ?? TimeUnit.Days, calendar);
    }

    /// <summary>Gets the dates of the minor ticks, which include those of the major ones.</summary>
    internal static double[] MinorTicks(AxisScale scale, DateSerialCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return Ticks(scale, (int)scale.MinorUnit, scale.MinorTimeUnit ?? TimeUnit.Days, calendar);
    }

    /// <summary>Gets the number of slots of the axis, each one base unit wide.</summary>
    internal static int SlotCount(AxisScale scale, DateSerialCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return SlotOf(scale.Maximum, scale, calendar) + 1;
    }

    /// <summary>Gets the 0-based slot of a date; dates of one base unit share it. It is negative, or beyond the last slot, for a date outside the bounds.</summary>
    internal static int SlotOf(double date, AxisScale scale, DateSerialCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(scale);
        TimeUnit unit = scale.BaseTimeUnit ?? TimeUnit.Days;
        return calendar.UnitIndex(date, unit) - calendar.UnitIndex(scale.Minimum, unit);
    }

    private static double[] Ticks(AxisScale scale, int step, TimeUnit unit, DateSerialCalendar calendar)
    {
        List<double> ticks = [];
        for (long i = 0; ticks.Count < NiceNumbers.MaxTicks; i++)
        {
            if (calendar.Add((int)scale.Minimum, i * Math.Max(step, 1), unit) is not { } tick || tick > scale.Maximum)
            {
                break;
            }

            ticks.Add(tick);
        }

        return [.. ticks];
    }

    private static int[] DistinctDays(ReadOnlySpan<double> dates, DateSerialCalendar calendar)
    {
        SortedSet<int> days = [];
        foreach (double date in dates)
        {
            if (double.IsFinite(date))
            {
                days.Add(calendar.Truncate(date, TimeUnit.Days));
            }
        }

        return [.. days];
    }

    // The smallest distance of two dates decides; a finer fixed major unit goes before it.
    private static TimeUnit BaseUnitOf(int[] days, AxisScaleOptions options, AxisScalingParameters parameters)
    {
        if (days.Length < 2)
        {
            return TimeUnit.Days;
        }

        int gap = int.MaxValue;
        for (int i = 1; i < days.Length; i++)
        {
            gap = Math.Min(gap, days[i] - days[i - 1]);
        }

        TimeUnit unit = gap >= parameters.MinDaysOfYearBase ? TimeUnit.Years : gap >= parameters.MinDaysOfMonthBase ? TimeUnit.Months : TimeUnit.Days;
        return options.MajorUnit is >= 1 and <= int.MaxValue && options.MajorTimeUnit is { } major && major < unit ? major : unit;
    }

    // The number of labels that fit side by side decides the unit, the number that fit when they are rotated decides how many units a label is from the next.
    private static (int Major, TimeUnit Unit) AutomaticMajor(int first, int last, TimeUnit baseUnit, AxisExtent extent, DateSerialCalendar calendar, AxisScalingParameters parameters)
    {
        int slots = calendar.UnitIndex(last, baseUnit) - calendar.UnitIndex(first, baseUnit) + 1;
        double sideBySide = Math.Floor((extent.Length / Math.Max(extent.LabelExtent, parameters.MinDateLabelEm * extent.FontSize)) + 1e-9);
        double labels = GetMostLabels(extent, parameters);
        bool hasRoom = sideBySide >= 1;
        if (baseUnit == TimeUnit.Years)
        {
            return (Units(slots, labels), TimeUnit.Years);
        }

        if (hasRoom && slots >= parameters.SlotsPerLabelForYears * sideBySide)
        {
            return (Units(baseUnit == TimeUnit.Days ? (last - first) / DaysPerYear : slots / 12.0, labels), TimeUnit.Years);
        }

        if (baseUnit == TimeUnit.Months)
        {
            return (Units(slots, labels), TimeUnit.Months);
        }

        if (hasRoom && slots >= parameters.DaysPerLabelForMonths * sideBySide)
        {
            return (Units((last - first) * 12 / DaysPerYear, labels), TimeUnit.Months);
        }

        int days = slots <= labels ? 1 : slots <= 2 * labels ? 2 : Units((double)slots / parameters.DaysPerWeek, labels) * parameters.DaysPerWeek;
        return (days, TimeUnit.Days);
    }

    private static double GetMostLabels(AxisExtent extent, AxisScalingParameters parameters)
    {
        return Math.Max(1, Math.Floor((extent.Length / (parameters.MinDateSpacingEm * extent.FontSize)) + 1e-9));
    }

    private static int Units(double span, double labels)
    {
        return (int)Math.Max(1, Math.Ceiling((span / labels) - 1e-9));
    }

    // A tick cannot be finer than a slot.
    private static TimeUnit Coarser(TimeUnit unit, TimeUnit baseUnit)
    {
        return unit < baseUnit ? baseUnit : unit;
    }
}

/// <summary>Conversion between the serial numbers of a workbook and calendar months and years.</summary>
/// <param name="Is1904">Whether serial 0 is 1 January 1904 (<c>c:date1904</c>); otherwise serial 1 is 1 January 1900 and serial 60 the day that this system adds to February 1900.</param>
internal readonly record struct DateSerialCalendar(bool Is1904)
{
    private const int MaxDayNumber = 3_652_058;
    private const int FictitiousLeapDay = 60;

    /// <summary>Gets the serial of the first day of the unit that contains a date.</summary>
    internal int Truncate(double serial, TimeUnit unit)
    {
        int day = Clamp(serial);
        if (unit == TimeUnit.Days)
        {
            return day;
        }

        DateOnly date = ToDate(day);
        return ToSerial(new DateOnly(date.Year, unit == TimeUnit.Years ? 1 : date.Month, 1));
    }

    /// <summary>Gets the running number of the unit that contains a date.</summary>
    internal int UnitIndex(double serial, TimeUnit unit)
    {
        int day = Clamp(serial);
        DateOnly date = ToDate(day);
        return unit switch
        {
            TimeUnit.Days => day,
            TimeUnit.Months => (date.Year * 12) + date.Month - 1,
            _ => date.Year,
        };
    }

    /// <summary>Gets the serial that is <paramref name="count"/> units after another, on the last day of a month that has no such day, or <see langword="null"/> beyond the year 9999.</summary>
    internal int? Add(int serial, long count, TimeUnit unit)
    {
        if (unit == TimeUnit.Days)
        {
            return serial + count <= MaxSerial ? (int)(serial + count) : null;
        }

        DateOnly date = ToDate(serial);
        long months = count * (unit == TimeUnit.Years ? 12 : 1);
        return (date.Year * 12L) + date.Month - 1 + months < 10_000L * 12 ? ToSerial(date.AddMonths((int)months)) : null;
    }

    private int MaxSerial => MaxDayNumber - Epoch;

    // The day number of serial 0 for all dates after the fictitious leap day.
    private int Epoch => (Is1904 ? new DateOnly(1904, 1, 1) : new DateOnly(1899, 12, 30)).DayNumber;

    private int Clamp(double serial)
    {
        return (int)Math.Clamp(Math.Floor(serial), 0, MaxSerial);
    }

    private DateOnly ToDate(int serial)
    {
        int shift = !Is1904 && serial < FictitiousLeapDay ? 1 : 0;
        return DateOnly.FromDayNumber(Epoch + serial + shift);
    }

    private int ToSerial(DateOnly date)
    {
        int serial = date.DayNumber - Epoch;
        return Math.Max(!Is1904 && serial <= FictitiousLeapDay ? serial - 1 : serial, 0);
    }
}
