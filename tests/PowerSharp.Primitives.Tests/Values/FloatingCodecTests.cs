// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Tests.Numerics;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// <c>xsd:double</c> and <c>xsd:decimal</c> parsing (T04.05.04). The lexical space is checked against an independent
/// regular expression, the conversion of <c>xsd:double</c> against an exact <see cref="BigInteger"/> oracle (including the
/// exact midpoints between neighbouring doubles), and the pairing with <see cref="InvariantFormat"/> by round trips.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FloatingCodecTests
{
    private const string InvalidValue = "PS0410";
    private const string ValueClamped = "PS0411";
    private const string PrecisionReduced = "PS0413";

    private static readonly Regex s_doubleLexical = new(
        @"^([+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)([eE][+-]?[0-9]+)?|[+-]?INF|NaN)$",
        RegexOptions.CultureInvariant | RegexOptions.ECMAScript);

    private static readonly Regex s_decimalLexical = new(
        @"^[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)$",
        RegexOptions.CultureInvariant | RegexOptions.ECMAScript);

    private static readonly BigInteger s_decimalMax = (BigInteger.One << 96) - BigInteger.One;

    // ---- ParseDouble: accepted forms ------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("0", 0.0)]
    [DataRow("+0", 0.0)]
    [DataRow("-0", -0.0)]
    [DataRow("0.0", 0.0)]
    [DataRow("-0.000", -0.0)]
    [DataRow("1", 1.0)]
    [DataRow("+1", 1.0)]
    [DataRow("-1.5", -1.5)]
    [DataRow(".5", 0.5)]
    [DataRow("-.5", -0.5)]
    [DataRow("+.5", 0.5)]
    [DataRow("5.", 5.0)]
    [DataRow("-5.", -5.0)]
    [DataRow("007", 7.0)]
    [DataRow("00.50", 0.5)]
    [DataRow("1E3", 1000.0)]
    [DataRow("1e3", 1000.0)]
    [DataRow("1E+3", 1000.0)]
    [DataRow("1e+3", 1000.0)]
    [DataRow("1E-3", 0.001)]
    [DataRow("1e-3", 0.001)]
    [DataRow("1E003", 1000.0)]
    [DataRow("-1.25E2", -125.0)]
    [DataRow("1.E2", 100.0)]
    [DataRow(".5E1", 5.0)]
    [DataRow("+.5e+1", 5.0)]
    [DataRow("0E0", 0.0)]
    [DataRow("0.1", 0.1)]
    [DataRow("0.2", 0.2)]
    [DataRow("0.30000000000000004", 0.30000000000000004)]
    [DataRow("3.141592653589793", Math.PI)]
    [DataRow("2.718281828459045", Math.E)]
    [DataRow("12345678901234567890", 12345678901234567890.0)]
    [DataRow("1E21", 1e21)]
    [DataRow("1E22", 1e22)]
    [DataRow("1E23", 1e23)]
    [DataRow("1E308", 1e308)]
    [DataRow("1.7976931348623157E308", double.MaxValue)]
    [DataRow("-1.7976931348623157E308", -double.MaxValue)]
    [DataRow("1.7976931348623158E308", double.MaxValue)]
    [DataRow("2.2250738585072014E-308", 2.2250738585072014E-308)]
    [DataRow("2.225073858507201E-308", 2.225073858507201E-308)]
    [DataRow("1E-307", 1e-307)]
    [DataRow("9007199254740992", 9007199254740992.0)]
    [DataRow("9007199254740993", 9007199254740992.0)]
    [DataRow("9007199254740994", 9007199254740994.0)]
    [DataRow("9007199254740995", 9007199254740996.0)]
    [DataRow("123456789012345678", 123456789012345680.0)]
    [DataRow("0.0000001", 1e-7)]
    [DataRow("-0.00000012345", -1.2345e-7)]
    public void ParseDouble_LexicalSpace_IsOkAndCorrectlyRounded(string text, double expected)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode, text);
        Assert.IsTrue(result.HasValue, text);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(result.Value), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("INF")]
    [DataRow("+INF")]
    public void ParseDouble_PositiveInfinityForms_AreOk(string text)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.IsTrue(double.IsPositiveInfinity(result.Value));
        Assert.IsNull(result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    public void ParseDouble_NegativeInfinityAndNaN_AreOk()
    {
        ValueParseResult<double> negative = OoxmlValues.ParseDouble("-INF");
        ValueParseResult<double> notANumber = OoxmlValues.ParseDouble("NaN");

        Assert.AreEqual(ValueParseStatus.Ok, negative.Status);
        Assert.IsTrue(double.IsNegativeInfinity(negative.Value));
        Assert.AreEqual(ValueParseStatus.Ok, notANumber.Status);
        Assert.IsTrue(double.IsNaN(notANumber.Value));
        Assert.IsNull(negative.DiagnosticCode);
        Assert.IsNull(notANumber.DiagnosticCode);
        Assert.IsTrue(notANumber.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-237")]
    [DataRow(" 1.5 ", 1.5)]
    [DataRow("\t-2E2\r\n", -200.0)]
    [DataRow("\n.25", 0.25)]
    public void ParseDouble_SurroundingXmlWhitespace_IsIgnored(string text, double expected)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(expected, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [DataRow(" INF\n", double.PositiveInfinity)]
    [DataRow("\t-INF", double.NegativeInfinity)]
    public void ParseDouble_WhitespaceAroundInfinity_IsIgnored(string text, double expected)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(expected, result.Value);
    }

    // ---- ParseDouble: rejected forms ------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow(".")]
    [DataRow("+.")]
    [DataRow("-.")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow("1E")]
    [DataRow("1e")]
    [DataRow("E5")]
    [DataRow("e5")]
    [DataRow(".E5")]
    [DataRow("1E+")]
    [DataRow("1e-")]
    [DataRow("1E+-5")]
    [DataRow("1E5.5")]
    [DataRow("1E5E5")]
    [DataRow("1.5.5")]
    [DataRow("1..5")]
    [DataRow("--1")]
    [DataRow("++1")]
    [DataRow("+-1")]
    [DataRow("1-")]
    [DataRow("1E 5")]
    [DataRow("1 E5")]
    [DataRow("1 2")]
    [DataRow("1\t2")]
    [DataRow("- 1")]
    [DataRow("1,5")]
    [DataRow("1,000.5")]
    [DataRow("1_000")]
    [DataRow("0x10")]
    [DataRow("0x1p3")]
    [DataRow("1f")]
    [DataRow("1F")]
    [DataRow("1d")]
    [DataRow("1D")]
    [DataRow("1.5f")]
    [DataRow("inf")]
    [DataRow("Inf")]
    [DataRow("INf")]
    [DataRow("+inf")]
    [DataRow("-inf")]
    [DataRow("INFINITY")]
    [DataRow("Infinity")]
    [DataRow("-Infinity")]
    [DataRow("+Infinity")]
    [DataRow("∞")]
    [DataRow("nan")]
    [DataRow("Nan")]
    [DataRow("NAN")]
    [DataRow("+NaN")]
    [DataRow("-NaN")]
    [DataRow("NaN1")]
    [DataRow("INF1")]
    [DataRow("INF INF")]
    [DataRow("1INF")]
    [DataRow("true")]
    [DataRow("١")]
    [DataRow("١٢")]
    [DataRow("1٢")]
    [DataRow("１")]
    [DataRow("1E٢")]
    [DataRow("−" + "1")]
    [DataRow(" 1")]
    [DataRow("1 ")]
    [DataRow("1 ")]
    [DataRow("\0")]
    [DataRow("1\0")]
    public void ParseDouble_OutsideTheLexicalSpace_IsInvalidWithPs0410(string text)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
        Assert.AreEqual(0.0, result.Value, text);
        Assert.IsFalse(result.HasValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t\r\n  ")]
    public void ParseDouble_EmptyText_IsEmptyWithoutCode(string text)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsFalse(result.HasValue);
    }

    // ---- ParseDouble: extremes -------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("4.9406564584124654E-324", 1L)]
    [DataRow("5E-324", 1L)]
    [DataRow("4.9E-324", 1L)]
    [DataRow("2.4703282292062328E-324", 1L)]
    [DataRow("9.8813129168249309E-324", 2L)]
    [DataRow("1E-323", 2L)]
    [DataRow("1.4821969375237396E-323", 3L)]
    [DataRow("2.225073858507201E-308", 0x000FFFFFFFFFFFFFL)]
    [DataRow("2.2250738585072014E-308", 0x0010000000000000L)]
    public void ParseDouble_SubnormalsAndTheSmallestNormals_AreExact(string text, long expectedBits)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(expectedBits, BitConverter.DoubleToInt64Bits(result.Value), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("-5E-324", long.MinValue | 1L)]
    [DataRow("-2.4703282292062328E-324", long.MinValue | 1L)]
    [DataRow("-2.225073858507201E-308", long.MinValue | 0x000FFFFFFFFFFFFFL)]
    public void ParseDouble_NegativeSubnormals_KeepTheSign(string text, long expectedBits)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(expectedBits, BitConverter.DoubleToInt64Bits(result.Value), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    public void ParseDouble_NegativeZero_KeepsItsSign()
    {
        Assert.AreEqual(long.MinValue, BitConverter.DoubleToInt64Bits(OoxmlValues.ParseDouble("-0").Value));
        Assert.AreEqual(long.MinValue, BitConverter.DoubleToInt64Bits(OoxmlValues.ParseDouble("-0.0E5").Value));
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(OoxmlValues.ParseDouble("+0").Value));
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("2.4703282292062327E-324", 0.0)]
    [DataRow("1E-324", 0.0)]
    [DataRow("1E-400", 0.0)]
    [DataRow("-1E-400", -0.0)]
    [DataRow("0.0000000000000001E-320", 0.0)]
    [DataRow("1E-99999999999999999999", 0.0)]
    [DataRow("-9E-99999999999999999999", -0.0)]
    public void ParseDouble_UnderflowToZero_IsRoundedWithPs0413(string text, double expected)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Rounded, result.Status, text);
        Assert.AreEqual(PrecisionReduced, result.DiagnosticCode, text);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(result.Value), text);
        Assert.IsTrue(result.HasValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("0E0")]
    [DataRow("0.000E-999")]
    [DataRow("0E99999999999999999999")]
    [DataRow("-0E-99999999999999999999")]
    [DataRow("0000.0000")]
    public void ParseDouble_ZeroWithAnyExponent_IsOk(string text)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(0.0, result.Value, text);
        Assert.IsNull(result.DiagnosticCode, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [DataRow("1.797693134862315808E308", false)]
    [DataRow("1.7976931348623159E308", false)]
    [DataRow("1E309", false)]
    [DataRow("-1E309", true)]
    [DataRow("1E99999999999999999999", false)]
    [DataRow("-1E99999999999999999999", true)]
    [DataRow("9E999", false)]
    [DataRow("1E+400", false)]
    public void ParseDouble_Overflow_IsRoundedToInfinityWithPs0413(string text, bool negative)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

        Assert.AreEqual(ValueParseStatus.Rounded, result.Status, text);
        Assert.AreEqual(PrecisionReduced, result.DiagnosticCode, text);
        Assert.AreEqual(negative ? double.NegativeInfinity : double.PositiveInfinity, result.Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    public void ParseDouble_TheLargestDoubleAndItsNeighbourBelowTheOverflowThreshold_AreOk()
    {
        // MaxValue + half an ulp is 1.79769313486231580793728971405303...E308; the tie rounds to even, which is infinity.
        ValueParseResult<double> below = OoxmlValues.ParseDouble("1.7976931348623158079E308");
        ValueParseResult<double> above = OoxmlValues.ParseDouble("1.7976931348623158080E308");

        Assert.AreEqual(ValueParseStatus.Ok, below.Status);
        Assert.AreEqual(double.MaxValue, below.Value);
        Assert.AreEqual(ValueParseStatus.Rounded, above.Status);
        Assert.IsTrue(double.IsPositiveInfinity(above.Value));
    }

    // ---- ParseDouble: length limit ---------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseDouble_TextOfExactly256Characters_IsParsed()
    {
        string digits = new('1', 256);
        string exponentForm = "1." + new string('0', 250) + "E-3";
        string fraction = "0." + new string('0', 253) + "1";

        ValueParseResult<double> integer = OoxmlValues.ParseDouble(digits);
        ValueParseResult<double> exponent = OoxmlValues.ParseDouble(exponentForm);
        ValueParseResult<double> small = OoxmlValues.ParseDouble(fraction);

        Assert.AreEqual(256, digits.Length);
        Assert.AreEqual(ValueParseStatus.Ok, integer.Status);
        Assert.AreEqual(double.Parse(digits, CultureInfo.InvariantCulture), integer.Value);
        Assert.AreEqual(ValueParseStatus.Ok, exponent.Status);
        Assert.AreEqual(0.001, exponent.Value);
        Assert.AreEqual(256, fraction.Length);
        Assert.AreEqual(ValueParseStatus.Ok, small.Status);
        Assert.AreEqual(1e-254, small.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseDouble_TextOf257Characters_IsInvalid()
    {
        foreach (string text in new[] { new string('1', 257), "0." + new string('0', 254) + "1", new string(' ', 257), " " + new string('1', 256), new string('1', 256) + " " })
        {
            ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

            Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text.Length.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(InvalidValue, result.DiagnosticCode);
        }
    }

    // ---- ParseDouble: correct rounding against an exact oracle ----------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-237")]
    public void ParseDouble_RoundsHalfwayCasesToEven_WithLongInputs()
    {
        // 2^53 + 1 is the midpoint of 2^53 and 2^53 + 2; any digit after it breaks the tie.
        Assert.AreEqual(9007199254740992.0, OoxmlValues.ParseDouble("9007199254740993").Value);
        Assert.AreEqual(9007199254740992.0, OoxmlValues.ParseDouble("9007199254740993.0").Value);
        Assert.AreEqual(9007199254740992.0, OoxmlValues.ParseDouble("9007199254740993.000000000000000000000000000000000000000").Value);
        Assert.AreEqual(9007199254740994.0, OoxmlValues.ParseDouble("9007199254740993.0000000000000000000000000000000000001").Value);
        Assert.AreEqual(9007199254740994.0, OoxmlValues.ParseDouble("9007199254740993.0000000000000000000000000000000000001E0").Value);
        Assert.AreEqual(9007199254740992.0, OoxmlValues.ParseDouble("9007199254740992.9999999999999999999999999999999999999").Value);
        Assert.AreEqual(9007199254740994.0, OoxmlValues.ParseDouble("9007199254740994.0000000000000000000000000000000000001").Value);
        Assert.AreEqual(9007199254740996.0, OoxmlValues.ParseDouble("9007199254740995.0").Value);
        Assert.AreEqual(9007199254740996.0, OoxmlValues.ParseDouble("90071992547409950E-1").Value);
        Assert.AreEqual(9007199254740996.0, OoxmlValues.ParseDouble("0.0000009007199254740995E+22").Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    public void ParseDouble_ExactMidpointsAndTheirNeighbours_RoundLikeTheExactOracle()
    {
        SplitMix64 rng = new(0x5EED_0001);
        int tested = 0;
        List<string> failures = [];
        for (int i = 0; i < 20_000; i++)
        {
            // A normal double whose exact midpoint to the next one has a decimal expansion that fits 256 characters.
            int biased = 875 + (int)Below(rng, 401);
            long bits = ((long)biased << 52) | (long)(rng.Next() & 0xFFFFFFFFFFFFFUL);
            double lower = BitConverter.Int64BitsToDouble(bits);
            double upper = BitConverter.Int64BitsToDouble(bits + 1);
            BigInteger significand = (bits & 0xFFFFFFFFFFFFFL) | (1L << 52);
            int q = biased - 1075;

            // Midpoint = (2m + 1) * 2^(q - 1), written exactly as digits * 10^exponent.
            BigInteger midpointDigits;
            int midpointExponent;
            if (q - 1 >= 0)
            {
                midpointDigits = ((2 * significand) + 1) << (q - 1);
                midpointExponent = 0;
            }
            else
            {
                midpointDigits = ((2 * significand) + 1) * BigInteger.Pow(5, 1 - q);
                midpointExponent = q - 1;
            }

            string tie = midpointDigits.ToString(CultureInfo.InvariantCulture) + "E" + midpointExponent.ToString(CultureInfo.InvariantCulture);
            string above = (midpointDigits * 10 + 1).ToString(CultureInfo.InvariantCulture) + "E" + (midpointExponent - 1).ToString(CultureInfo.InvariantCulture);
            string below = (midpointDigits * 10 - 1).ToString(CultureInfo.InvariantCulture) + "E" + (midpointExponent - 1).ToString(CultureInfo.InvariantCulture);
            if (above.Length > 256)
            {
                continue;
            }

            tested++;
            double even = (bits & 1) == 0 ? lower : upper;
            Expect(failures, tie, even);
            Expect(failures, above, upper);
            Expect(failures, below, lower);
            Expect(failures, "-" + tie, -even);
            Expect(failures, "-" + above, -upper);
            Expect(failures, "-" + below, -lower);
        }

        Assert.AreEqual(20_000, tested);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));

        static void Expect(List<string> failures, string text, double expected)
        {
            ValueParseResult<double> result = OoxmlValues.ParseDouble(text);
            if (result.Status != ValueParseStatus.Ok || BitConverter.DoubleToInt64Bits(result.Value) != BitConverter.DoubleToInt64Bits(expected))
            {
                failures.Add(text + " -> " + result.Value.ToString("R", CultureInfo.InvariantCulture) + " (" + result.Status + "), expected " + expected.ToString("R", CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    public void ParseDouble_RandomDecimalTexts_AreTheNearestDoubleByExactComparison()
    {
        SplitMix64 rng = new(0x5EED_0002);
        List<string> failures = [];
        for (int i = 0; i < 30_000; i++)
        {
            int digitCount = 1 + (int)Below(rng, 40);
            StringBuilder digits = new();
            for (int d = 0; d < digitCount; d++)
            {
                digits.Append((char)('0' + (int)Below(rng, 10)));
            }

            if (digits[0] == '0')
            {
                digits[0] = '1';
            }

            int point = (int)Below(rng, (ulong)digitCount + 1);
            int exponent = -330 + (int)Below(rng, 650);
            string text = digits.ToString(0, point) + "." + digits.ToString(point, digitCount - point) + "E" + exponent.ToString(CultureInfo.InvariantCulture);
            var value = BigInteger.Parse(digits.ToString(), CultureInfo.InvariantCulture);
            int scale = exponent - (digitCount - point);

            ValueParseResult<double> result = OoxmlValues.ParseDouble(text);
            string? failure = CheckNearest(text, value, scale, result.Value);

            // The oracle must not be vacuous: the neighbours of a correct result are rejected.
            if (i < 2_000 && double.IsFinite(result.Value) && result.Value > 0)
            {
                Assert.IsNotNull(CheckNearest(text, value, scale, Math.BitIncrement(result.Value)), text);
                Assert.IsNotNull(CheckNearest(text, value, scale, Math.BitDecrement(result.Value)), text);
            }
            if (failure != null)
            {
                failures.Add(failure);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    // ---- ParseDouble: lexical space against an independent regular expression ------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-231")]
    [Requirement("FR-CORE-237")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    [DataRow(12)]
    [DataRow(13)]
    [DataRow(14)]
    public void ParseDouble_ShortTextsOverTheLexicalAlphabet_AcceptExactlyTheXsdLexicalSpace(int part)
    {
        // The texts of all 15 parts together are all texts of up to six characters: each part takes every fifteenth one.
        const string Alphabet = "0159+-.eEINFa \t";
        Assert.AreEqual(15, Alphabet.Length);
        List<string> failures = [];
        char[] buffer = new char[6];
        for (int length = 0; length <= 6; length++)
        {
            long combinations = (long)Math.Pow(Alphabet.Length, length);
            for (long n = part; n < combinations; n += Alphabet.Length)
            {
                long rest = n;
                for (int i = 0; i < length; i++)
                {
                    buffer[i] = Alphabet[(int)(rest % Alphabet.Length)];
                    rest /= Alphabet.Length;
                }

                string text = new(buffer, 0, length);
                string trimmed = text.Trim(' ', '\t');
                ValueParseResult<double> result = OoxmlValues.ParseDouble(text);

                bool expectedValid = trimmed.Length > 0 && s_doubleLexical.IsMatch(trimmed);
                bool expectedEmpty = trimmed.Length == 0;
                if (expectedEmpty)
                {
                    if (result.Status != ValueParseStatus.Empty)
                    {
                        failures.Add("[" + text + "] should be empty");
                    }
                }
                else if (result.HasValue != expectedValid)
                {
                    failures.Add("[" + text + "] valid=" + expectedValid + " but " + result.Status);
                }
                else if (!result.HasValue && result.DiagnosticCode != InvalidValue)
                {
                    failures.Add("[" + text + "] has code " + result.DiagnosticCode);
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    // ---- ParseDouble paired with InvariantFormat (the corpus of T04.06.02) -------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [Requirement("FR-CORE-302")]
    [DataRow("0", 0.0)]
    [DataRow("1", 1.0)]
    [DataRow("-1.5", -1.5)]
    [DataRow("0.000001", 0.000001)]
    [DataRow("100000000000000000000", 1e20)]
    [DataRow("1.5E-8", 1.5e-8)]
    [DataRow("1E21", 1e21)]
    [DataRow("-1E21", -1e21)]
    [DataRow("0.0000001", 1e-7)]
    [DataRow("-0.00000012345", -1.2345e-7)]
    [DataRow("9.5E-8", 9.5e-8)]
    [DataRow("1E23", 1e23)]
    [DataRow("0.30000000000000004", 0.30000000000000004)]
    [DataRow("0.3333333333333333", 1.0 / 3)]
    [DataRow("0.6666666666666666", 2.0 / 3)]
    [DataRow("33.333333333333336", 100.0 / 3)]
    [DataRow("3.141592653589793", Math.PI)]
    [DataRow("123456.789", 123456.789)]
    [DataRow("9007199254740992", 9007199254740992.0)]
    [DataRow("9223372036854776000", 9223372036854775807.0)]
    [DataRow("123456789012345680000", 1.2345678901234568e20)]
    [DataRow("1.2345678901234568E21", 1.2345678901234568e21)]
    [DataRow("0.10000000149011612", 0.10000000149011612)]
    [DataRow("5E-324", 5e-324)]
    [DataRow("-5E-324", -5e-324)]
    [DataRow("1E-323", 1e-323)]
    [DataRow("2.225073858507201E-308", 2.225073858507201E-308)]
    [DataRow("1.7976931348623157E308", double.MaxValue)]
    [DataRow("-1.7976931348623157E308", -double.MaxValue)]
    [DataRow("1E100", 1e100)]
    [DataRow("1.5E300", 1.5e300)]
    public void ParseDouble_GoldenTextsOfTheFormatter_GiveTheirValuesAndFormatBackUnchanged(string text, double value)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);
        Span<char> buffer = stackalloc char[InvariantFormat.MaxDoubleFixedLength];

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(result.Value), text);
        Assert.IsTrue(InvariantFormat.TryFormat(result.Value, DoubleField.XsdDouble, buffer, out int written));
        Assert.AreEqual(text, buffer.Slice(0, written).ToString());
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [Requirement("FR-CORE-302")]
    public void ParseDouble_EveryPowerOfTwoAndItsNeighbours_RoundTripThroughTheFormatter()
    {
        List<string> failures = [];
        Span<char> buffer = stackalloc char[InvariantFormat.MaxDoubleFixedLength];
        for (int exponent = -1074; exponent <= 1023; exponent++)
        {
            double power = Math.ScaleB(1.0, exponent);
            foreach (double value in new[] { power, Math.BitIncrement(power), Math.BitDecrement(power), -power })
            {
                string? failure = CheckRoundTrip(value, buffer);
                if (failure != null)
                {
                    failures.Add(failure);
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [Requirement("FR-CORE-302")]
    public void ParseDouble_EveryPowerOfTenAndItsNeighbours_RoundTripThroughTheFormatter()
    {
        List<string> failures = [];
        Span<char> buffer = stackalloc char[InvariantFormat.MaxDoubleFixedLength];
        for (int exponent = -323; exponent <= 308; exponent++)
        {
            double power = OoxmlValues.ParseDouble("1E" + exponent.ToString(CultureInfo.InvariantCulture)).Value;
            foreach (double value in new[] { power, Math.BitIncrement(power), Math.BitDecrement(power) })
            {
                string? failure = CheckRoundTrip(value, buffer);
                if (failure != null)
                {
                    failures.Add(failure);
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [Requirement("FR-CORE-302")]
    public void ParseDouble_TwoHundredThousandRandomDoubles_RoundTripThroughTheFormatter()
    {
        SplitMix64 rng = new(0x5EED_0003);
        List<string> failures = [];
        Span<char> buffer = stackalloc char[InvariantFormat.MaxDoubleFixedLength];
        for (int i = 0; i < 200_000; i++)
        {
            double value = BitConverter.UInt64BitsToDouble(rng.Next());
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                continue;
            }

            string? failure = CheckRoundTrip(value, buffer);
            if (failure != null)
            {
                failures.Add(failure);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [Requirement("FR-CORE-302")]
    public void ParseDouble_FormattedSingles_ParseBackToTheSameSingle()
    {
        SplitMix64 rng = new(0x5EED_0004);
        List<string> failures = [];
        Span<char> buffer = stackalloc char[InvariantFormat.MaxDoubleFixedLength];
        for (int i = 0; i < 100_000; i++)
        {
            float value = BitConverter.UInt32BitsToSingle((uint)rng.Next());
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                continue;
            }

            Assert.IsTrue(InvariantFormat.TryFormat(value, DoubleField.XsdFloat, buffer, out int written));
            ValueParseResult<double> result = OoxmlValues.ParseDouble(buffer.Slice(0, written));
            if (result.Status != ValueParseStatus.Ok || BitConverter.SingleToInt32Bits((float)result.Value) != BitConverter.SingleToInt32Bits(value) && value != 0)
            {
                failures.Add(buffer.Slice(0, written).ToString() + " -> " + result.Status);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-237")]
    [Requirement("FR-CORE-302")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void ParseDouble_FormattedSpecialValues_ParseBack(double value)
    {
        Span<char> buffer = stackalloc char[InvariantFormat.MaxDoubleFixedLength];

        Assert.IsTrue(InvariantFormat.TryFormat(value, DoubleField.XsdDouble, buffer, out int written));
        ValueParseResult<double> result = OoxmlValues.ParseDouble(buffer.Slice(0, written));

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(double.IsNaN(value), double.IsNaN(result.Value));
        if (!double.IsNaN(value))
        {
            Assert.AreEqual(value, result.Value);
        }
    }

    // ---- ParseDecimal ----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-238")]
    [DataRow("0", "0")]
    [DataRow("-0", "0")]
    [DataRow("+0", "0")]
    [DataRow("0.000", "0")]
    [DataRow("-0.0", "0")]
    [DataRow("5", "5")]
    [DataRow("+5", "5")]
    [DataRow("-5", "-5")]
    [DataRow("5.", "5")]
    [DataRow("-5.", "-5")]
    [DataRow(".5", "0.5")]
    [DataRow("-.5", "-0.5")]
    [DataRow("+.5", "0.5")]
    [DataRow("007", "7")]
    [DataRow("-007.50", "-7.5")]
    [DataRow("1.50", "1.5")]
    [DataRow("1.0000000000", "1")]
    [DataRow("100", "100")]
    [DataRow("914400", "914400")]
    [DataRow("123.456", "123.456")]
    [DataRow("-123456789.123456789", "-123456789.123456789")]
    [DataRow("0.0000000000000000000000000001", "0.0000000000000000000000000001")]
    [DataRow("-0.0000000000000000000000000001", "-0.0000000000000000000000000001")]
    [DataRow("9999999999999999999999999999", "9999999999999999999999999999")]
    [DataRow("0.9999999999999999999999999999", "0.9999999999999999999999999999")]
    [DataRow("1.234567890123456789012345678", "1.234567890123456789012345678")]
    [DataRow("10000000000000000000000000000", "10000000000000000000000000000")]
    [DataRow("79228162514264337593543950335", "79228162514264337593543950335")]
    [DataRow("-79228162514264337593543950335", "-79228162514264337593543950335")]
    [DataRow("7.9228162514264337593543950335", "7.9228162514264337593543950335")]
    [DataRow("12345678901234567890123456789", "12345678901234567890123456789")]
    [DataRow("1.2345678901234567890123456789", "1.2345678901234567890123456789")]
    [DataRow("0.00000000000000000000000000010000", "0.0000000000000000000000000001")]
    [DataRow("1.0000000000000000000000000000000000000000", "1")]
    [DataRow("0.1000000000000000000000000000000000000000", "0.1")]
    public void ParseDecimal_LexicalSpace_IsOkAndExact(string text, string expected)
    {
        ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode, text);
        Assert.AreEqual(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Value, text);
        Assert.IsTrue(result.HasValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-238")]
    [DataRow(" 1.5 ", "1.5")]
    [DataRow("\t-2\r\n", "-2")]
    [DataRow("\n.25", "0.25")]
    public void ParseDecimal_SurroundingXmlWhitespace_IsIgnored(string text, string expected)
    {
        ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-238")]
    public void ParseDecimal_MoreDigitsThanADecimalHolds_IsRoundedWithPs0413()
    {
        string z27 = new('0', 27);
        string z28 = new('0', 28);
        (string Text, string Expected)[] cases =
        [
            // Beyond 28 decimals: ties away from zero, one step.
            ("0." + z28 + "4", "0"),
            ("0." + z28 + "5", "0." + z27 + "1"),
            ("-0." + z28 + "5", "-0." + z27 + "1"),
            ("0." + z28 + "1", "0"),
            ("0." + z27 + "149", "0." + z27 + "1"),
            ("0." + z27 + "151", "0." + z27 + "2"),
            ("0." + z27 + "1" + new string('0', 100) + "1", "0." + z27 + "1"),
            ("1." + z28 + "5", "1." + z27 + "1"),
            ("1." + z28 + "4", "1"),
            ("0.1234567890123456789012345678901", "0.1234567890123456789012345679"),
            ("-0.1234567890123456789012345678901", "-0.1234567890123456789012345679"),
            ("0.12345678901234567890123456784999", "0.1234567890123456789012345678"),

            // A 30th digit: 29 digits are kept when they fit.
            ("12345678901234567890123456789.5", "12345678901234567890123456790"),
            ("12345678901234567890123456789.4", "12345678901234567890123456789"),
            ("1234567890123456789012345678.95", "1234567890123456789012345679"),
            ("1234567890123456789012345678.45", "1234567890123456789012345678.5"),
            ("1.23456789012345678901234567891", "1.2345678901234567890123456789"),
            ("1.23456789012345678901234567895", "1.2345678901234567890123456790"),

            // Around decimal.MaxValue: 29 digits that do not fit lose one.
            ("7.9228162514264337593543950336", "7.922816251426433759354395034"),
            ("79228162514264337593543950335.4", "79228162514264337593543950335"),
            ("-79228162514264337593543950335.4", "-79228162514264337593543950335"),
            ("7.92281625142643375935439503350001", "7.9228162514264337593543950335"),
        ];

        foreach ((string text, string expected) in cases)
        {
            ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

            Assert.AreEqual(ValueParseStatus.Rounded, result.Status, text);
            Assert.AreEqual(PrecisionReduced, result.DiagnosticCode, text);
            Assert.AreEqual(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Value, text);
            Assert.IsTrue(result.HasValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-238")]
    public void ParseDecimal_TwentyEightAndTwentyNineSignificantDigits_AreExactWhenTheyFit()
    {
        // 28 digits always fit; 29 digits fit up to decimal.MaxValue; zeros that are not significant do not count.
        string[] exact =
        [
            new string('9', 28),
            "0." + new string('9', 28),
            "9." + new string('9', 27),
            "1" + new string('0', 28),
            "7922816251426433759354395033" + "5",
            "7.9228162514264337593543950335",
            "0." + new string('0', 27) + "1",
            "0." + new string('0', 27) + "1" + new string('0', 100),
            "1" + new string('0', 27),
            "5" + new string('0', 27) + "." + new string('0', 100),
        ];

        foreach (string text in exact)
        {
            ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
            Assert.IsNull(result.DiagnosticCode, text);
            Assert.AreEqual(decimal.Parse(text.Contains('.') ? text.TrimEnd('0') : text, CultureInfo.InvariantCulture), result.Value, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-238")]
    public void ParseDecimal_AboveTheRange_IsClampedToTheBoundWithPs0411()
    {
        (string Text, bool Negative)[] cases =
        [
            ("79228162514264337593543950336", false),
            ("-79228162514264337593543950336", true),
            ("79228162514264337593543950335.5", false),
            (new string('9', 29), false),
            ("-" + new string('9', 29), true),
            ("123456789012345678901234567890", false),
            ("1" + new string('0', 29), false),
            ("1" + new string('0', 30), false),
            ("-1" + new string('0', 30), true),
            ("1" + new string('0', 250), false),
            ("1" + new string('0', 200) + "." + new string('0', 40) + "1", false),
        ];

        foreach ((string text, bool negative) in cases)
        {
            ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

            Assert.AreEqual(ValueParseStatus.Clamped, result.Status, text);
            Assert.AreEqual(ValueClamped, result.DiagnosticCode, text);
            Assert.AreEqual(negative ? decimal.MinValue : decimal.MaxValue, result.Value, text);
            Assert.IsTrue(result.HasValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-238")]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow("+.")]
    [DataRow("-.")]
    [DataRow("+-1")]
    [DataRow("--1")]
    [DataRow("1-")]
    [DataRow("1.2.3")]
    [DataRow("1..2")]
    [DataRow("1e3")]
    [DataRow("1E3")]
    [DataRow("1.5E-3")]
    [DataRow("1,5")]
    [DataRow("1,000")]
    [DataRow("1_000")]
    [DataRow("1 2")]
    [DataRow("1\t2")]
    [DataRow("- 1")]
    [DataRow("1 .5")]
    [DataRow("INF")]
    [DataRow("-INF")]
    [DataRow("NaN")]
    [DataRow("0x10")]
    [DataRow("1f")]
    [DataRow("1m")]
    [DataRow("$1")]
    [DataRow("1%")]
    [DataRow("١")]
    [DataRow("1٢")]
    [DataRow("１")]
    [DataRow("−" + "1")]
    [DataRow(" 1")]
    [DataRow("1\0")]
    public void ParseDecimal_OutsideTheLexicalSpace_IsInvalidWithPs0410(string text)
    {
        if (text.Length == 0)
        {
            // The empty text is not invalid but empty (FR-CORE-240).
            Assert.AreEqual(ValueParseStatus.Empty, OoxmlValues.ParseDecimal(text).Status);
            return;
        }

        ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
        Assert.AreEqual(0m, result.Value, text);
        Assert.IsFalse(result.HasValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    public void ParseDecimal_EmptyText_IsEmptyWithoutCode(string text)
    {
        ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsFalse(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseDecimal_LengthLimit_Is256Characters()
    {
        string longestSmall = "0." + new string('0', 253) + "1";
        string longestLarge = new('1', 256);
        string longestExact = "1." + new string('0', 254);

        ValueParseResult<decimal> small = OoxmlValues.ParseDecimal(longestSmall);
        ValueParseResult<decimal> large = OoxmlValues.ParseDecimal(longestLarge);
        ValueParseResult<decimal> exact = OoxmlValues.ParseDecimal(longestExact);

        Assert.AreEqual(ValueParseStatus.Rounded, small.Status);
        Assert.AreEqual(0m, small.Value);
        Assert.AreEqual(ValueParseStatus.Clamped, large.Status);
        Assert.AreEqual(decimal.MaxValue, large.Value);
        Assert.AreEqual(ValueParseStatus.Ok, exact.Status);
        Assert.AreEqual(1m, exact.Value);

        foreach (string text in new[] { new string('1', 257), "0." + new string('0', 254) + "1", " " + new string('1', 256), new string(' ', 300) })
        {
            ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

            Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text.Length.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(InvalidValue, result.DiagnosticCode);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    [Requirement("FR-CORE-238")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    public void ParseDecimal_ShortTextsOverTheLexicalAlphabet_AcceptExactlyTheXsdLexicalSpace(int part)
    {
        // The texts of all 12 parts together are all texts of up to six characters: each part takes every twelfth one.
        const string Alphabet = "0159+-.eE \t,";
        Assert.AreEqual(12, Alphabet.Length);
        List<string> failures = [];
        char[] buffer = new char[6];
        for (int length = 0; length <= 6; length++)
        {
            long combinations = (long)Math.Pow(Alphabet.Length, length);
            for (long n = part; n < combinations; n += Alphabet.Length)
            {
                long rest = n;
                for (int i = 0; i < length; i++)
                {
                    buffer[i] = Alphabet[(int)(rest % Alphabet.Length)];
                    rest /= Alphabet.Length;
                }

                string text = new(buffer, 0, length);
                string trimmed = text.Trim(' ', '\t');
                ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);

                if (trimmed.Length == 0)
                {
                    if (result.Status != ValueParseStatus.Empty)
                    {
                        failures.Add("[" + text + "] should be empty");
                    }
                }
                else if (result.HasValue != s_decimalLexical.IsMatch(trimmed))
                {
                    failures.Add("[" + text + "] gives " + result.Status);
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-238")]
    public void ParseDecimal_RandomTexts_MatchTheExactNearestDecimal()
    {
        SplitMix64 rng = new(0x5EED_0005);
        List<string> failures = [];
        for (int i = 0; i < 100_000; i++)
        {
            bool negative = (rng.Next() & 1) == 1;
            StringBuilder digits = new();
            int fractionCount;
            int mode = (int)Below(rng, 4);
            if (mode == 0)
            {
                // Texts near decimal.MaxValue, where 29 digits fit or do not.
                digits.Append("7922816251426433759354395033");
                int extra = 1 + (int)Below(rng, 5);
                for (int d = 0; d < extra; d++)
                {
                    digits.Append((char)('0' + (int)Below(rng, 10)));
                }

                fractionCount = (int)Below(rng, (ulong)extra + 3);
            }
            else
            {
                int integerCount = (int)Below(rng, mode == 1 ? 8UL : 33UL);
                fractionCount = (int)Below(rng, mode == 1 ? 8UL : 41UL);
                if (integerCount + fractionCount == 0)
                {
                    fractionCount = 1;
                }

                for (int d = 0; d < integerCount + fractionCount; d++)
                {
                    // Runs of zeros and nines matter most for rounding.
                    ulong pick = Below(rng, 6);
                    digits.Append(pick == 0 ? '0' : pick == 1 ? '9' : (char)('0' + (int)Below(rng, 10)));
                }
            }

            string all = digits.ToString();
            int integerLength = all.Length - fractionCount;
            string text = string.Concat(
                negative ? "-" : (rng.Next() & 1) == 1 ? "+" : string.Empty,
                all.AsSpan(0, integerLength),
                fractionCount > 0 || (rng.Next() & 3) == 0 ? "." : string.Empty,
                all.AsSpan(integerLength));

            ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(text);
            (decimal expected, ValueParseStatus status) = ReferenceDecimal(negative, BigInteger.Parse(all, CultureInfo.InvariantCulture), fractionCount);
            if (result.Status != status || result.Value != expected)
            {
                failures.Add(text + " -> " + result.Value.ToString(CultureInfo.InvariantCulture) + " " + result.Status + ", expected " + expected.ToString(CultureInfo.InvariantCulture) + " " + status);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-CORE-238")]
    [Requirement("FR-CORE-303")]
    public void ParseDecimal_FormattedDecimals_ParseBackUnchangedAndOk()
    {
        SplitMix64 rng = new(0x5EED_0006);
        decimal[] fixedValues = [decimal.MaxValue, decimal.MinValue, 0m, 1m, -1m, 0.0000000000000000000000000001m, new decimal(-1, -1, -1, true, 28), 123.456m, 7.9228162514264337593543950335m];
        Span<char> buffer = stackalloc char[64];
        List<string> failures = [];
        for (int i = 0; i < 100_000 + fixedValues.Length; i++)
        {
            decimal value = i < fixedValues.Length
                ? fixedValues[i]
                : new decimal((int)rng.Next(), (int)rng.Next(), (int)(Below(rng, 3) == 0 ? rng.Next() : Below(rng, 1000)), (rng.Next() & 1) == 1, (byte)Below(rng, 29));

            Assert.IsTrue(InvariantFormat.TryFormat(value, buffer, out int written));
            ValueParseResult<decimal> result = OoxmlValues.ParseDecimal(buffer.Slice(0, written));
            if (result.Status != ValueParseStatus.Ok || result.Value != value)
            {
                failures.Add(buffer.Slice(0, written).ToString() + " -> " + result.Value.ToString(CultureInfo.InvariantCulture) + " " + result.Status);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private static ulong Below(SplitMix64 rng, ulong bound)
    {
        return rng.Next() % bound;
    }

    private static string? CheckRoundTrip(double value, Span<char> buffer)
    {
        if (!InvariantFormat.TryFormat(value, DoubleField.XsdDouble, buffer, out int written))
        {
            return "format failed for " + BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);
        }

        ValueParseResult<double> result = OoxmlValues.ParseDouble(buffer.Slice(0, written));
        bool same = value == 0 ? result.Value == 0 : BitConverter.DoubleToInt64Bits(result.Value) == BitConverter.DoubleToInt64Bits(value);
        if (result.Status != ValueParseStatus.Ok || !same)
        {
            return buffer.Slice(0, written).ToString() + " -> " + result.Status + " " + result.Value.ToString("R", CultureInfo.InvariantCulture);
        }

        return null;
    }

    /// <summary>Checks that <paramref name="result"/> is the double nearest to <c>value * 10^scale</c>, ties to even, by exact comparison.</summary>
    private static string? CheckNearest(string text, BigInteger value, int scale, double result)
    {
        if (value.IsZero)
        {
            return result == 0 ? null : text + " should be zero";
        }

        if (double.IsInfinity(result))
        {
            // MaxValue + half an ulp = (2^54 - 1) * 2^970; the tie rounds to even, which is infinity.
            return CompareScaled(value, scale, (BigInteger.One << 54) - 1, 970) >= 0 ? null : text + " is not above the overflow threshold";
        }

        long bits = BitConverter.DoubleToInt64Bits(result);
        int biased = (int)((bits >> 52) & 0x7FF);
        long fraction = bits & 0xFFFFFFFFFFFFFL;
        BigInteger significand = biased == 0 ? fraction : fraction | (1L << 52);
        int q = biased == 0 ? -1074 : biased - 1075;
        bool even = (bits & 1) == 0;

        // The upper midpoint is (2m + 1) * 2^(q - 1).
        int upper = CompareScaled(value, scale, (2 * significand) + 1, q - 1);
        if (upper > 0 || (upper == 0 && !even))
        {
            return text + " is above the upper midpoint of " + result.ToString("R", CultureInfo.InvariantCulture);
        }

        if (result == 0)
        {
            return null;
        }

        // Below a power of two the spacing halves: the lower midpoint is (4m - 1) * 2^(q - 2) instead of (2m - 1) * 2^(q - 1).
        int lower = fraction == 0 && biased > 1
            ? CompareScaled(value, scale, (4 * significand) - 1, q - 2)
            : CompareScaled(value, scale, (2 * significand) - 1, q - 1);
        if (lower < 0 || (lower == 0 && !even))
        {
            return text + " is below the lower midpoint of " + result.ToString("R", CultureInfo.InvariantCulture);
        }

        return null;
    }

    /// <summary>Returns the sign of <c>digits * 10^exponent10 - significand * 2^exponent2</c>.</summary>
    private static int CompareScaled(BigInteger digits, int exponent10, BigInteger significand, int exponent2)
    {
        BigInteger left = digits;
        BigInteger right = significand;
        if (exponent10 >= 0)
        {
            left *= BigInteger.Pow(10, exponent10);
        }
        else
        {
            right *= BigInteger.Pow(10, -exponent10);
        }

        if (exponent2 >= 0)
        {
            right <<= exponent2;
        }
        else
        {
            left <<= -exponent2;
        }

        return left.CompareTo(right);
    }

    /// <summary>The nearest value of <see cref="decimal"/> (finest scale whose mantissa fits 96 bits, ties away from zero).</summary>
    private static (decimal Value, ValueParseStatus Status) ReferenceDecimal(bool negative, BigInteger digits, int fractionCount)
    {
        if (digits.IsZero)
        {
            return (0m, ValueParseStatus.Ok);
        }

        var denominator = BigInteger.Pow(10, fractionCount);
        for (int scale = 28; scale >= 0; scale--)
        {
            var quotient = BigInteger.DivRem(digits * BigInteger.Pow(10, scale), denominator, out BigInteger remainder);
            if (remainder * 2 >= denominator)
            {
                quotient += BigInteger.One;
            }

            if (quotient <= s_decimalMax)
            {
                uint low = (uint)(quotient & uint.MaxValue);
                uint middle = (uint)((quotient >> 32) & uint.MaxValue);
                uint high = (uint)((quotient >> 64) & uint.MaxValue);
                decimal value = new((int)low, (int)middle, (int)high, negative, (byte)scale);
                return (value, remainder.IsZero ? ValueParseStatus.Ok : ValueParseStatus.Rounded);
            }
        }

        return (negative ? decimal.MinValue : decimal.MaxValue, ValueParseStatus.Clamped);
    }
}
