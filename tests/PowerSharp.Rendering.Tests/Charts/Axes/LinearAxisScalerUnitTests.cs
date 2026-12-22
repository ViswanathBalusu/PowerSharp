// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>The interval budget and the units of spec 17 section 6.3.3, with a line height of 12 pt, of which two are reserved.</summary>
[TestClass]
public sealed class LinearAxisScalerUnitTests
{
    [TestMethod]

    // Data 10 to 87: the target is 0 to 90.85, so 1, 2, 5 and 10 intervals have the units 100, 50, 20 and 10.
    [DataRow(20.0, 100.0)]
    [DataRow(47.0, 100.0)]
    [DataRow(48.0, 50.0)]
    [DataRow(83.0, 50.0)]
    [DataRow(84.0, 20.0)]
    [DataRow(143.0, 20.0)]
    [DataRow(144.0, 10.0)]
    [DataRow(5000.0, 10.0)]
    public void The_major_unit_shrinks_with_the_length_down_to_ten_intervals(double length, double major)
    {
        AxisScale scale = Scale(10, 87, new AxisExtent(length, 12, false, 10));
        Assert.AreEqual(new AxisScale(0, 100, major, major / 5), scale);
    }

    [TestMethod]
    public void Rounding_may_add_an_interval()
    {
        // The target -5.4 to 91.4 takes 9.68 of ten intervals, and its bounds are eleven apart. PowerPoint keeps them.
        Assert.AreEqual(new AxisScale(-10, 100, 10, 2), Scale(-1, 87, new AxisExtent(300, 12, false, 10)));
    }

    [TestMethod]
    public void A_horizontal_axis_needs_a_distance_that_grows_with_the_digits()
    {
        AxisExtent extent = new(420, 0, true, 10);
        Assert.AreEqual(10, LinearAxisScaler.IntervalBudget(extent, AxisScalingParameters.Default));
        Assert.AreEqual(10, LinearAxisScaler.IntervalBudget(extent, AxisScalingParameters.Default, 6));

        // 0.7 x 9 - 0.1 = 6.2 em.
        Assert.AreEqual(6, LinearAxisScaler.IntervalBudget(extent, AxisScalingParameters.Default, 9));
        Assert.AreEqual(5, LinearAxisScaler.IntervalBudget(extent with { FontSize = 20 }, AxisScalingParameters.Default));
    }

    [TestMethod]
    public void Labels_that_collide_double_the_unit_and_keep_the_bounds()
    {
        // Two intervals of 50 leave (130 - 15 - 25) / 2 = 45 pt for labels of 50 pt.
        AxisExtent extent = new(130, 0, true, 10);
        Assert.AreEqual(new AxisScale(0, 100, 50, 10), Scale(10, 87, extent));
        Assert.AreEqual(new AxisScale(0, 100, 100, 10), Scale(10, 87, extent with { LabelWidth = _ => 50 }));

        // Only two decimal places count: 20 + 13.9 pt.
        Assert.AreEqual(50, Scale(10, 87, extent with { LabelWidth = value => value == 50 ? 30 : 20 }).MajorUnit);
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
