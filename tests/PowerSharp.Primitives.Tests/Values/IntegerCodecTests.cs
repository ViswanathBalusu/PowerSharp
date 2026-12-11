// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class IntegerCodecTests
{
    private const string InvalidValue = "PS0410";
    private const string ValueClamped = "PS0411";
    private const string NonCanonicalValue = "PS0412";

    [TestMethod]
    [Requirement("FR-CORE-235")]
    [DataRow("0", 0L)]
    [DataRow("5", 5L)]
    [DataRow("-5", -5L)]
    [DataRow("+5", 5L)]
    [DataRow("+0", 0L)]
    [DataRow("-0", 0L)]
    [DataRow("007", 7L)]
    [DataRow("-007", -7L)]
    [DataRow("914400", 914400L)]
    [DataRow("-27273042329600", -27273042329600L)]
    public void ParseInteger_PlainIntegers_AreOk(string text, long expected)
    {
        foreach (ParseStrictness strictness in new[] { ParseStrictness.Lenient, ParseStrictness.Strict })
        {
            ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, strictness);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
            Assert.AreEqual(expected, result.Value, text);
            Assert.IsNull(result.DiagnosticCode, text);
            Assert.IsTrue(result.HasValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [DataRow(" 7 ", 7L)]
    [DataRow("7\t", 7L)]
    [DataRow("\r\n 7", 7L)]
    [DataRow("\t\r\n  -7 \n", -7L)]
    public void ParseInteger_SurroundingXmlWhitespace_IsIgnored(string text, long expected)
    {
        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Strict);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(expected, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-235")]
    [DataRow("1 2")]
    [DataRow("1\t2")]
    [DataRow("+ 5")]
    [DataRow("- 5")]
    [DataRow("5 .5")]
    [DataRow(" 5")]
    [DataRow("5 ")]
    [DataRow("٣")]
    [DataRow("١٢")]
    [DataRow("1٢")]
    [DataRow("５")]
    [DataRow("0x10")]
    [DataRow("0X10")]
    [DataRow("10h")]
    [DataRow("A")]
    [DataRow("1e3")]
    [DataRow("1E3")]
    [DataRow("1e+3")]
    [DataRow("1.5e3")]
    [DataRow("1,000")]
    [DataRow("1_000")]
    [DataRow("1'000")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow("+-5")]
    [DataRow("--5")]
    [DataRow("5-")]
    [DataRow("5+")]
    [DataRow(".")]
    [DataRow("-.")]
    [DataRow("1.2.3")]
    [DataRow("1..2")]
    [DataRow("..5")]
    [DataRow("NaN")]
    [DataRow("INF")]
    [DataRow("5%")]
    [DataRow("5px")]
    [DataRow("true")]
    public void ParseInteger_NotAnInteger_IsInvalid(string text)
    {
        foreach (ParseStrictness strictness in new[] { ParseStrictness.Lenient, ParseStrictness.Strict })
        {
            ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, strictness);

            Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
            Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
            Assert.AreEqual(0L, result.Value, text);
            Assert.IsFalse(result.HasValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-236")]
    [DataRow("12.0", 12L)]
    [DataRow("12.00000", 12L)]
    [DataRow("12.4", 12L)]
    [DataRow("12.49999999999999999999999", 12L)]
    [DataRow("12.5", 13L)]
    [DataRow("12.50000000000000000000000", 13L)]
    [DataRow("12.9", 13L)]
    [DataRow("-12.4", -12L)]
    [DataRow("-12.5", -13L)]
    [DataRow("-12.9", -13L)]
    [DataRow("+12.5", 13L)]
    [DataRow("0.5", 1L)]
    [DataRow("-0.5", -1L)]
    [DataRow("0.4", 0L)]
    [DataRow("-0.4", 0L)]
    [DataRow(".5", 1L)]
    [DataRow("-.5", -1L)]
    [DataRow(".4", 0L)]
    [DataRow("12.", 12L)]
    [DataRow("-12.", -12L)]
    [DataRow("1.5", 2L)]
    [DataRow("2.5", 3L)]
    [DataRow("-2.5", -3L)]
    public void ParseInteger_FractionalFormLenient_IsRoundedAwayFromZero(string text, long expected)
    {
        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Lenient);

        Assert.AreEqual(ValueParseStatus.Rounded, result.Status, text);
        Assert.AreEqual(expected, result.Value, text);
        Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode, text);
        Assert.IsTrue(result.HasValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-236")]
    [DataRow("12.0")]
    [DataRow("12.5")]
    [DataRow(".5")]
    [DataRow("12.")]
    [DataRow("-0.4")]
    public void ParseInteger_FractionalFormStrict_IsInvalid(string text)
    {
        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Strict);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-235")]
    public void ParseInteger_Int64Bounds_ArePreciseAndClampedBeyond()
    {
        AssertClamped("9223372036854775808", long.MaxValue);
        AssertClamped("9223372036854775809", long.MaxValue);
        AssertClamped("+9223372036854775808", long.MaxValue);
        AssertClamped("18446744073709551615", long.MaxValue);
        AssertClamped("18446744073709551616", long.MaxValue);
        AssertClamped("99999999999999999999999999999999999999", long.MaxValue);
        AssertClamped("-9223372036854775809", long.MinValue);
        AssertClamped("-18446744073709551616", long.MinValue);
        AssertClamped("-99999999999999999999999999999999999999", long.MinValue);

        AssertOk("9223372036854775807", long.MaxValue);
        AssertOk("9223372036854775806", long.MaxValue - 1);
        AssertOk("-9223372036854775808", long.MinValue);
        AssertOk("-9223372036854775807", long.MinValue + 1);

        // Rounding that carries over the bound is clamped, not wrapped.
        ValueParseResult<long> up = OoxmlValues.ParseInteger("9223372036854775807.5", long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, up.Status);
        Assert.AreEqual(long.MaxValue, up.Value);
        Assert.AreEqual(ValueClamped, up.DiagnosticCode);

        ValueParseResult<long> down = OoxmlValues.ParseInteger("-9223372036854775808.5", long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, down.Status);
        Assert.AreEqual(long.MinValue, down.Value);

        ValueParseResult<long> edge = OoxmlValues.ParseInteger("-9223372036854775807.5", long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Rounded, edge.Status);
        Assert.AreEqual(long.MinValue, edge.Value);

        ValueParseResult<long> edgeUp = OoxmlValues.ParseInteger("9223372036854775806.5", long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Rounded, edgeUp.Status);
        Assert.AreEqual(long.MaxValue, edgeUp.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-235")]
    public void ParseInteger_TypeRanges_ClampToTheNearestBound()
    {
        ValueParseResult<long> intHigh = OoxmlValues.ParseInteger("2147483648", int.MinValue, int.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, intHigh.Status);
        Assert.AreEqual((long)int.MaxValue, intHigh.Value);
        Assert.AreEqual(ValueClamped, intHigh.DiagnosticCode);

        ValueParseResult<long> intLow = OoxmlValues.ParseInteger("-2147483649", int.MinValue, int.MaxValue, ParseStrictness.Strict);
        Assert.AreEqual(ValueParseStatus.Clamped, intLow.Status);
        Assert.AreEqual((long)int.MinValue, intLow.Value);

        ValueParseResult<long> intMax = OoxmlValues.ParseInteger("2147483647", int.MinValue, int.MaxValue, ParseStrictness.Strict);
        Assert.AreEqual(ValueParseStatus.Ok, intMax.Status);
        Assert.AreEqual((long)int.MaxValue, intMax.Value);

        ValueParseResult<long> negative = OoxmlValues.ParseInteger("-1", 0, 20_116_800, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, negative.Status);
        Assert.AreEqual(0L, negative.Value);

        ValueParseResult<long> lineWidth = OoxmlValues.ParseInteger("20116801", 0, 20_116_800, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, lineWidth.Status);
        Assert.AreEqual(20_116_800L, lineWidth.Value);

        ValueParseResult<long> unsigned = OoxmlValues.ParseInteger("4294967296", 0, uint.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, unsigned.Status);
        Assert.AreEqual((long)uint.MaxValue, unsigned.Value);

        // Clamping outranks rounding.
        ValueParseResult<long> both = OoxmlValues.ParseInteger("200.5", 0, 100, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, both.Status);
        Assert.AreEqual(100L, both.Value);
        Assert.AreEqual(ValueClamped, both.DiagnosticCode);

        // A range that does not contain zero still clamps zero.
        ValueParseResult<long> zero = OoxmlValues.ParseInteger("0", 5, 10, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, zero.Status);
        Assert.AreEqual(5L, zero.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseInteger_MoreThan256Characters_IsInvalidWithoutScanning()
    {
        string digits256 = new('1', 256);
        string digits257 = new('1', 257);

        // 256 digits are within the limit; the value is far beyond Int64 and is clamped.
        ValueParseResult<long> atLimit = OoxmlValues.ParseInteger(digits256, long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, atLimit.Status);
        Assert.AreEqual(long.MaxValue, atLimit.Value);

        ValueParseResult<long> over = OoxmlValues.ParseInteger(digits257, long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, over.Status);
        Assert.AreEqual(InvalidValue, over.DiagnosticCode);

        ValueParseResult<long> overNegative = OoxmlValues.ParseInteger("-" + new string('1', 256), long.MinValue, long.MaxValue, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, overNegative.Status);

        // The limit counts every character, whitespace included, so that the text is not scanned at all.
        string padded = "5" + new string(' ', 256);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseInteger(padded, 0, 10, ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseInteger(new string(' ', 257), 0, 10, ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseInteger("1." + new string('0', 255), 0, 10, ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Rounded, OoxmlValues.ParseInteger("1." + new string('0', 254), 0, 10, ParseStrictness.Lenient).Status);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("   ")]
    [DataRow("\t")]
    [DataRow("\r\n")]
    [DataRow(" \t\r\n ")]
    public void ParseInteger_EmptyOrBlank_IsEmptyWithoutDiagnostic(string text)
    {
        foreach (ParseStrictness strictness in new[] { ParseStrictness.Lenient, ParseStrictness.Strict })
        {
            ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, strictness);

            Assert.AreEqual(ValueParseStatus.Empty, result.Status);
            Assert.IsNull(result.DiagnosticCode);
            Assert.AreEqual(0L, result.Value);
            Assert.IsFalse(result.HasValue);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void ParseInteger_InvertedRange_ThrowsForTheCaller()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParseInteger("1", 2, 1, ParseStrictness.Lenient));
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void ParseInteger_NeverThrowsOnArbitraryText()
    {
        Random random = TestRandom.Create();
        const string Alphabet = "0123456789+-.eExX \t\r\n٣ ,_abcdef%";
        char[] buffer = new char[300];
        for (int round = 0; round < 20_000; round++)
        {
            int length = random.Next(0, buffer.Length);
            for (int i = 0; i < length; i++)
            {
                buffer[i] = Alphabet[random.Next(Alphabet.Length)];
            }

            ValueParseResult<long> result = OoxmlValues.ParseInteger(buffer.AsSpan(0, length), -1000, 1000, round % 2 == 0 ? ParseStrictness.Lenient : ParseStrictness.Strict);

            Assert.IsTrue(result.Value >= -1000 && result.Value <= 1000);
            if (result.Status == ValueParseStatus.Ok || result.Status == ValueParseStatus.Empty)
            {
                Assert.IsNull(result.DiagnosticCode);
            }
            else
            {
                Assert.IsNotNull(result.DiagnosticCode);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-235")]
    public void ParseInteger_RandomIntegers_MatchTheRuntimeParser()
    {
        Random random = TestRandom.Create();
        for (int round = 0; round < 50_000; round++)
        {
            long value = random.NextInt64(long.MinValue, long.MaxValue);
            int bits = random.Next(1, 64);
            value >>= 64 - bits;
            string text = value.ToString(CultureInfo.InvariantCulture);
            if (value >= 0 && random.Next(4) == 0)
            {
                text = "+" + text;
            }

            ValueParseResult<long> full = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Strict);
            Assert.AreEqual(ValueParseStatus.Ok, full.Status, text);
            Assert.AreEqual(value, full.Value, text);

            long min = random.NextInt64(long.MinValue, 1);
            long max = random.NextInt64(min, long.MaxValue);
            ValueParseResult<long> ranged = OoxmlValues.ParseInteger(text, min, max, ParseStrictness.Lenient);
            long expected = Math.Clamp(value, min, max);
            Assert.AreEqual(expected, ranged.Value, text);
            Assert.AreEqual(expected == value ? ValueParseStatus.Ok : ValueParseStatus.Clamped, ranged.Status, text);
        }
    }

    private static void AssertOk(string text, long expected)
    {
        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Strict);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(expected, result.Value, text);
    }

    private static void AssertClamped(string text, long expected)
    {
        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Strict);

        Assert.AreEqual(ValueParseStatus.Clamped, result.Status, text);
        Assert.AreEqual(expected, result.Value, text);
        Assert.AreEqual(ValueClamped, result.DiagnosticCode, text);
    }
}
