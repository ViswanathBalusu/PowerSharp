// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

// The tests call the one-argument Parse overloads on purpose: they ignore the culture, which the culture tests prove.
#pragma warning disable CA1305

namespace PowerSharp.Primitives.Tests;

// T04.01.08: parsing of the absolute length, angle and ratio literals of spec 04 section 6.13 (FR-CORE-010, FR-CORE-045, FR-CORE-063).
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class UnitParsingTests
{
    private static readonly long[] s_sampleLengths =
    [
        0, 1, -1, 2, 127, 635, 4_762, 4_763, 9_525, 12_700, 156_790, 158_750, 360_000, 457_200, 914_400, -914_400,
        1_234_567_890, -1_234_567_890, 27_273_042_316_900, -27_273_042_329_600,
        long.MaxValue, long.MinValue, long.MaxValue - 1, long.MinValue + 1,
    ];

    private static readonly int[] s_sampleUnits =
    [
        0, 1, -1, 2, 3, -3, 29_999, 30_000, -30_000, 30_001, 2_730_000, 5_400_000, 21_600_000, -5_400_000, 12_345_678,
        int.MaxValue, int.MinValue, int.MaxValue - 1, int.MinValue + 1,
    ];

    // ---- Length: units ----

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("914400 EMU", 914_400L)]
    [DataRow("914400", 914_400L)]
    [DataRow("-914400", -914_400L)]
    [DataRow("0", 0L)]
    [DataRow("007", 7L)]
    [DataRow("1emu", 1L)]
    [DataRow("72pt", 914_400L)]
    [DataRow("12.5pt", 158_750L)]
    [DataRow("1in", 914_400L)]
    [DataRow("0.5in", 457_200L)]
    [DataRow("1cm", 360_000L)]
    [DataRow("2.54cm", 914_400L)]
    [DataRow("1mm", 36_000L)]
    [DataRow("25.4mm", 914_400L)]
    [DataRow("1pc", 152_400L)]
    [DataRow("6pc", 914_400L)]
    [DataRow("1px", 9_525L)]
    [DataRow("96px", 914_400L)]
    [DataRow("-12.5pt", -158_750L)]
    [DataRow("0pt", 0L)]
    [DataRow("-0pt", 0L)]
    public void Length_Parse_ReadsEveryUnit(string text, long expectedEmu)
    {
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text));
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text, null));
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text.AsSpan(), CultureInfo.InvariantCulture));
        Assert.IsTrue(Length.TryParse(text, null, out Length viaString));
        Assert.IsTrue(Length.TryParse(text.AsSpan(), null, out Length viaSpan));
        Assert.AreEqual(new Length(expectedEmu), viaString);
        Assert.AreEqual(new Length(expectedEmu), viaSpan);
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("72PT", 914_400L)]
    [DataRow("72Pt", 914_400L)]
    [DataRow("1IN", 914_400L)]
    [DataRow("1Cm", 360_000L)]
    [DataRow("914400 emu", 914_400L)]
    [DataRow("914400 Emu", 914_400L)]
    [DataRow("96PX", 914_400L)]
    public void Length_Parse_MatchesUnitNamesIgnoringAsciiCase(string text, long expectedEmu)
    {
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("72 pt", 914_400L)]
    [DataRow("72  pt", 914_400L)]
    [DataRow("72          pt", 914_400L)]
    [DataRow("-1 in", -914_400L)]
    [DataRow("+1 in", 914_400L)]
    [DataRow("0.5 cm", 180_000L)]
    [DataRow("  72pt", 914_400L)]
    [DataRow("72pt  ", 914_400L)]
    [DataRow("\t 72 pt\r\n", 914_400L)]
    [DataRow("\n914400\n", 914_400L)]
    public void Length_Parse_AllowsSpacesBetweenNumberAndUnitAndTrimsTheEnds(string text, long expectedEmu)
    {
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("+72pt", 914_400L)]
    [DataRow("+0.5in", 457_200L)]
    [DataRow(".5in", 457_200L)]
    [DataRow("+.5in", 457_200L)]
    [DataRow("-.5in", -457_200L)]
    [DataRow("5.in", 4_572_000L)]
    [DataRow("5.0in", 4_572_000L)]
    [DataRow("00.50in", 457_200L)]
    [DataRow("+5emu", 5L)]
    public void Length_Parse_AcceptsTheNumberProductionOfTheGrammar(string text, long expectedEmu)
    {
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("0.5emu", 1L)]
    [DataRow("-0.5emu", -1L)]
    [DataRow("1.5emu", 2L)]
    [DataRow("-1.5emu", -2L)]
    [DataRow("0.49999999999999999999emu", 0L)]
    [DataRow("0.4emu", 0L)]
    [DataRow("-0.4emu", 0L)]
    [DataRow("0.1pt", 1_270L)]
    [DataRow("12.345669pt", 156_790L)]
    [DataRow("0.0000005in", 0L)]
    [DataRow("0.000001in", 1L)]
    [DataRow("0.00000054680in", 0L)]
    [DataRow("0.0000005469in", 1L)]
    [DataRow("0.01mm", 360L)]
    [DataRow("0.0000138888mm", 0L)]
    [DataRow("0.0000138889cm", 5L)]
    public void Length_Parse_RoundsToTheNearestEmuTiesAwayFromZero(string text, long expectedEmu)
    {
        Assert.AreEqual(new Length(expectedEmu), Length.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    public void Length_Parse_KeepsAllDigitsOfTheTextExactly()
    {
        // 30 decimals are kept and further digits only break ties: a double would read 9007199254740993 as ...992.
        Assert.AreEqual(new Length(9_007_199_254_740_993), Length.Parse("9007199254740993"));
        Assert.AreEqual(new Length(9_007_199_254_740_993), Length.Parse("9007199254740993.000000000000000000000000000000000000000001emu"));
        Assert.AreEqual(new Length(9_007_199_254_740_994), Length.Parse("9007199254740993.5emu"));
        Assert.AreEqual(new Length(long.MaxValue), Length.Parse("9223372036854775807.4emu"));
        Assert.AreEqual(new Length(long.MinValue), Length.Parse("-9223372036854775808.4emu"));
    }

    // ---- Length: rejected texts ----

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("", 0)]
    [DataRow("   ", 0)]
    [DataRow("\t\r\n", 0)]
    [DataRow("abc", 0)]
    [DataRow("pt", 0)]
    [DataRow("-", 1)]
    [DataRow("+", 1)]
    [DataRow(".", 1)]
    [DataRow("-.pt", 2)]
    [DataRow("  -x", 3)]
    [DataRow("--1pt", 1)]
    [DataRow("+-1pt", 1)]
    [DataRow("- 1pt", 1)]
    [DataRow("NaN", 0)]
    [DataRow("Infinity", 0)]
    [DataRow("0x10", 1)]
    [DataRow("12xx", 2)]
    [DataRow("  12 xx", 5)]
    [DataRow("12pt x", 2)]
    [DataRow("12ptt", 2)]
    [DataRow("12pt2", 2)]
    [DataRow("1 2pt", 2)]
    [DataRow("1.2.3pt", 3)]
    [DataRow("12\tpt", 2)]
    [DataRow("12 pt", 2)]
    [DataRow(" 12pt", 0)]
    [DataRow("12pi", 2)]
    [DataRow("12 twip", 3)]
    [DataRow("12deg", 2)]
    public void Length_Parse_RejectsMalformedTextsAtTheOffendingPosition(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse(text));

        StringAssert.Contains(exception.Message, "Length");
        StringAssert.Contains(exception.Message, "at position " + position.ToString(CultureInfo.InvariantCulture));
        Assert.IsFalse(Length.TryParse(text, null, out Length result));
        Assert.AreEqual(default, result);
        Assert.IsFalse(Length.TryParse(text.AsSpan(), null, out result));
        Assert.AreEqual(default, result);
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("1e3pt")]
    [DataRow("1E3pt")]
    [DataRow("1e3")]
    [DataRow("1e+3pt")]
    [DataRow("1.5e2emu")]
    [DataRow("1,000pt")]
    [DataRow("1_000pt")]
    [DataRow("1 000pt")]
    [DataRow("0x1Fpt")]
    public void Length_Parse_RejectsExponentsAndSeparators(string text)
    {
        Assert.Throws<FormatException>(() => Length.Parse(text));
        Assert.IsFalse(Length.TryParse(text, null, out _));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("٣pt")]                  // ARABIC-INDIC DIGIT THREE
    [DataRow("१२pt")]            // DEVANAGARI DIGITS
    [DataRow("１２pt")]            // FULLWIDTH DIGITS
    [DataRow("12۵pt")]                // EXTENDED ARABIC-INDIC DIGIT FIVE
    [DataRow("1.٥pt")]
    [DataRow("١٢٣")]
    [DataRow("−" + "5pt")]            // MINUS SIGN
    [DataRow("12ｐｔ")]            // FULLWIDTH "pt"
    [DataRow("12İN")]                 // LATIN CAPITAL I WITH DOT ABOVE, N
    [DataRow("12ın")]                 // LATIN SMALL LETTER DOTLESS I, n
    [DataRow("12Kem")]                // KELVIN SIGN
    public void Length_Parse_RejectsUnicodeDigitsSignsAndLookalikeUnits(string text)
    {
        Assert.Throws<FormatException>(() => Length.Parse(text));
        Assert.IsFalse(Length.TryParse(text, null, out _));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("1.5", 1)]
    [DataRow("-1.5", 2)]
    [DataRow("5.", 1)]
    [DataRow(".5", 0)]
    [DataRow("-.5", 1)]
    [DataRow("  3.0", 3)]
    public void Length_Parse_RequiresAnIntegerWithoutAUnit(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse(text));

        StringAssert.Contains(exception.Message, "whole number of EMU");
        StringAssert.Contains(exception.Message, "at position " + position.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("+5", 0)]
    [DataRow("  +914400", 2)]
    public void Length_Parse_RejectsAPlusSignWithoutAUnit(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse(text));

        StringAssert.Contains(exception.Message, "'+'");
        StringAssert.Contains(exception.Message, "at position " + position.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [DataRow("50%", 2)]
    [DataRow("50 %", 3)]
    [DataRow("-12.5%", 5)]
    public void Length_Parse_RejectsPercentLengths(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse(text));

        StringAssert.Contains(exception.Message, "reference dimension");
        StringAssert.Contains(exception.Message, "at position " + position.ToString(CultureInfo.InvariantCulture));
        Assert.IsFalse(Length.TryParse(text, null, out _));
    }

    // ---- Length: range ----

    [TestMethod]
    [Requirement("FR-CORE-010")]
    public void Length_Parse_AcceptsTheLimitsOfInt64AndRejectsTheValuesBeyond()
    {
        Assert.AreEqual(new Length(long.MaxValue), Length.Parse("9223372036854775807"));
        Assert.AreEqual(new Length(long.MinValue), Length.Parse("-9223372036854775808"));
        Assert.AreEqual(new Length(long.MaxValue), Length.Parse("9223372036854775807emu"));
        Assert.AreEqual(new Length(long.MinValue), Length.Parse("-9223372036854775808 EMU"));

        foreach (string text in new[]
        {
            "9223372036854775808",
            "-9223372036854775809",
            "9223372036854775807.5emu",
            "-9223372036854775808.5emu",
            "9223372036854775808emu",
            "1000000000000000000pt",
            "-1000000000000000000pt",
            "725984000000000in",
            "99999999999999999999999999999999999999999999999999999999999999999pt",
            "340282366920938463463374607431768211456emu",
        })
        {
            Assert.IsFalse(Length.TryParse(text, null, out Length result), text);
            Assert.AreEqual(default, result, text);
            FormatException exception = Assert.Throws<FormatException>(() => Length.Parse(text));
            StringAssert.Contains(exception.Message, "out of range");
            StringAssert.Contains(exception.Message, "at position 0");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    public void Length_Parse_ReportsOverflowAsFormatExceptionAtTheNumber()
    {
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse("  \t9223372036854775808emu"));

        StringAssert.Contains(exception.Message, "at position 3");
    }

    // ---- Angle ----

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow("45.5deg", 2_730_000)]
    [DataRow("90deg", 5_400_000)]
    [DataRow("90", 5_400_000)]
    [DataRow("-90", -5_400_000)]
    [DataRow("45.5", 2_730_000)]
    [DataRow("0", 0)]
    [DataRow("0deg", 0)]
    [DataRow("-0deg", 0)]
    [DataRow("360deg", 21_600_000)]
    [DataRow("720deg", 43_200_000)]
    [DataRow("-0.00002deg", -1)]
    [DataRow("0.00002deg", 1)]
    [DataRow("1.025deg", 61_500)]
    [DataRow("90 deg", 5_400_000)]
    [DataRow("90   DEG", 5_400_000)]
    [DataRow("+90deg", 5_400_000)]
    [DataRow(".5deg", 30_000)]
    [DataRow("-.5deg", -30_000)]
    [DataRow("1.deg", 60_000)]
    [DataRow("1turn", 21_600_000)]
    [DataRow("0.25turn", 5_400_000)]
    [DataRow("0.25 turn", 5_400_000)]
    [DataRow("-1 TURN", -21_600_000)]
    [DataRow("+.5turn", 10_800_000)]
    [DataRow("0.0000000462963turn", 1)]
    [DataRow("  45.5deg\n", 2_730_000)]
    public void Angle_Parse_ReadsDegreesAndTurns(string text, int expectedUnits)
    {
        Assert.AreEqual(new Angle(expectedUnits), Angle.Parse(text));
        Assert.AreEqual(new Angle(expectedUnits), Angle.Parse(text, CultureInfo.InvariantCulture));
        Assert.AreEqual(new Angle(expectedUnits), Angle.Parse(text.AsSpan(), null));
        Assert.IsTrue(Angle.TryParse(text, null, out Angle result));
        Assert.AreEqual(new Angle(expectedUnits), result);
        Assert.IsTrue(Angle.TryParse(text.AsSpan(), null, out result));
        Assert.AreEqual(new Angle(expectedUnits), result);
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow("0.000025deg", 2)]
    [DataRow("-0.000025deg", -2)]
    [DataRow("0.0000249999deg", 1)]
    [DataRow("0.000025", 2)]
    [DataRow("0.0000083333turn", 180)]
    public void Angle_Parse_RoundsToTheNearestUnitTiesAwayFromZero(string text, int expectedUnits)
    {
        Assert.AreEqual(new Angle(expectedUnits), Angle.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    public void Angle_Parse_ReadsRadiansLikeFromRadians()
    {
        Assert.AreEqual(new Angle(10_800_000), Angle.Parse("3.14159265358979323846rad"));
        Assert.AreEqual(new Angle(0), Angle.Parse("0rad"));
        Assert.AreEqual(new Angle(0), Angle.Parse("-0 rad"));

        foreach (string number in new[] { "1", "-1", "1.5", "0.5", "-2.25", "6.283185307179586", "0.000001", ".75", "+0.1", "100", "-500.125" })
        {
            double radians = double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture);
            var expected = Angle.FromRadians(radians);

            Assert.AreEqual(expected, Angle.Parse(number + "rad"), number);
            Assert.AreEqual(expected, Angle.Parse(number + " RAD"), number);
            Assert.AreEqual(expected, Angle.Parse("  " + number + " rad\t"), number);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow("1pt")]
    [DataRow("1%")]
    [DataRow("1 degrees")]
    [DataRow("1°")]
    [DataRow("1 grad")]
    [DataRow("1 radians")]
    [DataRow("1turns")]
    [DataRow("deg")]
    [DataRow("")]
    [DataRow("1e2deg")]
    [DataRow("1e2")]
    [DataRow("३deg")]
    [DataRow("９０deg")]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    [DataRow("-Infinityrad")]
    [DataRow("1 2deg")]
    [DataRow("1\tdeg")]
    [DataRow("90 d")]
    public void Angle_Parse_RejectsMalformedTexts(string text)
    {
        Assert.Throws<FormatException>(() => Angle.Parse(text));
        Assert.IsFalse(Angle.TryParse(text, null, out Angle result));
        Assert.AreEqual(default, result);
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow("1pt", 1)]
    [DataRow("  1 %", 4)]
    [DataRow("+90", 0)]
    [DataRow(".5", 0)]
    [DataRow("5.", 1)]
    [DataRow("-.5", 1)]
    [DataRow("45.5 xyz", 5)]
    [DataRow("", 0)]
    [DataRow("-", 1)]
    public void Angle_Parse_ReportsThePositionOfTheOffendingCharacter(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Angle.Parse(text));

        StringAssert.Contains(exception.Message, "Angle");
        StringAssert.Contains(exception.Message, "at position " + position.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    public void Angle_Parse_AcceptsTheLimitsOfInt32UnitsAndRejectsTheValuesBeyond()
    {
        Assert.AreEqual(new Angle(int.MaxValue), Angle.Parse("35791.39412deg"));
        Assert.AreEqual(new Angle(int.MinValue), Angle.Parse("-35791.39413deg"));
        Assert.AreEqual(new Angle(int.MaxValue), Angle.Parse("35791.394116667"));
        Assert.AreEqual(new Angle(int.MaxValue), Angle.Parse("99.420539213 turn"));

        foreach (string text in new[]
        {
            "35791.39413deg",
            "-35791.39415deg",
            "35792deg",
            "99.43turn",
            "1000000000000000000000deg",
            "100000rad",
            "-100000rad",
            "1000000000000000000000000000000000000rad",
        })
        {
            Assert.IsFalse(Angle.TryParse(text, null, out Angle result), text);
            Assert.AreEqual(default, result, text);
            FormatException exception = Assert.Throws<FormatException>(() => Angle.Parse(text));
            StringAssert.Contains(exception.Message, "out of range");
        }
    }

    // ---- Ratio ----

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow("12.5%", 12_500)]
    [DataRow("100%", 100_000)]
    [DataRow("-3.333%", -3_333)]
    [DataRow("0%", 0)]
    [DataRow("-0%", 0)]
    [DataRow("+50%", 50_000)]
    [DataRow(".5%", 500)]
    [DataRow("50.%", 50_000)]
    [DataRow("150%", 150_000)]
    [DataRow("-25%", -25_000)]
    [DataRow("0.001%", 1)]
    [DataRow("0.75", 75_000)]
    [DataRow("0.125", 12_500)]
    [DataRow("1", 100_000)]
    [DataRow("0", 0)]
    [DataRow("-0.5", -50_000)]
    [DataRow("2", 200_000)]
    [DataRow("0.00001", 1)]
    [DataRow("  12.5%\r\n", 12_500)]
    public void Ratio_Parse_ReadsPercentsAndFractions(string text, int expectedUnits)
    {
        Assert.AreEqual(new Ratio(expectedUnits), Ratio.Parse(text));
        Assert.AreEqual(new Ratio(expectedUnits), Ratio.Parse(text, CultureInfo.InvariantCulture));
        Assert.AreEqual(new Ratio(expectedUnits), Ratio.Parse(text.AsSpan(), null));
        Assert.IsTrue(Ratio.TryParse(text, null, out Ratio result));
        Assert.AreEqual(new Ratio(expectedUnits), result);
        Assert.IsTrue(Ratio.TryParse(text.AsSpan(), null, out result));
        Assert.AreEqual(new Ratio(expectedUnits), result);
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow("0.0005%", 1)]
    [DataRow("-0.0005%", -1)]
    [DataRow("0.00049999%", 0)]
    [DataRow("0.0015%", 2)]
    [DataRow("0.000005", 1)]
    [DataRow("-0.000005", -1)]
    [DataRow("0.0000049999", 0)]
    [DataRow("12.3456%", 12_346)]
    public void Ratio_Parse_RoundsToTheNearestUnitTiesAwayFromZero(string text, int expectedUnits)
    {
        Assert.AreEqual(new Ratio(expectedUnits), Ratio.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow("")]
    [DataRow("%")]
    [DataRow("-%")]
    [DataRow("12.5 %")]
    [DataRow("12.5%%")]
    [DataRow("12.5pt")]
    [DataRow("12.5in")]
    [DataRow("12.5 percent")]
    [DataRow("1e2%")]
    [DataRow("1e-2")]
    [DataRow("1,5%")]
    [DataRow("٣%")]
    [DataRow("１００%")]
    [DataRow("1％")]                   // FULLWIDTH PERCENT SIGN
    [DataRow("1٪")]                   // ARABIC PERCENT SIGN
    [DataRow("NaN")]
    [DataRow("1/2")]
    [DataRow("%50")]
    public void Ratio_Parse_RejectsMalformedTexts(string text)
    {
        Assert.Throws<FormatException>(() => Ratio.Parse(text));
        Assert.IsFalse(Ratio.TryParse(text, null, out Ratio result));
        Assert.AreEqual(default, result);
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow("12 %", 2)]
    [DataRow("  12   %", 4)]
    [DataRow("12.5pt", 4)]
    [DataRow("+0.5", 0)]
    [DataRow(".5", 0)]
    [DataRow("5.", 1)]
    [DataRow("%", 0)]
    [DataRow("", 0)]
    public void Ratio_Parse_ReportsThePositionOfTheOffendingCharacter(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Ratio.Parse(text));

        StringAssert.Contains(exception.Message, "Ratio");
        StringAssert.Contains(exception.Message, "at position " + position.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    public void Ratio_Parse_AcceptsTheLimitsOfInt32UnitsAndRejectsTheValuesBeyond()
    {
        Assert.AreEqual(new Ratio(int.MaxValue), Ratio.Parse("2147483.647%"));
        Assert.AreEqual(new Ratio(int.MinValue), Ratio.Parse("-2147483.648%"));
        Assert.AreEqual(new Ratio(int.MaxValue), Ratio.Parse("21474.83647"));
        Assert.AreEqual(new Ratio(int.MinValue), Ratio.Parse("-21474.83648"));

        foreach (string text in new[]
        {
            "2147483.648%",
            "-2147483.649%",
            "21474.83648",
            "-21474.836485",
            "99999999999999999999999999999999999999999999%",
            "1000000000000",
        })
        {
            Assert.IsFalse(Ratio.TryParse(text, null, out Ratio result), text);
            Assert.AreEqual(default, result, text);
            FormatException exception = Assert.Throws<FormatException>(() => Ratio.Parse(text));
            StringAssert.Contains(exception.Message, "out of range");
        }
    }

    // ---- shared behavior ----

    [TestMethod]
    [Requirement("FR-CORE-010")]
    public void Parse_RejectsNullAndTryParseReturnsFalse()
    {
        Assert.Throws<ArgumentNullException>(() => Length.Parse((string)null!));
        Assert.Throws<ArgumentNullException>(() => Angle.Parse((string)null!));
        Assert.Throws<ArgumentNullException>(() => Ratio.Parse((string)null!, null));

        Assert.IsFalse(Length.TryParse((string?)null, null, out Length length));
        Assert.IsFalse(Angle.TryParse((string?)null, null, out Angle angle));
        Assert.IsFalse(Ratio.TryParse((string?)null, null, out Ratio ratio));
        Assert.AreEqual(default, length);
        Assert.AreEqual(default, angle);
        Assert.AreEqual(default, ratio);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void Parse_LimitsTheTextTo256CharactersAfterTrimming()
    {
        string zeros253 = new('0', 253);

        Assert.AreEqual(new Length(0), Length.Parse(zeros253 + "pt"));
        Assert.AreEqual(new Angle(0), Angle.Parse(zeros253 + "deg"));
        Assert.AreEqual(new Ratio(0), Ratio.Parse(zeros253 + "%"));
        Assert.AreEqual(new Length(5), Length.Parse(new string(' ', 100) + new string('0', 250) + "5" + new string(' ', 100)));

        string tooLong = new string('0', 255) + "pt";
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse(tooLong));
        StringAssert.Contains(exception.Message, "256 characters");
        StringAssert.Contains(exception.Message, "at position 256");
        Assert.IsFalse(Length.TryParse(tooLong, null, out _));
        Assert.IsFalse(Angle.TryParse(tooLong.Replace("pt", "deg", StringComparison.Ordinal), null, out _));
        Assert.IsFalse(Ratio.TryParse(new string('0', 300) + "%", null, out _));
        Assert.IsFalse(Length.TryParse("1." + new string('0', 1_000_000) + "pt", null, out _));
    }

    [TestMethod]
    [Requirement("FR-CORE-010")]
    public void Parse_MessagesQuoteAndTruncateTheText()
    {
        FormatException exception = Assert.Throws<FormatException>(() => Length.Parse("12xx"));
        StringAssert.Contains(exception.Message, "'12xx'");

        string longText = "1" + new string('x', 400);
        exception = Assert.Throws<FormatException>(() => Length.Parse(longText));
        StringAssert.Contains(exception.Message, "...");
        Assert.IsTrue(exception.Message.Length < 250, exception.Message);
    }

    // ---- round trips with the formatters ----

    [TestMethod]
    [Requirement("FR-CORE-007")]
    public void Length_FormattedTextParsesBackToTheSameValue()
    {
        string[] formats = ["", "G", "E", "pt", "in", "cm", "mm", "pc", "px"];

        foreach (long emu in SampleLengths())
        {
            var length = new Length(emu);
            foreach (string format in formats)
            {
                string text = length.ToString(format, null);

                Assert.AreEqual(length, Length.Parse(text), $"{emu} EMU as '{text}'");
                Assert.IsTrue(Length.TryParse(text.AsSpan(), null, out Length back), text);
                Assert.AreEqual(length, back, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    public void Length_ExplicitDecimalCountsParseBackToTheRoundedValue()
    {
        // "pt2" writes 12.34567pt (156,790 EMU is 12.345669...) as 12.35pt, which is 156,845 EMU.
        Assert.AreEqual(new Length(156_845), Length.Parse(new Length(156_790).ToString("pt2", null)));
        Assert.AreEqual(new Length(914_400), Length.Parse(new Length(914_400).ToString("in0", null)));
        Assert.AreEqual(new Length(0), Length.Parse(new Length(1).ToString("in2", null)));

        // Nine decimals always identify the value.
        foreach (long emu in SampleLengths())
        {
            string text = new Length(emu).ToString("pt9", null);

            Assert.AreEqual(new Length(emu), Length.Parse(text), text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    public void Angle_FormattedTextParsesBackToTheSameValue()
    {
        string[] formats = ["", "G", "deg5", "deg6", "deg7", "deg8", "deg9"];

        foreach (int units in SampleUnits())
        {
            var angle = new Angle(units);
            foreach (string format in formats)
            {
                string text = angle.ToString(format, null);

                Assert.AreEqual(angle, Angle.Parse(text), $"{units} units as '{text}'");
                Assert.IsTrue(Angle.TryParse(text.AsSpan(), null, out Angle back), text);
                Assert.AreEqual(angle, back, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    public void Ratio_FormattedTextParsesBackToTheSameValue()
    {
        string[] formats = ["", "G", "%3", "%4", "%5", "%6", "%7", "%8", "%9"];

        foreach (int units in SampleUnits())
        {
            var ratio = new Ratio(units);
            foreach (string format in formats)
            {
                string text = ratio.ToString(format, null);

                Assert.AreEqual(ratio, Ratio.Parse(text), $"{units} units as '{text}'");
                Assert.IsTrue(Ratio.TryParse(text.AsSpan(), null, out Ratio back), text);
                Assert.AreEqual(ratio, back, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    [Requirement("FR-CORE-045")]
    [Requirement("FR-CORE-063")]
    public void ParsedValuesRoundTripThroughTheGenericInterface()
    {
        Assert.AreEqual(new Length(158_750), ParseGeneric<Length>("12.5pt"));
        Assert.AreEqual(new Angle(2_730_000), ParseGeneric<Angle>("45.5deg"));
        Assert.AreEqual(new Ratio(12_500), ParseGeneric<Ratio>("12.5%"));

        Assert.IsTrue(TryParseGeneric("914400 EMU", out Length length));
        Assert.AreEqual(new Length(914_400), length);
        Assert.IsFalse(TryParseGeneric("nope", out length));
        Assert.IsFalse(TryParseGeneric<Angle>(null, out _));
        Assert.IsFalse(TryParseGeneric<Ratio>("1pt", out _));
        Assert.Throws<FormatException>(() => ParseGeneric<Angle>("1pt"));
    }

    // ---- culture independence ----

    [TestMethod]
    [Requirement("FR-CORE-010")]
    [Requirement("FR-CORE-045")]
    [Requirement("FR-CORE-063")]
    public void Parsing_IgnoresTheProviderAndTheCurrentCulture()
    {
        var hostile = new NumberFormatInfo
        {
            NegativeSign = "~",
            PositiveSign = "!",
            NumberDecimalSeparator = ",",
            NumberGroupSeparator = ".",
            PercentSymbol = "pct",
            PercentDecimalSeparator = ";",
            NativeDigits = ["٠", "١", "٢", "٣", "٤", "٥", "٦", "٧", "٨", "٩"],
            DigitSubstitution = DigitShapes.NativeNational,
        };
        var hostileCulture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostileCulture.NumberFormat = hostile;

        var providers = new List<IFormatProvider?> { null, hostile, hostileCulture, CultureInfo.InvariantCulture };
        foreach (string name in new[] { "tr-TR", "ar-SA", "fa-IR", "de-DE", "fr-FR", "hi-IN", "th-TH", "ja-JP" })
        {
            try
            {
                providers.Add(CultureInfo.GetCultureInfo(name));
            }
            catch (CultureNotFoundException)
            {
                // Invariant globalization has no culture data; the hostile clones above still run.
            }
        }

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            foreach (IFormatProvider? current in providers)
            {
                CultureInfo.CurrentCulture = current as CultureInfo ?? hostileCulture;

                foreach (IFormatProvider? provider in providers)
                {
                    Assert.AreEqual(new Length(-158_750), Length.Parse("-12.5pt", provider));
                    Assert.AreEqual(new Length(914_400), Length.Parse("914400 EMU", provider));
                    Assert.AreEqual(new Length(-158_750), Length.Parse("-12.5 PT"));
                    Assert.AreEqual(new Angle(-2_730_000), Angle.Parse("-45.5deg", provider));
                    Assert.AreEqual(new Angle(-2_730_000), Angle.Parse("-45.5 DEG"));
                    Assert.AreEqual(Angle.FromRadians(-1.5), Angle.Parse("-1.5rad", provider));
                    Assert.AreEqual(new Ratio(-12_500), Ratio.Parse("-12.5%", provider));
                    Assert.AreEqual(new Ratio(-12_500), Ratio.Parse("-0.125", provider));

                    Assert.IsFalse(Length.TryParse("12,5pt", provider, out _));
                    Assert.IsFalse(Length.TryParse("~12.5pt", provider, out _));
                    Assert.IsFalse(Length.TryParse("!12.5pt", provider, out _));
                    Assert.IsFalse(Length.TryParse("١٢pt", provider, out _));
                    Assert.IsFalse(Angle.TryParse("45,5deg", provider, out _));
                    Assert.IsFalse(Angle.TryParse("1,5rad", provider, out _));
                    Assert.IsFalse(Ratio.TryParse("12;5%", provider, out _));
                    Assert.IsFalse(Ratio.TryParse("12.5pct", provider, out _));
                    Assert.IsFalse(Length.TryParse("1 İN", provider, out _));
                }

                Assert.AreEqual(new Length(914_400), Length.Parse("1IN"));
                Assert.AreEqual(new Length(914_400), Length.Parse("1in"));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ---- allocation ----

    [TestMethod]
    [Requirement("FR-CORE-010")]
    public void TryParse_AllocatesNothing()
    {
        // Warm up so that JIT and static initialization are not measured.
        Exercise();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Exercise();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);

        static void Exercise()
        {
            _ = Length.TryParse("914400 EMU".AsSpan(), null, out _);
            _ = Length.TryParse("12.345669pt".AsSpan(), null, out _);
            _ = Length.TryParse(" -2.54 cm ".AsSpan(), null, out _);
            _ = Length.TryParse("9223372036854775808".AsSpan(), null, out _);
            _ = Length.TryParse("50%".AsSpan(), null, out _);
            _ = Length.TryParse("garbage".AsSpan(), null, out _);
            _ = Angle.TryParse("45.5deg".AsSpan(), null, out _);
            _ = Angle.TryParse("0.25 turn".AsSpan(), null, out _);
            _ = Angle.TryParse("1.5rad".AsSpan(), null, out _);
            _ = Angle.TryParse("1pt".AsSpan(), null, out _);
            _ = Ratio.TryParse("12.5%".AsSpan(), null, out _);
            _ = Ratio.TryParse("0.125".AsSpan(), null, out _);
            _ = Ratio.TryParse("12 %".AsSpan(), null, out _);
            _ = Length.TryParse("72pt", null, out _);
            _ = Length.TryParse((string?)null, null, out _);
        }
    }

    // ---- helpers ----

    private static T ParseGeneric<T>(string text)
        where T : ISpanParsable<T>
    {
        return T.Parse(text, CultureInfo.InvariantCulture);
    }

    private static bool TryParseGeneric<T>(string? text, out T result)
        where T : ISpanParsable<T>
    {
        return T.TryParse(text, CultureInfo.InvariantCulture, out result!);
    }

    private static List<long> SampleLengths()
    {
        var values = new List<long>(s_sampleLengths);
        var random = new Random(20_260_511);
        long[] limits = [10, 1_000, 1_000_000, 1_000_000_000, 1_000_000_000_000, 1_000_000_000_000_000, long.MaxValue];
        for (int i = 0; i < 3_000; i++)
        {
            long limit = limits[i % limits.Length];
            values.Add(random.NextInt64(-limit, limit));
        }

        return values;
    }

    private static List<int> SampleUnits()
    {
        var values = new List<int>(s_sampleUnits);
        var random = new Random(20_260_512);
        int[] limits = [10, 1_000, 1_000_000, 100_000_000, int.MaxValue];
        for (int i = 0; i < 3_000; i++)
        {
            int limit = limits[i % limits.Length];
            values.Add(random.Next(-limit, limit));
        }

        return values;
    }
}
