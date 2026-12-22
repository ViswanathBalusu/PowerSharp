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
    // Room for ten labels.
    private static readonly AxisExtent s_extent = new(600, 50, true, 10);

    [TestMethod]
    public void Days_have_the_smallest_unit_that_fits()
    {
        double[] dates = [.. Enumerable.Range(0, 31).Select(i => Serial(2024, 1, 10) + i)];
        AxisScale scale = Scale(dates);
        Assert.AreEqual(Serial(2024, 1, 10), scale.Minimum);
        Assert.AreEqual(Serial(2024, 2, 9), scale.Maximum);
        Assert.AreEqual(TimeUnit.Days, scale.BaseTimeUnit);
        Assert.AreEqual(7, scale.MajorUnit);
        Assert.AreEqual(TimeUnit.Days, scale.MajorTimeUnit);
        Assert.AreEqual(31, DateAxisScaler.SlotCount(scale, default));
    }

    [TestMethod]
    public void First_days_of_months_and_years_have_these_base_units()
    {
        AxisScale months = Scale([Serial(2023, 11, 1), Serial(2023, 12, 1), Serial(2024, 3, 1)]);
        Assert.AreEqual(TimeUnit.Months, months.BaseTimeUnit);
        Assert.AreEqual(1, months.MajorUnit);
        Assert.AreEqual(5, DateAxisScaler.SlotCount(months, default));
        Assert.AreEqual(4, DateAxisScaler.SlotOf(Serial(2024, 3, 17), months, default));
        CollectionAssert.AreEqual(new[] { Serial(2023, 11, 1), Serial(2023, 12, 1), Serial(2024, 1, 1), Serial(2024, 2, 1), Serial(2024, 3, 1) }, DateAxisScaler.MajorTicks(months, default));

        AxisScale years = Scale([.. Enumerable.Range(1980, 40).Select(y => Serial(y, 1, 1))]);
        Assert.AreEqual(TimeUnit.Years, years.BaseTimeUnit);
        Assert.AreEqual(5, years.MajorUnit);
        Assert.AreEqual(TimeUnit.Years, years.MajorTimeUnit);
        Assert.AreEqual(40, DateAxisScaler.SlotCount(years, default));
    }

    [TestMethod]
    public void Irregular_days_grow_into_months_and_years()
    {
        AxisScale months = Scale([Serial(2024, 1, 10), Serial(2024, 1, 11), Serial(2025, 2, 13)]);
        Assert.AreEqual(TimeUnit.Days, months.BaseTimeUnit);
        Assert.AreEqual(TimeUnit.Months, months.MajorTimeUnit);
        Assert.AreEqual(2, months.MajorUnit);
        AxisScale years = Scale([Serial(1990, 1, 10), Serial(1990, 1, 11), Serial(2025, 2, 13)]);
        Assert.AreEqual(TimeUnit.Years, years.MajorTimeUnit);
        Assert.AreEqual(5, years.MajorUnit);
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
        Assert.AreEqual(2_958_465, huge.Maximum);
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
