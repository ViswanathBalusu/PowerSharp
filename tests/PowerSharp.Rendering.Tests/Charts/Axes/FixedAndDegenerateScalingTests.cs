// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class FixedAndDegenerateScalingTests
{
    // Eight intervals.
    private static readonly AxisExtent s_extent = new(200, 12, false, 10);

    [TestMethod]
    [DataRow(20.0, null, 20.0, 100.0)]
    [DataRow(-50.0, null, -50.0, 100.0)]
    [DataRow(null, 50.0, 0.0, 50.0)]
    [DataRow(null, 93.0, 0.0, 93.0)]
    [DataRow(13.0, 77.0, 13.0, 77.0)]
    public void Fixed_bounds_stay(double? minimum, double? maximum, double expectedMinimum, double expectedMaximum)
    {
        AxisScale scale = Scale(new DataRange(10, 87), new AxisScaleOptions { Minimum = minimum, Maximum = maximum });
        Assert.AreEqual(expectedMinimum, scale.Minimum);
        Assert.AreEqual(expectedMaximum, scale.Maximum);
        Assert.AreEqual(minimum is null, scale.MinimumIsAuto);
        Assert.AreEqual(maximum is null, scale.MaximumIsAuto);
    }

    [TestMethod]
    public void Fixed_units_stay_and_the_bounds_round_to_the_major_one()
    {
        AxisScale scale = Scale(new DataRange(10, 87), new AxisScaleOptions { MajorUnit = 7, MinorUnit = 3 });
        Assert.AreEqual(new AxisScale(0, 91, 7, 3, MajorUnitIsAuto: false, MinorUnitIsAuto: false), scale);
        Assert.AreEqual(1.4, Scale(new DataRange(10, 87), new AxisScaleOptions { MajorUnit = 7 }).MinorUnit);
        Assert.IsTrue(Scale(new DataRange(10, 87), new AxisScaleOptions { MajorUnit = -7, MinorUnit = 0 }).MajorUnitIsAuto);
    }

    [TestMethod]
    [DataRow(90.0, 20.0)]
    [DataRow(50.0, 50.0)]
    public void Bounds_without_a_range_are_automatic(double minimum, double maximum)
    {
        AxisScaleOptions options = new() { Minimum = minimum, Maximum = maximum };
        Assert.IsTrue(options.HasInconsistentBounds);
        Assert.AreEqual(Scale(new DataRange(10, 87), AxisScaleOptions.Automatic), Scale(new DataRange(10, 87), options));
    }

    [TestMethod]
    public void A_bound_beyond_the_data_keeps_a_range()
    {
        AxisScale above = Scale(new DataRange(10, 87), new AxisScaleOptions { Minimum = 200 });
        Assert.AreEqual(200, above.Minimum);
        Assert.IsGreaterThan(200, above.Maximum);
        AxisScale below = Scale(new DataRange(10, 87), new AxisScaleOptions { Maximum = -5 });
        Assert.AreEqual(-5, below.Maximum);
        Assert.IsLessThan(-5, below.Minimum);
        AxisScale zero = Scale(new DataRange(0, 0), new AxisScaleOptions { Maximum = 0 });
        Assert.AreEqual(0, zero.Maximum);
        Assert.IsLessThan(0, zero.Minimum);
    }

    [TestMethod]
    public void Data_without_a_range_has_the_bounds_of_the_chapter()
    {
        AssertBounds(0, 1, Scale(null, AxisScaleOptions.Automatic));
        AssertBounds(0, 1, Scale(new DataRange(0, 0), AxisScaleOptions.Automatic));

        // 42 × 1.05 = 44.1 in steps of 10; 100 × 1.05 = 105 in steps of 20.
        AssertBounds(0, 50, Scale(new DataRange(42, 42), AxisScaleOptions.Automatic));
        AssertBounds(0, 120, Scale(new DataRange(100, 100), AxisScaleOptions.Automatic));
        AssertBounds(-50, 0, Scale(new DataRange(-42, -42), AxisScaleOptions.Automatic));
    }

    private static void AssertBounds(double minimum, double maximum, AxisScale scale)
    {
        Assert.AreEqual(minimum, scale.Minimum);
        Assert.AreEqual(maximum, scale.Maximum);
    }

    private static AxisScale Scale(DataRange? data, AxisScaleOptions options)
    {
        return LinearAxisScaler.Scale(data, options, s_extent, AxisScalingParameters.Default);
    }
}
