// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Coverage;

/// <summary>
/// The fill-rule fold and the 8-bit rounding of the coverage numerator (T25.01.04, FR-RAS-042, RR-RAS-002, spec 25 section 6.3 steps
/// 5 and 6). The numerators are in units of 1/131,072 of a pixel; the expected bytes are worked out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-042")]
[Requirement("RR-RAS-002")]
public sealed class FillRuleResolverTests
{
    [TestMethod]
    // NonZero: min(131,072, |n|), then (f × 255 + 65,536) >> 17.
    [DataRow(FillRule.NonZero, 0, 0)]
    [DataRow(FillRule.NonZero, 131_072, 255)]
    [DataRow(FillRule.NonZero, -131_072, 255)]
    [DataRow(FillRule.NonZero, 262_144, 255)]
    [DataRow(FillRule.NonZero, 65_536, 128)] // 127.5 rounds up
    [DataRow(FillRule.NonZero, 32_768, 64)] // 63.75
    [DataRow(FillRule.NonZero, -32_768, 64)]
    [DataRow(FillRule.NonZero, 98_304, 191)] // 191.25
    [DataRow(FillRule.NonZero, 257, 0)] // 0.4999 of a step
    [DataRow(FillRule.NonZero, 258, 1)] // just past half a step
    [DataRow(FillRule.NonZero, int.MaxValue, 255)]
    [DataRow(FillRule.NonZero, int.MinValue, 255)]
    // EvenOdd: |n| mod 262,144, folded to 262,144 − f when f > 131,072.
    [DataRow(FillRule.EvenOdd, 0, 0)]
    [DataRow(FillRule.EvenOdd, 131_072, 255)]
    [DataRow(FillRule.EvenOdd, -131_072, 255)]
    [DataRow(FillRule.EvenOdd, 262_144, 0)]
    [DataRow(FillRule.EvenOdd, -262_144, 0)]
    [DataRow(FillRule.EvenOdd, 196_608, 128)] // 1.5 → 0.5
    [DataRow(FillRule.EvenOdd, 327_680, 128)] // 2.5 → 0.5
    [DataRow(FillRule.EvenOdd, 393_216, 255)] // 3 → 1
    [DataRow(FillRule.EvenOdd, 524_288, 0)] // 4 → 0
    [DataRow(FillRule.EvenOdd, 65_536, 128)]
    [DataRow(FillRule.EvenOdd, 229_376, 64)] // 1.75 → 0.25
    [DataRow(FillRule.EvenOdd, int.MinValue, 0)] // 2^31 = 8,192 × 262,144
    [DataRow(FillRule.EvenOdd, int.MaxValue, 0)] // 2^31 − 1 ≡ 262,143 → f = 1 → 0
    public void Resolve_FollowsTheSpec(FillRule rule, int numerator, int expected)
    {
        Assert.AreEqual((byte)expected, FillRuleResolver.Resolve(rule, numerator));
    }

    [TestMethod]
    public void ToByte_EqualsTheRoundedCoverageForEveryValue()
    {
        // round(f ÷ 131,072 × 255), halves up, in doubles: f × 255 is below 2^25 and the division by a power of two is exact.
        for (int f = 0; f <= FillRuleResolver.FullCoverage; f++)
        {
            byte expected = (byte)Math.Floor(f * 255.0 / 131_072 + 0.5);
            Assert.AreEqual(expected, FillRuleResolver.ToByte(f), $"f = {f}");
        }
    }

    [TestMethod]
    public void Fold_StaysInRangeAndIsSymmetric()
    {
        int[] samples = [0, 1, 255, 65_535, 131_071, 131_072, 131_073, 262_143, 262_144, 262_145, 1_000_003, int.MaxValue];
        foreach (int n in samples)
        {
            foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
            {
                int f = FillRuleResolver.Fold(rule, n);
                Assert.IsTrue(f is >= 0 and <= FillRuleResolver.FullCoverage, $"{rule} {n} gave {f}");
                Assert.AreEqual(f, FillRuleResolver.Fold(rule, -n), $"{rule} ±{n}");
            }
        }
    }

    [TestMethod]
    public void EvenOdd_IsATriangleWaveOfPeriodTwoPixels()
    {
        // Independent triangle wave: the distance from n to the nearest multiple of 262,144.
        for (int n = -600_000; n <= 600_000; n += 997)
        {
            int distance = Math.Abs(n) % 262_144;
            distance = Math.Min(distance, 262_144 - distance);
            Assert.AreEqual(distance, FillRuleResolver.Fold(FillRule.EvenOdd, n), $"n = {n}");
        }
    }

    [TestMethod]
    public void UnknownRule_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FillRuleResolver.Fold((FillRule)2, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FillRuleResolver.Resolve((FillRule)(-1), 1));
    }
}
