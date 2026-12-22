// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class AxisCrossingTests
{
    [TestMethod]
    [DataRow(-20.0, 100.0, AxisCrosses.AutoZero, null, 0.0)]
    [DataRow(20.0, 100.0, AxisCrosses.AutoZero, null, 20.0)]
    [DataRow(-100.0, -20.0, AxisCrosses.AutoZero, null, -20.0)]
    [DataRow(-20.0, 100.0, AxisCrosses.Minimum, null, -20.0)]
    [DataRow(-20.0, 100.0, AxisCrosses.Maximum, null, 100.0)]
    [DataRow(-20.0, 100.0, AxisCrosses.Value, 45.0, 45.0)]
    [DataRow(-20.0, 100.0, AxisCrosses.Value, 500.0, 100.0)]
    [DataRow(-20.0, 100.0, AxisCrosses.Value, -500.0, -20.0)]
    [DataRow(-20.0, 100.0, AxisCrosses.Value, null, 0.0)]
    public void A_value_axis_is_crossed_inside_its_bounds(double minimum, double maximum, AxisCrosses crosses, double? at, double expected)
    {
        AxisScale scale = new(minimum, maximum, 20, 4);
        Assert.AreEqual(expected, AxisCrossing.OnValues(crosses, at, scale));
        Assert.AreEqual(expected, AxisCrossing.OnValues(crosses, at, scale with { IsReversed = true }));
    }

    [TestMethod]
    public void A_logarithmic_axis_is_crossed_at_1_and_a_date_axis_at_its_start()
    {
        Assert.AreEqual(1, AxisCrossing.OnValues(AxisCrosses.AutoZero, null, new AxisScale(0.1, 100, 10, 10, 10)));
        Assert.AreEqual(5, AxisCrossing.OnValues(AxisCrosses.AutoZero, null, new AxisScale(5, 500, 10, 10, 10)));
        Assert.AreEqual(45_000, AxisCrossing.OnValues(AxisCrosses.AutoZero, null, new AxisScale(45_000, 45_030, 7, 1, BaseTimeUnit: TimeUnit.Days)));
    }

    [TestMethod]
    [DataRow(AxisCrosses.AutoZero, null, CrossBetween.Between, 0.0)]
    [DataRow(AxisCrosses.Minimum, null, CrossBetween.Between, 0.0)]
    [DataRow(AxisCrosses.Maximum, null, CrossBetween.Between, 120.0)]
    [DataRow(AxisCrosses.Value, 2.0, CrossBetween.Between, 30.0)]
    [DataRow(AxisCrosses.Value, 0.0, CrossBetween.Between, 0.0)]
    [DataRow(AxisCrosses.Value, 9.0, CrossBetween.Between, 90.0)]
    [DataRow(AxisCrosses.AutoZero, null, CrossBetween.MidpointOfCategory, 0.0)]
    [DataRow(AxisCrosses.Maximum, null, CrossBetween.MidpointOfCategory, 120.0)]
    [DataRow(AxisCrosses.Value, 3.0, CrossBetween.MidpointOfCategory, 80.0)]
    public void Four_categories_are_crossed_at_an_edge_or_at_a_category(AxisCrosses crosses, double? at, CrossBetween between, double expected)
    {
        CategoryCrossing crossing = AxisCrossing.OnCategories(crosses, at, 4);
        Assert.AreEqual(expected, new CategoryAxisMapper(4, 120, between, false).PositionOf(crossing), 1e-9);
        Assert.AreEqual(120 - expected, new CategoryAxisMapper(4, 120, between, true).PositionOf(crossing), 1e-9);
    }

    [TestMethod]
    public void The_side_of_the_file_counts_only_without_a_crossing_axis()
    {
        Assert.IsNull(AxisCrossing.FallbackSide(AxisPosition.Right, true));
        Assert.AreEqual(AxisPosition.Right, AxisCrossing.FallbackSide(AxisPosition.Right, false));
    }
}
