// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>The five cases of spec 17 section 6.3.2 before rounding, with the expected values worked out by hand.</summary>
[TestClass]
public sealed class LinearAxisScalerBoundsTests
{
    [TestMethod]

    // Data from zero up, with a range above a sixth of the maximum.
    [DataRow(0.0, 100.0, 0.0, 105.0)]
    [DataRow(10.0, 87.0, 0.0, 90.85)]
    [DataRow(80.0, 100.0, 0.0, 101.0)]
    [DataRow(1.0, 2.0, 0.0, 2.05)]
    [DataRow(5.0, 6.1, 0.0, 6.155)]
    [DataRow(1000.0, 1201.0, 0.0, 1211.05)]
    [DataRow(1e-6, 8e-6, 0.0, 8.35e-6)]
    [DataRow(1e12, 8e12, 0.0, 8.35e12)]

    // Data from zero up, with a range of at most a sixth of the maximum.
    [DataRow(90.0, 100.0, 85.0, 100.5)]
    [DataRow(95.0, 100.0, 92.5, 100.25)]
    [DataRow(50.0, 60.0, 45.0, 60.5)]
    [DataRow(5.0, 6.0, 4.5, 6.05)]
    [DataRow(500.0, 600.0, 450.0, 605.0)]
    [DataRow(1000.0, 1100.0, 950.0, 1105.0)]
    [DataRow(1000.0, 1001.0, 999.5, 1001.05)]
    [DataRow(7.0, 8.0, 6.5, 8.05)]
    [DataRow(99.0, 100.0, 98.5, 100.05)]

    // The mirror of both.
    [DataRow(-100.0, 0.0, -105.0, 0.0)]
    [DataRow(-87.0, -10.0, -90.85, 0.0)]
    [DataRow(-100.0, -80.0, -101.0, 0.0)]
    [DataRow(-2.0, -1.0, -2.05, 0.0)]
    [DataRow(-6.1, -5.0, -6.155, 0.0)]
    [DataRow(-1201.0, -1000.0, -1211.05, 0.0)]
    [DataRow(-8e-6, -1e-6, -8.35e-6, 0.0)]
    [DataRow(-8e12, -1e12, -8.35e12, 0.0)]
    [DataRow(-100.0, -90.0, -100.5, -85.0)]
    [DataRow(-100.0, -95.0, -100.25, -92.5)]
    [DataRow(-60.0, -50.0, -60.5, -45.0)]
    [DataRow(-6.0, -5.0, -6.05, -4.5)]
    [DataRow(-600.0, -500.0, -605.0, -450.0)]
    [DataRow(-1100.0, -1000.0, -1105.0, -950.0)]
    [DataRow(-1001.0, -1000.0, -1001.05, -999.5)]
    [DataRow(-8.0, -7.0, -8.05, -6.5)]
    [DataRow(-100.0, -99.0, -100.05, -98.5)]

    // Data on both sides of zero.
    [DataRow(-10.0, 10.0, -11.0, 11.0)]
    [DataRow(-1.0, 99.0, -6.0, 104.0)]
    [DataRow(-99.0, 1.0, -104.0, 6.0)]
    [DataRow(-50.0, 150.0, -60.0, 160.0)]
    [DataRow(-0.5, 0.5, -0.55, 0.55)]
    [DataRow(-1000.0, 1000.0, -1100.0, 1100.0)]
    [DataRow(-1e-6, 1e-6, -1.1e-6, 1.1e-6)]
    [DataRow(-3.0, 7.0, -3.5, 7.5)]
    public void Targets_follow_the_table(double low, double high, double minimum, double maximum)
    {
        DataRange target = LinearAxisScaler.Target(new DataRange(low, high), null, null, AxisScalingParameters.Default);
        double tolerance = 1e-12 * double.Max(double.Abs(low), double.Abs(high));
        Assert.AreEqual(minimum, target.Minimum, tolerance);
        Assert.AreEqual(maximum, target.Maximum, tolerance);
    }

    [TestMethod]
    public void The_ratio_and_the_shares_are_parameters()
    {
        AxisScalingParameters parameters = AxisScalingParameters.Default with { ZeroBaselineRatio = 0.05, HeadroomFraction = 0.1, NarrowRangeExtension = 1 };
        Assert.AreEqual(new DataRange(0, 101), LinearAxisScaler.Target(new DataRange(90, 100), null, null, parameters));
        Assert.AreEqual(new DataRange(92, 100.4), LinearAxisScaler.Target(new DataRange(96, 100), null, null, parameters));
    }
}
