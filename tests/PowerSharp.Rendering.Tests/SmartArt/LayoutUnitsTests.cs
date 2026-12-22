// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

[TestClass]
[Requirement("FR-SMA-157")]
public sealed class LayoutUnitsTests
{
    public static IEnumerable<object[]> Lengths => ObservedCases.Names("units/lengths");

    // Values of constraints without a scale, a length from a font size, and growth to a multiple of it.
    [TestMethod]
    [DynamicData(nameof(Lengths))]
    public void Constraints_GiveTheSizesOfPowerPoint(string name)
    {
        ObservedCases.Check("units/lengths", name);
    }

    [TestMethod]
    [DataRow(30, 1_080_000)]
    [DataRow(-0.00001, 0)]
    [DataRow(0.5 / 36000, 1)]
    [DataRow(-0.5 / 36000, -1)]
    [DataRow(double.NaN, 0)]
    [DataRow(double.PositiveInfinity, 0)]
    [DataRow(1e300, 36_000_000_000)]
    public void ToLength_RoundsMillimetersToEmu(double millimeters, long emu)
    {
        Assert.AreEqual(emu, LayoutUnits.ToLength(millimeters).Emu);
    }

    [TestMethod]
    public void CustomUnits_AreEmuAndPartsOfHundredThousand()
    {
        Assert.AreEqual(20, LayoutUnits.FromEmu(720_000));
        Assert.AreEqual(1.5, LayoutUnits.FromCustomFactor(150_000));
    }
}
