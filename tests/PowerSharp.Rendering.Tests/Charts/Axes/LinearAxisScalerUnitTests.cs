// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>The interval budget and the units of spec 17 section 6.3.3, with a line height of 12 pt and thus 24 pt for an interval.</summary>
[TestClass]
public sealed class LinearAxisScalerUnitTests
{
    [TestMethod]

    // Data 10 to 87: the target is 0 to 90.85.
    [DataRow(60.0, 50.0, 100.0)]
    [DataRow(100.0, 50.0, 100.0)]
    [DataRow(119.0, 50.0, 100.0)]
    [DataRow(120.0, 20.0, 100.0)]
    [DataRow(200.0, 20.0, 100.0)]
    [DataRow(239.0, 20.0, 100.0)]
    [DataRow(240.0, 10.0, 100.0)]
    [DataRow(455.0, 10.0, 100.0)]
    [DataRow(456.0, 5.0, 95.0)]
    [DataRow(600.0, 5.0, 95.0)]
    public void The_major_unit_shrinks_with_the_length(double length, double major, double maximum)
    {
        AxisScale scale = Scale(10, 87, new AxisExtent(length, 12, false, 10));
        Assert.AreEqual(major, scale.MajorUnit);
        Assert.AreEqual(major / 5, scale.MinorUnit);
        Assert.AreEqual(0, scale.Minimum);
        Assert.AreEqual(maximum, scale.Maximum);
    }

    [TestMethod]
    public void Rounding_that_adds_an_interval_takes_the_next_unit()
    {
        // The target -11 to 11 needs a step of 5.5 in 4 intervals, hence 10; the bounds -20 and 20 have exactly 4.
        AxisScale four = Scale(-10, 10, new AxisExtent(96, 12, false, 10));
        Assert.AreEqual(new AxisScale(-20, 20, 10, 2), four);

        // In 3 intervals the step 7.33 also gives 10, but -20 to 20 would have 4 of them.
        AxisScale three = Scale(-10, 10, new AxisExtent(72, 12, false, 10));
        Assert.AreEqual(new AxisScale(-20, 20, 20, 4), three);
    }

    [TestMethod]
    public void A_horizontal_axis_needs_room_for_the_widest_label_and_one_em()
    {
        Assert.AreEqual(5, LinearAxisScaler.IntervalBudget(new AxisExtent(200, 30, true, 10), AxisScalingParameters.Default));
        Assert.AreEqual(4, LinearAxisScaler.IntervalBudget(new AxisExtent(200, 30, true, 20), AxisScalingParameters.Default));
        Assert.AreEqual(8, LinearAxisScaler.IntervalBudget(new AxisExtent(200, 12, false, 10), AxisScalingParameters.Default));
    }

    [TestMethod]
    [DataRow(0.0, 12.0)]
    [DataRow(-5.0, 12.0)]
    [DataRow(double.NaN, 12.0)]
    [DataRow(200.0, 0.0)]
    [DataRow(5.0, 12.0)]
    public void An_axis_without_room_still_has_an_interval(double length, double lineHeight)
    {
        int budget = LinearAxisScaler.IntervalBudget(new AxisExtent(length, lineHeight, false, 10), AxisScalingParameters.Default);
        Assert.IsGreaterThanOrEqualTo(1, budget);
        Assert.IsLessThanOrEqualTo(NiceNumbers.MaxTicks, budget);
    }

    [TestMethod]
    [DataRow(-1e307, 1e307)]
    [DataRow(1e-300, 9e-300)]
    [DataRow(5e-324, 1e-323)]
    [DataRow(1e15, 1.0000001e15)]
    [DataRow(1.0, 1.0000000000001)]
    public void Extreme_data_lies_inside_finite_bounds(double low, double high)
    {
        AxisScale scale = Scale(low, high, new AxisExtent(200, 12, false, 10));
        Assert.IsTrue(double.IsFinite(scale.Minimum) && double.IsFinite(scale.Maximum));
        Assert.IsLessThanOrEqualTo(low, scale.Minimum);
        Assert.IsGreaterThanOrEqualTo(high, scale.Maximum);
        Assert.IsGreaterThan(0, scale.MajorUnit);
    }

    private static AxisScale Scale(double low, double high, AxisExtent extent)
    {
        return LinearAxisScaler.Scale(new DataRange(low, high), AxisScaleOptions.Automatic, extent, AxisScalingParameters.Default);
    }
}
