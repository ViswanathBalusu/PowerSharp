// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Numerics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RoundingTests
{
    private static readonly RoundingMode[] s_allModes =
    [
        RoundingMode.NearestAwayFromZero,
        RoundingMode.NearestEven,
        RoundingMode.TowardZero,
        RoundingMode.Floor,
        RoundingMode.Ceiling,
    ];

    [TestMethod]
    [Requirement("FR-CORE-020")]
    [DataRow(0.5, 1L)]
    [DataRow(-0.5, -1L)]
    [DataRow(1.5, 2L)]
    [DataRow(2.5, 3L)]
    [DataRow(-2.5, -3L)]
    [DataRow(0.49999999999999994, 0L)]
    [DataRow(-0.49999999999999994, 0L)]
    [DataRow(4_503_599_627_370_497.0, 4_503_599_627_370_497L)]
    [DataRow(9_223_372_036_854_774_784.0, 9_223_372_036_854_774_784L)]
    [DataRow(-9_223_372_036_854_775_808.0, long.MinValue)]
    public void ToInt64_FiniteValue_RoundsTiesAwayFromZero(double value, long expected)
    {
        Assert.AreEqual(expected, Rounding.ToInt64(value, nameof(value)));
    }

    [TestMethod]
    [Requirement("FR-CORE-020")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(9_223_372_036_854_775_808.0)]
    [DataRow(-9_223_372_036_854_777_856.0)]
    public void ToInt64_NonFiniteOrOutOfRange_ThrowsArgumentOutOfRangeException(double value)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => Rounding.ToInt64(value, "parameter"));

        Assert.AreEqual("parameter", exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    [DataRow(0.5, 1)]
    [DataRow(-0.5, -1)]
    [DataRow(2_147_483_647.4, int.MaxValue)]
    [DataRow(-2_147_483_648.4, int.MinValue)]
    [DataRow(-2_147_483_647.5, -2_147_483_648)]
    public void ToInt32_FiniteValue_RoundsTiesAwayFromZero(double value, int expected)
    {
        Assert.AreEqual(expected, Rounding.ToInt32(value, nameof(value)));
    }

    [TestMethod]
    [Requirement("FR-CORE-041")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(2_147_483_647.5)]
    [DataRow(-2_147_483_648.5)]
    [DataRow(1e12)]
    public void ToInt32_NonFiniteOrOutOfRange_ThrowsArgumentOutOfRangeException(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rounding.ToInt32(value, nameof(value)));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void Divide_ExactQuotient_IsTheSameForEveryMode()
    {
        foreach (RoundingMode mode in s_allModes)
        {
            Assert.AreEqual((Int128)6, Rounding.Divide(12, 2, mode));
            Assert.AreEqual((Int128)(-6), Rounding.Divide(-12, 2, mode));
            Assert.AreEqual((Int128)0, Rounding.Divide(0, 7, mode));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void Divide_RandomValues_MatchTheBigIntegerReferenceForEveryMode()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 5_000; i++)
        {
            Int128 numerator = i % 3 == 0
                ? (Int128)random.NextInt64(long.MinValue, long.MaxValue) * random.NextInt64(1, long.MaxValue)
                : random.NextInt64(-1_000, 1_000);
            Int128 denominator = i % 5 == 0 ? random.NextInt64(1, long.MaxValue) : random.NextInt64(1, 12);

            foreach (RoundingMode mode in s_allModes)
            {
                Assert.AreEqual(
                    ReferenceDivide((BigInteger)numerator, (BigInteger)denominator, mode),
                    (BigInteger)Rounding.Divide(numerator, denominator, mode),
                    $"{numerator} / {denominator} {mode}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void Divide_UndefinedMode_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rounding.Divide(1, 2, (RoundingMode)5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rounding.Divide(1, 2, (RoundingMode)(-1)));
    }

    private static BigInteger ReferenceDivide(BigInteger numerator, BigInteger denominator, RoundingMode mode)
    {
        var floor = BigInteger.Divide(numerator - (((numerator % denominator) + denominator) % denominator), denominator);
        BigInteger fraction = numerator - (floor * denominator);
        if (fraction.IsZero)
        {
            return floor;
        }

        BigInteger ceiling = floor + 1;
        switch (mode)
        {
            case RoundingMode.Floor:
                return floor;
            case RoundingMode.Ceiling:
                return ceiling;
            case RoundingMode.TowardZero:
                return numerator.Sign >= 0 ? floor : ceiling;
            default:
                BigInteger twice = fraction * 2;
                if (twice < denominator)
                {
                    return floor;
                }

                if (twice > denominator)
                {
                    return ceiling;
                }

                if (mode == RoundingMode.NearestEven)
                {
                    return floor.IsEven ? floor : ceiling;
                }

                return numerator.Sign >= 0 ? ceiling : floor;
        }
    }
}
