// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RationalTests
{
    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void Constructor_NumeratorAndDenominator_KeepsThemExactlyAsWritten()
    {
        Rational value = new(100, 100);

        Assert.AreEqual(100L, value.Numerator);
        Assert.AreEqual(100L, value.Denominator);
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [Requirement("SR-CORE-044")]
    [DataRow(long.MinValue, long.MinValue)]
    [DataRow(long.MaxValue, long.MaxValue)]
    [DataRow(long.MinValue, long.MaxValue)]
    [DataRow(0L, 0L)]
    [DataRow(-7L, 0L)]
    [DataRow(0L, -7L)]
    [DataRow(6L, 8L)]
    [DataRow(-6L, -8L)]
    public void Constructor_AnyXsdLongPair_IsKeptWithoutNormalization(long numerator, long denominator)
    {
        Rational value = new(numerator, denominator);

        Assert.AreEqual(numerator, value.Numerator);
        Assert.AreEqual(denominator, value.Denominator);
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void Default_NoArguments_IsZeroOverZero()
    {
        Rational value = default;

        Assert.AreEqual(0L, value.Numerator);
        Assert.AreEqual(0L, value.Denominator);
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void Equality_HundredOverHundredAndOneOverOne_AreDifferentStructurallyButValueEqual()
    {
        Rational written = new(100, 100);
        Rational reduced = new(1, 1);

        Assert.AreNotEqual(written, reduced);
        Assert.IsTrue(written != reduced);
        Assert.IsTrue(written.ValueEquals(reduced));
        Assert.IsTrue(reduced.ValueEquals(written));
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void Equality_SamePair_IsEqualWithTheSameHash()
    {
        Rational first = new(3, 4);
        Rational second = new(3, 4);

        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void ToDouble_Fractions_ReturnTheQuotient()
    {
        Assert.AreEqual(0.5, new Rational(1, 2).ToDouble());
        Assert.AreEqual(1.0, new Rational(100, 100).ToDouble());
        Assert.AreEqual(-0.75, new Rational(-3, 4).ToDouble());
        Assert.AreEqual(-0.75, new Rational(3, -4).ToDouble());
        Assert.AreEqual(0.75, new Rational(-3, -4).ToDouble());
        Assert.AreEqual(12.0, new Rational(12, 1).ToDouble());
        Assert.AreEqual(0.25, new Rational(25, 100).ToDouble());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void ToDouble_ZeroNumerator_IsPositiveZeroEvenWithNegativeDenominator()
    {
        double value = new Rational(0, -5).ToDouble();

        Assert.AreEqual(0.0, value);
        Assert.IsFalse(double.IsNegative(value), "0/d must not be negative zero.");
        Assert.AreEqual(0.0, new Rational(0, 5).ToDouble());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void ToDouble_ExtremeLongs_ReturnsFiniteResults()
    {
        Assert.AreEqual(1.0, new Rational(long.MaxValue, long.MaxValue).ToDouble());
        Assert.AreEqual(1.0, new Rational(long.MinValue, long.MinValue).ToDouble());
        Assert.AreEqual(-1.0, new Rational(long.MinValue, long.MaxValue).ToDouble(), 1e-18);
        Assert.AreEqual(9.223372036854775807E18, new Rational(long.MaxValue, 1).ToDouble());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [Requirement("FR-CORE-066")]
    [DataRow(1L, 0L)]
    [DataRow(0L, 0L)]
    [DataRow(-1L, 0L)]
    [DataRow(long.MaxValue, 0L)]
    public void ToDouble_ZeroDenominator_ThrowsInvalidOperationException(long numerator, long denominator)
    {
        Rational value = new(numerator, denominator);

        Assert.Throws<InvalidOperationException>(() => value.ToDouble());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [DataRow(100L, 100L, 1L, 1L)]
    [DataRow(6L, 8L, 3L, 4L)]
    [DataRow(-6L, 8L, -3L, 4L)]
    [DataRow(6L, -8L, -3L, 4L)]
    [DataRow(-6L, -8L, 3L, 4L)]
    [DataRow(0L, 5L, 0L, 1L)]
    [DataRow(0L, -5L, 0L, 1L)]
    [DataRow(7L, 1L, 7L, 1L)]
    [DataRow(3L, -1L, -3L, 1L)]
    [DataRow(-3L, -1L, 3L, 1L)]
    [DataRow(3L, 4L, 3L, 4L)]
    [DataRow(1_000_000L, 4_000L, 250L, 1L)]
    [DataRow(long.MinValue, long.MinValue, 1L, 1L)]
    [DataRow(long.MaxValue, long.MaxValue, 1L, 1L)]
    [DataRow(long.MinValue, 2L, -4_611_686_018_427_387_904L, 1L)]
    [DataRow(long.MinValue, -2L, 4_611_686_018_427_387_904L, 1L)]
    [DataRow(long.MinValue, long.MaxValue, long.MinValue, long.MaxValue)]
    [DataRow(long.MaxValue, long.MinValue, long.MaxValue, long.MinValue)]
    [DataRow(long.MinValue, -1L, long.MinValue, -1L)]
    [DataRow(1L, long.MinValue, 1L, long.MinValue)]
    [DataRow(3L, long.MinValue, 3L, long.MinValue)]
    public void Reduce_Pair_ReturnsLowestTermsWithPositiveDenominatorWhenPossible(long numerator, long denominator, long expectedNumerator, long expectedDenominator)
    {
        Rational result = new Rational(numerator, denominator).Reduce();

        Assert.AreEqual(new Rational(expectedNumerator, expectedDenominator), result);
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [DataRow(1L, 0L)]
    [DataRow(-5L, 0L)]
    [DataRow(0L, 0L)]
    [DataRow(long.MinValue, 0L)]
    public void Reduce_ZeroDenominator_ReturnsThePairUnchanged(long numerator, long denominator)
    {
        Rational value = new(numerator, denominator);

        Assert.AreEqual(value, value.Reduce());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void Reduce_NegativeFractionsOfAllSignCombinations_ShareOneCanonicalForm()
    {
        Rational negative = new Rational(-12, 18).Reduce();

        Assert.AreEqual(new Rational(-2, 3), negative);
        Assert.AreEqual(negative, new Rational(12, -18).Reduce());
        Assert.AreEqual(new Rational(2, 3), new Rational(-12, -18).Reduce());
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void Reduce_RandomPairs_ProducesCoprimePairValueEqualToTheInput()
    {
        Random random = TestRandom.Create();

        for (int i = 0; i < 2_000; i++)
        {
            long numerator = NextLong(random);
            long denominator = NextLong(random);
            if (denominator == 0)
            {
                continue;
            }

            Rational original = new(numerator, denominator);
            Rational reduced = original.Reduce();

            Assert.IsTrue(original.ValueEquals(reduced), $"{numerator}/{denominator} -> {reduced.Numerator}/{reduced.Denominator}");
            Assert.AreEqual(BigInteger.One, BigInteger.GreatestCommonDivisor(reduced.Numerator, reduced.Denominator), $"{numerator}/{denominator}");
            Assert.AreEqual(reduced, reduced.Reduce(), "Reduce must be idempotent.");
            if (reduced.Denominator < 0)
            {
                Assert.IsTrue(reduced.Numerator == long.MinValue || reduced.Denominator == long.MinValue, "A negative denominator is allowed only when the sign cannot move.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [DataRow(100L, 100L, 1L, 1L)]
    [DataRow(1L, 3L, 2L, 6L)]
    [DataRow(2L, -4L, -1L, 2L)]
    [DataRow(-2L, -4L, 1L, 2L)]
    [DataRow(0L, 5L, 0L, -7L)]
    [DataRow(long.MaxValue, long.MaxValue, 1L, 1L)]
    [DataRow(long.MinValue, long.MinValue, 5L, 5L)]
    public void ValueEquals_PairsOfTheSameNumber_ReturnsTrue(long n1, long d1, long n2, long d2)
    {
        Assert.IsTrue(new Rational(n1, d1).ValueEquals(new Rational(n2, d2)));
        Assert.IsTrue(new Rational(n2, d2).ValueEquals(new Rational(n1, d1)));
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [DataRow(1L, 3L, 1L, 2L)]
    [DataRow(1L, 3L, -1L, 3L)]
    [DataRow(1L, 1L, 1L, 2L)]
    [DataRow(long.MaxValue, 1L, long.MaxValue, 2L)]
    [DataRow(long.MaxValue, long.MaxValue - 1, 1L, 1L)]
    [DataRow(long.MinValue, 1L, long.MaxValue, 1L)]
    [DataRow(long.MinValue, -1L, long.MaxValue, 1L)]
    public void ValueEquals_PairsOfDifferentNumbers_ReturnsFalse(long n1, long d1, long n2, long d2)
    {
        Assert.IsFalse(new Rational(n1, d1).ValueEquals(new Rational(n2, d2)));
        Assert.IsFalse(new Rational(n2, d2).ValueEquals(new Rational(n1, d1)));
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    [Requirement("FR-CORE-066")]
    public void ValueEquals_ZeroDenominators_AreEqualOnlyToTheSamePair()
    {
        Assert.IsTrue(new Rational(1, 0).ValueEquals(new Rational(1, 0)));
        Assert.IsTrue(default(Rational).ValueEquals(default));
        Assert.IsFalse(new Rational(1, 0).ValueEquals(new Rational(2, 0)));
        Assert.IsFalse(new Rational(1, 0).ValueEquals(new Rational(1, 1)));
        Assert.IsFalse(new Rational(1, 1).ValueEquals(new Rational(1, 0)));
        Assert.IsFalse(new Rational(0, 0).ValueEquals(new Rational(0, 1)));
        Assert.IsFalse(new Rational(0, 1).ValueEquals(new Rational(0, 0)));
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void ValueEquals_RandomPairsAgainstBigIntegerCrossProduct_Agree()
    {
        Random random = TestRandom.Create();

        for (int i = 0; i < 2_000; i++)
        {
            long n1 = NextLong(random);
            long d1 = NextNonZero(random);
            long n2 = NextLong(random);
            long d2 = NextNonZero(random);
            bool expected = (BigInteger)n1 * d2 == (BigInteger)n2 * d1;

            Assert.AreEqual(expected, new Rational(n1, d1).ValueEquals(new Rational(n2, d2)), $"{n1}/{d1} vs {n2}/{d2}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-065")]
    public void ValueEquals_ScaledPair_EqualsTheOriginalForAnyNonZeroFactor()
    {
        Random random = TestRandom.Create();

        for (int i = 0; i < 500; i++)
        {
            long n = random.NextInt64(-1_000_000, 1_000_000);
            long d = random.NextInt64(1, 1_000_000);
            long factor = random.NextInt64(1, 1_000_000);

            Assert.IsTrue(new Rational(n, d).ValueEquals(new Rational(n * factor, d * factor)), $"{n}/{d} x {factor}");
            Assert.IsTrue(new Rational(n, d).ValueEquals(new Rational(-n * factor, -d * factor)), $"{n}/{d} x -{factor}");
        }
    }

    private static long NextLong(Random random)
    {
        return random.Next(4) switch
        {
            0 => random.NextInt64(-100, 100),
            1 => random.NextInt64(-1_000_000, 1_000_000) * random.NextInt64(1, 1_000),
            2 => random.NextInt64(long.MinValue, long.MaxValue),
            _ => random.Next(3) switch
            {
                0 => long.MinValue,
                1 => long.MaxValue,
                _ => 0L,
            },
        };
    }

    private static long NextNonZero(Random random)
    {
        long value = NextLong(random);
        return value == 0 ? 1 : value;
    }
}
