// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class FixedAndDegenerateScalingTests
{
    // Ten intervals.
    private static readonly AxisExtent s_extent = new(200, 11.5, false, 10);

    [TestMethod]
    [DataRow(10.0, 87.0, 13.0, null, 13.0, 93.0, 10.0)]
    [DataRow(10.0, 87.0, 20.0, null, 20.0, 100.0, 10.0)]
    [DataRow(90.0, 100.0, 20.0, null, 20.0, 110.0, 10.0)]
    [DataRow(10.0, 87.0, -50.0, null, -50.0, 110.0, 20.0)]
    [DataRow(90.0, 100.0, 13.0, null, 13.0, 113.0, 10.0)]
    [DataRow(10.0, 87.0, null, 50.0, 0.0, 50.0, 5.0)]
    [DataRow(10.0, 87.0, null, 93.0, -7.0, 93.0, 10.0)]
    [DataRow(90.0, 100.0, null, 93.0, 88.5, 93.0, 0.5)]
    [DataRow(90.0, 100.0, null, 100.0, 84.0, 100.0, 2.0)]
    [DataRow(10.0, 87.0, 200.0, null, 200.0, 400.0, 20.0)]
    [DataRow(10.0, 87.0, null, -5.0, -10.0, -5.0, 0.5)]
    [DataRow(10.0, 87.0, 13.0, 77.0, 13.0, 77.0, 10.0)]
    public void A_bound_beside_a_fixed_one_is_whole_units_away(double low, double high, double? minimum, double? maximum, double expectedMinimum, double expectedMaximum, double major)
    {
        // The rows are readings of PowerPoint, but for the last one.
        AxisScale scale = Scale(new DataRange(low, high), new AxisScaleOptions { Minimum = minimum, Maximum = maximum });
        Assert.AreEqual(new AxisScale(expectedMinimum, expectedMaximum, major, major / 5, MinimumIsAuto: minimum is null, MaximumIsAuto: maximum is null), scale);
    }

    [TestMethod]
    public void Fixed_units_stay_and_the_bounds_round_to_the_major_one()
    {
        AxisScale scale = Scale(new DataRange(10, 87), new AxisScaleOptions { MajorUnit = 7, MinorUnit = 3 });
        Assert.AreEqual(new AxisScale(0, 98, 7, 3, MajorUnitIsAuto: false, MinorUnitIsAuto: false), scale);

        // The headroom reaches 91.35, beyond 13 units of 7. A minor unit that is larger than the automatic major one replaces it.
        Assert.AreEqual(new AxisScale(0, 120, 30, 30, MinorUnitIsAuto: false), Scale(new DataRange(10, 87), new AxisScaleOptions { MinorUnit = 30 }));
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
        AssertBounds(0, 1.2, Scale(null, AxisScaleOptions.Automatic));
        AssertBounds(0, 1, Scale(new DataRange(0, 0), AxisScaleOptions.Automatic));

        // 42 × 1.05 = 44.1 in steps of 5; 100 × 1.05 = 105 in steps of 20.
        AssertBounds(0, 45, Scale(new DataRange(42, 42), AxisScaleOptions.Automatic));
        AssertBounds(0, 120, Scale(new DataRange(100, 100), AxisScaleOptions.Automatic));
        AssertBounds(-45, 0, Scale(new DataRange(-42, -42), AxisScaleOptions.Automatic));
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
