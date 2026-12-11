// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>Quantization of unit-range components to 8 bits (T04.03.05, FR-CORE-198, RR-CORE-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-198")]
public sealed class QuantizationTests
{
    [TestMethod]
    public void ToByte_ExactHalf_RoundsAwayFromZero()
    {
        // 127.5 / 255 is exactly 0.5, so 0.5 x 255 is the exact tie 127.5.
        Assert.AreEqual((byte)128, Quantization.ToByte(127.5 / 255.0));
        Assert.AreEqual((byte)128, Quantization.ToByte(0.5));
        Assert.AreEqual((byte)128, Quantization.ToByte(0.5f));
        Assert.AreEqual(new Rgba32(128, 128, 128, 128), Quantization.ToRgba32(new ColorF(0.5f, 0.5f, 0.5f, 0.5f)));
        Assert.AreEqual(new Rgba32(128, 128, 128, 128), Quantization.ToRgba32(0.5, 0.5, 0.5, 0.5));
    }

    [TestMethod]
    public void ToByte_ValuesAroundTheTie_RoundToTheNearestInteger()
    {
        Assert.AreEqual((byte)127, Quantization.ToByte(double.BitDecrement(0.5)));
        Assert.AreEqual((byte)128, Quantization.ToByte(double.BitIncrement(0.5)));
        Assert.AreEqual((byte)127, Quantization.ToByte(127.4999 / 255.0));
        Assert.AreEqual((byte)128, Quantization.ToByte(127.5001 / 255.0));
    }

    [TestMethod]
    public void RoundScaled_AllExactHalves_RoundAwayFromZero()
    {
        // Every tie k + 0.5 is exact in double, so the rounding function is tested directly on all of them.
        for (int k = 0; k < 255; k++)
        {
            Assert.AreEqual((double)(k + 1), Quantization.RoundScaled(k + 0.5), $"k = {k}");
        }
    }

    [TestMethod]
    public void ToByte_ClampsOutOfRangeValuesAndMapsNanToZero()
    {
        Assert.AreEqual((byte)0, Quantization.ToByte(-0.001));
        Assert.AreEqual((byte)0, Quantization.ToByte(-0.0));
        Assert.AreEqual((byte)0, Quantization.ToByte(double.NegativeInfinity));
        Assert.AreEqual((byte)0, Quantization.ToByte(double.NaN));
        Assert.AreEqual((byte)0, Quantization.ToByte(float.NaN));
        Assert.AreEqual((byte)255, Quantization.ToByte(1.001));
        Assert.AreEqual((byte)255, Quantization.ToByte(double.PositiveInfinity));
        Assert.AreEqual((byte)255, Quantization.ToByte(float.MaxValue));
        Assert.AreEqual((byte)255, Quantization.ToByte(double.BitDecrement(1.0)));
        Assert.AreEqual((byte)0, Quantization.ToByte(double.Epsilon));
    }

    [TestMethod]
    public void EightBitValues_RoundTripThroughDoubleAndFloat()
    {
        for (int k = 0; k <= 255; k++)
        {
            byte value = (byte)k;
            Assert.AreEqual(value, Quantization.ToByte(Quantization.ToUnit(value)), $"double, k = {k}");
            Assert.AreEqual(value, Quantization.ToByte((float)Quantization.ToUnit(value)), $"float, k = {k}");
        }
    }

    [TestMethod]
    public void ToColorF_AndBack_IsTheIdentityForEveryChannelValue()
    {
        for (int k = 0; k <= 255; k++)
        {
            var color = new Rgba32((byte)k, (byte)(255 - k), (byte)((k * 31) & 0xFF), (byte)((k * 97) & 0xFF));
            Assert.AreEqual(color, Quantization.ToRgba32(Quantization.ToColorF(color)), $"k = {k}");
        }
    }

    [TestMethod]
    public void ToColorF_ProducesUnitRangeComponents()
    {
        Assert.AreEqual(new ColorF(0f, 1f, 0f, 1f), Quantization.ToColorF(new Rgba32(0, 255, 0, 255)));
        Assert.AreEqual(new ColorF(0f, 1f, 0f, 1f), Quantization.ToColorF(new Rgb24(0, 255, 0)));
        Assert.AreEqual((float)(68 / 255.0), Quantization.ToColorF(new Rgb24(68, 114, 196)).R);
    }

    [TestMethod]
    public void ToRgb24_DropsAlpha()
    {
        Assert.AreEqual(new Rgb24(68, 114, 196), Quantization.ToRgb24(Quantization.ToColorF(new Rgb24(68, 114, 196)) with { A = 0.25f }));
    }

    [TestMethod]
    public void ToByte_MatchesTheIntegerRoundingOfAllDyadicInputs()
    {
        // Independent reference: for c = n / 1024 the product 255 n / 1024 is exact in double, and the nearest integer
        // with ties away from zero is (255 n + 512) div 1024 in integer arithmetic.
        for (int n = 0; n <= 1024; n++)
        {
            int expected = ((255 * n) + 512) / 1024;
            Assert.AreEqual((byte)expected, Quantization.ToByte(n / 1024.0), $"n = {n}");
        }
    }
}
