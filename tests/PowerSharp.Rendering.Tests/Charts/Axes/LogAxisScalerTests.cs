// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class LogAxisScalerTests
{
    [TestMethod]
    [DataRow(10.0, 10.0, 870.0, 1.0, 1000.0)]
    [DataRow(10.0, 0.02, 0.09, 0.01, 1.0)]
    [DataRow(10.0, 0.003, 7000.0, 0.001, 10_000.0)]
    [DataRow(10.0, 11.0, 99.0, 1.0, 100.0)]
    [DataRow(10.0, 1.0, 1000.0, 1.0, 1000.0)]
    [DataRow(2.0, 3.0, 40.0, 1.0, 64.0)]
    [DataRow(1000.0, 3.0, 870.0, 1.0, 1000.0)]
    [DataRow(1000.0, 0.5, 2000.0, 0.001, 1_000_000.0)]
    public void Bounds_are_whole_powers_of_the_base_and_include_1(double logBase, double low, double high, double minimum, double maximum)
    {
        AxisScale scale = Scale(new DataRange(low, high), new AxisScaleOptions { LogBase = logBase });
        Assert.AreEqual(new AxisScale(minimum, maximum, logBase, logBase, logBase), scale);
    }

    [TestMethod]
    public void A_single_power_gets_one_interval()
    {
        AxisScale scale = Scale(new DataRange(1, 1), new AxisScaleOptions { LogBase = 10 });
        Assert.AreEqual(1, scale.Minimum);
        Assert.AreEqual(10, scale.Maximum);
    }

    [TestMethod]
    public void No_values_show_the_first_interval()
    {
        AxisScale scale = Scale(null, new AxisScaleOptions { LogBase = 5 });
        Assert.AreEqual(1, scale.Minimum);
        Assert.AreEqual(5, scale.Maximum);
    }

    [TestMethod]
    public void Values_that_are_not_positive_are_counted()
    {
        Assert.AreEqual(new DataRange(2, 70), LogAxisScaler.PositiveRange([-5, 0, 70, double.NaN, 2], out int dropped));
        Assert.AreEqual(2, dropped);
        Assert.IsNull(LogAxisScaler.PositiveRange([0], out _));
    }

    [TestMethod]
    public void Fixed_bounds_stay_and_unusable_ones_are_automatic()
    {
        AxisScale scale = Scale(new DataRange(10, 870), new AxisScaleOptions { LogBase = 10, Minimum = 3, Maximum = 2000 });
        Assert.AreEqual(3, scale.Minimum);
        Assert.AreEqual(2000, scale.Maximum);
        Assert.IsFalse(scale.MinimumIsAuto);
        CollectionAssert.AreEqual(new double[] { 3, 30, 300 }, LogAxisScaler.MajorTicks(scale));
        Assert.AreEqual(1, Scale(new DataRange(10, 870), new AxisScaleOptions { LogBase = 10, Minimum = -3 }).Minimum);
        Assert.AreEqual(1000, Scale(new DataRange(10, 870), new AxisScaleOptions { LogBase = 10, Minimum = 50, Maximum = 20 }).Maximum);
    }

    [TestMethod]
    public void A_major_unit_is_a_factor()
    {
        AxisScale scale = Scale(new DataRange(1, 1_000_000), new AxisScaleOptions { LogBase = 10, MajorUnit = 100 });
        CollectionAssert.AreEqual(new double[] { 1, 100, 10_000, 1_000_000 }, LogAxisScaler.MajorTicks(scale));
        Assert.IsFalse(scale.MajorUnitIsAuto);
    }

    [TestMethod]
    [DataRow(200.0, 10.0)]
    [DataRow(81.0, 10.0)]
    [DataRow(80.0, 100.0)]
    [DataRow(46.0, 1000.0)]
    [DataRow(30.0, 100_000.0)]
    public void The_major_unit_is_the_power_that_leaves_room_for_the_labels(double length, double major)
    {
        // Five decades; a label is 11.5 pt high and two of them are reserved, so 80.5 pt hold five intervals.
        AxisScale scale = LogAxisScaler.Scale(new DataRange(1, 100_000), new AxisScaleOptions { LogBase = 10 }, new AxisExtent(length, 11.5, false, 10), AxisScalingParameters.Default);
        Assert.AreEqual(new AxisScale(1, 100_000, major, major, 10), scale);
    }

    [TestMethod]
    public void Minor_ticks_are_the_whole_multiples_of_a_small_whole_base()
    {
        CollectionAssert.AreEqual(new double[] { 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 2, 3, 4, 5, 6, 7, 8, 9 }, LogAxisScaler.MinorTicks(new AxisScale(0.1, 10, 10, 10, 10)));
        Assert.IsEmpty(LogAxisScaler.MinorTicks(new AxisScale(1, 1000, 1000, 1000, 1000)));
        Assert.IsEmpty(LogAxisScaler.MinorTicks(new AxisScale(1, 6.25, 2.5, 2.5, 2.5)));
        Assert.IsEmpty(LogAxisScaler.MinorTicks(new AxisScale(1, 4, 2, 2, 2)));
    }

    [TestMethod]
    public void Another_minor_unit_divides_the_major_interval_evenly()
    {
        AxisScale scale = Scale(new DataRange(1, 100), new AxisScaleOptions { LogBase = 10, MinorUnit = 2 });
        CollectionAssert.AreEqual(new double[] { 2, 4, 6, 8, 20, 40, 60, 80 }, LogAxisScaler.MinorTicks(scale));
    }

    [TestMethod]
    public void The_widest_range_ends()
    {
        AxisScale scale = Scale(new DataRange(5e-324, 1e307), new AxisScaleOptions { LogBase = 2, MajorUnit = 1.0000001 });
        Assert.IsTrue(double.IsFinite(scale.Maximum));
        Assert.IsLessThanOrEqualTo(NiceNumbers.MaxTicks, LogAxisScaler.MajorTicks(scale).Length);
        Assert.IsLessThanOrEqualTo(NiceNumbers.MaxTicks, LogAxisScaler.MinorTicks(scale).Length);
    }

    private static AxisScale Scale(DataRange? data, AxisScaleOptions options)
    {
        return LogAxisScaler.Scale(data, options, new AxisExtent(300, 11.5, false, 10), AxisScalingParameters.Default);
    }
}
