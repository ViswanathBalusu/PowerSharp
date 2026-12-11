// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OdfLengthTests
{
    private const string InvalidValue = "PS0410";
    private const string ValueClamped = "PS0411";
    private const string NonCanonicalValue = "PS0412";

    private static readonly (string Suffix, LengthUnit Unit, long Emu)[] s_units =
    [
        ("cm", LengthUnit.Centimeter, 360_000),
        ("mm", LengthUnit.Millimeter, 36_000),
        ("in", LengthUnit.Inch, 914_400),
        ("pt", LengthUnit.Point, 12_700),
        ("pc", LengthUnit.Pica, 152_400),
        ("px", LengthUnit.Pixel, 9_525),
    ];

    [TestMethod]
    [Requirement("FR-CORE-288")]
    [DataRow("1.27cm", 457_200L)]
    [DataRow("96px", 914_400L)]
    [DataRow("1px", 9_525L)]
    [DataRow("1in", 914_400L)]
    [DataRow("72pt", 914_400L)]
    [DataRow("6pc", 914_400L)]
    [DataRow("1pc", 152_400L)]
    [DataRow("10mm", 360_000L)]
    [DataRow("1cm", 360_000L)]
    [DataRow("2.54cm", 914_400L)]
    [DataRow("25.4mm", 914_400L)]
    [DataRow("0cm", 0L)]
    [DataRow("0.0in", 0L)]
    [DataRow("-0mm", 0L)]
    [DataRow("-1.5cm", -540_000L)]
    [DataRow(".5in", 457_200L)]
    [DataRow("5.mm", 180_000L)]
    [DataRow("-.5cm", -180_000L)]
    [DataRow("007px", 66_675L)]
    [DataRow("0.0001in", 91L)]
    [DataRow("0.00005in", 46L)]
    [DataRow("0.000001in", 1L)]
    [DataRow("0.0000005in", 0L)]
    [DataRow("-0.0000005in", 0L)]
    [DataRow("-0.0000017in", -2L)]
    [DataRow(" 1.27cm ", 457_200L)]
    [DataRow("\t96px\r\n", 914_400L)]
    public void Parse_OdfLengths_AreOkAndExact(string text, long expectedEmu)
    {
        ValueParseResult<Length> result = OdfLength.Parse(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode, text);
        Assert.AreEqual(expectedEmu, result.Value.Emu, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    [DataRow("+1cm", 360_000L)]
    [DataRow("1CM", 360_000L)]
    [DataRow("1Cm", 360_000L)]
    [DataRow("96PX", 914_400L)]
    [DataRow("+.5IN", 457_200L)]
    public void Parse_CssForms_AreNonCanonical(string text, long expectedEmu)
    {
        ValueParseResult<Length> result = OdfLength.Parse(text);

        Assert.AreEqual(ValueParseStatus.NonCanonical, result.Status, text);
        Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode, text);
        Assert.AreEqual(expectedEmu, result.Value.Emu, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    [DataRow("1")]
    [DataRow("0")]
    [DataRow("cm")]
    [DataRow("1 cm")]
    [DataRow("1\tcm")]
    [DataRow("1cm cm")]
    [DataRow("1cmcm")]
    [DataRow("1c")]
    [DataRow("1m")]
    [DataRow("1em")]
    [DataRow("1ex")]
    [DataRow("1%")]
    [DataRow("1pi")]
    [DataRow("1twip")]
    [DataRow("1e3cm")]
    [DataRow("1E3cm")]
    [DataRow("1,5cm")]
    [DataRow("1.2.3cm")]
    [DataRow("--1cm")]
    [DataRow("+-1cm")]
    [DataRow(".cm")]
    [DataRow("-cm")]
    [DataRow("١cm")]
    [DataRow("1ċm")]
    [DataRow("1Kelvin")]
    [DataRow("1cK")]
    [DataRow("1ın")]
    [DataRow("1İn")]
    [DataRow("1cm;")]
    public void Parse_Malformed_IsInvalidWithPS0410(string text)
    {
        ValueParseResult<Length> result = OdfLength.Parse(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
        Assert.AreEqual(default, result.Value, text);
        Assert.IsFalse(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t\r\n ")]
    public void Parse_EmptyText_IsEmpty(string text)
    {
        ValueParseResult<Length> result = OdfLength.Parse(text);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    [Requirement("FR-CORE-239")]
    public void Parse_LongText_IsCappedAt256Characters()
    {
        string at256 = new string('0', 253) + "1cm";
        string at257 = new string('0', 254) + "1cm";
        Assert.AreEqual(256, at256.Length);
        Assert.AreEqual(257, at257.Length);

        Assert.AreEqual(360_000, OdfLength.Parse(at256).Value.Emu);
        ValueParseResult<Length> tooLong = OdfLength.Parse(at257);
        Assert.AreEqual(ValueParseStatus.Invalid, tooLong.Status);
        Assert.AreEqual(InvalidValue, tooLong.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    public void Parse_BeyondInt64_IsClamped()
    {
        ValueParseResult<Length> high = OdfLength.Parse("99999999999999999999in");
        ValueParseResult<Length> low = OdfLength.Parse("-99999999999999999999in");

        Assert.AreEqual(ValueParseStatus.Clamped, high.Status);
        Assert.AreEqual(ValueClamped, high.DiagnosticCode);
        Assert.AreEqual(long.MaxValue, high.Value.Emu);
        Assert.AreEqual(ValueParseStatus.Clamped, low.Status);
        Assert.AreEqual(long.MinValue, low.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    public void Parse_RandomDecimals_MatchDecimalReference()
    {
        Random random = TestRandom.Create();
        StringBuilder builder = new();

        foreach ((string suffix, _, long emu) in s_units)
        {
            for (int sample = 0; sample < 4_000; sample++)
            {
                builder.Clear();
                bool negative = random.Next(3) == 0;
                int integerDigits = random.Next(1, 7);
                for (int i = 0; i < integerDigits; i++)
                {
                    builder.Append((char)('0' + random.Next(10)));
                }

                int fractionDigits = random.Next(0, 8);
                if (fractionDigits > 0)
                {
                    builder.Append('.');
                    for (int i = 0; i < fractionDigits; i++)
                    {
                        builder.Append((char)('0' + random.Next(10)));
                    }
                }

                string number = builder.ToString();
                decimal exact = decimal.Parse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) * emu;
                long expected = (long)Math.Round(exact, MidpointRounding.AwayFromZero) * (negative ? -1 : 1);
                string text = (negative ? "-" : string.Empty) + number + suffix;

                ValueParseResult<Length> result = OdfLength.Parse(text);

                Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
                Assert.AreEqual(expected, result.Value.Emu, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    [DataRow(457_200L, LengthUnit.Centimeter, 4, "1.27cm")]
    [DataRow(914_400L, LengthUnit.Pixel, 4, "96px")]
    [DataRow(914_400L, LengthUnit.Inch, 4, "1in")]
    [DataRow(914_400L, LengthUnit.Point, 4, "72pt")]
    [DataRow(914_400L, LengthUnit.Pica, 4, "6pc")]
    [DataRow(914_400L, LengthUnit.Millimeter, 4, "25.4mm")]
    [DataRow(914_400L, LengthUnit.Centimeter, 4, "2.54cm")]
    [DataRow(0L, LengthUnit.Centimeter, 4, "0cm")]
    [DataRow(-540_000L, LengthUnit.Centimeter, 4, "-1.5cm")]
    [DataRow(1L, LengthUnit.Centimeter, 4, "0cm")]
    [DataRow(-1L, LengthUnit.Centimeter, 4, "0cm")]
    [DataRow(18L, LengthUnit.Centimeter, 4, "0.0001cm")]
    [DataRow(-18L, LengthUnit.Centimeter, 4, "-0.0001cm")]
    [DataRow(17L, LengthUnit.Centimeter, 4, "0cm")]
    [DataRow(1_587L, LengthUnit.Pixel, 4, "0.1666px")]
    [DataRow(1_588L, LengthUnit.Pixel, 4, "0.1667px")]
    [DataRow(4_762L, LengthUnit.Pixel, 0, "0px")]
    [DataRow(4_763L, LengthUnit.Pixel, 0, "1px")]
    [DataRow(-4_763L, LengthUnit.Pixel, 0, "-1px")]
    [DataRow(1L, LengthUnit.Inch, 9, "0.000001094in")]
    [DataRow(12_700L, LengthUnit.Point, 9, "1pt")]
    [DataRow(long.MaxValue, LengthUnit.Inch, 4, "10086802315020.5335in")]
    [DataRow(long.MinValue, LengthUnit.Inch, 0, "-10086802315021in")]
    public void TryFormatLength_UsesTheUnitDecimalsAndNoTrailingZeros(long emu, LengthUnit unit, int decimals, string expected)
    {
        char[] chars = new char[48];
        byte[] bytes = new byte[48];

        Assert.IsTrue(InvariantFormat.TryFormatLength(new Length(emu), unit, decimals, chars, out int charsWritten));
        Assert.IsTrue(InvariantFormat.TryFormatLength(new Length(emu), unit, decimals, bytes, out int bytesWritten));

        Assert.AreEqual(expected, new string(chars, 0, charsWritten));
        Assert.AreEqual(expected, Encoding.ASCII.GetString(bytes, 0, bytesWritten));
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    public void TryFormatLength_DestinationTooSmall_WritesNothing()
    {
        char[] chars = new char[5];
        byte[] bytes = new byte[5];
        Array.Fill(chars, '#');
        Array.Fill(bytes, (byte)'#');

        Assert.IsFalse(InvariantFormat.TryFormatLength(new Length(457_200), LengthUnit.Centimeter, 4, chars, out int charsWritten));
        Assert.IsFalse(InvariantFormat.TryFormatLength(new Length(457_200), LengthUnit.Centimeter, 4, bytes, out int bytesWritten));

        Assert.AreEqual(0, charsWritten);
        Assert.AreEqual(0, bytesWritten);
        Assert.AreEqual("#####", new string(chars));
        Assert.IsTrue(bytes.All(b => b == '#'));
        Assert.IsTrue(InvariantFormat.TryFormatLength(new Length(457_200), LengthUnit.Centimeter, 4, new char[6], out charsWritten));
        Assert.AreEqual(6, charsWritten);
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    public void TryFormatLength_UnsupportedArguments_Throw()
    {
        char[] chars = new char[48];

        foreach (LengthUnit unit in new[] { LengthUnit.Emu, LengthUnit.Twip, LengthUnit.Centipoint, LengthUnit.HundredthMillimeter, LengthUnit.MasterUnit, (LengthUnit)99 })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => InvariantFormat.TryFormatLength(new Length(1), unit, 4, new char[48], out _), unit.ToString());
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => InvariantFormat.TryFormatLength(new Length(1), LengthUnit.Inch, -1, new char[48], out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => InvariantFormat.TryFormatLength(new Length(1), LengthUnit.Inch, 10, new byte[48], out _));
        Assert.IsTrue(InvariantFormat.TryFormatLength(new Length(1), LengthUnit.Inch, 9, chars, out _));
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    public void TryFormatLength_RandomLengths_RoundTripAtNineDecimalsAndMatchLengthToString()
    {
        Random random = TestRandom.Create();
        char[] chars = new char[48];

        foreach ((string suffix, LengthUnit unit, long emu) in s_units)
        {
            for (int sample = 0; sample < 4_000; sample++)
            {
                long value = random.Next(3) == 0 ? random.NextInt64(long.MinValue, long.MaxValue) : random.NextInt64(-100_000_000, 100_000_000);
                Length length = new(value);

                Assert.IsTrue(InvariantFormat.TryFormatLength(length, unit, 9, chars, out int written));
                string text = new(chars, 0, written);
                ValueParseResult<Length> parsed = OdfLength.Parse(text);

                Assert.IsTrue(text.EndsWith(suffix, StringComparison.Ordinal), text);
                Assert.AreEqual(ValueParseStatus.Ok, parsed.Status, text);
                Assert.AreEqual(value, parsed.Value.Emu, text + " " + emu);

                // The general Length formatter writes the same text with 9 decimals.
                Assert.AreEqual(length.ToString(suffix + "9", CultureInfo.InvariantCulture), text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-288")]
    public void OdfLength_UnderTurkishCulture_IsCultureInvariant()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            char[] chars = new char[48];

            Assert.AreEqual(457_200, OdfLength.Parse("1.27CM").Value.Emu);
            Assert.AreEqual(914_400, OdfLength.Parse("1IN").Value.Emu);
            Assert.IsTrue(InvariantFormat.TryFormatLength(new Length(457_200), LengthUnit.Inch, 4, chars, out int written));
            Assert.AreEqual("0.5in", new string(chars, 0, written));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
