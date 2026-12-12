// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Coverage;

/// <summary>
/// The 24.8 fixed-point conversion of the rasterizer (T25.01.02, FR-RAS-041, spec 25 section 6.3 step 1): x × 256 rounded half to
/// even, exact at the ties of 1/512, saturating at the ends of the range.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-041")]
[Requirement("FR-RAS-044")]
public sealed class FixedPointTests
{
    [TestMethod]
    public void ToFixed_RoundsTheTiesOfOneFivehundredTwelfthToEven()
    {
        // k/512 is exactly representable; x × 256 = k/2, so every odd k is a tie. The expected values are written out by hand:
        // 0.5 → 0, 1.5 → 2, 2.5 → 2, 3.5 → 4, 4.5 → 4, 5.5 → 6 and the same with the sign flipped.
        (double Value, int Expected)[] cases =
        [
            (1.0 / 512, 0),
            (3.0 / 512, 2),
            (5.0 / 512, 2),
            (7.0 / 512, 4),
            (9.0 / 512, 4),
            (11.0 / 512, 6),
            (-1.0 / 512, 0),
            (-3.0 / 512, -2),
            (-5.0 / 512, -2),
            (-7.0 / 512, -4),
            (-9.0 / 512, -4),
            (-11.0 / 512, -6),
            (257.0 / 512, 128),
            (259.0 / 512, 130),
        ];

        foreach ((double value, int expected) in cases)
        {
            Assert.AreEqual(expected, FixedPoint.ToFixed(value), $"x = {value}");
            Assert.AreEqual(expected, FixedPoint.ToFixed((float)value), $"x = {value} as float");
        }
    }

    [TestMethod]
    public void ToFixed_RoundsEverythingElseToTheNearest()
    {
        // Just below the tie 1/512 = 0.001953125 rounds down, just above rounds up.
        Assert.AreEqual(0, FixedPoint.ToFixed(0.00195));
        Assert.AreEqual(1, FixedPoint.ToFixed(0.00196));
        Assert.AreEqual(0, FixedPoint.ToFixed(-0.00195));
        Assert.AreEqual(-1, FixedPoint.ToFixed(-0.00196));

        // Whole and fractional pixels: 1 px = 256, 100.5 px = 25,728, 0.25 px = 64, 0.1 px = 25.6 → 26.
        Assert.AreEqual(0, FixedPoint.ToFixed(0.0));
        Assert.AreEqual(256, FixedPoint.ToFixed(1.0));
        Assert.AreEqual(-256, FixedPoint.ToFixed(-1.0));
        Assert.AreEqual(25_728, FixedPoint.ToFixed(100.5));
        Assert.AreEqual(64, FixedPoint.ToFixed(0.25));
        Assert.AreEqual(26, FixedPoint.ToFixed(0.1));
        Assert.AreEqual(0, FixedPoint.ToFixed(-0.0));
    }

    [TestMethod]
    public void ToFixed_AtPlusAndMinusTwoToTheTwentyThird_NeverOverflows()
    {
        // −2^23 × 256 = −2^31 is int.MinValue exactly.
        Assert.AreEqual(int.MinValue, FixedPoint.ToFixed(-FixedPoint.MaxCoordinate));

        // 2^23 × 256 = 2^31 is one above int.MaxValue; the conversion saturates, and so does the last step below it that is a tie.
        Assert.AreEqual(int.MaxValue, FixedPoint.ToFixed(FixedPoint.MaxCoordinate));
        Assert.AreEqual(int.MaxValue, FixedPoint.ToFixed(FixedPoint.MaxCoordinate - (1.0 / 512)));

        // The largest representable coordinate is 2^23 − 1/256 and converts exactly.
        Assert.AreEqual(int.MaxValue, FixedPoint.ToFixed(FixedPoint.MaxCoordinate - (1.0 / 256)));
        Assert.AreEqual(int.MaxValue - 1, FixedPoint.ToFixed(FixedPoint.MaxCoordinate - (2.0 / 256)));
        Assert.AreEqual(int.MinValue + 1, FixedPoint.ToFixed(-FixedPoint.MaxCoordinate + (1.0 / 256)));

        // Far beyond the range, in both widths.
        Assert.AreEqual(int.MaxValue, FixedPoint.ToFixed(1e30));
        Assert.AreEqual(int.MinValue, FixedPoint.ToFixed(-1e30));
        Assert.AreEqual(int.MaxValue, FixedPoint.ToFixed(float.MaxValue));
        Assert.AreEqual(int.MinValue, FixedPoint.ToFixed(float.MinValue));
        Assert.AreEqual(int.MaxValue, FixedPoint.ToFixed(double.PositiveInfinity));
        Assert.AreEqual(int.MinValue, FixedPoint.ToFixed(double.NegativeInfinity));
    }

    [TestMethod]
    public void ToFixed_OfNaN_IsZero()
    {
        Assert.AreEqual(0, FixedPoint.ToFixed(double.NaN));
        Assert.AreEqual(0, FixedPoint.ToFixed(float.NaN));
    }

    [TestMethod]
    public void ToPixels_UndoesTheConversionOfEveryFixedValue()
    {
        int[] values = [0, 1, 255, 256, 257, -1, -255, -256, -257, 25_728, int.MaxValue, int.MinValue];
        foreach (int value in values)
        {
            Assert.AreEqual(value, FixedPoint.ToFixed(FixedPoint.ToPixels(value)), $"value {value}");
        }

        Assert.AreEqual(0.5, FixedPoint.ToPixels(128));
        Assert.AreEqual(-FixedPoint.MaxCoordinate, FixedPoint.ToPixels(int.MinValue));
    }

    [TestMethod]
    public void CellOfAndFractionOf_SplitAtThePixelBoundaryAlsoBelowZero()
    {
        // 513 = 2 × 256 + 1; −1 is the last 1/256 before pixel 0, so it lies in pixel −1 at 255; −256 is the start of pixel −1.
        (int Value, int Cell, int Fraction)[] cases =
        [
            (0, 0, 0),
            (255, 0, 255),
            (256, 1, 0),
            (513, 2, 1),
            (-1, -1, 255),
            (-256, -1, 0),
            (-257, -2, 255),
            (int.MaxValue, 8_388_607, 255),
            (int.MinValue, -8_388_608, 0),
        ];

        foreach ((int value, int cell, int fraction) in cases)
        {
            Assert.AreEqual(cell, FixedPoint.CellOf(value), $"cell of {value}");
            Assert.AreEqual(fraction, FixedPoint.FractionOf(value), $"fraction of {value}");
            Assert.AreEqual((long)value, ((long)cell * FixedPoint.One) + fraction, $"recomposed {value}");
        }
    }
}
