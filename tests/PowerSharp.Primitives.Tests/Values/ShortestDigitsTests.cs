// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Tests.Numerics;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// The internals of the Ryū digit generation (T04.06.02): every table entry and every logarithm approximation is
/// recomputed with <see cref="BigInteger"/>, and the digits are compared with an exact rational reference that searches
/// the rounding interval of the value directly, independently of the runtime's formatting.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-302")]
public sealed class ShortestDigitsTests
{
    [TestMethod]
    public void Pow5Split_EveryEntry_IsFiveToThePowerScaledTo125Bits()
    {
        ReadOnlySpan<ulong> table = ShortestDigits.Pow5Split;

        Assert.AreEqual(2 * ShortestDigits.Pow5SplitCount, table.Length);
        BigInteger power = BigInteger.One;
        for (int i = 0; i < ShortestDigits.Pow5SplitCount; i++)
        {
            int length = (int)power.GetBitLength();
            int shift = length - ShortestDigits.Pow5TableBits;
            BigInteger expected = shift >= 0 ? power >> shift : power << -shift;

            Assert.AreEqual(expected, Entry(table, i), $"5^{i}");
            power *= 5;
        }
    }

    [TestMethod]
    public void Pow5InverseSplit_EveryEntry_IsTheInversePowerOfFiveRoundedUp()
    {
        ReadOnlySpan<ulong> table = ShortestDigits.Pow5InverseSplit;

        Assert.AreEqual(2 * ShortestDigits.Pow5InverseSplitCount, table.Length);
        BigInteger power = BigInteger.One;
        for (int q = 0; q < ShortestDigits.Pow5InverseSplitCount; q++)
        {
            int length = (int)power.GetBitLength();
            BigInteger expected = (BigInteger.One << (length - 1 + ShortestDigits.Pow5TableBits)) / power + 1;

            Assert.AreEqual(expected, Entry(table, q), $"5^-{q}");
            power *= 5;
        }
    }

    [TestMethod]
    public void Log10Pow2_WholeRange_IsTheFloorOfTheDecimalLogarithm()
    {
        BigInteger power = BigInteger.One;
        BigInteger ten = 10;
        int log = 0;
        for (int e = 0; e <= 1650; e++)
        {
            while (power >= ten)
            {
                ten *= 10;
                log++;
            }

            Assert.AreEqual(log, ShortestDigits.Log10Pow2(e), $"2^{e}");
            power <<= 1;
        }
    }

    [TestMethod]
    public void Log10Pow5_WholeRange_IsTheFloorOfTheDecimalLogarithm()
    {
        BigInteger power = BigInteger.One;
        BigInteger ten = 10;
        int log = 0;
        for (int e = 0; e <= 2620; e++)
        {
            while (power >= ten)
            {
                ten *= 10;
                log++;
            }

            Assert.AreEqual(log, ShortestDigits.Log10Pow5(e), $"5^{e}");
            power *= 5;
        }
    }

    [TestMethod]
    public void Pow5BitLength_WholeRange_IsTheBitLengthOfThePower()
    {
        BigInteger power = BigInteger.One;
        for (int e = 0; e <= 3528; e++)
        {
            Assert.AreEqual((int)power.GetBitLength(), ShortestDigits.Pow5BitLength(e), $"5^{e}");
            power *= 5;
        }
    }

    [TestMethod]
    public void FromDouble_ExtremeMantissasOfEveryBinade_MatchTheExactReference()
    {
        ulong[] mantissas = [0, 1, 2, 0x8000000000000, 0xFFFFFFFFFFFFF, 0xFFFFFFFFFFFFE];
        for (ulong biased = 0; biased <= 2046; biased++)
        {
            foreach (ulong mantissa in mantissas)
            {
                if ((biased | mantissa) != 0)
                {
                    AssertDoubleMatchesReference(mantissa, (int)biased);
                }
            }
        }
    }

