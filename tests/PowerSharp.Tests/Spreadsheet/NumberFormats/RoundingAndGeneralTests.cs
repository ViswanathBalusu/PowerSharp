// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of decimal rounding and the General format (T16.24.02, FR-CHM-366, FR-CHM-367, spec 16 sections 6.13.7 and 6.13.8).
/// Every expected value comes from one of three sources that do not use the code under test: the pair files of
/// <c>corpus/charts/numfmt/</c>, hand-derived rows, and a reference implementation below that works on the exact value of the
/// binary64 number as a <see cref="BigInteger"/> over a power of ten (true half-away-from-zero rounding of the exact value, not
/// the first-dropped-digit rule of the production code) and builds the texts from strings.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RoundingAndGeneralTests
{
    // ---- DecimalDigits.FromDouble ----

    [TestMethod]
    [Requirement("FR-CHM-367")]
    [DataRow(1.0, 100000000000000L, 0)]
    [DataRow(1.005, 100500000000000L, 0)]
    [DataRow(0.285, 285000000000000L, -1)]
    [DataRow(0.1, 100000000000000L, -1)]
    [DataRow(0.30000000000000004, 300000000000000L, -1)]
    [DataRow(123456789012345678.0, 123456789012346L, 17)]
    [DataRow(9007199254740992.0, 900719925474099L, 15)]
    [DataRow(1e22, 100000000000000L, 22)]
    [DataRow(0.9999999999999999, 100000000000000L, 0)]
    [DataRow(999999999999999.9, 100000000000000L, 15)]
    [DataRow(12345.5, 123455000000000L, 4)]
    [DataRow(1234567890123.456, 123456789012346L, 12)]
    [DataRow(double.MaxValue, 179769313486232L, 308)]
    [DataRow(double.Epsilon, 494065645841247L, -324)]
    [DataRow(2.2250738585072014e-308, 222507385850720L, -308)]
    [DataRow(1.7976931348623157e308 / 3, 599231044954105L, 307)]
    public void FromDouble_RoundsTheExactExpansionToFifteenDigits(double value, long mantissa, int exponent)
    {
        var digits = DecimalDigits.FromDouble(value);

        Assert.AreEqual(mantissa, digits.Mantissa);
        Assert.AreEqual(exponent, digits.Exponent);
        Assert.IsFalse(digits.IsNegative);

        var negative = DecimalDigits.FromDouble(-value);
        Assert.IsTrue(negative.IsNegative);
        Assert.AreEqual(mantissa, negative.Mantissa);
        Assert.AreEqual(exponent, negative.Exponent);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void FromDouble_Zero_IsZeroAndNegativeZeroIsNotNegative()
    {
        var positive = DecimalDigits.FromDouble(0.0);
        var negative = DecimalDigits.FromDouble(-0.0);

        Assert.IsTrue(positive.IsZero);
        Assert.IsTrue(negative.IsZero);
        Assert.IsFalse(negative.IsNegative);
        Assert.AreEqual(0, negative.TrimmedDigitCount);
        Assert.AreEqual(0, negative.DigitAt(0));
        Assert.AreEqual(positive, negative);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void FromDouble_NotFinite_Throws(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DecimalDigits.FromDouble(value));
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void FromDouble_RandomValues_MatchTheBigIntegerReference()
    {
        var random = new Random(20261211);
        int checkedCount = 0;
        foreach (double value in Samples(random, 6000))
        {
            var digits = DecimalDigits.FromDouble(value);
            if (value == 0)
            {
                Assert.IsTrue(digits.IsZero);
                checkedCount++;
                continue;
            }

            Reference.Scaled expected = Reference.RoundToSignificant(Reference.Exact(Math.Abs(value)), 15);

            Assert.AreEqual(Reference.Exponent(expected), digits.Exponent, Describe(value));
            Assert.AreEqual(Reference.MantissaOf15(expected), digits.Mantissa, Describe(value));
            Assert.AreEqual(value < 0, digits.IsNegative, Describe(value));
            checkedCount++;
        }

        Assert.IsGreaterThanOrEqualTo(6000, checkedCount);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void FromDouble_EveryBinaryExponent_MatchesTheBigIntegerReference()
    {
        // The limb arithmetic of the production code changes shape at the integer fast path and at every power of five.
        var random = new Random(77);
        for (int biased = 1; biased < 0x7FF; biased++)
        {
            long fraction = random.NextInt64(0, 1L << 52);
            double value = BitConverter.Int64BitsToDouble(((long)biased << 52) | fraction);
            var digits = DecimalDigits.FromDouble(value);
            Reference.Scaled expected = Reference.RoundToSignificant(Reference.Exact(value), 15);

            Assert.AreEqual(Reference.MantissaOf15(expected), digits.Mantissa, Describe(value));
            Assert.AreEqual(Reference.Exponent(expected), digits.Exponent, Describe(value));
        }

        // The largest value of each subnormal bit length.
        for (int bits = 1; bits <= 52; bits++)
        {
            double value = BitConverter.Int64BitsToDouble((1L << bits) - 1);
            var digits = DecimalDigits.FromDouble(value);
            Reference.Scaled expected = Reference.RoundToSignificant(Reference.Exact(value), 15);

            Assert.AreEqual(Reference.MantissaOf15(expected), digits.Mantissa, Describe(value));
            Assert.AreEqual(Reference.Exponent(expected), digits.Exponent, Describe(value));
        }
    }

    // ---- Rounding to the displayed precision ----

    [TestMethod]
    [Requirement("FR-CHM-367")]
    [DataRow(1.005, 2, "1.01")]
    [DataRow(0.285, 2, "0.29")]
    [DataRow(2.675, 2, "2.68")]
    [DataRow(1.255, 2, "1.26")]
    [DataRow(1.00499999999999, 2, "1.00")]
    [DataRow(0.5, 0, "1")]
    [DataRow(1.5, 0, "2")]
    [DataRow(2.5, 0, "3")]
    [DataRow(-2.5, 0, "-3")]
    [DataRow(-0.5, 0, "-1")]
    [DataRow(0.25, 1, "0.3")]
    [DataRow(0.35, 1, "0.4")]
    [DataRow(0.45, 1, "0.5")]
    [DataRow(0.994999999999999, 2, "0.99")]
    [DataRow(0.9950000000000001, 2, "1.00")]
    [DataRow(0.049999999999999996, 1, "0.1")]
    [DataRow(0.49999999999999994, 0, "1")]
    [DataRow(999.5, 0, "1000")]
    [DataRow(99.995, 2, "100.00")]
    [DataRow(9.9999999999999, 5, "10.00000")]
    [DataRow(0.04, 1, "0.0")]
    [DataRow(0.05, 1, "0.1")]
    [DataRow(0.0499, 1, "0.0")]
    [DataRow(0.0000051, 5, "0.00001")]
    [DataRow(0.0000049, 5, "0.00000")]
    [DataRow(0.00000049999, 5, "0.00000")]
    [DataRow(1234567890123.456, 2, "1234567890123.46")]
    [DataRow(1234567890123.456, 3, "1234567890123.460")]
    [DataRow(12345678901234567.0, 0, "12345678901234600")]
    [DataRow(1e22, 2, "10000000000000000000000.00")]
    [DataRow(1e-20, 1, "0.0")]
    [DataRow(1234.5, -2, "1200")]
    [DataRow(1250.0, -2, "1300")]
    [DataRow(0.1, 20, "0.10000000000000000000")]
    [DataRow(0.0, 3, "0.000")]
    [DataRow(-0.0, 3, "0.000")]
    [DataRow(-0.2, 0, "-0")]
    [DataRow(-0.001, 2, "-0.00")]
    [DataRow(-0.04, 1, "-0.0")]
    [DataRow(-1e-300, 4, "-0.0000")]
    public void RoundToDecimals_RoundsDecimalDigitsHalfAwayFromZero(double value, int decimals, string expected)
    {
        DecimalDigits digits = DecimalDigits.FromDouble(value).RoundToDecimals(decimals);

        Assert.AreEqual(expected, FixedText(digits, decimals, grouping: false));
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundToDecimals_CarryRaisesTheExponent()
    {
        DecimalDigits rounded = DecimalDigits.FromDouble(9.995).RoundToDecimals(2);

        Assert.AreEqual(100000000000000L, rounded.Mantissa);
        Assert.AreEqual(1, rounded.Exponent);
        Assert.AreEqual(1, rounded.TrimmedDigitCount);
        Assert.AreEqual(1, rounded.DigitAt(1));
        Assert.AreEqual(0, rounded.DigitAt(0));
        Assert.AreEqual(1, rounded.LowestPosition);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundToDecimals_NegativeValueThatRoundsToZero_KeepsItsSign()
    {
        DecimalDigits rounded = DecimalDigits.FromDouble(-0.2).RoundToDecimals(0);

        Assert.IsTrue(rounded.IsZero);
        Assert.IsTrue(rounded.IsNegative);
        Assert.AreEqual(0, rounded.Exponent);
        Assert.IsFalse(DecimalDigits.FromDouble(0.2).RoundToDecimals(0).IsNegative);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundToDecimals_MoreDecimalsThanTheDigits_ReturnsTheSameValue()
    {
        var digits = DecimalDigits.FromDouble(0.1234);

        Assert.AreEqual(digits, digits.RoundToDecimals(4));
        Assert.AreEqual(digits, digits.RoundToDecimals(30));
        Assert.AreEqual(digits, digits.RoundToSignificant(15));
        Assert.AreEqual(digits, digits.RoundToSignificant(400));
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    [DataRow(123456.789, 3, "123000000000000", 5)]
    [DataRow(123456.789, 4, "123500000000000", 5)]
    [DataRow(999999.5, 6, "100000000000000", 6)]
    [DataRow(0.000999999, 3, "100000000000000", -3)]
    [DataRow(5.0, 1, "500000000000000", 0)]
    [DataRow(95.0, 1, "100000000000000", 2)]
    [DataRow(94.9, 1, "900000000000000", 1)]
    public void RoundToSignificant_KeepsTheDigitsAndTheCarry(double value, int digits, string expectedMantissa, int expectedExponent)
    {
        DecimalDigits rounded = DecimalDigits.FromDouble(value).RoundToSignificant(digits);

        Assert.AreEqual(expectedMantissa, rounded.Mantissa.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual(expectedExponent, rounded.Exponent);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundToSignificant_ZeroDigits_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DecimalDigits.FromDouble(1.5).RoundToSignificant(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DecimalDigits.FromDouble(1.5).RoundToSignificant(-3));
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void Accessors_ReadPositionsAndTrimTrailingZeros()
    {
        var digits = DecimalDigits.FromDouble(-1234.5);

        Assert.AreEqual(3, digits.Exponent);
        Assert.AreEqual(5, digits.TrimmedDigitCount);
        Assert.AreEqual(-1, digits.LowestPosition);
        Assert.AreEqual(1, digits.DigitAt(3));
        Assert.AreEqual(2, digits.DigitAt(2));
        Assert.AreEqual(3, digits.DigitAt(1));
        Assert.AreEqual(4, digits.DigitAt(0));
        Assert.AreEqual(5, digits.DigitAt(-1));
        Assert.AreEqual(0, digits.DigitAt(-2));
        Assert.AreEqual(0, digits.DigitAt(4));
        Assert.AreEqual(0, digits.DigitAt(-30));
        Assert.AreEqual(0, digits.DigitAt(int.MinValue));
        Assert.AreEqual(0, digits.DigitAt(int.MaxValue));

        var thousand = DecimalDigits.FromDouble(1000);
        Assert.AreEqual(1, thousand.TrimmedDigitCount);
        Assert.AreEqual(3, thousand.LowestPosition);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void ScaleByPowerOfTen_ShiftsTheExponentExactly()
    {
        DecimalDigits percent = DecimalDigits.FromDouble(0.99995).ScaleByPowerOfTen(2);

        Assert.AreEqual("100.0", FixedText(percent.RoundToDecimals(1), 1, grouping: false));
        Assert.AreEqual(DecimalDigits.FromDouble(12.5), DecimalDigits.FromDouble(0.125).ScaleByPowerOfTen(2));
        Assert.AreEqual(DecimalDigits.FromDouble(1.25), DecimalDigits.FromDouble(1250).ScaleByPowerOfTen(-3));
        Assert.AreEqual(DecimalDigits.FromDouble(0.0), DecimalDigits.FromDouble(0.0).ScaleByPowerOfTen(5));
        Assert.IsTrue(DecimalDigits.FromDouble(-5).ScaleByPowerOfTen(1).IsNegative);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundToDecimals_RandomValues_MatchTheBigIntegerReference()
    {
        var random = new Random(4711);
        int pairs = 0;
        foreach (double value in Samples(random, 4000))
        {
            double magnitude = Math.Abs(value);
            for (int pick = 0; pick < 3; pick++)
            {
                int decimals = random.Next(-3, 21);
                DecimalDigits digits = DecimalDigits.FromDouble(value).RoundToDecimals(decimals);
                string expected = (value < 0 ? "-" : string.Empty) + Reference.Plain(Reference.RoundToScale(Reference.RoundToSignificant(Reference.Exact(magnitude), 15), decimals), decimals);

                Assert.AreEqual(expected, FixedText(digits, decimals, grouping: false), Describe(value) + " decimals " + decimals.ToString(CultureInfo.InvariantCulture));
                pairs++;
            }
        }

        Assert.IsGreaterThanOrEqualTo(12000, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundToDecimals_DecimalLiteralsWithTies_MatchTheBigIntegerReference()
    {
        // Short decimal literals such as 0.285 or 12.345 are the values where a binary shortcut and decimal rounding differ.
        int pairs = 0;
        for (int units = 0; units <= 300; units++)
        {
            foreach (int scale in new[] { 1, 2, 3, 4 })
            {
                double value = double.Parse(units.ToString(CultureInfo.InvariantCulture) + "E-" + scale.ToString(CultureInfo.InvariantCulture) + "5", NumberStyles.Float, CultureInfo.InvariantCulture);
                for (int decimals = 0; decimals <= scale + 1; decimals++)
                {
                    DecimalDigits digits = DecimalDigits.FromDouble(value).RoundToDecimals(decimals);
                    string expected = Reference.Plain(Reference.RoundToScale(Reference.RoundToSignificant(Reference.Exact(value), 15), decimals), decimals);

                    Assert.AreEqual(expected, FixedText(digits, decimals, grouping: false), Describe(value) + " decimals " + decimals.ToString(CultureInfo.InvariantCulture));
                    pairs++;
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(2000, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundingPairsOfTheCorpus_GiveTheTextOfExcel()
    {
        // The rounding.tsv pairs use only 0, 0.0.., #,##0 and a percent sign. FixedText stands in for the numeric sections of T16.24.03.
        int run = 0;
        foreach (FormatPair pair in FormatPairs.LoadAll().Where(p => p.Category == "rounding"))
        {
            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(pair.Code, @"^(?<int>#,##0|0)(?:\.(?<frac>0+))?(?<pct>%)?$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5));
            Assert.IsTrue(match.Success, "unexpected code in " + pair.Name);
            int decimals = match.Groups["frac"].Length;
            bool percent = match.Groups["pct"].Success;
            var digits = DecimalDigits.FromDouble(pair.Value.Number);
            if (percent)
            {
                digits = digits.ScaleByPowerOfTen(2);
            }

            string text = FixedText(digits.RoundToDecimals(decimals), decimals, match.Groups["int"].Value.Length > 1) + (percent ? "%" : string.Empty);

            Assert.AreEqual(pair.Expected, text, pair.Name);
            run++;
        }

        Assert.IsGreaterThanOrEqualTo(20, run);
    }

    // ---- General ----

    [TestMethod]
    [Requirement("FR-CHM-366")]
    [Requirement("TR-CHM-013")]
    public void GeneralPairsOfTheCorpus_GiveTheTextOfExcel()
    {
        int run = 0;
        foreach (FormatPair pair in FormatPairs.LoadAll().Where(p => p.Category is "general-chart" or "general-cell"))
        {
            GeneralFormatMode mode = pair.Mode == "Cell" ? GeneralFormatMode.Cell : GeneralFormatMode.Chart;
            string text = pair.Value.Kind switch
            {
                FormatPairValueKind.Number => GeneralFormatter.Format(pair.Value.Number, mode),
                FormatPairValueKind.Text => GeneralFormatter.FormatText(pair.Value.Text),
                FormatPairValueKind.Boolean => GeneralFormatter.FormatBoolean(pair.Value.Boolean),
                FormatPairValueKind.Error => GeneralFormatter.FormatError(pair.Value.Text!),
                _ => throw new InvalidOperationException(pair.Name),
            };

            Assert.AreEqual(pair.Expected, text, pair.Name);
            run++;
        }

        Assert.IsGreaterThanOrEqualTo(49, run);
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    [DataRow(0.0, GeneralFormatMode.Chart, "0")]
    [DataRow(-0.0, GeneralFormatMode.Chart, "0")]
    [DataRow(0.0, GeneralFormatMode.Cell, "0")]
    [DataRow(-0.0, GeneralFormatMode.Cell, "0")]
    [DataRow(1.0, GeneralFormatMode.Chart, "1")]
    [DataRow(0.1, GeneralFormatMode.Chart, "0.1")]
    [DataRow(0.5, GeneralFormatMode.Chart, "0.5")]
    [DataRow(-0.5, GeneralFormatMode.Chart, "-0.5")]
    [DataRow(0.05, GeneralFormatMode.Chart, "0.05")]
    [DataRow(0.7, GeneralFormatMode.Chart, "0.7")]
    [DataRow(1.1, GeneralFormatMode.Chart, "1.1")]
    [DataRow(4.35, GeneralFormatMode.Chart, "4.35")]
    [DataRow(1234.5, GeneralFormatMode.Chart, "1234.5")]
    [DataRow(1.0 / 3, GeneralFormatMode.Chart, "0.3333333333")]
    [DataRow(2.0 / 3, GeneralFormatMode.Chart, "0.6666666667")]
    [DataRow(22.0 / 7, GeneralFormatMode.Chart, "3.142857143")]
    [DataRow(100.0 / 3, GeneralFormatMode.Chart, "33.33333333")]
    [DataRow(1e5 / 3, GeneralFormatMode.Chart, "33333.33333")]
    [DataRow(1e8 / 3, GeneralFormatMode.Chart, "33333333.33")]
    [DataRow(1e9 / 3, GeneralFormatMode.Chart, "333333333.3")]
    [DataRow(0.1 + 0.2, GeneralFormatMode.Chart, "0.3")]
    [DataRow(1e9, GeneralFormatMode.Chart, "1000000000")]
    [DataRow(9999999999.0, GeneralFormatMode.Chart, "9999999999")]
    [DataRow(1e10, GeneralFormatMode.Chart, "1E+10")]
    [DataRow(1e15, GeneralFormatMode.Chart, "1E+15")]
    [DataRow(-1e10, GeneralFormatMode.Chart, "-1E+10")]
    [DataRow(15e9, GeneralFormatMode.Chart, "1.5E+10")]
    [DataRow(123456789012.0, GeneralFormatMode.Chart, "1.23457E+11")]
    [DataRow(9007199254740992.0, GeneralFormatMode.Chart, "9.0072E+15")]
    [DataRow(999999999.9999999, GeneralFormatMode.Chart, "1000000000")]
    [DataRow(123456789.123, GeneralFormatMode.Chart, "123456789.1")]
    [DataRow(1234567890.5, GeneralFormatMode.Chart, "1234567891")]
    [DataRow(12345.6789012345, GeneralFormatMode.Chart, "12345.6789")]
    [DataRow(0.000123456789012, GeneralFormatMode.Chart, "0.000123456789")]
    [DataRow(0.00001234567890123, GeneralFormatMode.Chart, "0.0000123456789")]
    [DataRow(0.00005, GeneralFormatMode.Chart, "0.00005")]
    [DataRow(0.000001, GeneralFormatMode.Chart, "1E-06")]
    [DataRow(-0.000001, GeneralFormatMode.Chart, "-1E-06")]
    [DataRow(1.5e-7, GeneralFormatMode.Chart, "1.5E-07")]
    [DataRow(1.234565e-8, GeneralFormatMode.Chart, "1.23457E-08")]
    [DataRow(1e100, GeneralFormatMode.Chart, "1E+100")]
    [DataRow(1.5e300, GeneralFormatMode.Chart, "1.5E+300")]
    [DataRow(1e-100, GeneralFormatMode.Chart, "1E-100")]
    [DataRow(double.MaxValue, GeneralFormatMode.Chart, "1.79769E+308")]
    [DataRow(-double.MaxValue, GeneralFormatMode.Chart, "-1.79769E+308")]
    [DataRow(double.Epsilon, GeneralFormatMode.Chart, "4.94066E-324")]
    [DataRow(9999999999.5, GeneralFormatMode.Chart, "1E+10")]
    [DataRow(0.0000099999999996, GeneralFormatMode.Chart, "0.00001")]
    [DataRow(0.000009999999999, GeneralFormatMode.Chart, "1E-05")]
    [DataRow(0.9999999999999999, GeneralFormatMode.Chart, "1")]
    [DataRow(5.0, GeneralFormatMode.Cell, "5")]
    [DataRow(100000.0, GeneralFormatMode.Cell, "100000")]
    [DataRow(1e9, GeneralFormatMode.Cell, "1000000000")]
    [DataRow(1e10, GeneralFormatMode.Cell, "10000000000")]
    [DataRow(1e11, GeneralFormatMode.Cell, "1E+11")]
    [DataRow(0.5, GeneralFormatMode.Cell, "0.5")]
    [DataRow(-0.5, GeneralFormatMode.Cell, "-0.5")]
    [DataRow(-1234.5, GeneralFormatMode.Cell, "-1234.5")]
    [DataRow(1.0 / 3, GeneralFormatMode.Cell, "0.333333333")]
    [DataRow(2.0 / 3, GeneralFormatMode.Cell, "0.666666667")]
    [DataRow(22.0 / 7, GeneralFormatMode.Cell, "3.142857143")]
    [DataRow(3.14159265358979, GeneralFormatMode.Cell, "3.141592654")]
    [DataRow(0.1 + 0.2, GeneralFormatMode.Cell, "0.3")]
    [DataRow(0.1234567890123, GeneralFormatMode.Cell, "0.123456789")]
    [DataRow(0.999999999999, GeneralFormatMode.Cell, "1")]
    [DataRow(0.9999999999999999, GeneralFormatMode.Cell, "1")]
    [DataRow(12345.6789012345, GeneralFormatMode.Cell, "12345.6789")]
    [DataRow(123456.7, GeneralFormatMode.Cell, "123456.7")]
    [DataRow(12345678.9, GeneralFormatMode.Cell, "12345678.9")]
    [DataRow(123456789.123, GeneralFormatMode.Cell, "123456789.1")]
    [DataRow(1234567.89123456, GeneralFormatMode.Cell, "1234567.891")]
    [DataRow(1234567890.123, GeneralFormatMode.Cell, "1234567890")]
    [DataRow(10000000000.5, GeneralFormatMode.Cell, "10000000001")]
    [DataRow(12345678901.5, GeneralFormatMode.Cell, "12345678902")]
    [DataRow(99999999999.4, GeneralFormatMode.Cell, "99999999999")]
    [DataRow(99999999999.5, GeneralFormatMode.Cell, "1E+11")]
    [DataRow(123456789012345.0, GeneralFormatMode.Cell, "1.23457E+14")]
    [DataRow(9007199254740992.0, GeneralFormatMode.Cell, "9.0072E+15")]
    [DataRow(0.0001234, GeneralFormatMode.Cell, "0.0001234")]
    [DataRow(0.00012345678, GeneralFormatMode.Cell, "0.000123457")]
    [DataRow(0.000015, GeneralFormatMode.Cell, "0.000015")]
    [DataRow(0.000012345, GeneralFormatMode.Cell, "0.000012345")]
    [DataRow(0.0000123456, GeneralFormatMode.Cell, "1.23456E-05")]
    [DataRow(0.00000123456, GeneralFormatMode.Cell, "1.23456E-06")]
    [DataRow(1e-9, GeneralFormatMode.Cell, "0.000000001")]
    [DataRow(4e-9, GeneralFormatMode.Cell, "0.000000004")]
    [DataRow(1.5e-9, GeneralFormatMode.Cell, "1.5E-09")]
    [DataRow(1e-11, GeneralFormatMode.Cell, "1E-11")]
    [DataRow(-1e-11, GeneralFormatMode.Cell, "-1E-11")]
    [DataRow(1e100, GeneralFormatMode.Cell, "1E+100")]
    [DataRow(1.23456789e100, GeneralFormatMode.Cell, "1.2346E+100")]
    [DataRow(1.5e-100, GeneralFormatMode.Cell, "1.5E-100")]
    [DataRow(1.23456789e-100, GeneralFormatMode.Cell, "1.2346E-100")]
    [DataRow(1.234567e300, GeneralFormatMode.Cell, "1.2346E+300")]
    [DataRow(9.999996e99, GeneralFormatMode.Cell, "1E+100")]
    [DataRow(1.23456789e99, GeneralFormatMode.Cell, "1.23457E+99")]
    [DataRow(double.MaxValue, GeneralFormatMode.Cell, "1.7977E+308")]
    [DataRow(double.Epsilon, GeneralFormatMode.Cell, "4.9407E-324")]
    public void Format_Number_GivesTheHandDerivedText(double value, GeneralFormatMode mode, string expected)
    {
        Assert.AreEqual(expected, GeneralFormatter.Format(value, mode));
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_RandomNumbers_MatchTheReferenceInBothModes()
    {
        var random = new Random(31415);
        int pairs = 0;
        foreach (double value in Samples(random, 5000))
        {
            string chart = GeneralFormatter.Format(value, GeneralFormatMode.Chart);
            string cell = GeneralFormatter.Format(value, GeneralFormatMode.Cell);

            Assert.AreEqual(Reference.GeneralChart(value), chart, "Chart " + Describe(value));
            Assert.AreEqual(Reference.GeneralCell(value), cell, "Cell " + Describe(value));
            Assert.IsLessThanOrEqualTo(11 + (value < 0 ? 1 : 0), cell.Length, "Cell width " + Describe(value));
            pairs += 2;
        }

        Assert.IsGreaterThanOrEqualTo(10000, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_PowersOfTenAndTheirNeighbours_MatchTheReferenceInBothModes()
    {
        // The thresholds sit at powers of ten: the chart exponent range, the width of a cell and the carry of every rounding.
        int pairs = 0;
        for (int exponent = -330; exponent <= 308; exponent++)
        {
            double power = double.Parse("1E" + exponent.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            foreach (double value in new[] { power, Math.BitDecrement(power), Math.BitIncrement(power), power * 0.99999999999, power * 9.999999999999, power * 9.9999949, power * 9.99999499, power * 1.5 })
            {
                if (!double.IsFinite(value) || value == 0)
                {
                    continue;
                }

                Assert.AreEqual(Reference.GeneralChart(value), GeneralFormatter.Format(value, GeneralFormatMode.Chart), "Chart " + Describe(value));
                Assert.AreEqual(Reference.GeneralCell(value), GeneralFormatter.Format(value, GeneralFormatMode.Cell), "Cell " + Describe(value));
                pairs += 2;
            }
        }

        Assert.IsGreaterThanOrEqualTo(8000, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_ShortDecimals_MatchTheReferenceInBothModes()
    {
        var random = new Random(2718);
        int pairs = 0;
        for (int i = 0; i < 3000; i++)
        {
            long units = random.NextInt64(1, (long)Math.Pow(10, random.Next(1, 17)));
            int scale = random.Next(-14, 16);
            double value = double.Parse(units.ToString(CultureInfo.InvariantCulture) + "E" + (-scale).ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            if (random.Next(2) == 0)
            {
                value = -value;
            }

            Assert.AreEqual(Reference.GeneralChart(value), GeneralFormatter.Format(value, GeneralFormatMode.Chart), "Chart " + Describe(value));
            Assert.AreEqual(Reference.GeneralCell(value), GeneralFormatter.Format(value, GeneralFormatMode.Cell), "Cell " + Describe(value));
            pairs += 2;
        }

        Assert.IsGreaterThanOrEqualTo(6000, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_TextBooleanAndError_ShowUnchanged()
    {
        Assert.AreEqual("hello", GeneralFormatter.FormatText("hello"));
        Assert.AreEqual("  1.50\t", GeneralFormatter.FormatText("  1.50\t"));
        Assert.AreEqual(string.Empty, GeneralFormatter.FormatText(null));
        Assert.AreEqual(string.Empty, GeneralFormatter.FormatText(string.Empty));
        Assert.AreEqual("TRUE", GeneralFormatter.FormatBoolean(true));
        Assert.AreEqual("FALSE", GeneralFormatter.FormatBoolean(false));
        Assert.AreEqual("#N/A", GeneralFormatter.FormatError("#N/A"));
        Assert.AreEqual("#DIV/0!", GeneralFormatter.FormatError("#DIV/0!"));
        Assert.Throws<ArgumentNullException>(() => GeneralFormatter.FormatError(null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void Format_NotFinite_ShowsNumError(double value)
    {
        Assert.AreEqual("#NUM!", GeneralFormatter.Format(value, GeneralFormatMode.Chart));
        Assert.AreEqual("#NUM!", GeneralFormatter.Format(value, GeneralFormatMode.Cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_UndefinedMode_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralFormatter.Format(1.5, (GeneralFormatMode)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralFormatter.TryFormat(1.5, (GeneralFormatMode)(-1), new char[24], out _));
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_DoesNotDependOnTheHostCulture()
    {
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.NumberFormat.NumberDecimalSeparator = ",";
        odd.NumberFormat.NegativeSign = "−";
        odd.NumberFormat.NumberGroupSeparator = ".";
        odd.NumberFormat.NativeDigits = ["٠", "١", "٢", "٣", "٤", "٥", "٦", "٧", "٨", "٩"];
        odd.NumberFormat.DigitSubstitution = DigitShapes.NativeNational;
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("-1234.5678", GeneralFormatter.Format(-1234.5678, GeneralFormatMode.Chart));
            Assert.AreEqual("1.23457E+11", GeneralFormatter.Format(123456789012, GeneralFormatMode.Cell));
            Assert.AreEqual("-0.000012345", GeneralFormatter.Format(-0.000012345, GeneralFormatMode.Cell));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void TryFormat_BufferTooSmall_ReturnsFalse()
    {
        char[] exact = new char[11];
        char[] small = new char[10];

        Assert.IsTrue(GeneralFormatter.TryFormat(-1234.5678, GeneralFormatMode.Chart, exact, out int written));
        Assert.AreEqual("-1234.5678", new string(exact, 0, written));
        Assert.IsTrue(GeneralFormatter.TryFormat(1234.5678, GeneralFormatMode.Chart, small, out written));
        Assert.AreEqual(9, written);
        Assert.IsFalse(GeneralFormatter.TryFormat(-1234.5678, GeneralFormatMode.Chart, small.AsSpan(0, 9), out written));
        Assert.AreEqual(0, written);
        Assert.IsFalse(GeneralFormatter.TryFormat(1.5, GeneralFormatMode.Cell, Span<char>.Empty, out written));
        Assert.AreEqual(0, written);
        Assert.IsTrue(GeneralFormatter.TryFormat(double.NaN, GeneralFormatMode.Cell, exact, out written));
        Assert.AreEqual("#NUM!", new string(exact, 0, written));
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void TryFormat_LongestTexts_FitMaxLength()
    {
        char[] buffer = new char[GeneralFormatter.MaxLength];
        foreach (GeneralFormatMode mode in new[] { GeneralFormatMode.Chart, GeneralFormatMode.Cell })
        {
            foreach (double value in new[] { -0.00001234567890123, -1234567890.123, -double.MaxValue, -double.Epsilon, -1e-100, -0.000123456789012 })
            {
                Assert.IsTrue(GeneralFormatter.TryFormat(value, mode, buffer, out int written), Describe(value));
                Assert.AreEqual(GeneralFormatter.Format(value, mode), new string(buffer, 0, written));
                Assert.IsLessThanOrEqualTo(GeneralFormatter.MaxLength, written);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    [Requirement("FR-CHM-367")]
    public void TryFormat_DoesNotAllocate()
    {
        char[] buffer = new char[GeneralFormatter.MaxLength];
        double[] values = [0, 1, -1.5, 0.1 + 0.2, 1.0 / 3, 123456789012, 1e-10, 1e100, double.Epsilon, double.MaxValue, 2.675, 99999999999.5, 0.000012345678];

        // Warm up the static tables and the JIT.
        foreach (double value in values)
        {
            GeneralFormatter.TryFormat(value, GeneralFormatMode.Chart, buffer, out _);
            GeneralFormatter.TryFormat(value, GeneralFormatMode.Cell, buffer, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 50; round++)
        {
            foreach (double value in values)
            {
                GeneralFormatter.TryFormat(value, GeneralFormatMode.Chart, buffer, out _);
                GeneralFormatter.TryFormat(value, GeneralFormatMode.Cell, buffer, out _);
            }
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [Requirement("FR-CHM-366")]
    public void Format_ConcurrentUse_GivesTheSameTexts()
    {
        var random = new Random(99);
        double[] values = Samples(random, 2000).ToArray();
        string[] expected = values.Select(v => GeneralFormatter.Format(v, GeneralFormatMode.Cell) + "|" + GeneralFormatter.Format(v, GeneralFormatMode.Chart)).ToArray();
        string[] actual = new string[values.Length];

        Parallel.For(0, values.Length, i => actual[i] = GeneralFormatter.Format(values[i], GeneralFormatMode.Cell) + "|" + GeneralFormatter.Format(values[i], GeneralFormatMode.Chart));

        CollectionAssert.AreEqual(expected, actual);
    }

    // ---- Helpers ----

    /// <summary>Yields values of all shapes: random bit patterns, short decimals, integers and ties, all finite and mixed in sign.</summary>
    private static IEnumerable<double> Samples(Random random, int count)
    {
        for (int i = 0; i < count; i++)
        {
            double value;
            switch (i % 5)
            {
                case 0:
                    // A random bit pattern: every binary exponent, 52 random fraction bits.
                    do
                    {
                        value = BitConverter.Int64BitsToDouble(random.NextInt64());
                    }
                    while (!double.IsFinite(value));
                    break;
                case 1:
                    // A decimal with up to 17 digits and a decimal exponent from -25 to 25.
                    value = double.Parse(random.NextInt64(1, (long)Math.Pow(10, random.Next(1, 18))).ToString(CultureInfo.InvariantCulture) + "E" + random.Next(-25, 26).ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
                    break;
                case 2:
                    // An integer, from small to 2^62.
                    value = random.NextInt64(0, 1L << random.Next(1, 63));
                    break;
                case 3:
                    // A decimal with few digits and a few places: the ties of rounding.
                    value = random.Next(0, 100000) / Math.Pow(10, random.Next(0, 8)) + (random.Next(2) == 0 ? 0 : 5 / Math.Pow(10, random.Next(1, 9)));
                    break;
                default:
                    // A value of a normal size with 12 to 17 random digits.
                    value = random.NextDouble() * Math.Pow(10, random.Next(-12, 14));
                    break;
            }

            yield return random.Next(3) == 0 ? -value : value;
        }
    }

    private static string Describe(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture) + " (0x" + BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>
    /// Writes rounded digits in fixed notation with exactly <paramref name="decimals"/> places (none when it is 0 or less), an
    /// optional grouping comma, and a minus sign for a negative value even when it rounds to zero.
    /// </summary>
    private static string FixedText(DecimalDigits digits, int decimals, bool grouping)
    {
        var builder = new StringBuilder();
        if (digits.IsNegative)
        {
            builder.Append('-');
        }

        int top = Math.Max(digits.Exponent, 0);
        for (int position = top; position >= 0; position--)
        {
            builder.Append((char)('0' + digits.DigitAt(position)));
            if (grouping && position > 0 && position % 3 == 0)
            {
                builder.Append(',');
            }
        }

        if (decimals > 0)
        {
            builder.Append('.');
            for (int position = -1; position >= -decimals; position--)
            {
                builder.Append((char)('0' + digits.DigitAt(position)));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// The reference implementation. A number is an integer of digits and a decimal scale: value = Digits × 10^-Scale. The exact
    /// value of a binary64 number is <c>m × 2^k</c>, which is <c>m × 5^-k</c> at scale <c>-k</c> when k is negative. All rounding is
    /// half away from zero on the exact value.
    /// </summary>
    private static class Reference
    {
        public readonly record struct Scaled(BigInteger Digits, int Scale);

        public static Scaled Exact(double magnitude)
        {
            long bits = BitConverter.DoubleToInt64Bits(magnitude);
            int biased = (int)((bits >> 52) & 0x7FF);
            long fraction = bits & 0xF_FFFF_FFFF_FFFFL;
            BigInteger significand = biased == 0 ? fraction : fraction | (1L << 52);
            int power = (biased == 0 ? 1 : biased) - 1075;
            return power >= 0 ? new Scaled(significand << power, 0) : new Scaled(significand * BigInteger.Pow(5, -power), -power);
        }

        public static int Length(BigInteger digits)
        {
            return digits.IsZero ? 0 : digits.ToString(CultureInfo.InvariantCulture).Length;
        }

        /// <summary>The decimal exponent of the first digit: 10^e ≤ value &lt; 10^(e+1).</summary>
        public static int Exponent(Scaled value)
        {
            return Length(value.Digits) - 1 - value.Scale;
        }

        public static long MantissaOf15(Scaled value)
        {
            string text = value.Digits.ToString(CultureInfo.InvariantCulture);
            return long.Parse(text.TrimEnd('0').PadRight(15, '0')[..15], CultureInfo.InvariantCulture);
        }

        public static Scaled RoundToScale(Scaled value, int scale)
        {
            if (value.Scale <= scale)
            {
                return value;
            }

            var divisor = BigInteger.Pow(10, value.Scale - scale);
            var quotient = BigInteger.DivRem(value.Digits, divisor, out BigInteger remainder);
            if (remainder * 2 >= divisor)
            {
                quotient += 1;
            }

            return new Scaled(quotient, scale);
        }

        public static Scaled RoundToSignificant(Scaled value, int digits)
        {
            int length = Length(value.Digits);
            return length <= digits ? value : RoundToScale(value, value.Scale - (length - digits));
        }

        /// <summary>The value with exactly max(decimals, 0) places, which the value must already be rounded to.</summary>
        public static string Plain(Scaled value, int decimals)
        {
            int places = Math.Max(decimals, 0);
            BigInteger digits = value.Digits;
            if (value.Scale < places)
            {
                digits *= BigInteger.Pow(10, places - value.Scale);
            }
            else if (value.Scale > places)
            {
                throw new InvalidOperationException("The value has more places than " + places.ToString(CultureInfo.InvariantCulture));
            }

            string text = digits.ToString(CultureInfo.InvariantCulture).PadLeft(places + 1, '0');
            return places == 0 ? text : text[..^places] + "." + text[^places..];
        }

        public static string TrimZeros(string text)
        {
            return text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
        }

        public static string Scientific(Scaled value)
        {
            int exponent = Exponent(value);
            string digits = value.Digits.ToString(CultureInfo.InvariantCulture).TrimEnd('0');
            string mantissa = digits.Length > 1 ? digits[0] + "." + digits[1..] : digits;
            return mantissa + "E" + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture);
        }

        public static string GeneralChart(double value)
        {
            if (value == 0)
            {
                return "0";
            }

            string sign = value < 0 ? "-" : string.Empty;
            Scaled rounded15 = RoundToSignificant(Exact(Math.Abs(value)), 15);
            Scaled rounded10 = RoundToSignificant(rounded15, 10);
            int exponent = Exponent(rounded10);
            if (exponent >= -5 && exponent <= 9)
            {
                return sign + TrimZeros(Plain(rounded10, Math.Max(rounded10.Scale, 0)));
            }

            return sign + Scientific(RoundToSignificant(rounded15, 6));
        }

        public static string GeneralCell(double value)
        {
            if (value == 0)
            {
                return "0";
            }

            string sign = value < 0 ? "-" : string.Empty;
            Scaled rounded15 = RoundToSignificant(Exact(Math.Abs(value)), 15);

            // Fixed notation: the most places for which the text, without the sign, is at most 11 characters wide.
            string? fixedText = null;
            for (int places = 11; places >= 0 && fixedText is null; places--)
            {
                Scaled rounded = RoundToScale(rounded15, places);
                string text = Plain(rounded, places);
                if (text.Length <= 11 && !rounded.Digits.IsZero)
                {
                    fixedText = TrimZeros(text);
                }
            }

            // Scientific notation: the most mantissa digits, at most 6, for which the text is at most 11 characters wide.
            string scientific = string.Empty;
            for (int digits = 6; digits >= 1; digits--)
            {
                scientific = Scientific(RoundToSignificant(rounded15, digits));
                if (scientific.Length <= 11)
                {
                    break;
                }
            }

            bool useFixed = fixedText is not null && SignificantDigits(fixedText) >= SignificantDigits(scientific[..scientific.IndexOf('E', StringComparison.Ordinal)]);
            return sign + (useFixed ? fixedText! : scientific);
        }

        private static int SignificantDigits(string text)
        {
            string digits = text.Replace(".", string.Empty, StringComparison.Ordinal).TrimStart('0').TrimEnd('0');
            return digits.Length;
        }
    }
}
