// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class DisplayUnitsTests
{
    [TestMethod]
    [DataRow(BuiltInDisplayUnit.Hundreds, 12_000_000.0)]
    [DataRow(BuiltInDisplayUnit.Thousands, 1_200_000.0)]
    [DataRow(BuiltInDisplayUnit.TenThousands, 120_000.0)]
    [DataRow(BuiltInDisplayUnit.HundredThousands, 12_000.0)]
    [DataRow(BuiltInDisplayUnit.Millions, 1_200.0)]
    [DataRow(BuiltInDisplayUnit.TenMillions, 120.0)]
    [DataRow(BuiltInDisplayUnit.HundredMillions, 12.0)]
    [DataRow(BuiltInDisplayUnit.Billions, 1.2)]
    [DataRow(BuiltInDisplayUnit.Trillions, 0.0012)]
    [DataRow(BuiltInDisplayUnit.Percentage, 120_000_000_000.0)]
    public void The_label_of_1200000000_is_divided_by_the_unit(BuiltInDisplayUnit unit, double expected)
    {
        Assert.AreEqual(expected, DisplayUnitDivisors.LabelValue(1_200_000_000, DisplayUnitDivisors.Of(unit, null)));
    }

    [TestMethod]
    [DataRow(12.0, 12.0)]
    [DataRow(0.0, 1.0)]
    [DataRow(-3.0, 1.0)]
    [DataRow(double.NaN, 1.0)]
    [DataRow(null, 1.0)]
    public void A_divisor_of_its_own_counts_when_it_is_usable(double? custom, double expected)
    {
        Assert.AreEqual(expected, DisplayUnitDivisors.Of(null, custom));
    }

    [TestMethod]
    public void The_unit_changes_no_scale()
    {
        AxisExtent extent = new(200, 12, false, 10);
        AxisScale plain = LinearAxisScaler.Scale(new DataRange(1000, 870_000), AxisScaleOptions.Automatic, extent, AxisScalingParameters.Default);
        AxisScale divided = LinearAxisScaler.Scale(new DataRange(1000, 870_000), new AxisScaleOptions { DisplayUnitDivisor = 1000 }, extent, AxisScalingParameters.Default);
        Assert.AreEqual(plain with { DisplayUnitDivisor = 1000 }, divided);
    }
}
