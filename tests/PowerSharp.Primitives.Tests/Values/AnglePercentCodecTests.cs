// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AnglePercentCodecTests
{
    private const string InvalidValue = "PS0410";
    private const string ValueClamped = "PS0411";
    private const string NonCanonicalValue = "PS0412";
    private const string PrecisionReduced = "PS0413";

    private static readonly OoxmlValueSyntax[] s_syntaxes = [OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict];

    private static readonly PercentageType[] s_percentageTypes =
    [
        PercentageType.Percentage,
        PercentageType.PositivePercentage,
        PercentageType.FixedPercentage,
        PercentageType.PositiveFixedPercentage,
    ];

    // ---- Angles -----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-260")]
    [Requirement("SR-CORE-040")]
    [DataRow(AngleType.Angle, "0", 0)]
    [DataRow(AngleType.Angle, "5400000", 5_400_000)]
    [DataRow(AngleType.Angle, "-5400000", -5_400_000)]
    [DataRow(AngleType.Angle, "21600000", 21_600_000)]
    [DataRow(AngleType.Angle, "+75000", 75_000)]
    [DataRow(AngleType.Angle, "2147483647", int.MaxValue)]
    [DataRow(AngleType.Angle, "-2147483648", int.MinValue)]
    [DataRow(AngleType.FixedAngle, "0", 0)]
    [DataRow(AngleType.FixedAngle, "5399999", 5_399_999)]
    [DataRow(AngleType.FixedAngle, "-5399999", -5_399_999)]
    [DataRow(AngleType.PositiveFixedAngle, "0", 0)]
    [DataRow(AngleType.PositiveFixedAngle, "21599999", 21_599_999)]
    [DataRow(AngleType.PositiveFixedAngle, " 5400000 ", 5_400_000)]
    [DataRow(AngleType.FovAngle, "0", 0)]
    [DataRow(AngleType.FovAngle, "10800000", 10_800_000)]
    [DataRow(AngleType.FovAngle, "10799999", 10_799_999)]
    public void ParseAngle_InsideRange_IsOk(AngleType type, string text, int expected)
    {
        ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, type);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(expected, result.Value.Units, text);
        Assert.IsNull(result.DiagnosticCode, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-260")]
    [Requirement("FR-CORE-261")]
    [DataRow(AngleType.Angle, "2147483648", int.MaxValue)]
    [DataRow(AngleType.Angle, "-2147483649", int.MinValue)]
    [DataRow(AngleType.Angle, "99999999999999999999999", int.MaxValue)]
    [DataRow(AngleType.FixedAngle, "5400000", 5_399_999)]
    [DataRow(AngleType.FixedAngle, "-5400000", -5_399_999)]
    [DataRow(AngleType.FixedAngle, "5400001", 5_399_999)]
    [DataRow(AngleType.FixedAngle, "21600000", 5_399_999)]
    [DataRow(AngleType.FixedAngle, "-21600000", -5_399_999)]
    [DataRow(AngleType.FovAngle, "10800001", 10_800_000)]
    [DataRow(AngleType.FovAngle, "-1", 0)]
    [DataRow(AngleType.FovAngle, "21600000", 10_800_000)]
    public void ParseAngle_OutsideRange_IsClampedToTheNearestValidValue(AngleType type, string text, int expected)
    {
        ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, type);

        Assert.AreEqual(ValueParseStatus.Clamped, result.Status, text);
        Assert.AreEqual(expected, result.Value.Units, text);
        Assert.AreEqual(ValueClamped, result.DiagnosticCode, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-261")]
    [DataRow("21600000", 0)]
    [DataRow("21600001", 1)]
    [DataRow("43200000", 0)]
    [DataRow("43200001", 1)]
    [DataRow("-1", 21_599_999)]
    [DataRow("-21600000", 0)]
    [DataRow("-21600001", 21_599_999)]
    [DataRow("-5400000", 16_200_000)]
    [DataRow("2147483647", 2_147_483_647 % 21_600_000)]
    [DataRow("-2147483648", 12_516_352)]
    public void ParseAngle_PositiveFixedAngleOutsideRange_IsNormalizedModulo21600000(string text, int expected)
    {
        ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, AngleType.PositiveFixedAngle);

        Assert.AreEqual(ValueParseStatus.Clamped, result.Status, text);
        Assert.AreEqual(expected, result.Value.Units, text);
        Assert.AreEqual(ValueClamped, result.DiagnosticCode, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-261")]
    public void ParseAngle_PositiveFixedAngleBeyondInt64_IsNormalizedIntoRange()
    {
        ValueParseResult<Angle> result = OoxmlValues.ParseAngle("99999999999999999999999", AngleType.PositiveFixedAngle);

        Assert.AreEqual(ValueParseStatus.Clamped, result.Status);
        Assert.IsTrue(result.Value.Units >= 0 && result.Value.Units < 21_600_000);
    }

    [TestMethod]
    [Requirement("FR-CORE-236")]
    [Requirement("FR-CORE-260")]
    [DataRow(AngleType.Angle, "90.5", 91)]
    [DataRow(AngleType.Angle, "-90.5", -91)]
    [DataRow(AngleType.PositiveFixedAngle, "5400000.0", 5_400_000)]
    [DataRow(AngleType.FixedAngle, "10.4", 10)]
    [DataRow(AngleType.FovAngle, "10800000.4", 10_800_000)]
    public void ParseAngle_FractionalForm_IsRounded(AngleType type, string text, int expected)
    {
        ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, type);

        Assert.AreEqual(ValueParseStatus.Rounded, result.Status, text);
        Assert.AreEqual(expected, result.Value.Units, text);
        Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    [DataRow("90deg")]
    [DataRow("90°")]
    [DataRow("1e3")]
    [DataRow("0x10")]
    [DataRow("5 400 000")]
    [DataRow("5,400,000")]
    [DataRow("75%")]
    [DataRow("٣")]
    [DataRow("-")]
    [DataRow("NaN")]
    [DataRow("abc")]
    public void ParseAngle_Malformed_IsInvalid(string text)
    {
        foreach (AngleType type in new[] { AngleType.Angle, AngleType.FixedAngle, AngleType.PositiveFixedAngle, AngleType.FovAngle })
        {
            ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, type);

            Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
            Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
            Assert.AreEqual(default, result.Value, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [Requirement("FR-CORE-239")]
    public void ParseAngle_EmptyAndTooLong_AreEmptyAndInvalid()
    {
        Assert.AreEqual(ValueParseStatus.Empty, OoxmlValues.ParseAngle("", AngleType.Angle).Status);
        Assert.AreEqual(ValueParseStatus.Empty, OoxmlValues.ParseAngle(" \t\r\n", AngleType.PositiveFixedAngle).Status);
        Assert.IsNull(OoxmlValues.ParseAngle("", AngleType.Angle).DiagnosticCode);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseAngle(new string('1', 257), AngleType.Angle).Status);
    }

    [TestMethod]
    [Requirement("SR-CORE-040")]
    public void ParseAngle_UndefinedType_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParseAngle("1", (AngleType)99));
    }

    // ---- Percentages ------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-270")]
    [Requirement("FR-CORE-271")]
    [Requirement("SR-CORE-041")]
    public void ParsePercentage_75000And75Percent_InBothSyntaxes()
    {
        foreach (PercentageType type in s_percentageTypes)
        {
            AssertRatio(OoxmlValues.ParsePercentage("75%", type, OoxmlValueSyntax.Transitional), 75_000, ValueParseStatus.Ok, null, type.ToString());
            AssertRatio(OoxmlValues.ParsePercentage("75%", type, OoxmlValueSyntax.Strict), 75_000, ValueParseStatus.Ok, null, type.ToString());
            AssertRatio(OoxmlValues.ParsePercentage("75000", type, OoxmlValueSyntax.Transitional), 75_000, ValueParseStatus.Ok, null, type.ToString());
            AssertRatio(OoxmlValues.ParsePercentage("75000", type, OoxmlValueSyntax.Strict), 75_000, ValueParseStatus.NonCanonical, NonCanonicalValue, type.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-270")]
    [Requirement("FR-CORE-272")]
    [DataRow("0%", 0)]
    [DataRow("-0%", 0)]
    [DataRow("100%", 100_000)]
    [DataRow("12.5%", 12_500)]
    [DataRow("12.500%", 12_500)]
    [DataRow("33.333%", 33_333)]
    [DataRow("0.001%", 1)]
    [DataRow("007%", 7_000)]
    [DataRow(" 75% ", 75_000)]
    [DataRow("\t75%\r\n", 75_000)]
    [DataRow("-12.5%", -12_500)]
    [DataRow("-0.001%", -1)]
    [DataRow("-100%", -100_000)]
    [DataRow("-5000%", -5_000_000)]
    public void ParsePercentage_PercentString_ConvertsExactly(string text, int expected)
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            AssertRatio(OoxmlValues.ParsePercentage(text, PercentageType.Percentage, syntax), expected, ValueParseStatus.Ok, null, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-272")]
    [DataRow("33.3335%", 33_334)]
    [DataRow("33.3334%", 33_333)]
    [DataRow("33.33349%", 33_333)]
    [DataRow("-33.3335%", -33_334)]
    [DataRow("0.0005%", 1)]
    [DataRow("-0.0005%", -1)]
    [DataRow("0.00049%", 0)]
    [DataRow("1.00000000000000000000000000000000001%", 1_000)]
    public void ParsePercentage_MoreThanThreeDecimals_IsRoundedAwayFromZeroWithPS0413(string text, int expected)
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            AssertRatio(OoxmlValues.ParsePercentage(text, PercentageType.Percentage, syntax), expected, ValueParseStatus.Rounded, PrecisionReduced, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-272")]
    [DataRow("33.3330%")]
    [DataRow("33.33300000000000000000000000000000000%")]
    public void ParsePercentage_TrailingZerosBeyondThreeDecimals_AreNotReportedAsRounded(string text)
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            AssertRatio(OoxmlValues.ParsePercentage(text, PercentageType.Percentage, syntax), 33_333, ValueParseStatus.Ok, null, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-273")]
    [DataRow(PercentageType.FixedPercentage, "-100.5%", -100_000)]
    [DataRow(PercentageType.FixedPercentage, "100.001%", 100_000)]
    [DataRow(PercentageType.FixedPercentage, "-100.001%", -100_000)]
    [DataRow(PercentageType.FixedPercentage, "100001", 100_000)]
    [DataRow(PercentageType.FixedPercentage, "-100001", -100_000)]
    [DataRow(PercentageType.FixedPercentage, "-5000%", -100_000)]
    [DataRow(PercentageType.PositiveFixedPercentage, "-5%", 0)]
    [DataRow(PercentageType.PositiveFixedPercentage, "-1", 0)]
    [DataRow(PercentageType.PositiveFixedPercentage, "100.001%", 100_000)]
    [DataRow(PercentageType.PositiveFixedPercentage, "100001", 100_000)]
    [DataRow(PercentageType.PositivePercentage, "-0.001%", 0)]
    [DataRow(PercentageType.PositivePercentage, "-1", 0)]
    [DataRow(PercentageType.PositivePercentage, "3000000%", int.MaxValue)]
    [DataRow(PercentageType.PositivePercentage, "2147483648", int.MaxValue)]
    [DataRow(PercentageType.Percentage, "3000000%", int.MaxValue)]
    [DataRow(PercentageType.Percentage, "-3000000%", int.MinValue)]
    [DataRow(PercentageType.Percentage, "2147483648", int.MaxValue)]
    [DataRow(PercentageType.Percentage, "-2147483649", int.MinValue)]
    [DataRow(PercentageType.Percentage, "99999999999999999999999999999999%", int.MaxValue)]
    [DataRow(PercentageType.Percentage, "-99999999999999999999999999999999%", int.MinValue)]
    public void ParsePercentage_OutsideRange_IsClampedWithPS0411(PercentageType type, string text, int expected)
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            AssertRatio(OoxmlValues.ParsePercentage(text, type, syntax), expected, ValueParseStatus.Clamped, ValueClamped, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-273")]
    [DataRow(PercentageType.Percentage, "2147483647", int.MaxValue)]
    [DataRow(PercentageType.Percentage, "-2147483648", int.MinValue)]
    [DataRow(PercentageType.PositivePercentage, "0", 0)]
    [DataRow(PercentageType.PositivePercentage, "2147483647", int.MaxValue)]
    [DataRow(PercentageType.PositivePercentage, "250%", 250_000)]
    [DataRow(PercentageType.FixedPercentage, "100000", 100_000)]
    [DataRow(PercentageType.FixedPercentage, "-100000", -100_000)]
    [DataRow(PercentageType.FixedPercentage, "100%", 100_000)]
    [DataRow(PercentageType.FixedPercentage, "-100%", -100_000)]
    [DataRow(PercentageType.PositiveFixedPercentage, "100000", 100_000)]
    [DataRow(PercentageType.PositiveFixedPercentage, "0", 0)]
    [DataRow(PercentageType.PositiveFixedPercentage, "100%", 100_000)]
    public void ParsePercentage_AtTheBounds_IsInRange(PercentageType type, string text, int expected)
    {
        ValueParseResult<Ratio> transitional = OoxmlValues.ParsePercentage(text, type, OoxmlValueSyntax.Transitional);
        Assert.AreEqual(expected, transitional.Value.Units, text);
        Assert.AreEqual(ValueParseStatus.Ok, transitional.Status, text);

        ValueParseResult<Ratio> strict = OoxmlValues.ParsePercentage(text, type, OoxmlValueSyntax.Strict);
        Assert.AreEqual(expected, strict.Value.Units, text);
        Assert.AreEqual(text.EndsWith('%') ? ValueParseStatus.Ok : ValueParseStatus.NonCanonical, strict.Status, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-271")]
    [Requirement("FR-CORE-273")]
    public void ParsePercentage_IntegerForm_KeepsTheMoreSevereStatus()
    {
        AssertRatio(OoxmlValues.ParsePercentage("150000", PercentageType.FixedPercentage, OoxmlValueSyntax.Strict), 100_000, ValueParseStatus.Clamped, ValueClamped, "clamped");
        AssertRatio(OoxmlValues.ParsePercentage("75000.5", PercentageType.Percentage, OoxmlValueSyntax.Strict), 75_001, ValueParseStatus.Rounded, NonCanonicalValue, "rounded");
        AssertRatio(OoxmlValues.ParsePercentage("75000.5", PercentageType.Percentage, OoxmlValueSyntax.Transitional), 75_001, ValueParseStatus.Rounded, NonCanonicalValue, "rounded");
        AssertRatio(OoxmlValues.ParsePercentage("+75000", PercentageType.Percentage, OoxmlValueSyntax.Transitional), 75_000, ValueParseStatus.Ok, null, "plus");
    }

    [TestMethod]
    [Requirement("FR-CORE-270")]
    [DataRow("+75%", 75_000)]
    [DataRow(".5%", 500)]
    [DataRow("-.5%", -500)]
    [DataRow("5.%", 5_000)]
    public void ParsePercentage_NonCanonicalPercentNumber_IsNonCanonical(string text, int expected)
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            AssertRatio(OoxmlValues.ParsePercentage(text, PercentageType.Percentage, syntax), expected, ValueParseStatus.NonCanonical, NonCanonicalValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-231")]
    [DataRow("%")]
    [DataRow("-%")]
    [DataRow("75 %")]
    [DataRow("7 5%")]
    [DataRow("75%%")]
    [DataRow("%75")]
    [DataRow("75%x")]
    [DataRow("75px")]
    [DataRow("75pt")]
    [DataRow("1e3")]
    [DataRow("1e3%")]
    [DataRow("0x10")]
    [DataRow("1,5%")]
    [DataRow("٣%")]
    [DataRow("75‰")]
    [DataRow("abc")]
    [DataRow("NaN")]
    [DataRow("INF")]
    public void ParsePercentage_Malformed_IsInvalid(string text)
    {
        foreach (PercentageType type in s_percentageTypes)
        {
            foreach (OoxmlValueSyntax syntax in s_syntaxes)
            {
                ValueParseResult<Ratio> result = OoxmlValues.ParsePercentage(text, type, syntax);

                Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
                Assert.AreEqual(InvalidValue, result.DiagnosticCode, text);
                Assert.AreEqual(default, result.Value, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [Requirement("FR-CORE-239")]
    public void ParsePercentage_EmptyAndTooLong_AreEmptyAndInvalid()
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            ValueParseResult<Ratio> empty = OoxmlValues.ParsePercentage(" ", PercentageType.Percentage, syntax);
            Assert.AreEqual(ValueParseStatus.Empty, empty.Status);
            Assert.IsNull(empty.DiagnosticCode);
            Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParsePercentage(new string('1', 256) + "%", PercentageType.Percentage, syntax).Status);
            Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParsePercentage(new string('1', 257), PercentageType.Percentage, syntax).Status);
            Assert.AreEqual(ValueParseStatus.Clamped, OoxmlValues.ParsePercentage(new string('1', 255) + "%", PercentageType.Percentage, syntax).Status);
        }
    }

    [TestMethod]
    [Requirement("SR-CORE-040")]
    public void ParsePercentage_UndefinedArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParsePercentage("1", (PercentageType)99, OoxmlValueSyntax.Transitional));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParsePercentage("1", PercentageType.Percentage, (OoxmlValueSyntax)99));
    }

    private static void AssertRatio(ValueParseResult<Ratio> actual, int expectedUnits, ValueParseStatus expectedStatus, string? expectedCode, string message)
    {
        Assert.AreEqual(expectedStatus, actual.Status, message);
        Assert.AreEqual(expectedUnits, actual.Value.Units, message);
        Assert.AreEqual(expectedCode, actual.DiagnosticCode, message);
        Assert.IsTrue(actual.HasValue, message);
    }
}
