// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class DateAxisScalerTests
{
    // Room for two labels side by side and for eleven rotated ones of 13.4 pt.
    private static readonly AxisExtent s_extent = new(150, 50.1, true, 10);

    [TestMethod]
    public void A_month_of_days_has_weeks()
    {
        double[] dates = [.. Enumerable.Range(0, 29).Select(i => Serial(2024, 1, 10) + i)];
        AxisScale scale = Scale(dates);
        Assert.AreEqual(Serial(2024, 1, 10), scale.Minimum);
        Assert.AreEqual(Serial(2024, 2, 7), scale.Maximum);
        Assert.AreEqual(TimeUnit.Days, scale.BaseTimeUnit);
        Assert.AreEqual(7, scale.MajorUnit);
        Assert.AreEqual(TimeUnit.Days, scale.MajorTimeUnit);
        Assert.AreEqual(29, DateAxisScaler.SlotCount(scale, default));
    }

    [TestMethod]
    public void Dates_that_are_months_and_years_apart_have_these_base_units()
    {
        AxisScale months = Scale([Serial(2023, 11, 1), Serial(2023, 12, 1), Serial(2024, 3, 1)]);
        Assert.AreEqual(TimeUnit.Months, months.BaseTimeUnit);
        Assert.AreEqual(1, months.MajorUnit);
        Assert.AreEqual(5, DateAxisScaler.SlotCount(months, default));
        Assert.AreEqual(4, DateAxisScaler.SlotOf(Serial(2024, 3, 17), months, default));
        CollectionAssert.AreEqual(new[] { Serial(2023, 11, 1), Serial(2023, 12, 1), Serial(2024, 1, 1), Serial(2024, 2, 1), Serial(2024, 3, 1) }, DateAxisScaler.MajorTicks(months, default));

        AxisScale years = Scale([.. Enumerable.Range(1980, 40).Select(y => Serial(y, 1, 1))]);
        Assert.AreEqual(TimeUnit.Years, years.BaseTimeUnit);
        Assert.AreEqual(4, years.MajorUnit);
        Assert.AreEqual(TimeUnit.Years, years.MajorTimeUnit);
        Assert.AreEqual(40, DateAxisScaler.SlotCount(years, default));
    }

    [TestMethod]
    public void Irregular_days_grow_into_months_and_years()
    {
        AxisScale months = Scale([Serial(2024, 1, 10), Serial(2024, 1, 11), Serial(2024, 12, 27)]);
        Assert.AreEqual(TimeUnit.Days, months.BaseTimeUnit);
        Assert.AreEqual(TimeUnit.Months, months.MajorTimeUnit);
        Assert.AreEqual(2, months.MajorUnit);
        AxisScale years = Scale([Serial(1990, 1, 10), Serial(1990, 1, 11), Serial(2025, 2, 13)]);
        Assert.AreEqual(TimeUnit.Years, years.MajorTimeUnit);
        Assert.AreEqual(4, years.MajorUnit);
    }

    [TestMethod]
    [DataRow(11, 1, TimeUnit.Days)]
    [DataRow(12, 2, TimeUnit.Days)]
    [DataRow(22, 2, TimeUnit.Days)]
    [DataRow(23, 7, TimeUnit.Days)]
    [DataRow(29, 7, TimeUnit.Days)]
    [DataRow(30, 1, TimeUnit.Months)]
    [DataRow(333, 1, TimeUnit.Months)]
    [DataRow(354, 2, TimeUnit.Months)]
    [DataRow(375, 1, TimeUnit.Years)]
    public void The_unit_grows_with_the_number_of_days(int days, int major, TimeUnit unit)
    {
        // Readings of PowerPoint for an axis of 150 pt with the labels m/d/yyyy in 10 pt Arial.
        double first = Serial(2024, 1, 10);
        AxisScale scale = Scale([first, first + 1, first + days - 1]);
        Assert.AreEqual(major, scale.MajorUnit);
        Assert.AreEqual(unit, scale.MajorTimeUnit);
        Assert.AreEqual(unit, scale.MinorTimeUnit);
    }

    [TestMethod]
    [DataRow(27, TimeUnit.Days)]
    [DataRow(28, TimeUnit.Months)]
    [DataRow(364, TimeUnit.Months)]
    [DataRow(365, TimeUnit.Years)]
    public void The_smallest_distance_decides_the_base_unit(int gap, TimeUnit unit)
    {
        double first = Serial(2024, 1, 10);
        Assert.AreEqual(unit, Scale([first + gap + 800, first, first + gap]).BaseTimeUnit);
        Assert.AreEqual(TimeUnit.Days, Scale([first, first + gap], new AxisScaleOptions { MajorUnit = 3, MajorTimeUnit = TimeUnit.Days }).BaseTimeUnit);
    }

    [TestMethod]
    public void An_axis_that_is_too_short_for_a_label_stays_with_weeks()
    {
        // 59 pt hold two rotated labels of 18 pt, but none of 90 pt side by side.
        double first = Serial(2024, 1, 10);
        AxisScale scale = DateAxisScaler.Scale([first, first + 1, first + 150], AxisScaleOptions.Automatic, new AxisExtent(59, 90, true, 18), default, AxisScalingParameters.Default);
        Assert.AreEqual(77, scale.MajorUnit);
        Assert.AreEqual(TimeUnit.Days, scale.MajorTimeUnit);
    }

    [TestMethod]
    public void Explicit_units_win()
    {
        double[] dates = [Serial(2024, 1, 31), Serial(2024, 2, 1), Serial(2024, 5, 31)];
        AxisScale scale = Scale(dates, new AxisScaleOptions { MajorUnit = 1, MajorTimeUnit = TimeUnit.Months, MinorUnit = 7, MinorTimeUnit = TimeUnit.Days });
        CollectionAssert.AreEqual(new[] { Serial(2024, 1, 31), Serial(2024, 2, 29), Serial(2024, 3, 31), Serial(2024, 4, 30), Serial(2024, 5, 31) }, DateAxisScaler.MajorTicks(scale, default));
        Assert.AreEqual(Serial(2024, 2, 7), DateAxisScaler.MinorTicks(scale, default)[1]);
        AxisScale months = Scale(dates, new AxisScaleOptions { BaseTimeUnit = TimeUnit.Months, MajorUnit = 2, MajorTimeUnit = TimeUnit.Days });
        Assert.AreEqual(Serial(2024, 1, 1), months.Minimum);
        Assert.AreEqual(TimeUnit.Months, months.MajorTimeUnit);
    }

    [TestMethod]
    public void The_1904_system_counts_from_another_day()
    {
        DateSerialCalendar calendar = new(true);
        double[] dates = [.. new[] { Serial(2024, 1, 1), Serial(2024, 2, 1), Serial(2024, 3, 1) }.Select(d => d - 1462)];
        AxisScale scale = DateAxisScaler.Scale(dates, AxisScaleOptions.Automatic, s_extent, calendar, AxisScalingParameters.Default);
        Assert.AreEqual(TimeUnit.Months, scale.BaseTimeUnit);
        CollectionAssert.AreEqual(dates, DateAxisScaler.MajorTicks(scale, calendar));
    }

    [TestMethod]
    public void The_first_months_of_1900_have_the_day_that_the_system_adds()
    {
        Assert.AreEqual(1, default(DateSerialCalendar).Truncate(20, TimeUnit.Months));
        Assert.AreEqual(32, default(DateSerialCalendar).Truncate(59, TimeUnit.Months));
        Assert.AreEqual(61, default(DateSerialCalendar).Truncate(61, TimeUnit.Months));
        Assert.AreEqual(61, default(DateSerialCalendar).Add(1, 2, TimeUnit.Months));
    }

    [TestMethod]
    public void Odd_input_gives_a_scale()
    {
        Assert.AreEqual(1, DateAxisScaler.SlotCount(Scale([Serial(2024, 1, 1)]), default));
        Assert.AreEqual(1, DateAxisScaler.SlotCount(Scale([]), default));
        AxisScale huge = Scale([-5, 1e300, double.NaN, double.PositiveInfinity]);
        Assert.AreEqual(0, huge.Minimum);
        Assert.AreEqual(2_958_101, huge.Maximum);
        Assert.IsNotEmpty(DateAxisScaler.MajorTicks(huge, default));
        Assert.IsNull(default(DateSerialCalendar).Add(2_958_465, 1, TimeUnit.Days));
        Assert.IsNull(default(DateSerialCalendar).Add(2_958_465, 1, TimeUnit.Months));
    }

    [TestMethod]
    public void Only_automatic_axes_of_dates_become_date_axes()
    {
        Assert.IsTrue(DateAxisScaler.IsDateAxis(true, 3, true));
        Assert.IsFalse(DateAxisScaler.IsDateAxis(false, 3, true));
        Assert.IsFalse(DateAxisScaler.IsDateAxis(true, 3, false));
        Assert.IsFalse(DateAxisScaler.IsDateAxis(true, 0, true));
    }

    private static AxisScale Scale(double[] dates, AxisScaleOptions? options = null)
    {
        return DateAxisScaler.Scale(dates, options ?? AxisScaleOptions.Automatic, s_extent, default, AxisScalingParameters.Default);
    }

    private static double Serial(int year, int month, int day)
    {
        return (new DateTime(year, month, day) - new DateTime(1899, 12, 30)).Days;
    }
}
