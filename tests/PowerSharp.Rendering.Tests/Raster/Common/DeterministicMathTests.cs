// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Common;

/// <summary>
/// The transcendental functions that the raster backend uses in result-defining paths (T25.03.02, FR-RAS-140): <c>Exp</c> for the weights of
/// blur kernels, <c>Atan2</c> for sweep gradients and <c>Pow</c>, through the sRGB transfer functions, for <c>LinearSrgb</c> gradient tables.
/// The accuracy is checked against the platform functions on dense grids of exactly representable inputs (the references are accurate to
/// about one unit in the last place, so the allowed distance is 2); the golden hash pins the bit patterns of 4,000 results, so that a result
/// that differs on any RID, runtime or compiler setting fails. The algorithms themselves are tested in depth in the tests of
/// <c>PowerSharp.Primitives</c> (T04.02.01 and T04.02.02) against arbitrary-precision references.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-140")]
public sealed class DeterministicMathTests
{
    // The SHA-256 of the little-endian bit patterns of GoldenResults(), in order. It was computed on x64 from the implementation of
    // T04.02.01 and T04.02.02 after every result had passed the 2-ULP checks below, and it must be reproduced on every Tier 1 leg.
    private const string GoldenHash = "5090A7DEE2CB11D1A5424469070A5EFAD9F3648330AF819844684001F1067AD2";

    [TestMethod]
    public void Exp_OverTheBlurKernelDomain_IsWithinTwoUlpOfTheReference()
    {
        // exp(−d² ÷ 2σ²) takes arguments from 0 down to about −4.5 for a kernel of 3σ, and the grid reaches far below that.
        for (int i = 0; i <= 60 * 256; i++)
        {
            double x = -i / 256.0;

            AssertWithinUlps(Math.Exp(x), DeterministicMath.Exp(x), 2, $"exp({x})");
        }
    }

    [TestMethod]
    public void Exp_OfKnownArguments_HasTheExactBitPatterns()
    {
        Assert.AreEqual(0x3FF0000000000000UL, BitConverter.DoubleToUInt64Bits(DeterministicMath.Exp(0.0)));
        Assert.AreEqual(0.0, DeterministicMath.Exp(-800.0));
        Assert.IsTrue(double.IsPositiveInfinity(DeterministicMath.Exp(800.0)));
    }

    [TestMethod]
    public void Atan2_OverADenseGrid_IsWithinTwoUlpOfTheReference()
    {
        for (int yi = -64; yi <= 64; yi++)
        {
            for (int xi = -64; xi <= 64; xi++)
            {
                double y = yi / 8.0;
                double x = xi / 8.0;

                AssertWithinUlps(Math.Atan2(y, x), DeterministicMath.Atan2(y, x), 2, $"atan2({y}, {x})");
            }
        }
    }

    [TestMethod]
    public void Atan2_OfTheAxesAndDiagonals_IsTheCorrectlyRoundedAngle()
    {
        // The correctly rounded doubles of π, π/2 and π/4 are the constants of System.Math, which are decimal literals of the exact values.
        Assert.AreEqual(0.0, DeterministicMath.Atan2(0.0, 1.0));
        Assert.AreEqual(Math.PI / 2.0, DeterministicMath.Atan2(1.0, 0.0));
        Assert.AreEqual(-Math.PI / 2.0, DeterministicMath.Atan2(-1.0, 0.0));
        Assert.AreEqual(Math.PI, DeterministicMath.Atan2(0.0, -1.0));
        Assert.AreEqual(Math.PI / 4.0, DeterministicMath.Atan2(1.0, 1.0));
        Assert.AreEqual(3.0 * Math.PI / 4.0, DeterministicMath.Atan2(1.0, -1.0), 4e-16);
    }

    [TestMethod]
    public void TheSrgbTransferFunctions_MatchTheDefinitionForEveryEightBitValue()
    {
        for (int v = 0; v <= 255; v++)
        {
            double encoded = v / 255.0;
            double linear = encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4);

            Assert.AreEqual(linear, SrgbTransfer.Decode(encoded), 1e-15, $"decode {v}");
            Assert.AreEqual(encoded, SrgbTransfer.Encode(linear), 1e-15, $"encode {v}");
        }
    }

    [TestMethod]
    public void Pow_ForTheSrgbExponents_IsWithinTwoUlpOfTheReference()
    {
        for (int i = 1; i <= 1000; i++)
        {
            double x = i / 1001.0;

            AssertWithinUlps(Math.Pow(x, 2.4), DeterministicMath.Pow(x, 2.4), 2, $"pow({x}, 2.4)");
            AssertWithinUlps(Math.Pow(x, 1.0 / 2.4), DeterministicMath.Pow(x, 1.0 / 2.4), 2, $"pow({x}, 1/2.4)");
        }
    }

    [TestMethod]
    public void TheGoldenResults_AreWithinTwoUlpOfTheReferenceAndHaveTheGoldenHash()
    {
        double[] results = GoldenResults();

        Assert.AreEqual(4000, results.Length);
        for (int i = 0; i < 1000; i++)
        {
            AssertWithinUlps(Math.Exp(ExpInput(i)), results[i], 2, $"exp {i}");
            AssertWithinUlps(Math.Atan2(AtanY(i), AtanX(i)), results[1000 + i], 2, $"atan2 {i}");
            AssertWithinUlps(Math.Pow(PowBase(i), 2.4), results[2000 + i], 2, $"pow 2.4 {i}");
            AssertWithinUlps(Math.Pow(PowBase(i), 1.0 / 2.4), results[3000 + i], 2, $"pow 1/2.4 {i}");
        }

        Assert.AreEqual(GoldenHash, Hash(results));
    }

    // 1,000 arguments of each function from integers and exact scalings, so that the inputs are the same on every platform.
    private static double ExpInput(int i)
    {
        return -i * 0.0625;
    }

    private static double AtanY(int i)
    {
        return (((i * 37) % 201) - 100) / 8.0;
    }

    private static double AtanX(int i)
    {
        return (((i * 91) % 203) - 101) / 8.0;
    }

    private static double PowBase(int i)
    {
        return (i + 1) / 1001.0;
    }

    private static double[] GoldenResults()
    {
        double[] results = new double[4000];
        for (int i = 0; i < 1000; i++)
        {
            results[i] = DeterministicMath.Exp(ExpInput(i));
            results[1000 + i] = DeterministicMath.Atan2(AtanY(i), AtanX(i));
            results[2000 + i] = DeterministicMath.Pow(PowBase(i), 2.4);
            results[3000 + i] = DeterministicMath.Pow(PowBase(i), 1.0 / 2.4);
        }

        return results;
    }

    private static string Hash(double[] values)
    {
        byte[] bytes = new byte[values.Length * 8];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(i * 8), BitConverter.DoubleToUInt64Bits(values[i]));
        }

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    // The distance in units in the last place; results of the same sign are ordered like their bit patterns, and zero must be exact.
    private static void AssertWithinUlps(double expected, double actual, long maxUlps, string where)
    {
        if (expected == 0.0 || actual == 0.0)
        {
            Assert.AreEqual(expected, actual, where);
            return;
        }

        Assert.AreEqual(Math.Sign(expected), Math.Sign(actual), where);
        long distance = Math.Abs(BitConverter.DoubleToInt64Bits(Math.Abs(expected)) - BitConverter.DoubleToInt64Bits(Math.Abs(actual)));
        Assert.IsTrue(distance <= maxUlps, $"{where}: expected {expected:R}, actual {actual:R}, {distance} ULP apart");
    }
}
