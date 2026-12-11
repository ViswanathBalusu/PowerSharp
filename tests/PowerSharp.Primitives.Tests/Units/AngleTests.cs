// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AngleTests
{
    private const int Full = 21_600_000;
    private const int QuarterUnits = 5_400_000;

    [TestMethod]
    [Requirement("FR-CORE-040")]
    public void Default_NoArguments_IsZeroUnits()
    {
        Angle value = default;

        Assert.AreEqual(0, value.Units);
        Assert.AreEqual(Angle.Zero, value);
    }

    [TestMethod]
    [Requirement("FR-CORE-040")]
    public void Constants_HaveTheSpecValues()
    {
        Assert.AreEqual(60_000, Angle.UnitsPerDegree);
        Assert.AreEqual(21_600_000, Angle.FullCircleUnits);
        Assert.AreEqual(0, Angle.Zero.Units);
        Assert.AreEqual(5_400_000, Angle.Quarter.Units);
        Assert.AreEqual(10_800_000, Angle.Half.Units);
        Assert.AreEqual(90.0, Angle.Quarter.Degrees);
        Assert.AreEqual(180.0, Angle.Half.Degrees);
    }

    [TestMethod]
    [Requirement("FR-CORE-040")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void Constructor_AnyUnitCount_KeepsTheValueExactly(int units)
    {
        Assert.AreEqual(units, new Angle(units).Units);
    }

    // ---- conversion (FR-CORE-041, FR-CORE-043) ----

    [TestMethod]
    [Requirement("FR-CORE-041")]
    public void FromDegrees_ExactAndFractionalValues_RoundToTheNearestUnit()
    {
        Assert.AreEqual(0, Angle.FromDegrees(0).Units);
        Assert.AreEqual(5_400_000, Angle.FromDegrees(90).Units);
        Assert.AreEqual(21_600_000, Angle.FromDegrees(360).Units);
        Assert.AreEqual(-5_400_000, Angle.FromDegrees(-90).Units);
        Assert.AreEqual(2_730_000, Angle.FromDegrees(45.5).Units);
        Assert.AreEqual(1, Angle.FromDegrees(1.0 / 60_000).Units);
        Assert.AreEqual(0, Angle.FromDegrees(0.4 / 60_000).Units);
        Assert.AreEqual(1, Angle.FromDegrees(0.6 / 60_000).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    public void FromDegrees_ExactTie_RoundsAwayFromZero()
    {
        // 1/64 degree is 937.5 units, exact in binary.
        Assert.AreEqual(938, Angle.FromDegrees(1.0 / 64).Units);
        Assert.AreEqual(-938, Angle.FromDegrees(-1.0 / 64).Units);
        Assert.AreEqual(2_813, Angle.FromDegrees(3.0 / 64).Units);
        Assert.AreEqual(-2_813, Angle.FromDegrees(-3.0 / 64).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    public void FromRadians_QuarterTurns_GiveExactUnits()
    {
        Assert.AreEqual(5_400_000, Angle.FromRadians(Math.PI / 2).Units);
        Assert.AreEqual(10_800_000, Angle.FromRadians(Math.PI).Units);
        Assert.AreEqual(21_600_000, Angle.FromRadians(2 * Math.PI).Units);
        Assert.AreEqual(-5_400_000, Angle.FromRadians(-Math.PI / 2).Units);
        Assert.AreEqual(0, Angle.FromRadians(0).Units);
        Assert.AreEqual(1_800_000, Angle.FromRadians(Math.PI / 6).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    [Requirement("FR-CORE-043")]
    public void RoundTrip_AnyUnits_ThroughDegreesAndRadians_ReturnsTheSameUnits()
    {
        Random random = TestRandom.Create();
        List<int> values = [0, 1, -1, QuarterUnits, int.MaxValue, int.MinValue, Full, -Full];
        for (int i = 0; i < 5_000; i++)
        {
            values.Add(random.Next(int.MinValue, int.MaxValue));
        }

        foreach (int units in values)
        {
            Angle angle = new(units);

            Assert.AreEqual(units, Angle.FromDegrees(angle.Degrees).Units, $"degrees of {units}");
            Assert.AreEqual(units, Angle.FromRadians(angle.Radians).Units, $"radians of {units}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-043")]
    public void DegreesAndRadians_UseTheDocumentedFormulas()
    {
        Angle angle = new(1_234_567);

        Assert.AreEqual(1_234_567 / 60_000.0, angle.Degrees);
        Assert.AreEqual(1_234_567 * Math.PI / 10_800_000, angle.Radians);
        Assert.AreEqual(Math.PI / 2, Angle.Quarter.Radians, 1e-15);
        Assert.AreEqual(Math.PI, Angle.Half.Radians, 1e-15);
        Assert.AreEqual(0.0, Angle.Zero.Radians);
        Assert.AreEqual(-45.0, new Angle(-2_700_000).Degrees);
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(35_792.0)]
    [DataRow(-35_792.0)]
    [DataRow(1e300)]
    public void From_NonFiniteOrOutOfRange_ThrowsArgumentOutOfRangeException(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Angle.FromDegrees(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Angle.FromRadians(value * 1e6));
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    public void FromDegrees_NearTheInt32Limits_IsAcceptedInsideAndRejectedOutside()
    {
        Assert.AreEqual(2_147_483_400, Angle.FromDegrees(35_791.39).Units);
        Assert.AreEqual(-2_147_483_400, Angle.FromDegrees(-35_791.39).Units);
        Assert.Throws<ArgumentOutOfRangeException>(() => Angle.FromDegrees(35_791.4));
        Assert.Throws<ArgumentOutOfRangeException>(() => Angle.FromDegrees(-35_791.4));
    }

    // ---- arithmetic (FR-CORE-042) ----

    [TestMethod]
    [Requirement("FR-CORE-042")]
    public void Arithmetic_Operators_AreCheckedAndNotNormalized()
    {
        Assert.AreEqual(25_000_000, (new Angle(20_000_000) + new Angle(5_000_000)).Units);
        Assert.AreEqual(-3, (new Angle(2) - new Angle(5)).Units);
        Assert.AreEqual(-7, (-new Angle(7)).Units);
        Assert.AreEqual(0, (-new Angle(0)).Units);
        Assert.AreEqual(int.MaxValue, (new Angle(int.MaxValue - 1) + new Angle(1)).Units);
        Assert.AreEqual(int.MinValue, (new Angle(int.MinValue + 1) - new Angle(1)).Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-042")]
    public void Arithmetic_PastTheInt32Range_ThrowsOverflowException()
    {
        Assert.Throws<OverflowException>(() => new Angle(int.MaxValue) + new Angle(1));
        Assert.Throws<OverflowException>(() => new Angle(int.MinValue) + new Angle(-1));
        Assert.Throws<OverflowException>(() => new Angle(int.MinValue) - new Angle(1));
        Assert.Throws<OverflowException>(() => new Angle(int.MaxValue) - new Angle(-1));
        Assert.Throws<OverflowException>(() => -new Angle(int.MinValue));
        Assert.Throws<OverflowException>(() => unchecked(new Angle(int.MaxValue) + new Angle(1)));
    }

    [TestMethod]
    [Requirement("FR-CORE-042")]
    public void GenericMath_Operators_AreAvailableThroughTheInterfaces()
    {
        Assert.AreEqual(new Angle(30), Sum<Angle>(new Angle(10), new Angle(20)));
        Assert.AreEqual(new Angle(-10), Negate<Angle>(new Angle(10)));
    }

    // ---- normalization (FR-CORE-042, FR-CORE-046) ----

    [TestMethod]
    [Requirement("FR-CORE-042")]
    [DataRow(0, 0)]
    [DataRow(-1, 21_599_999)]
    [DataRow(1, 1)]
    [DataRow(21_600_000, 0)]
    [DataRow(21_599_999, 21_599_999)]
    [DataRow(21_600_001, 1)]
    [DataRow(-21_600_000, 0)]
    [DataRow(-21_600_001, 21_599_999)]
    [DataRow(-5_400_000, 16_200_000)]
    [DataRow(43_200_000, 0)]
    [DataRow(int.MaxValue, 9_083_647)]
    [DataRow(int.MinValue, 12_516_352)]
    public void Normalize_AnyValue_MapsIntoZeroToFullCircleExclusive(int units, int expected)
    {
        Assert.AreEqual(expected, new Angle(units).Normalize().Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-042")]
    [DataRow(0, 0)]
    [DataRow(-1, -1)]
    [DataRow(10_800_000, 10_800_000)]
    [DataRow(-10_800_000, 10_800_000)]
    [DataRow(10_800_001, -10_799_999)]
    [DataRow(-10_800_001, 10_799_999)]
    [DataRow(21_600_000, 0)]
    [DataRow(16_200_000, -5_400_000)]
    [DataRow(-16_200_000, 5_400_000)]
    [DataRow(int.MaxValue, 9_083_647)]
    [DataRow(int.MinValue, -9_083_648)]
    public void NormalizeSigned_AnyValue_MapsIntoMinusHalfExclusiveToHalfInclusive(int units, int expected)
    {
        Assert.AreEqual(expected, new Angle(units).NormalizeSigned().Units);
    }

    [TestMethod]
    [Requirement("FR-CORE-042")]
    public void Normalize_RandomValues_MatchTheBigIntegerReferenceAndStayInRange()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 10_000; i++)
        {
            int units = random.Next(int.MinValue, int.MaxValue);
            BigInteger modulo = ((units % (BigInteger)Full) + Full) % Full;
            BigInteger signed = modulo > 10_800_000 ? modulo - Full : modulo;

            Assert.AreEqual((int)modulo, new Angle(units).Normalize().Units, $"{units}");
            Assert.AreEqual((int)signed, new Angle(units).NormalizeSigned().Units, $"{units}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-046")]
    public void Creation_FullCircleAndNegativeValues_AreKeptAsCreated()
    {
        Assert.AreEqual(21_600_000, new Angle(21_600_000).Units);
        Assert.AreEqual(21_600_000, Angle.FromDegrees(360).Units);
        Assert.AreEqual(21_600_000, Angle.FromRadians(2 * Math.PI).Units);
        Assert.AreEqual(-5_400_000, new Angle(-5_400_000).Units);
        Assert.AreNotEqual(Angle.Zero, new Angle(21_600_000));
        Assert.AreEqual(Angle.Zero, new Angle(21_600_000).Normalize());
        Assert.AreEqual(43_200_000, (new Angle(21_600_000) + new Angle(21_600_000)).Units);
    }

    // ---- quarter turns and SinCos (FR-CORE-044) ----

    [TestMethod]
    [Requirement("FR-CORE-044")]
    [DataRow(0, true)]
    [DataRow(5_400_000, true)]
    [DataRow(-5_400_000, true)]
    [DataRow(10_800_000, true)]
    [DataRow(21_600_000, true)]
    [DataRow(-43_200_000, true)]
    [DataRow(1, false)]
    [DataRow(-1, false)]
    [DataRow(5_400_001, false)]
    [DataRow(5_399_999, false)]
    [DataRow(2_700_000, false)]
    public void IsMultipleOfQuarter_Values_AreDetectedByUnits(int units, bool expected)
    {
        Assert.AreEqual(expected, new Angle(units).IsMultipleOfQuarter);
    }

    [TestMethod]
    [Requirement("FR-CORE-044")]
    public void SinCos_EveryQuarterTurnFromMinus720ToPlus720_IsExact()
    {
        for (int degrees = -720; degrees <= 720; degrees += 90)
        {
            var angle = Angle.FromDegrees(degrees);
            int quarter = ((degrees / 90 % 4) + 4) % 4;
            (double expectedSin, double expectedCos) = quarter switch
            {
                0 => (0.0, 1.0),
                1 => (1.0, 0.0),
                2 => (0.0, -1.0),
                _ => (-1.0, 0.0),
            };

            (double sin, double cos) = angle.SinCos();

            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedSin), BitConverter.DoubleToInt64Bits(sin), $"sin {degrees}");
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedCos), BitConverter.DoubleToInt64Bits(cos), $"cos {degrees}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-044")]
    public void SinCos_QuarterTurnsAtTheInt32Extremes_AreExact()
    {
        // int.MinValue is not a multiple of a quarter; the nearest multiples at both ends are.
        int low = -(int.MaxValue / QuarterUnits) * QuarterUnits;
        int high = (int.MaxValue / QuarterUnits) * QuarterUnits;

        Assert.IsTrue(new Angle(low).IsMultipleOfQuarter);
        Assert.IsTrue(new Angle(high).IsMultipleOfQuarter);

        foreach (int units in new[] { low, high })
        {
            (double sin, double cos) = new Angle(units).SinCos();

            Assert.IsTrue(sin is 0.0 or 1.0 or -1.0);
            Assert.IsTrue(cos is 0.0 or 1.0 or -1.0);
            Assert.AreEqual(1.0, (sin * sin) + (cos * cos));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-044")]
    public void SinCos_OtherAngles_UseDeterministicMathOfTheRadians()
    {
        Random random = TestRandom.Create();
        List<int> values = [1, -1, 2_700_000, 1_800_000, -1_800_000, 3_600_000, 5_399_999, 5_400_001, 21_599_999, 100_000_000, int.MaxValue, int.MinValue];
        for (int i = 0; i < 2_000; i++)
        {
            values.Add(random.Next(int.MinValue, int.MaxValue));
        }

        foreach (int units in values)
        {
            Angle angle = new(units);
            if (angle.IsMultipleOfQuarter)
            {
                continue;
            }

            (double sin, double cos) = angle.SinCos();
            (double expectedSin, double expectedCos) = DeterministicMath.SinCos(angle.Radians);

            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedSin), BitConverter.DoubleToInt64Bits(sin), $"sin {units}");
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedCos), BitConverter.DoubleToInt64Bits(cos), $"cos {units}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-044")]
    public void SinCos_CommonAngles_AreCloseToTheMathematicalValues()
    {
        (double sin, double cos) = Angle.FromDegrees(30).SinCos();
        Assert.AreEqual(0.5, sin, 1e-15);
        Assert.AreEqual(Math.Sqrt(3) / 2, cos, 1e-15);

        (sin, cos) = Angle.FromDegrees(45).SinCos();
        Assert.AreEqual(Math.Sqrt(0.5), sin, 1e-15);
        Assert.AreEqual(Math.Sqrt(0.5), cos, 1e-15);

        (sin, cos) = Angle.FromDegrees(-60).SinCos();
        Assert.AreEqual(-Math.Sqrt(3) / 2, sin, 1e-15);
        Assert.AreEqual(0.5, cos, 1e-15);

        (sin, cos) = Angle.FromDegrees(1.0 / 60_000).SinCos();
        Assert.AreEqual(Math.PI / 10_800_000, sin, 1e-20);
        Assert.AreEqual(1.0, cos, 1e-13);
    }

    // ---- equality, ordering, hashing ----

    [TestMethod]
    [Requirement("FR-CORE-040")]
    [Requirement("FR-CORE-045")]
    public void EqualityOrderingAndHashing_UseTheUnitCount()
    {
        Angle small = new(10);
        Angle large = new(20);

        Assert.AreEqual(new Angle(10), small);
        Assert.IsTrue(small == new Angle(10));
        Assert.IsTrue(small != large);
        Assert.AreEqual(new Angle(10).GetHashCode(), small.GetHashCode());
        Assert.IsTrue(small < large);
        Assert.IsTrue(small <= large);
        Assert.IsTrue(small <= new Angle(10));
        Assert.IsTrue(large > small);
        Assert.IsTrue(large >= small);
        Assert.IsTrue(large >= new Angle(20));
        Assert.IsFalse(small > large);
        Assert.IsFalse(small >= large);
        Assert.IsFalse(large < small);
        Assert.IsFalse(large <= small);
        Assert.IsTrue(small.CompareTo(large) < 0);
        Assert.IsTrue(large.CompareTo(small) > 0);
        Assert.AreEqual(0, small.CompareTo(new Angle(10)));
        Assert.IsTrue(new Angle(-1) < Angle.Zero);
        Assert.IsTrue(new Angle(21_600_000) > new Angle(1));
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