    [TestMethod]
    public void FromSingle_ExtremeMantissasOfEveryBinade_MatchTheExactReference()
    {
        uint[] mantissas = [0, 1, 2, 0x400000, 0x7FFFFF, 0x7FFFFE];
        for (uint biased = 0; biased <= 254; biased++)
        {
            foreach (uint mantissa in mantissas)
            {
                if ((biased | mantissa) != 0)
                {
                    AssertSingleMatchesReference(mantissa, (int)biased);
                }
            }
        }
    }

    [TestMethod]
    public void FromDoubleAndFromSingle_RandomValues_MatchTheExactReference()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 5_000; i++)
        {
            ulong bits = rng.Next();
            int biased = (int)((bits >> 52) & 0x7FF);
            ulong mantissa = bits & 0xFFFFFFFFFFFFFUL;
            if (biased != 0x7FF && (biased != 0 || mantissa != 0))
            {
                AssertDoubleMatchesReference(mantissa, biased);
            }

            uint singleBits = (uint)rng.Next();
            int singleBiased = (int)((singleBits >> 23) & 0xFF);
            uint singleMantissa = singleBits & 0x7FFFFFU;
            if (singleBiased != 0xFF && (singleBiased != 0 || singleMantissa != 0))
            {
                AssertSingleMatchesReference(singleMantissa, singleBiased);
            }
        }
    }

    [TestMethod]
    public void FromDouble_ExactTiesAndIntegers_MatchTheExactReference()
    {
        // Small integers, halves and values whose exact decimal expansion ends in 5 exercise the trailing-zero paths.
        for (int i = 1; i <= 1_000; i++)
        {
            foreach (double value in new[] { i, i + 0.5, i * 0.25, i * 1e15, i * 1e-3, i * 1024.0, i * 9007199254740992.0 })
            {
                ulong bits = BitConverter.DoubleToUInt64Bits(value);
                AssertDoubleMatchesReference(bits & 0xFFFFFFFFFFFFFUL, (int)(bits >> 52));
            }
        }
    }

    private static BigInteger Entry(ReadOnlySpan<ulong> table, int index)
    {
        return ((BigInteger)table[(2 * index) + 1] << 64) | table[2 * index];
    }

    private static void AssertDoubleMatchesReference(ulong mantissa, int biased)
    {
        double value = BitConverter.UInt64BitsToDouble(((ulong)biased << 52) | mantissa);
        ulong digits = ShortestDigits.FromDouble(value, out int exponent);
        (BigInteger expectedDigits, int expectedExponent) = ExactShortest.Compute(mantissa, biased, 52, 1023);

        Assert.AreEqual(expectedDigits, (BigInteger)digits, $"{value:R} digits");
        Assert.AreEqual(expectedExponent, exponent, $"{value:R} exponent");
        Assert.IsTrue(digits <= 99_999_999_999_999_999UL, $"{value:R} has more than 17 digits");
    }

    private static void AssertSingleMatchesReference(uint mantissa, int biased)
    {
        float value = BitConverter.UInt32BitsToSingle(((uint)biased << 23) | mantissa);
        ulong digits = ShortestDigits.FromSingle(value, out int exponent);
        (BigInteger expectedDigits, int expectedExponent) = ExactShortest.Compute(mantissa, biased, 23, 127);

        Assert.AreEqual(expectedDigits, (BigInteger)digits, $"{value:R} digits");
        Assert.AreEqual(expectedExponent, exponent, $"{value:R} exponent");
        Assert.IsTrue(digits <= 999_999_999UL, $"{value:R} has more than 9 digits");
    }

    /// <summary>
    /// An exact reference for the shortest round-trip digits: for n = 1, 2, … it takes the two n-digit decimals next to
    /// the value and keeps those inside the rounding interval of the value (bounds included when the mantissa is even,
    /// as round-to-nearest-even parsing maps them to the value). The first n with a candidate wins; of two candidates
    /// the closer wins, and an exact tie goes to the even one. All arithmetic is on <see cref="BigInteger"/>.
    /// </summary>
    private static class ExactShortest
    {
        internal static (BigInteger Digits, int Exponent) Compute(ulong mantissaField, int biased, int mantissaBits, int bias)
        {
            ulong m;
            int e;
            if (biased == 0)
            {
                m = mantissaField;
                e = 1 - bias - mantissaBits;
            }
            else
            {
                m = (1UL << mantissaBits) | mantissaField;
                e = biased - bias - mantissaBits;
            }

            // In units of 2^(e − 2): the value is 4m, the bounds are halfway to the neighbors. The neighbor below is
            // half as far away when the value is the first of its binade.
            bool lowerGapIsHalf = mantissaField == 0 && biased > 1;
            BigInteger value = 4 * (BigInteger)m;
            BigInteger upper = value + 2;
            BigInteger lower = value - (lowerGapIsHalf ? 1 : 2);
            bool inclusive = (m & 1) == 0;

            // Scale so that the value is valueScaled / denominator with integers.
            int binaryShift = e - 2;
            BigInteger binaryNumerator = binaryShift >= 0 ? BigInteger.One << binaryShift : BigInteger.One;
            BigInteger binaryDenominator = binaryShift >= 0 ? BigInteger.One : BigInteger.One << -binaryShift;

            // k = ⌊log10(value)⌋, found exactly.
            double approximate = (double)m * Math.Pow(2, e);
            int k = (int)Math.Floor(Math.Log10(approximate));
            while (Compare(value * binaryNumerator, binaryDenominator, k) < 0)
            {
                k--;
            }

            while (Compare(value * binaryNumerator, binaryDenominator, k + 1) >= 0)
            {
                k++;
            }

            for (int n = 1; n <= 20; n++)
            {
                int p = k - n + 1;

                // Candidates c × 10^p; everything is multiplied by binaryDenominator × 10^max(0, −p).
                BigInteger decimalUp = p < 0 ? BigInteger.Pow(10, -p) : BigInteger.One;
                BigInteger unit = (p > 0 ? BigInteger.Pow(10, p) : BigInteger.One) * binaryDenominator;
                BigInteger scaledValue = value * binaryNumerator * decimalUp;
                BigInteger scaledLower = lower * binaryNumerator * decimalUp;
                BigInteger scaledUpper = upper * binaryNumerator * decimalUp;

                var floor = BigInteger.Divide(scaledValue, unit);
                BigInteger? best = null;
                BigInteger bestDistance = BigInteger.Zero;
                foreach (BigInteger candidate in new[] { floor, floor + 1 })
                {
                    BigInteger scaled = candidate * unit;
                    bool inside = inclusive
                        ? scaled >= scaledLower && scaled <= scaledUpper
                        : scaled > scaledLower && scaled < scaledUpper;
                    if (!inside || candidate.IsZero)
                    {
                        continue;
                    }

                    var distance = BigInteger.Abs(scaled - scaledValue);
                    if (best is null || distance < bestDistance || (distance == bestDistance && candidate.IsEven))
                    {
                        best = candidate;
                        bestDistance = distance;
                    }
                }

                if (best is BigInteger digits)
                {
                    int exponent = p;
                    while ((digits % 10).IsZero)
                    {
                        digits /= 10;
                        exponent++;
                    }

                    return (digits, exponent);
                }
            }

            throw new InvalidOperationException("No candidate of up to 20 digits lies in the rounding interval.");
        }

        /// <summary>Compares numerator / denominator with 10^power.</summary>
        private static int Compare(BigInteger numerator, BigInteger denominator, int power)
        {
            return power >= 0
                ? numerator.CompareTo(denominator * BigInteger.Pow(10, power))
                : (numerator * BigInteger.Pow(10, -power)).CompareTo(denominator);
        }
    }
}
