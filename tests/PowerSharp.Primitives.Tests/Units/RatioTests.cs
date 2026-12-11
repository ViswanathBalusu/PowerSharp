// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RatioTests
{
    [TestMethod]
    [Requirement("FR-CORE-060")]
    public void Default_NoArguments_IsZeroUnits()
    {
        Ratio value = default;

        Assert.AreEqual(0, value.Units);
        Assert.AreEqual(Ratio.Zero, value);
    }

    [TestMethod]
    [Requirement("FR-CORE-060")]
    public void Constants_HaveTheSpecValues()
    {
        Assert.AreEqual(100_000, Ratio.UnitsPerWhole);
        Assert.AreEqual(0, Ratio.Zero.Units);
        Assert.AreEqual(100_000, Ratio.One.Units);
        Assert.AreEqual(100.0, Ratio.One.Percent);
        Assert.AreEqual(1.0, Ratio.One.ToFraction());
    }

    [TestMethod]
    [Requirement("FR-CORE-060")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(-100_000)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void Constructor_AnyUnitCount_KeepsTheValueExactly(int units)
    {
        Assert.AreEqual(units, new Ratio(units).Units);
    }

    // ---- conversion (FR-CORE-061) ----

    [TestMethod]
    [Requirement("FR-CORE-061")]
    public void FromPercentAndFromFraction_CommonValues_GiveTheDocumentedUnits()
    {
        Assert.AreEqual(12_500, Ratio.FromPercent(12.5).Units);
        Assert.AreEqual(12_500, Ratio.FromFraction(0.125).Units);
        Assert.AreEqual(100_000, Ratio.FromPercent(100).Units);
        Assert.AreEqual(100_000, Ratio.FromFraction(1).Units);
        Assert.AreEqual(-3_333, Ratio.FromPercent(-3.333).Units);
        Assert.AreEqual(0, Ratio.FromPercent(0).Units);
        Assert.AreEqual(0, Ratio.FromFraction(-0.0).Units);
        Assert.AreEqual(250_000, Ratio.FromPercent(250).Units);
        Assert.AreEqual(1, Ratio.FromPercent(0.001).Units);
        Assert.AreEqual(1, Ratio.FromFraction(0.00001).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-061")]
    public void FromPercentAndFromFraction_ExactTie_RoundAwayFromZero()
    {
        // 1/16 percent is 62.5 units and 1/64 is 1,562.5 units, both exact in binary.
        Assert.AreEqual(63, Ratio.FromPercent(1.0 / 16).Units);
        Assert.AreEqual(-63, Ratio.FromPercent(-1.0 / 16).Units);
        Assert.AreEqual(188, Ratio.FromPercent(3.0 / 16).Units);
        Assert.AreEqual(1_563, Ratio.FromFraction(1.0 / 64).Units);
        Assert.AreEqual(-1_563, Ratio.FromFraction(-1.0 / 64).Units);
        Assert.AreEqual(0, Ratio.FromFraction(0.4e-5).Units);
        Assert.AreEqual(1, Ratio.FromFraction(0.6e-5).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-061")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(1e300)]
    [DataRow(-1e300)]
    public void From_NonFinite_ThrowsArgumentOutOfRangeException(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ratio.FromPercent(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ratio.FromFraction(value));
    }

    [TestMethod]
    [Requirement("FR-CORE-061")]
    public void From_ResultOutsideTheInt32Range_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ratio.FromPercent(2_147_484));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ratio.FromPercent(-2_147_484));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ratio.FromFraction(21_475));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ratio.FromFraction(-21_475));
        Assert.AreEqual(2_147_483_000, Ratio.FromPercent(2_147_483).Units);
        Assert.AreEqual(2_147_400_000, Ratio.FromFraction(21_474).Units);
        Assert.AreEqual(-2_147_400_000, Ratio.FromFraction(-21_474).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-061")]
    public void RoundTrip_AnyUnits_ThroughPercentAndFraction_ReturnsTheSameUnits()
    {
        Random random = TestRandom.Create();
        List<int> values = [0, 1, -1, 100_000, int.MaxValue, int.MinValue, 12_500];
        for (int i = 0; i < 5_000; i++)
        {
            values.Add(random.Next(int.MinValue, int.MaxValue));
        }

        foreach (int units in values)
        {
            Ratio ratio = new(units);

            Assert.AreEqual(units, Ratio.FromPercent(ratio.Percent).Units, $"percent of {units}");
            Assert.AreEqual(units, Ratio.FromFraction(ratio.ToFraction()).Units, $"fraction of {units}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-060")]
    public void PercentAndToFraction_UseTheDocumentedFormulas()
    {
        Ratio ratio = new(12_345);

        Assert.AreEqual(12_345 / 1_000.0, ratio.Percent);
        Assert.AreEqual(12_345 / 100_000.0, ratio.ToFraction());
        Assert.AreEqual(-50.0, new Ratio(-50_000).Percent);
    }

    // ---- Of(Length) (FR-CORE-062) ----

    [TestMethod]
    [Requirement("FR-CORE-062")]
    public void Of_CommonRatios_ScaleTheLength()
    {
        Assert.AreEqual(457_200L, Ratio.FromPercent(50).Of(new Length(914_400)).Emu);
        Assert.AreEqual(914_400L, Ratio.One.Of(new Length(914_400)).Emu);
        Assert.AreEqual(0L, Ratio.Zero.Of(new Length(914_400)).Emu);
        Assert.AreEqual(1_828_800L, Ratio.FromPercent(200).Of(new Length(914_400)).Emu);
        Assert.AreEqual(-457_200L, Ratio.FromPercent(-50).Of(new Length(914_400)).Emu);
        Assert.AreEqual(-457_200L, Ratio.FromPercent(50).Of(new Length(-914_400)).Emu);
        Assert.AreEqual(0L, Ratio.FromPercent(50).Of(Length.Zero).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-062")]
    public void Of_ExactHalfEmu_RoundsAwayFromZero()
    {
        Assert.AreEqual(1L, new Ratio(50_000).Of(new Length(1)).Emu);
        Assert.AreEqual(-1L, new Ratio(50_000).Of(new Length(-1)).Emu);
        Assert.AreEqual(-1L, new Ratio(-50_000).Of(new Length(1)).Emu);
        Assert.AreEqual(1L, new Ratio(-50_000).Of(new Length(-1)).Emu);
        Assert.AreEqual(2L, new Ratio(50_000).Of(new Length(3)).Emu);
        Assert.AreEqual(1L, new Ratio(25_000).Of(new Length(2)).Emu);
        Assert.AreEqual(1L, new Ratio(1).Of(new Length(50_000)).Emu);
        Assert.AreEqual(-1L, new Ratio(1).Of(new Length(-50_000)).Emu);
        Assert.AreEqual(0L, new Ratio(1).Of(new Length(49_999)).Emu);
        Assert.AreEqual(1L, new Ratio(1).Of(new Length(50_001)).Emu);
        Assert.AreEqual(0L, new Ratio(-1).Of(new Length(49_999)).Emu);
        Assert.AreEqual(-1L, new Ratio(-1).Of(new Length(50_001)).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-062")]
    public void Of_TenThousandRandomPairs_MatchTheBigIntegerReference()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 10_000; i++)
        {
            long emu;
            int units;
            switch (i % 4)
            {
                case 0:
                    // The whole long range with a ratio of at most 100 percent: the result always fits.
                    emu = random.NextInt64(long.MinValue, long.MaxValue);
                    units = random.Next(-100_000, 100_001);
                    break;
                case 1:
                    // Small lengths with any ratio, so that the product exceeds 64 bits only for huge units.
                    emu = random.NextInt64(-1_000_000_000, 1_000_000_000);
                    units = random.Next(int.MinValue, int.MaxValue);
                    break;
                case 2:
                    // Values that make exact halves likely.
                    emu = random.Next(-1_000, 1_000) * 1L;
                    units = random.Next(-100, 100) * 500;
                    break;
                default:
                    emu = random.NextInt64(-4_000_000_000_000_000L, 4_000_000_000_000_000L);
                    units = random.Next(-2_000_000, 2_000_000);
                    break;
            }

            BigInteger expected = ReferenceOf(emu, units);
            if (expected < long.MinValue || expected > long.MaxValue)
            {
                Assert.Throws<OverflowException>(() => new Ratio(units).Of(new Length(emu)));
            }
            else
            {
                Assert.AreEqual((long)expected, new Ratio(units).Of(new Length(emu)).Emu, $"{units} of {emu}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-062")]
    public void Of_ExtremeLengths_AreExactWithoutIntermediateOverflow()
    {
        Assert.AreEqual(long.MaxValue, Ratio.One.Of(new Length(long.MaxValue)).Emu);
        Assert.AreEqual(long.MinValue, Ratio.One.Of(new Length(long.MinValue)).Emu);
        Assert.AreEqual(long.MaxValue / 2, Ratio.FromPercent(50).Of(new Length(long.MaxValue - 1)).Emu);
        Assert.AreEqual(4_611_686_018_427_387_904L, Ratio.FromPercent(50).Of(new Length(long.MaxValue)).Emu);
        Assert.AreEqual(-4_611_686_018_427_387_904L, Ratio.FromPercent(50).Of(new Length(long.MinValue)).Emu);
        Assert.AreEqual((long)ReferenceOf(long.MaxValue, 99_999), Ratio.FromPercent(99.999).Of(new Length(long.MaxValue)).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-062")]
    public void Of_ResultOutsideTheLongRange_ThrowsOverflowException()
    {
        Assert.Throws<OverflowException>(() => new Ratio(int.MaxValue).Of(new Length(long.MaxValue)));
        Assert.Throws<OverflowException>(() => new Ratio(100_001).Of(new Length(long.MaxValue)));
        Assert.Throws<OverflowException>(() => new Ratio(-100_000).Of(new Length(long.MinValue)));
        Assert.Throws<OverflowException>(() => new Ratio(100_001).Of(new Length(long.MinValue)));
    }

    // ---- Clamp, arithmetic, ordering (FR-CORE-064) ----

    [TestMethod]
    [Requirement("FR-CORE-064")]
    public void Clamp_Values_AreLimitedToTheRange()
    {
        Ratio min = Ratio.Zero;
        Ratio max = Ratio.One;

        Assert.AreEqual(Ratio.Zero, new Ratio(-5).Clamp(min, max));
        Assert.AreEqual(Ratio.One, new Ratio(100_001).Clamp(min, max));
        Assert.AreEqual(new Ratio(50_000), new Ratio(50_000).Clamp(min, max));
        Assert.AreEqual(Ratio.Zero, Ratio.Zero.Clamp(min, max));
        Assert.AreEqual(Ratio.One, Ratio.One.Clamp(min, max));
        Assert.AreEqual(new Ratio(7), new Ratio(3).Clamp(new Ratio(7), new Ratio(7)));
        Assert.AreEqual(new Ratio(-10), new Ratio(-20).Clamp(new Ratio(-10), new Ratio(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-064")]
    public void Clamp_MinGreaterThanMax_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Ratio.Zero.Clamp(Ratio.One, Ratio.Zero));
    }

    [TestMethod]
    [Requirement("FR-CORE-064")]
    public void Arithmetic_Operators_AreChecked()
    {
        Assert.AreEqual(150_000, (Ratio.One + new Ratio(50_000)).Units);
        Assert.AreEqual(-50_000, (new Ratio(50_000) - Ratio.One).Units);
        Assert.AreEqual(-100_000, (-Ratio.One).Units);
        Assert.AreEqual(0, (-Ratio.Zero).Units);
        Assert.AreEqual(int.MaxValue, (new Ratio(int.MaxValue - 1) + new Ratio(1)).Units);
        Assert.AreEqual(int.MinValue, (new Ratio(int.MinValue + 1) - new Ratio(1)).Units);

        Assert.Throws<OverflowException>(() => new Ratio(int.MaxValue) + new Ratio(1));
        Assert.Throws<OverflowException>(() => new Ratio(int.MinValue) + new Ratio(-1));
        Assert.Throws<OverflowException>(() => new Ratio(int.MinValue) - new Ratio(1));
        Assert.Throws<OverflowException>(() => new Ratio(int.MaxValue) - new Ratio(-1));
        Assert.Throws<OverflowException>(() => -new Ratio(int.MinValue));
        Assert.Throws<OverflowException>(() => unchecked(new Ratio(int.MaxValue) + new Ratio(1)));
    }

    [TestMethod]
    [Requirement("FR-CORE-064")]
    public void GenericMath_Operators_AreAvailableThroughTheInterfaces()
    {
        Assert.AreEqual(new Ratio(30), Sum<Ratio>(new Ratio(10), new Ratio(20)));
        Assert.AreEqual(new Ratio(-10), Negate<Ratio>(new Ratio(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-064")]
    public void EqualityOrderingAndHashing_UseTheUnitCount()
    {
        Ratio small = new(10);
        Ratio large = new(20);

        Assert.AreEqual(new Ratio(10), small);
        Assert.IsTrue(small == new Ratio(10));
        Assert.IsTrue(small != large);
        Assert.AreEqual(new Ratio(10).GetHashCode(), small.GetHashCode());
        Assert.IsTrue(small < large);
        Assert.IsTrue(small <= large);
        Assert.IsTrue(small <= new Ratio(10));
        Assert.IsTrue(large > small);
        Assert.IsTrue(large >= small);
        Assert.IsTrue(large >= new Ratio(20));
        Assert.IsFalse(small > large);
        Assert.IsFalse(small >= large);
        Assert.IsFalse(large < small);
        Assert.IsFalse(large <= small);
        Assert.IsTrue(small.CompareTo(large) < 0);
        Assert.IsTrue(large.CompareTo(small) > 0);
        Assert.AreEqual(0, small.CompareTo(new Ratio(10)));
        Assert.IsTrue(new Ratio(-1) < Ratio.Zero);
    }

    private static BigInteger ReferenceOf(long emu, int units)
    {
        BigInteger product = (BigInteger)emu * units;
        var quotient = BigInteger.DivRem(product, 100_000, out BigInteger remainder);
        if (BigInteger.Abs(remainder) * 2 >= 100_000)
        {
            quotient += product.Sign;
        }

        return quotient;
    }

    private static T Sum<T>(T left, T right)
        where T : IAdditionOperators<T, T, T>
    {
        return left + right;
    }

    private static T Negate<T>(T value)
        where T : IUnaryNegationOperators<T, T>
    {
        return -value;
    }
}
