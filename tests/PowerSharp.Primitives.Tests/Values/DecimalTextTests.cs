// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DecimalTextTests
{
    private const long MmToEmu = 36_000;
    private const long CmToEmu = 360_000;
    private const long InchToEmu = 914_400;
    private const long PointToEmu = 12_700;
    private const long PicaToEmu = 152_400;
    private const long PercentToUnits = 1_000;

    private static readonly (string Name, long Numerator, long Denominator)[] s_factors =
    [
        ("mm", MmToEmu, 1),
        ("cm", CmToEmu, 1),
        ("in", InchToEmu, 1),
        ("pt", PointToEmu, 1),
        ("pc", PicaToEmu, 1),
        ("percent", PercentToUnits, 1),
        ("one", 1, 1),
        ("thirds", 7, 3),
        ("large", 99_999_999, 100_000_000),
        ("maxFactor", DecimalText.MaxFactor, DecimalText.MaxFactor - 1),
    ];

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("5", false, false, 1, 0, false, 1)]
    [DataRow("5.", false, false, 1, 0, true, 2)]
    [DataRow(".5", false, false, 0, 1, true, 2)]
    [DataRow("-0.0", true, false, 1, 1, true, 4)]
    [DataRow("+0.5", false, true, 1, 1, true, 4)]
    [DataRow("-.25", true, false, 0, 2, true, 4)]
    [DataRow("007.500", false, false, 3, 3, true, 7)]
    [DataRow("2.54cm", false, false, 1, 2, true, 4)]
    [DataRow("-12.5%", true, false, 2, 1, true, 5)]
    [DataRow("1in", false, false, 1, 0, false, 1)]
    [DataRow("1e3", false, false, 1, 0, false, 1)]
    [DataRow("1.2.3", false, false, 1, 1, true, 3)]
    [DataRow("12 mm", false, false, 2, 0, false, 2)]
    [DataRow("0", false, false, 1, 0, false, 1)]
    public void TryScan_SplitsSignDigitsFractionAndSuffix(string text, bool negative, bool plus, int integerDigits, int fractionDigits, bool point, int suffixStart)
    {
        Assert.IsTrue(DecimalText.TryScan(text, out DecimalText scanned), text);

        Assert.AreEqual(negative, scanned.IsNegative, text);
        Assert.AreEqual(plus, scanned.HasPlusSign, text);
        Assert.AreEqual(integerDigits, scanned.IntegerDigitCount, text);
        Assert.AreEqual(fractionDigits, scanned.FractionDigitCount, text);
        Assert.AreEqual(point, scanned.HasPoint, text);
        Assert.AreEqual(suffixStart, scanned.SuffixStart, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("")]
    [DataRow("-")]
    [DataRow("+")]
    [DataRow(".")]
    [DataRow("-.")]
    [DataRow("+.")]
    [DataRow("mm")]
    [DataRow("-mm")]
    [DataRow("e3")]
    [DataRow("--1")]
    [DataRow("+-1")]
    [DataRow(" 1")]
    [DataRow("٣")]
    [DataRow("１")]
    [DataRow("−" + "1")]
    public void TryScan_NoNumberAtTheStart_IsRejected(string text)
    {
        Assert.IsFalse(DecimalText.TryScan(text, out DecimalText scanned), text);
        Assert.AreEqual(default(DecimalText), scanned);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void TryScan_Limit_Is256Characters()
    {
        Assert.IsTrue(DecimalText.TryScan(new string('1', 256), out _));
        Assert.IsFalse(DecimalText.TryScan(new string('1', 257), out DecimalText over));
        Assert.AreEqual(default(DecimalText), over);
        Assert.IsTrue(DecimalText.TryScan("1." + new string('0', 252) + "mm", out _));
        Assert.IsFalse(DecimalText.TryScan("1." + new string('0', 253) + "mm", out _));
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("1", InchToEmu, 1L, 914_400L)]
    [DataRow("2.54", CmToEmu, 1L, 914_400L)]
    [DataRow("25.4", MmToEmu, 1L, 914_400L)]
    [DataRow("72", PointToEmu, 1L, 914_400L)]
    [DataRow("6", PicaToEmu, 1L, 914_400L)]
    [DataRow("-2.5", MmToEmu, 1L, -90_000L)]
    [DataRow("1", PercentToUnits, 1L, 1_000L)]
    [DataRow("33.333", PercentToUnits, 1L, 33_333L)]
    [DataRow("33.3335", PercentToUnits, 1L, 33_334L)]
    [DataRow("-33.3335", PercentToUnits, 1L, -33_334L)]
    [DataRow("33.3334", PercentToUnits, 1L, 33_333L)]
    public void Scale_UnitConversions_AreExact(string text, long numerator, long denominator, long expected)
    {
        ScaledDecimal result = Scale(text, numerator, denominator);

        Assert.AreEqual(expected, result.Value, text);
        Assert.IsFalse(result.IsOverflow, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("1", 914_400L, true)]
    [DataRow("2.54", 360_000L, true)]
    [DataRow("33.333", 1_000L, true)]
    [DataRow("33.3335", 1_000L, false)]
    [DataRow("0.0000001", 1_000L, false)]
    public void Scale_IsExactOnlyWhenNothingWasRounded(string text, long numerator, bool exact)
    {
        Assert.AreEqual(exact, Scale(text, numerator, 1).IsExact, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow(".5", 1L, 1L, 1L)]
    [DataRow("-.5", 1L, 1L, -1L)]
    [DataRow("5.", 36_000L, 1L, 180_000L)]
    [DataRow("-5.", 36_000L, 1L, -180_000L)]
    [DataRow(".5", 1_000L, 1L, 500L)]
    [DataRow("-0.0", 914_400L, 1L, 0L)]
    [DataRow("0", 914_400L, 1L, 0L)]
    [DataRow("0.0000", 914_400L, 1L, 0L)]
    [DataRow("000", 914_400L, 1L, 0L)]
    [DataRow("0001", 914_400L, 1L, 914_400L)]
    [DataRow("000000000000000000000000000000000000000000000000000001.5", 1L, 1L, 2L)]
    [DataRow("0.4", 1L, 1L, 0L)]
    [DataRow("0.5", 1L, 1L, 1L)]
    [DataRow("-0.4", 1L, 1L, 0L)]
    [DataRow("-0.5", 1L, 1L, -1L)]
    [DataRow("1.5", 1L, 1L, 2L)]
    [DataRow("2.5", 1L, 1L, 3L)]
    [DataRow("-2.5", 1L, 1L, -3L)]
    [DataRow("0.05", 10L, 1L, 1L)]
    [DataRow("0.049999", 10L, 1L, 0L)]
    [DataRow("1", 7L, 3L, 2L)]
    [DataRow("1", 8L, 3L, 3L)]
    [DataRow("1.5", 1L, 2L, 1L)]
    [DataRow("-1.5", 1L, 2L, -1L)]
    [DataRow("0.5", 1L, 2L, 0L)]
    [DataRow("1", 1L, 2L, 1L)]
    [DataRow("-1", 1L, 2L, -1L)]
    public void Scale_FormsAndTies_RoundAwayFromZero(string text, long numerator, long denominator, long expected)
    {
        ScaledDecimal result = Scale(text, numerator, denominator);

        Assert.AreEqual(expected, result.Value, text);
        Assert.IsFalse(result.IsOverflow, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void Scale_NegativeZero_IsZeroAndExact()
    {
        Assert.IsTrue(DecimalText.TryScan("-0.0", out DecimalText scanned));

        ScaledDecimal result = scanned.Scale(InchToEmu, 1);

        Assert.AreEqual(0L, result.Value);
        Assert.IsTrue(result.IsExact);
        Assert.IsFalse(result.IsOverflow);
        Assert.IsTrue(scanned.IsNegative);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void Scale_MoreThan30FractionDigits_KeepsThirtyAndRemembersTheRest()
    {
        string thirtyZeros = new('0', 30);

        // A non-zero digit after the 30th: the value is not exact, and the result still rounds correctly.
        ScaledDecimal tiny = Scale("0." + thirtyZeros + "1", InchToEmu, 1);
        Assert.AreEqual(0L, tiny.Value);
        Assert.IsFalse(tiny.IsExact);

        ScaledDecimal tinyNegative = Scale("-0." + thirtyZeros + "1", InchToEmu, 1);
        Assert.AreEqual(0L, tinyNegative.Value);
        Assert.IsFalse(tinyNegative.IsExact);

        // Zeros after the 30th change nothing, not even exactness.
        ScaledDecimal zeros = Scale("1." + thirtyZeros + "000000", InchToEmu, 1);
        Assert.AreEqual(914_400L, zeros.Value);
        Assert.IsTrue(zeros.IsExact);

        Assert.IsTrue(DecimalText.TryScan("1." + thirtyZeros + "000000", out DecimalText scannedZeros));
        Assert.IsFalse(scannedZeros.HasDiscardedNonZeroDigits);
        Assert.AreEqual(36, scannedZeros.FractionDigitCount);
        Assert.IsTrue(DecimalText.TryScan("1." + thirtyZeros + "000001", out DecimalText scannedSticky));
        Assert.IsTrue(scannedSticky.HasDiscardedNonZeroDigits);

        // Just below and just above a tie, with 31 and more digits.
        string below = "0." + new string('4', 5) + new string('9', 30);
        Assert.AreEqual(0L, Scale(below, 1, 1).Value);
        Assert.IsFalse(Scale(below, 1, 1).IsExact);
        Assert.AreEqual(1L, Scale("0.5" + new string('0', 40) + "1", 1, 1).Value);
        Assert.AreEqual(1L, Scale("0.5" + new string('0', 40), 1, 1).Value);
        Assert.IsFalse(Scale("0.5" + new string('0', 40), 1, 1).IsExact);
        Assert.AreEqual(-1L, Scale("-0.5" + new string('0', 40) + "1", 1, 1).Value);

        // 1 / 3 of an inch with 40 digits.
        Assert.AreEqual(304_800L, Scale("0." + new string('3', 40), InchToEmu, 1).Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void Scale_BeyondInt64_SaturatesAndReportsOverflow()
    {
        AssertScale("9223372036854775807", 1, 9223372036854775807L, overflow: false);
        AssertScale("9223372036854775808", 1, long.MaxValue, overflow: true);
        AssertScale("-9223372036854775808", 1, long.MinValue, overflow: false);
        AssertScale("-9223372036854775809", 1, long.MinValue, overflow: true);
        AssertScale("9223372036854775807.5", 1, long.MaxValue, overflow: true);
        AssertScale("-9223372036854775807.5", 1, long.MinValue, overflow: false);
        AssertScale("-9223372036854775808.5", 1, long.MinValue, overflow: true);
        AssertScale("20000000000000", InchToEmu, long.MaxValue, overflow: true);
        AssertScale("-20000000000000", InchToEmu, long.MinValue, overflow: true);
        AssertScale(new string('9', 200), InchToEmu, long.MaxValue, overflow: true);
        AssertScale("-" + new string('9', 200), 1, long.MinValue, overflow: true);
        AssertScale(new string('9', 39), 1, long.MaxValue, overflow: true);
        AssertScale(new string('9', 38), 100_000_000, long.MaxValue, overflow: true);

        // Leading zeros do not count towards overflow.
        AssertScale(new string('0', 200) + "5", 1, 5, overflow: false);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void Scale_FactorOutsideSupportedRange_Throws()
    {
        Assert.IsTrue(DecimalText.TryScan("1", out DecimalText scanned));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scanned.Scale(0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scanned.Scale(-1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scanned.Scale(1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scanned.Scale(1, -5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scanned.Scale(DecimalText.MaxFactor + 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scanned.Scale(1, DecimalText.MaxFactor + 1));
        Assert.AreEqual(DecimalText.MaxFactor, scanned.Scale(DecimalText.MaxFactor, 1).Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [Requirement("FR-CORE-272")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Scale_RandomDecimals_MatchBigIntegerReferenceForEveryUnitFactor(int part)
    {
        // The four parts together check every factor. Each part draws all samples, so that a factor has the same ones whichever parts run.
        Random random = TestRandom.Create();
        StringBuilder builder = new();

        for (int factor = 0; factor < s_factors.Length; factor++)
        {
            (string name, long numerator, long denominator) = s_factors[factor];

            // The six factors of the spec get 100,000 samples each; the extra general factors get fewer.
            int samples = factor < 6 ? 100_000 : 20_000;
            for (int sample = 0; sample < samples; sample++)
            {
                string text = RandomDecimal(random, builder);
                if (factor % 4 != part)
                {
                    continue;
                }

                Assert.IsTrue(DecimalText.TryScan(text, out DecimalText scanned), text);
                Assert.AreEqual(text.Length, scanned.SuffixStart, text);

                ScaledDecimal actual = scanned.Scale(numerator, denominator);
                (BigInteger expected, bool exact) = Reference(text, numerator, denominator);

                if (expected > long.MaxValue || expected < long.MinValue)
                {
                    Assert.IsTrue(actual.IsOverflow, $"{name}: {text}");
                    Assert.AreEqual(expected.Sign < 0 ? long.MinValue : long.MaxValue, actual.Value, $"{name}: {text}");
                }
                else
                {
                    Assert.IsFalse(actual.IsOverflow, $"{name}: {text}");
                    Assert.AreEqual((long)expected, actual.Value, $"{name}: {text}");
                    Assert.AreEqual(exact, actual.IsExact, $"{name}: {text}");
                }
            }
        }
    }

    /// <summary>Tie and near-tie inputs: a digit pattern times a power of ten, so that many results sit exactly on a rounding boundary.</summary>
    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void Scale_TiesAndNeighbours_MatchBigIntegerReference()
    {
        string[] mantissas = ["5", "25", "75", "125", "375", "0625", "5", "49999", "50001", "9999999999", "1"];
        foreach ((string name, long numerator, long denominator) in s_factors)
        {
            foreach (string mantissa in mantissas)
            {
                for (int scale = 0; scale <= 12; scale++)
                {
                    foreach (string sign in new[] { string.Empty, "-" })
                    {
                        string text = scale == 0
                            ? sign + mantissa
                            : sign + "0." + new string('0', Math.Max(0, scale - mantissa.Length)) + mantissa;
                        (BigInteger expected, bool exact) = Reference(text, numerator, denominator);

                        Assert.IsTrue(DecimalText.TryScan(text, out DecimalText scanned), text);
                        ScaledDecimal actual = scanned.Scale(numerator, denominator);

                        Assert.AreEqual((long)expected, actual.Value, $"{name}: {text}");
                        Assert.AreEqual(exact, actual.IsExact, $"{name}: {text}");
                    }
                }
            }
        }
    }

    private static void AssertScale(string text, long numerator, long expected, bool overflow)
    {
        ScaledDecimal result = Scale(text, numerator, 1);

        Assert.AreEqual(expected, result.Value, text);
        Assert.AreEqual(overflow, result.IsOverflow, text);
        if (overflow)
        {
            Assert.IsFalse(result.IsExact, text);
        }
    }

    private static ScaledDecimal Scale(string text, long numerator, long denominator)
    {
        Assert.IsTrue(DecimalText.TryScan(text, out DecimalText scanned), text);
        return scanned.Scale(numerator, denominator);
    }

    /// <summary>Exact result: round(|N| * n / (d * 10^k)) with ties away from zero, and whether the division was exact.</summary>
    private static (BigInteger Value, bool Exact) Reference(string text, long numerator, long denominator)
    {
        int index = 0;
        bool negative = false;
        if (text[0] == '-' || text[0] == '+')
        {
            negative = text[0] == '-';
            index = 1;
        }

        BigInteger mantissa = BigInteger.Zero;
        int fractionDigits = 0;
        bool afterPoint = false;
        for (; index < text.Length; index++)
        {
            if (text[index] == '.')
            {
                afterPoint = true;
                continue;
            }

            mantissa = (mantissa * 10) + (text[index] - '0');
            if (afterPoint)
            {
                fractionDigits++;
            }
        }

        BigInteger divisor = denominator * BigInteger.Pow(10, fractionDigits);
        var quotient = BigInteger.DivRem(mantissa * numerator, divisor, out BigInteger remainder);
        if (remainder * 2 >= divisor)
        {
            quotient += 1;
        }

        return (negative ? -quotient : quotient, remainder.IsZero);
    }

    private static string RandomDecimal(Random random, StringBuilder builder)
    {
        builder.Clear();
        int sign = random.Next(5);
        if (sign == 0)
        {
            builder.Append('-');
        }
        else if (sign == 1 && random.Next(4) == 0)
        {
            builder.Append('+');
        }

        int integerDigits = random.Next(0, 4) == 0 ? random.Next(0, 24) : random.Next(0, 9);
        int fractionDigits = random.Next(0, 3) == 0 ? random.Next(0, 45) : random.Next(0, 8);
        if (integerDigits + fractionDigits == 0)
        {
            integerDigits = 1;
        }

        int style = random.Next(4);
        AppendDigits(random, builder, integerDigits, style);
        if (fractionDigits > 0 || random.Next(8) == 0)
        {
            builder.Append('.');
            AppendDigits(random, builder, fractionDigits, style);
        }

        return builder.ToString();
    }

    private static void AppendDigits(Random random, StringBuilder builder, int count, int style)
    {
        for (int i = 0; i < count; i++)
        {
            int digit = style switch
            {
                1 => random.Next(4) == 0 ? random.Next(10) : 0,
                2 => random.Next(4) == 0 ? random.Next(10) : 9,
                3 => random.Next(3) == 0 ? 5 : (random.Next(2) == 0 ? 0 : random.Next(10)),
                _ => random.Next(10),
            };
            builder.Append((char)('0' + digit));
        }
    }
}
