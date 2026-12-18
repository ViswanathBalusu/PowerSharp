// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Compositing;

/// <summary>
/// The division by 255 of the compositor (T25.01.06, FR-RAS-046, RR-RAS-003, spec 25 section 6.4): div255(x) = (x + 128 + ((x + 128) &gt;&gt; 8)) &gt;&gt; 8
/// is the nearest integer to x ÷ 255 for every product of two 8-bit values. The expected value is computed from the exact rational
/// x ÷ 255 with integer arithmetic only, never from the formula under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-046")]
[Requirement("RR-RAS-003")]
public sealed class Div255Tests
{
    // round(x / 255) for non-negative x: floor((2x + 255) / 510). x / 255 is never a half-integer, so the tie rule is not exercised.
    private static int ExactRound(int x)
    {
        return ((2 * x) + 255) / 510;
    }

    [TestMethod]
    public void Divide_IsTheNearestIntegerToXOver255_ForEveryProductOfTwoBytes()
    {
        for (int x = 0; x <= 65_025; x++)
        {
            Assert.AreEqual(ExactRound(x), Div255.Divide(x), $"x = {x}");
        }
    }

    [TestMethod]
    public void Divide_HitsTheHandCheckedValues()
    {
        // 127 / 255 = 0.498 rounds down, 128 / 255 = 0.502 rounds up; 255 x k is exact; the largest product gives 255.
        Assert.AreEqual(0, Div255.Divide(0));
        Assert.AreEqual(0, Div255.Divide(127));
        Assert.AreEqual(1, Div255.Divide(128));
        Assert.AreEqual(1, Div255.Divide(255));
        Assert.AreEqual(1, Div255.Divide(382));
        Assert.AreEqual(2, Div255.Divide(383));
        Assert.AreEqual(128, Div255.Divide(255 * 128));
        Assert.AreEqual(255, Div255.Divide(65_025));
    }

    [TestMethod]
    public void Multiply_Leaves255AsTheIdentityAndZeroAsZero()
    {
        for (int value = 0; value <= 255; value++)
        {
            Assert.AreEqual(value, Div255.Multiply((byte)value, 255));
            Assert.AreEqual(value, Div255.Multiply(255, (byte)value));
            Assert.AreEqual(0, Div255.Multiply((byte)value, 0));
        }
    }

    [TestMethod]
    public void Multiply_IsCommutativeAndMatchesTheExactRounding()
    {
        for (int a = 0; a <= 255; a++)
        {
            for (int b = a; b <= 255; b++)
            {
                byte product = Div255.Multiply((byte)a, (byte)b);
                Assert.AreEqual(ExactRound(a * b), product, $"{a} x {b}");
                Assert.AreEqual(product, Div255.Multiply((byte)b, (byte)a));
            }
        }
    }
}
