// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

// T04.01.03: master units, twips, centipoints and hundredths of a millimeter (FR-CORE-021, FR-CORE-022, FR-CORE-026).
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LegacyUnitTests
{
    private static readonly RoundingMode[] s_allModes =
    [
        RoundingMode.NearestAwayFromZero,
        RoundingMode.NearestEven,
        RoundingMode.TowardZero,
        RoundingMode.Floor,
        RoundingMode.Ceiling,
    ];

    private static readonly long[] s_sampleEmus =
    [
        0, 1, -1, 2, -2, 126, 127, 128, 179, 180, 181, 317, 318, 635, 636, 1_587, 1_588, 3_174, 3_175, 3_176,
        -179, -180, -181, -318, -1_587, -1_588, -3_175, 914_400, -914_400, 123_456_789, -123_456_789,
        long.MaxValue, long.MaxValue - 1, long.MinValue, long.MinValue + 1,
    ];

    // ---- FromMasterUnits (FR-CORE-022) ----

    [TestMethod]
    [Requirement("FR-CORE-022")]
    [DataRow(0L, 0L)]
    [DataRow(1L, 1_588L)]
    [DataRow(3L, 4_763L)]
    [DataRow(5L, 7_938L)]
    [DataRow(2L, 3_175L)]
    [DataRow(576L, 914_400L)]
    [DataRow(-1L, -1_588L)]
    [DataRow(-3L, -4_763L)]
    [DataRow(-5L, -7_938L)]
    [DataRow(-2L, -3_175L)]
    [DataRow(-576L, -914_400L)]
    public void FromMasterUnits_RoundsHalfEmuAwayFromZero(long masterUnits, long expectedEmu)
    {
        Assert.AreEqual(expectedEmu, Length.FromMasterUnits(masterUnits).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-022")]
    public void FromMasterUnits_MatchesTheExactQuotientForOddAndEvenCounts()
    {
        for (long count = -2_000; count <= 2_000; count++)
        {
            long expected = (long)Reference(new BigInteger(count) * 3_175, 2, RoundingMode.NearestAwayFromZero);

            Assert.AreEqual(expected, Length.FromMasterUnits(count).Emu, $"{count} master units");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-022")]
    public void FromMasterUnits_SmallestTieIsHalfAnEmuAwayFromZero()
    {
        // 1 master unit is 1,587.5 EMU: the result is the next EMU away from zero on both sides.
        Assert.IsTrue(Length.FromMasterUnits(1).Emu > 1_587.5);
        Assert.IsTrue(Length.FromMasterUnits(-1).Emu < -1_587.5);
        Assert.AreEqual(-Length.FromMasterUnits(7), Length.FromMasterUnits(-7));
    }

    [TestMethod]
    [Requirement("FR-CORE-022")]
    public void FromMasterUnits_AtTheInt64Limit_ThrowsOnlyWhenTheResultDoesNotFit()
    {
        BigInteger max = long.MaxValue;
        BigInteger min = long.MinValue;
        long approximateLimit = (long)(max * 2 / 3_175);

        for (long count = approximateLimit - 3; count <= approximateLimit + 3; count++)
        {
            AssertFromMasterUnitsMatchesReference(count, max, min);
            AssertFromMasterUnitsMatchesReference(-count, max, min);
        }

        Assert.Throws<OverflowException>(() => Length.FromMasterUnits(long.MaxValue));
        Assert.Throws<OverflowException>(() => Length.FromMasterUnits(long.MinValue));
    }

    // ---- exact integer multiplications (FR-CORE-021) ----

    [TestMethod]
    [Requirement("FR-CORE-021")]
    public void FromTwips_FromCentipoints_FromHundredthsOfMillimeter_AreExactMultiplications()
    {
        long[] counts = [0, 1, -1, 17, -17, 1_000_000, -1_000_000];
        foreach (long count in counts)
        {
            Assert.AreEqual(count * 635, Length.FromTwips(count).Emu);
            Assert.AreEqual(count * 127, Length.FromCentipoints(count).Emu);
            Assert.AreEqual(count * 360, Length.FromHundredthsOfMillimeter(count).Emu);
        }

        // 20 twips are a point, 100 centipoints are a point, 100 hundredths of a millimeter are a millimeter.
        Assert.AreEqual(Length.FromPoints(1), Length.FromTwips(20));
        Assert.AreEqual(Length.FromPoints(1), Length.FromCentipoints(100));
        Assert.AreEqual(Length.FromMillimeters(1), Length.FromHundredthsOfMillimeter(100));
    }

    [TestMethod]
    [Requirement("FR-CORE-021")]
    public void FromTwips_AtTheInt64Limit_ThrowsOnlyWhenTheProductDoesNotFit()
    {
        AssertLimit(635, Length.FromTwips);
    }

    [TestMethod]
    [Requirement("FR-CORE-021")]
    public void FromCentipoints_AtTheInt64Limit_ThrowsOnlyWhenTheProductDoesNotFit()
    {
        AssertLimit(127, Length.FromCentipoints);
    }

    [TestMethod]
    [Requirement("FR-CORE-021")]
    public void FromHundredthsOfMillimeter_AtTheInt64Limit_ThrowsOnlyWhenTheProductDoesNotFit()
    {
        AssertLimit(360, Length.FromHundredthsOfMillimeter);
    }

    [TestMethod]
    [Requirement("FR-CORE-021")]
    public void FromIntegralUnits_Overflow_IsCheckedEvenInAnUncheckedContext()
    {
        Assert.Throws<OverflowException>(() => unchecked(Length.FromTwips(long.MaxValue)));
        Assert.Throws<OverflowException>(() => unchecked(Length.FromCentipoints(long.MinValue)));
        Assert.Throws<OverflowException>(() => unchecked(Length.FromHundredthsOfMillimeter(long.MaxValue)));
    }

    // ---- ToTwips, ToCentipoints, ToHundredthsOfMillimeter, ToMasterUnits (FR-CORE-026) ----

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_EveryMode_MatchesTheExactQuotient()
    {
        foreach (long emu in s_sampleEmus)
        {
            var length = new Length(emu);
            foreach (RoundingMode mode in s_allModes)
            {
                string context = $"{emu} EMU, {mode}";
                Assert.AreEqual((long)Reference(emu, 635, mode), length.ToTwips(mode), "twips " + context);
                Assert.AreEqual((long)Reference(emu, 127, mode), length.ToCentipoints(mode), "centipoints " + context);
                Assert.AreEqual((long)Reference(emu, 360, mode), length.ToHundredthsOfMillimeter(mode), "hundredths of a millimeter " + context);
                Assert.AreEqual((long)Reference(new BigInteger(emu) * 2, 3_175, mode), length.ToMasterUnits(mode), "master units " + context);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_DefaultMode_IsNearestAwayFromZero()
    {
        foreach (long emu in s_sampleEmus)
        {
            var length = new Length(emu);

            Assert.AreEqual(length.ToTwips(RoundingMode.NearestAwayFromZero), length.ToTwips());
            Assert.AreEqual(length.ToCentipoints(RoundingMode.NearestAwayFromZero), length.ToCentipoints());
            Assert.AreEqual(length.ToHundredthsOfMillimeter(RoundingMode.NearestAwayFromZero), length.ToHundredthsOfMillimeter());
            Assert.AreEqual(length.ToMasterUnits(RoundingMode.NearestAwayFromZero), length.ToMasterUnits());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    [DataRow(180L, RoundingMode.NearestAwayFromZero, 1L)]
    [DataRow(180L, RoundingMode.NearestEven, 0L)]
    [DataRow(180L, RoundingMode.TowardZero, 0L)]
    [DataRow(180L, RoundingMode.Floor, 0L)]
    [DataRow(180L, RoundingMode.Ceiling, 1L)]
    [DataRow(-180L, RoundingMode.NearestAwayFromZero, -1L)]
    [DataRow(-180L, RoundingMode.NearestEven, 0L)]
    [DataRow(-180L, RoundingMode.TowardZero, 0L)]
    [DataRow(-180L, RoundingMode.Floor, -1L)]
    [DataRow(-180L, RoundingMode.Ceiling, 0L)]
    [DataRow(540L, RoundingMode.NearestAwayFromZero, 2L)]
    [DataRow(540L, RoundingMode.NearestEven, 2L)]
    [DataRow(540L, RoundingMode.TowardZero, 1L)]
    [DataRow(540L, RoundingMode.Floor, 1L)]
    [DataRow(540L, RoundingMode.Ceiling, 2L)]
    [DataRow(900L, RoundingMode.NearestEven, 2L)]
    [DataRow(-540L, RoundingMode.NearestAwayFromZero, -2L)]
    [DataRow(-540L, RoundingMode.NearestEven, -2L)]
    [DataRow(-540L, RoundingMode.TowardZero, -1L)]
    [DataRow(-540L, RoundingMode.Floor, -2L)]
    [DataRow(-540L, RoundingMode.Ceiling, -1L)]
    public void ToHundredthsOfMillimeter_ExactTies_FollowTheMode(long emu, RoundingMode mode, long expected)
    {
        // 360 EMU per hundredth of a millimeter is even, so 180, 540, 900 EMU are exact halves.
        Assert.AreEqual(expected, new Length(emu).ToHundredthsOfMillimeter(mode));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    [DataRow(1L, RoundingMode.NearestAwayFromZero, 0L, 0L)]
    [DataRow(1L, RoundingMode.NearestEven, 0L, 0L)]
    [DataRow(1L, RoundingMode.TowardZero, 0L, 0L)]
    [DataRow(1L, RoundingMode.Floor, 0L, 0L)]
    [DataRow(1L, RoundingMode.Ceiling, 1L, 1L)]
    [DataRow(-1L, RoundingMode.NearestAwayFromZero, 0L, 0L)]
    [DataRow(-1L, RoundingMode.NearestEven, 0L, 0L)]
    [DataRow(-1L, RoundingMode.TowardZero, 0L, 0L)]
    [DataRow(-1L, RoundingMode.Floor, -1L, -1L)]
    [DataRow(-1L, RoundingMode.Ceiling, 0L, 0L)]
    [DataRow(-318L, RoundingMode.NearestAwayFromZero, -1L, -3L)]
    [DataRow(-318L, RoundingMode.NearestEven, -1L, -3L)]
    [DataRow(-318L, RoundingMode.TowardZero, 0L, -2L)]
    [DataRow(-318L, RoundingMode.Floor, -1L, -3L)]
    [DataRow(-318L, RoundingMode.Ceiling, 0L, -2L)]
    [DataRow(318L, RoundingMode.NearestAwayFromZero, 1L, 3L)]
    [DataRow(318L, RoundingMode.Floor, 0L, 2L)]
    [DataRow(318L, RoundingMode.Ceiling, 1L, 3L)]
    public void ToTwipsAndCentipoints_NegativeAndPositiveFractions_FollowTheMode(long emu, RoundingMode mode, long expectedTwips, long expectedCentipoints)
    {
        // 318 EMU is 0.5008 twip and 2.504 centipoints; 1 EMU is 0.0016 twip and 0.0079 centipoint.
        var length = new Length(emu);

        Assert.AreEqual(expectedTwips, length.ToTwips(mode));
        Assert.AreEqual(expectedCentipoints, length.ToCentipoints(mode));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    [DataRow(1_587L, RoundingMode.NearestAwayFromZero, 1L)]
    [DataRow(1_587L, RoundingMode.TowardZero, 0L)]
    [DataRow(1_587L, RoundingMode.Floor, 0L)]
    [DataRow(1_587L, RoundingMode.Ceiling, 1L)]
    [DataRow(-1_587L, RoundingMode.NearestAwayFromZero, -1L)]
    [DataRow(-1_587L, RoundingMode.NearestEven, -1L)]
    [DataRow(-1_587L, RoundingMode.TowardZero, 0L)]
    [DataRow(-1_587L, RoundingMode.Floor, -1L)]
    [DataRow(-1_587L, RoundingMode.Ceiling, 0L)]
    [DataRow(1_588L, RoundingMode.NearestAwayFromZero, 1L)]
    [DataRow(1_588L, RoundingMode.Ceiling, 2L)]
    [DataRow(1_588L, RoundingMode.Floor, 1L)]
    [DataRow(-1_588L, RoundingMode.Floor, -2L)]
    [DataRow(-1_588L, RoundingMode.Ceiling, -1L)]
    [DataRow(2_380L, RoundingMode.NearestAwayFromZero, 1L)]
    [DataRow(2_381L, RoundingMode.NearestAwayFromZero, 1L)]
    [DataRow(2_382L, RoundingMode.NearestAwayFromZero, 2L)]
    [DataRow(-2_382L, RoundingMode.NearestAwayFromZero, -2L)]
    public void ToMasterUnits_FractionsOfAMasterUnit_FollowTheMode(long emu, RoundingMode mode, long expected)
    {
        // 1,587.5 EMU is one master unit; 2,381 EMU is 1.49984 and 2,382 EMU is 1.50047 master units.
        // There are no exact ties: 3,175 is odd, so emu × 2 / 3,175 is never a half.
        Assert.AreEqual(expected, new Length(emu).ToMasterUnits(mode));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_WholeMultiples_AreExactForEveryMode()
    {
        long[] counts = [0, 1, -1, 3, -7, 1_000, -123_456];
        foreach (long count in counts)
        {
            foreach (RoundingMode mode in s_allModes)
            {
                Assert.AreEqual(count, Length.FromTwips(count).ToTwips(mode));
                Assert.AreEqual(count, Length.FromCentipoints(count).ToCentipoints(mode));
                Assert.AreEqual(count, Length.FromHundredthsOfMillimeter(count).ToHundredthsOfMillimeter(mode));

                // An even number of master units is a whole number of EMU, so it converts back exactly.
                Assert.AreEqual(count * 2, Length.FromMasterUnits(count * 2).ToMasterUnits(mode));
            }
        }

        // An odd number of master units is a half EMU; converting it back with nearest rounding returns the count.
        Assert.AreEqual(3L, Length.FromMasterUnits(3).ToMasterUnits(RoundingMode.NearestAwayFromZero));
        Assert.AreEqual(-3L, Length.FromMasterUnits(-3).ToMasterUnits(RoundingMode.NearestAwayFromZero));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToMasterUnits_AtTheInt64Limit_DoesNotOverflow()
    {
        // emu × 2 does not fit in 64 bits; the quotient is computed in 128 bits.
        long expectedMax = (long)Reference(new BigInteger(long.MaxValue) * 2, 3_175, RoundingMode.NearestAwayFromZero);
        long expectedMin = (long)Reference(new BigInteger(long.MinValue) * 2, 3_175, RoundingMode.NearestAwayFromZero);

        Assert.AreEqual(expectedMax, new Length(long.MaxValue).ToMasterUnits());
        Assert.AreEqual(expectedMin, new Length(long.MinValue).ToMasterUnits());
        Assert.AreEqual(-expectedMax, new Length(-long.MaxValue).ToMasterUnits());
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_AtTheInt64Limit_MatchTheQuotient()
    {
        var max = new Length(long.MaxValue);
        var min = new Length(long.MinValue);

        Assert.AreEqual(long.MaxValue / 635, max.ToTwips(RoundingMode.TowardZero));
        Assert.AreEqual(long.MinValue / 635, min.ToTwips(RoundingMode.TowardZero));
        Assert.AreEqual(long.MaxValue / 127, max.ToCentipoints(RoundingMode.TowardZero));
        Assert.AreEqual(long.MinValue / 360, min.ToHundredthsOfMillimeter(RoundingMode.TowardZero));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_UndefinedMode_ThrowsArgumentOutOfRange()
    {
        var length = new Length(1_000);
        var undefined = (RoundingMode)99;

        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToTwips(undefined));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToCentipoints(undefined));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToHundredthsOfMillimeter(undefined));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToMasterUnits(undefined));
    }

    private static void AssertLimit(long factor, Func<long, Length> convert)
    {
        long largest = long.MaxValue / factor;
        long smallest = long.MinValue / factor;

        Assert.AreEqual(largest * factor, convert(largest).Emu);
        Assert.AreEqual(smallest * factor, convert(smallest).Emu);
        Assert.Throws<OverflowException>(() => convert(largest + 1));
        Assert.Throws<OverflowException>(() => convert(smallest - 1));
        Assert.Throws<OverflowException>(() => convert(long.MaxValue));
        Assert.Throws<OverflowException>(() => convert(long.MinValue));
    }

    private static void AssertFromMasterUnitsMatchesReference(long count, BigInteger max, BigInteger min)
    {
        BigInteger expected = Reference(new BigInteger(count) * 3_175, 2, RoundingMode.NearestAwayFromZero);
        if (expected >= min && expected <= max)
        {
            Assert.AreEqual((long)expected, Length.FromMasterUnits(count).Emu, $"{count} master units");
        }
        else
        {
            Assert.Throws<OverflowException>(() => Length.FromMasterUnits(count));
        }
    }

    // The exact quotient numerator / denominator (denominator > 0), rounded with the mode, in arbitrary precision.
    private static BigInteger Reference(BigInteger numerator, BigInteger denominator, RoundingMode mode)
    {
        var floor = BigInteger.DivRem(numerator, denominator, out BigInteger remainder);
        if (remainder.Sign < 0)
        {
            floor -= 1;
            remainder += denominator;
        }

        if (remainder.IsZero)
        {
            return floor;
        }

        switch (mode)
        {
            case RoundingMode.Floor:
                return floor;
            case RoundingMode.Ceiling:
                return floor + 1;
            case RoundingMode.TowardZero:
                return numerator.Sign < 0 ? floor + 1 : floor;
            default:
                BigInteger twice = remainder * 2;
                if (twice < denominator)
                {
                    return floor;
                }

                if (twice > denominator)
                {
                    return floor + 1;
                }

                if (mode == RoundingMode.NearestEven)
                {
                    return floor.IsEven ? floor : floor + 1;
                }

                return numerator.Sign < 0 ? floor : floor + 1;
        }
    }
}
