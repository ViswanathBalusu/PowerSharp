// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoordinateCodecTests
{
    private const string InvalidValue = "PS0410";
    private const string ValueClamped = "PS0411";
    private const string NonCanonicalValue = "PS0412";
    private const string InvalidUniversalMeasure = "PS0418";

    private const long CoordinateMin = -27_273_042_329_600L;
    private const long CoordinateMax = 27_273_042_316_900L;

    private static readonly ParseStrictness[] s_strictnesses = [ParseStrictness.Lenient, ParseStrictness.Strict];

    private static readonly (string Suffix, long Emu)[] s_units =
    [
        ("mm", 36_000),
        ("cm", 360_000),
        ("in", 914_400),
        ("pt", 12_700),
        ("pc", 152_400),
        ("pi", 152_400),
    ];

    [TestMethod]
    [Requirement("FR-CORE-250")]
    [Requirement("FR-CORE-252")]
    [Requirement("SR-CORE-040")]
    [DataRow(CoordinateType.Coordinate, CoordinateMin, CoordinateMax)]
    [DataRow(CoordinateType.CoordinateUnqualified, CoordinateMin, CoordinateMax)]
    [DataRow(CoordinateType.Coordinate32, int.MinValue, int.MaxValue)]
    [DataRow(CoordinateType.Coordinate32Unqualified, int.MinValue, int.MaxValue)]
    [DataRow(CoordinateType.PositiveCoordinate, 0L, CoordinateMax)]
    [DataRow(CoordinateType.PositiveCoordinate32, 0L, int.MaxValue)]
    [DataRow(CoordinateType.LineWidth, 0L, 20_116_800L)]
    public void ParseCoordinate_BoundsAndNeighbours_AreOkInsideAndClampedOutside(CoordinateType type, long min, long max)
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            AssertLength(OoxmlValues.ParseCoordinate(Text(min), type, strictness), min, ValueParseStatus.Ok, null, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate(Text(max), type, strictness), max, ValueParseStatus.Ok, null, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate(Text(min + 1), type, strictness), min + 1, ValueParseStatus.Ok, null, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate(Text(max - 1), type, strictness), max - 1, ValueParseStatus.Ok, null, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate(Text(min - 1), type, strictness), min, ValueParseStatus.Clamped, ValueClamped, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate(Text(max + 1), type, strictness), max, ValueParseStatus.Clamped, ValueClamped, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate("99999999999999999999999999", type, strictness), max, ValueParseStatus.Clamped, ValueClamped, type.ToString());
            AssertLength(OoxmlValues.ParseCoordinate("-99999999999999999999999999", type, strictness), min, ValueParseStatus.Clamped, ValueClamped, type.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-250")]
    [Requirement("FR-CORE-251")]
    [DataRow("1in", 914_400L)]
    [DataRow("1pc", 152_400L)]
    [DataRow("1pi", 152_400L)]
    [DataRow("-2.5mm", -90_000L)]
    [DataRow("2.54cm", 914_400L)]
    [DataRow("72pt", 914_400L)]
    [DataRow("0.5in", 457_200L)]
    [DataRow("0in", 0L)]
    [DataRow("-0mm", 0L)]
    [DataRow("007mm", 252_000L)]
    [DataRow("0.000625in", 572L)]
    [DataRow("-0.000625in", -572L)]
    [DataRow("0.000624in", 571L)]
    [DataRow("0.0000005in", 0L)]
    [DataRow("0.0000006in", 1L)]
    [DataRow(" 1in ", 914_400L)]
    [DataRow("\t1in\r\n", 914_400L)]
    public void ParseCoordinate_UniversalMeasureWhereAllowed_ConvertsExactlyInBothModes(string text, long expected)
    {
        foreach (CoordinateType type in new[] { CoordinateType.Coordinate, CoordinateType.Coordinate32 })
        {
            foreach (ParseStrictness strictness in s_strictnesses)
            {
                AssertLength(OoxmlValues.ParseCoordinate(text, type, strictness), expected, ValueParseStatus.Ok, null, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void ParseCoordinate_PicaAndPi_AreTheSame()
    {
        ValueParseResult<Length> pc = OoxmlValues.ParseCoordinate("1pc", CoordinateType.Coordinate, ParseStrictness.Strict);
        ValueParseResult<Length> pi = OoxmlValues.ParseCoordinate("1pi", CoordinateType.Coordinate, ParseStrictness.Strict);

        Assert.AreEqual(pc, pi);
        Assert.AreEqual(152_400L, pc.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-253")]
    [DataRow(CoordinateType.CoordinateUnqualified, "1in", 914_400L)]
    [DataRow(CoordinateType.Coordinate32Unqualified, "-2.5mm", -90_000L)]
    [DataRow(CoordinateType.PositiveCoordinate, "1pt", 12_700L)]
    [DataRow(CoordinateType.PositiveCoordinate32, "1cm", 360_000L)]
    [DataRow(CoordinateType.LineWidth, "1pt", 12_700L)]
    public void ParseCoordinate_UniversalMeasureInUnqualifiedType_IsNonCanonicalLenientAndInvalidStrict(CoordinateType type, string text, long expected)
    {
        ValueParseStatus expectedStatus = expected < 0 && (type == CoordinateType.PositiveCoordinate || type == CoordinateType.LineWidth)
            ? ValueParseStatus.Clamped
            : ValueParseStatus.NonCanonical;
        string expectedCode = expectedStatus == ValueParseStatus.Clamped ? ValueClamped : NonCanonicalValue;
        AssertLength(OoxmlValues.ParseCoordinate(text, type, ParseStrictness.Lenient), expected, expectedStatus, expectedCode, text);

        ValueParseResult<Length> strict = OoxmlValues.ParseCoordinate(text, type, ParseStrictness.Strict);
        Assert.AreEqual(ValueParseStatus.Invalid, strict.Status, text);
        Assert.AreEqual(InvalidValue, strict.DiagnosticCode, text);
        Assert.AreEqual(default, strict.Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-252")]
    [Requirement("FR-CORE-253")]
    public void ParseCoordinate_UniversalMeasureOutsideRange_IsClampedWithTheMoreSevereStatus()
    {
        // 100 in = 91,440,000 EMU is above the ST_LineWidth maximum of 20,116,800 and also not allowed in the type.
        AssertLength(OoxmlValues.ParseCoordinate("100in", CoordinateType.LineWidth, ParseStrictness.Lenient), 20_116_800L, ValueParseStatus.Clamped, ValueClamped, "100in");
        AssertLength(OoxmlValues.ParseCoordinate("-1in", CoordinateType.LineWidth, ParseStrictness.Lenient), 0L, ValueParseStatus.Clamped, ValueClamped, "-1in");
        AssertLength(OoxmlValues.ParseCoordinate("2in", CoordinateType.Coordinate32, ParseStrictness.Strict), 1_828_800L, ValueParseStatus.Ok, null, "2in");
        AssertLength(OoxmlValues.ParseCoordinate("3000in", CoordinateType.Coordinate32, ParseStrictness.Strict), int.MaxValue, ValueParseStatus.Clamped, ValueClamped, "3000in");
        AssertLength(OoxmlValues.ParseCoordinate("-3000in", CoordinateType.Coordinate32, ParseStrictness.Strict), int.MinValue, ValueParseStatus.Clamped, ValueClamped, "-3000in");
        AssertLength(OoxmlValues.ParseCoordinate("999999999999999999999999in", CoordinateType.Coordinate, ParseStrictness.Lenient), CoordinateMax, ValueParseStatus.Clamped, ValueClamped, "overflow");
        AssertLength(OoxmlValues.ParseCoordinate("-999999999999999999999999in", CoordinateType.Coordinate, ParseStrictness.Lenient), CoordinateMin, ValueParseStatus.Clamped, ValueClamped, "overflow");
    }

    [TestMethod]
    [Requirement("FR-CORE-250")]
    [Requirement("FR-CORE-252")]
    public void ParseCoordinate_LineWidth_ClampsAbove20116800()
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            AssertLength(OoxmlValues.ParseCoordinate("20116800", CoordinateType.LineWidth, strictness), 20_116_800L, ValueParseStatus.Ok, null, "max");
            AssertLength(OoxmlValues.ParseCoordinate("20116801", CoordinateType.LineWidth, strictness), 20_116_800L, ValueParseStatus.Clamped, ValueClamped, "max+1");
            AssertLength(OoxmlValues.ParseCoordinate("-1", CoordinateType.LineWidth, strictness), 0L, ValueParseStatus.Clamped, ValueClamped, "-1");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-236")]
    [DataRow("12.0", 12L)]
    [DataRow("12.5", 13L)]
    [DataRow("-12.5", -13L)]
    [DataRow("12.", 12L)]
    public void ParseCoordinate_FractionalIntegerForm_IsRoundedLenientAndInvalidStrict(string text, long expected)
    {
        foreach (CoordinateType type in new[] { CoordinateType.Coordinate, CoordinateType.CoordinateUnqualified })
        {
            AssertLength(OoxmlValues.ParseCoordinate(text, type, ParseStrictness.Lenient), expected, ValueParseStatus.Rounded, NonCanonicalValue, text);
            Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseCoordinate(text, type, ParseStrictness.Strict).Status, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("+1in", 914_400L)]
    [DataRow("+1.5mm", 54_000L)]
    [DataRow(".5in", 457_200L)]
    [DataRow("-.5in", -457_200L)]
    [DataRow("1.in", 914_400L)]
    public void ParseCoordinate_NonCanonicalMeasureNumber_IsNonCanonicalLenientAndInvalidStrict(string text, long expected)
    {
        AssertLength(OoxmlValues.ParseCoordinate(text, CoordinateType.Coordinate, ParseStrictness.Lenient), expected, ValueParseStatus.NonCanonical, NonCanonicalValue, text);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseCoordinate(text, CoordinateType.Coordinate, ParseStrictness.Strict).Status, text);

        AssertLength(OoxmlValues.ParseUniversalMeasure(text, false), expected, ValueParseStatus.NonCanonical, NonCanonicalValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-231")]
    [DataRow("abc")]
    [DataRow("in")]
    [DataRow("1 in")]
    [DataRow("1\tin")]
    [DataRow("1IN")]
    [DataRow("1In")]
    [DataRow("1MM")]
    [DataRow("1px")]
    [DataRow("1em")]
    [DataRow("1inch")]
    [DataRow("1i")]
    [DataRow("1pcc")]
    [DataRow("1%")]
    [DataRow("1e3")]
    [DataRow("1e3mm")]
    [DataRow("1,5mm")]
    [DataRow("1_000")]
    [DataRow("1 2")]
    [DataRow("0x10")]
    [DataRow("٣in")]
    [DataRow("٣")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow(".")]
    [DataRow("-.mm")]
    [DataRow("--1mm")]
    [DataRow("1mm1")]
    [DataRow("NaN")]
    public void ParseCoordinate_Malformed_IsInvalid(string text)
    {
        foreach (CoordinateType type in new[] { CoordinateType.Coordinate, CoordinateType.PositiveCoordinate })
        {
            foreach (ParseStrictness strictness in s_strictnesses)
            {
                ValueParseResult<Length> result = OoxmlValues.ParseCoordinate(text, type, strictness);

                Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
                Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
                Assert.AreEqual(default, result.Value, text);
                Assert.IsFalse(result.HasValue, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t\r\n ")]
    public void ParseCoordinate_Empty_IsEmpty(string text)
    {
        ValueParseResult<Length> coordinate = OoxmlValues.ParseCoordinate(text, CoordinateType.Coordinate, ParseStrictness.Lenient);
        ValueParseResult<Length> measure = OoxmlValues.ParseUniversalMeasure(text, false);

        Assert.AreEqual(ValueParseStatus.Empty, coordinate.Status);
        Assert.IsNull(coordinate.DiagnosticCode);
        Assert.AreEqual(ValueParseStatus.Empty, measure.Status);
        Assert.IsNull(measure.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseCoordinate_LongerThan256Characters_IsInvalid()
    {
        string digits256 = new('1', 256);
        string digits257 = new('1', 257);

        Assert.AreEqual(ValueParseStatus.Clamped, OoxmlValues.ParseCoordinate(digits256, CoordinateType.Coordinate, ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseCoordinate(digits257, CoordinateType.Coordinate, ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseCoordinate("0." + new string('0', 255) + "1in", CoordinateType.Coordinate, ParseStrictness.Lenient).Status);

        string measure256 = new string('0', 253) + "1in";
        string measure257 = new string('0', 254) + "1in";
        Assert.AreEqual(256, measure256.Length);
        AssertLength(OoxmlValues.ParseUniversalMeasure(measure256, false), 914_400L, ValueParseStatus.Ok, null, "256");
        ValueParseResult<Length> tooLong = OoxmlValues.ParseUniversalMeasure(measure257, false);
        Assert.AreEqual(ValueParseStatus.Invalid, tooLong.Status);
        Assert.AreEqual(InvalidUniversalMeasure, tooLong.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void ParseUniversalMeasure_EachUnit_ConvertsOneUnit()
    {
        foreach ((string suffix, long emu) in s_units)
        {
            AssertLength(OoxmlValues.ParseUniversalMeasure("1" + suffix, false), emu, ValueParseStatus.Ok, null, suffix);
            AssertLength(OoxmlValues.ParseUniversalMeasure("-1" + suffix, false), -emu, ValueParseStatus.Ok, null, suffix);
            AssertLength(OoxmlValues.ParseUniversalMeasure("1" + suffix, true), emu, ValueParseStatus.Ok, null, suffix);
            AssertLength(OoxmlValues.ParseUniversalMeasure("0.5" + suffix, true), emu / 2, ValueParseStatus.Ok, null, suffix);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("-1in")]
    [DataRow("-0in")]
    [DataRow("-0.5mm")]
    public void ParseUniversalMeasure_PositiveVariantWithMinusSign_IsInvalid(string text)
    {
        ValueParseResult<Length> result = OoxmlValues.ParseUniversalMeasure(text, true);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidUniversalMeasure, result.DiagnosticCode, text);
        Assert.AreEqual(ValueParseStatus.Ok, OoxmlValues.ParseUniversalMeasure(text, false).Status, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    [DataRow("1")]
    [DataRow("12")]
    [DataRow("1 in")]
    [DataRow("1IN")]
    [DataRow("1px")]
    [DataRow("in")]
    [DataRow("1e3in")]
    [DataRow("1inin")]
    [DataRow("abc")]
    [DataRow("%")]
    public void ParseUniversalMeasure_Malformed_IsInvalidWithPS0418(string text)
    {
        ValueParseResult<Length> result = OoxmlValues.ParseUniversalMeasure(text, false);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidUniversalMeasure, result.DiagnosticCode, text);
        Assert.AreEqual(default, result.Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void ParseUniversalMeasure_BeyondInt64_IsClamped()
    {
        AssertLength(OoxmlValues.ParseUniversalMeasure("99999999999999999999in", false), long.MaxValue, ValueParseStatus.Clamped, ValueClamped, "max");
        AssertLength(OoxmlValues.ParseUniversalMeasure("-99999999999999999999in", false), long.MinValue, ValueParseStatus.Clamped, ValueClamped, "min");
    }

    [TestMethod]
    [Requirement("FR-CORE-251")]
    public void ParseUniversalMeasure_RandomMeasures_MatchBigIntegerReference()
    {
        Random random = TestRandom.Create();
        StringBuilder builder = new();

        foreach ((string suffix, long emu) in s_units)
        {
            for (int sample = 0; sample < 5_000; sample++)
            {
                builder.Clear();
                bool negative = random.Next(3) == 0;
                if (negative)
                {
                    builder.Append('-');
                }

                int integerDigits = random.Next(1, random.Next(4) == 0 ? 20 : 8);
                for (int i = 0; i < integerDigits; i++)
                {
                    builder.Append((char)('0' + random.Next(10)));
                }

                int fractionDigits = random.Next(3) == 0 ? 0 : random.Next(1, 12);
                if (fractionDigits > 0)
                {
                    builder.Append('.');
                    for (int i = 0; i < fractionDigits; i++)
                    {
                        builder.Append((char)('0' + random.Next(10)));
                    }
                }

                string number = builder.ToString();
                string text = number + suffix;
                BigInteger expected = Reference(number, emu);

                ValueParseResult<Length> result = OoxmlValues.ParseUniversalMeasure(text, false);

                if (expected > long.MaxValue || expected < long.MinValue)
                {
                    Assert.AreEqual(ValueParseStatus.Clamped, result.Status, text);
                    Assert.AreEqual(expected.Sign < 0 ? long.MinValue : long.MaxValue, result.Value.Emu, text);
                }
                else
                {
                    Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
                    Assert.AreEqual((long)expected, result.Value.Emu, text);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("SR-CORE-040")]
    public void ParseCoordinate_UndefinedArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParseCoordinate("1", (CoordinateType)99, ParseStrictness.Lenient));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParseCoordinate("1", CoordinateType.Coordinate, (ParseStrictness)99));
    }

    [TestMethod]
    [Requirement("FR-CORE-250")]
    [DataRow("0", 0L)]
    [DataRow("+0", 0L)]
    [DataRow("-0", 0L)]
    [DataRow("914400", 914_400L)]
    [DataRow("+914400", 914_400L)]
    [DataRow("-914400", -914_400L)]
    [DataRow(" 914400 ", 914_400L)]
    public void ParseCoordinate_PlainIntegers_AreOk(string text, long expected)
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            AssertLength(OoxmlValues.ParseCoordinate(text, CoordinateType.Coordinate, strictness), expected, ValueParseStatus.Ok, null, text);
        }
    }

    private static string Text(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static void AssertLength(ValueParseResult<Length> actual, long expectedEmu, ValueParseStatus expectedStatus, string? expectedCode, string message)
    {
        Assert.AreEqual(expectedStatus, actual.Status, message);
        Assert.AreEqual(expectedEmu, actual.Value.Emu, message);
        Assert.AreEqual(expectedCode, actual.DiagnosticCode, message);
        Assert.IsTrue(actual.HasValue, message);
    }

    /// <summary>round(|number| * emu), ties away from zero, computed with <see cref="BigInteger"/>.</summary>
    private static BigInteger Reference(string number, long emu)
    {
        bool negative = number[0] == '-';
        BigInteger mantissa = BigInteger.Zero;
        int fractionDigits = 0;
        bool afterPoint = false;
        foreach (char c in number)
        {
            if (c == '-')
            {
                continue;
            }

            if (c == '.')
            {
                afterPoint = true;
                continue;
            }

            mantissa = (mantissa * 10) + (c - '0');
            if (afterPoint)
            {
                fractionDigits++;
            }
        }

        var divisor = BigInteger.Pow(10, fractionDigits);
        var quotient = BigInteger.DivRem(mantissa * emu, divisor, out BigInteger remainder);
        if (remainder * 2 >= divisor)
        {
            quotient += 1;
        }

        return negative ? -quotient : quotient;
    }
}
