// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of the number-format code parser (T16.24.01, FR-CHM-360, FR-CHM-361, FR-CHM-909): tokens, replacements, every
/// invalid case, classification and the cache. <see cref="Dump(NumberFormatSection)"/> writes a section as one line:
/// <c>"text"</c> literal; <c>0I</c> a digit placeholder with its part (I integer, F fraction, N numerator, D denominator,
/// X exponent); <c>.</c> decimal point; <c>,g</c> grouping; <c>,s</c> scaling; <c>/</c> or <c>/8</c> fraction bar;
/// <c>Y4</c>, <c>Mo2</c> (month), <c>Mi2</c> (minute), <c>D2</c>, <c>H2</c>, <c>S2</c> date parts and their letter counts;
/// <c>FS3</c> fractional seconds; <c>[h]</c> elapsed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize] // The cache tests count entries of the process-wide cache.
public sealed class NumberFormatParserTests
{
    // ---- Literals, escapes, fills ----

    [TestMethod]
    [Requirement("FR-CHM-361")]
    [DataRow("\"abc\"", "\"abc\"")]
    [DataRow("\"a;b[c\"", "\"a;b[c\"")]
    [DataRow("\\x\\\"", "\"x\"\"")]
    [DataRow("\\;", "\";\"")]
    [DataRow("_)", "\" \"")]
    [DataRow("_;", "\" \"")]
    [DataRow("*x", "*x")]
    [DataRow("*;", "*;")]
    [DataRow("0*-0", "0I *- 0I")]
    [DataRow("$-+():!^&'~{}<>= ", "\"$-+():!^&'~{}<>= \"")]
    [DataRow("€£ä", "\"€£ä\"")]
    [DataRow("0 x", "0I \" x\"")]
    [DataRow("0 kb", "0I \" kb\"")]
    [DataRow("w", "\"w\"")]
    [DataRow("aa", "\"aa\"")]
    [DataRow("\"a\"\"b\"", "\"ab\"")]
    [DataRow("\\", "")]
    [DataRow("_", "\" \"")]
    public void Parse_LiteralsEscapesAndFills_GiveTheExpectedTokens(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    [TestMethod]
    [Requirement("FR-CHM-361")]
    public void Parse_FillEmitsNothingButKeepsItsCharacter()
    {
        NumberFormatSection section = NumberFormatCode.Parse("_($* #,##0_)").Sections[0];

        Assert.AreEqual("\" $\" *_ #I ,g #I #I 0I \" \"", Dump(section));
    }

    // ---- Placeholders, decimal point, grouping, scaling, percent ----

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [DataRow("0", "0I")]
    [DataRow("0.00", "0I . 0F 0F")]
    [DataRow("#.##", "#I . #F #F")]
    [DataRow("?.?", "?I . ?F")]
    [DataRow(".00", ". 0F 0F")]
    [DataRow("#.", "#I .")]
    [DataRow("0.0.0", "0I . 0F \".\" 0F")]
    [DataRow("000-00-0000", "0I 0I 0I \"-\" 0I 0I \"-\" 0I 0I 0I 0I")]
    [DataRow("#,##0", "#I ,g #I #I 0I")]
    [DataRow("#,##0.00", "#I ,g #I #I 0I . 0F 0F")]
    [DataRow("#,##0,", "#I ,g #I #I 0I ,s")]
    [DataRow("0.0,,\"M\"", "0I . 0F ,s ,s \"M\"")]
    [DataRow("0,.0", "0I ,s . 0F")]
    [DataRow("0.,", "0I . ,s")]
    [DataRow(",0", "\",\" 0I")]
    [DataRow("0.0,0", "0I . 0F \",\" 0F")]
    [DataRow("0%", "0I %")]
    [DataRow("0.00%", "0I . 0F 0F %")]
    [DataRow("%0%", "% 0I %")]
    [DataRow("\"x,\"0", "\"x,\" 0I")]
    public void Parse_DigitPlaceholders_AssignPartsAndResolveCommas(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    public void Parse_NumericSection_SummarizesGroupingScalingAndPercent()
    {
        NumberFormatSection section = NumberFormatCode.Parse("#,##0.00,,%").Sections[0];

        Assert.IsTrue(section.HasDecimalPoint);
        Assert.IsTrue(section.HasGrouping);
        Assert.AreEqual(2, section.ScalingCount);
        Assert.AreEqual(1, section.PercentCount);
        Assert.IsTrue(section.IsPercent);
        Assert.IsFalse(section.IsDateTime);
        Assert.AreEqual(NumberFormatSectionKind.Numeric, section.Kind);
    }

    // ---- Scientific notation ----

    [TestMethod]
    [Requirement("FR-CHM-363")]
    [DataRow("0.00E+00", "0I . 0F 0F E+ 0X 0X")]
    [DataRow("0.0E-0", "0I . 0F E- 0X")]
    [DataRow("##0.0e+0", "#I #I 0I . 0F e+ 0X")]
    [DataRow("0.00E+0#", "0I . 0F 0F E+ 0X #X")]
    [DataRow("#,##0E+0", "#I ,g #I #I 0I E+ 0X")]
    [DataRow("0E+0,", "0I E+ 0X \",\"")]
    public void Parse_ScientificNotation_GivesExponentDigits(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
        Assert.AreEqual(NumberFormatSectionKind.Scientific, parsed.Sections[0].Kind);
    }

    // ---- Fractions ----

    [TestMethod]
    [Requirement("FR-CHM-364")]
    [DataRow("# ?/?", "#I \" \" ?N / ?D")]
    [DataRow("# ??/??", "#I \" \" ?N ?N / ?D ?D")]
    [DataRow("?/???", "?N / ?D ?D ?D")]
    [DataRow("# ?/8", "#I \" \" ?N /8")]
    [DataRow("?/100", "?N /100")]
    [DataRow("# ?/16", "#I \" \" ?N /16")]
    [DataRow("#,##0 ?/?", "#I ,g #I #I 0I \" \" ?N / ?D")]
    [DataRow("00/00", "0N 0N / 0D 0D")]
    [DataRow("0/0", "0N / 0D")]
    [DataRow("# ?/10", "#I \" \" ?N /10")]
    public void Parse_FractionCodes_SplitWholeNumeratorAndDenominator(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
        Assert.AreEqual(NumberFormatSectionKind.Fraction, parsed.Sections[0].Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-361")]
    [DataRow("0/", "0I \"/\"")]
    [DataRow("/0", "\"/\" 0I")]
    [DataRow("\"x\"/0", "\"x/\" 0I")]
    [DataRow("0.0/0", "0I . 0F \"/\" 0F")]
    [DataRow("0/ 0", "0I \"/ \" 0I")]
    [DataRow("@/@", "@ \"/\" @")]
    [DataRow("a/b", "\"a/b\"")]
    public void Parse_SlashOutsideDigitPlaceholders_IsALiteral(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    // ---- Text, General ----

    [TestMethod]
    [Requirement("FR-CHM-361")]
    [DataRow("@", "@")]
    [DataRow("\"x\"@", "\"x\" @")]
    [DataRow("_(@_)", "\" \" @ \" \"")]
    [DataRow("@\" \"@", "@ \" \" @")]
    [DataRow("General", "General")]
    [DataRow("GENERAL", "General")]
    [DataRow("general", "General")]
    [DataRow("General\" units\"", "General \" units\"")]
    [DataRow("0 General", "0I \" \" General")]
    public void Parse_TextAndGeneralTokens_AreRecognized(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    // ---- Colors and conditions ----

    [TestMethod]
    [Requirement("FR-CHM-361")]
    [DataRow("[Black]0", 1)]
    [DataRow("[White]0", 2)]
    [DataRow("[Red]0", 3)]
    [DataRow("[Green]0", 4)]
    [DataRow("[Blue]0", 5)]
    [DataRow("[Yellow]0", 6)]
    [DataRow("[Magenta]0", 7)]
    [DataRow("[Cyan]0", 8)]
    [DataRow("[RED]0", 3)]
    [DataRow("[red]0", 3)]
    [DataRow("0[Blue]", 5)]
    [DataRow("[Color1]0", 1)]
    [DataRow("[Color10]0", 10)]
    [DataRow("[COLOR56]0", 56)]
    [DataRow("[Color 12]0", 12)]
    [DataRow("[Color05]0", 5)]
    [DataRow("[Red][Blue]0", 3)]
    public void Parse_ColorTokens_SetThePaletteNumber(string code, int expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, parsed.Sections[0].ColorNumber);
        Assert.AreEqual("0I", Dump(parsed.Sections[0]));
    }

    [TestMethod]
    [Requirement("FR-CHM-361")]
    public void Parse_SectionWithoutColor_HasNoColorNumber()
    {
        Assert.IsNull(NumberFormatCode.Parse("0").Sections[0].ColorNumber);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    [DataRow("[=0]0", "Equal", 0d)]
    [DataRow("[<>5]0", "NotEqual", 5d)]
    [DataRow("[<5]0", "Less", 5d)]
    [DataRow("[<=-1]0", "LessOrEqual", -1d)]
    [DataRow("[>100]0", "Greater", 100d)]
    [DataRow("[>=1.5]0", "GreaterOrEqual", 1.5d)]
    [DataRow("[>=1.5e2]0", "GreaterOrEqual", 150d)]
    [DataRow("[> 100 ]0", "Greater", 100d)]
    [DataRow("[>+7]0", "Greater", 7d)]
    [DataRow("[>.5]0", "Greater", 0.5d)]
    public void Parse_Condition_GivesOperatorAndOperand(string code, string op, double operand)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        NumberFormatSection section = parsed.Sections[0];
        Assert.IsTrue(section.HasCondition);
        var expected = new NumberFormatCondition(Enum.Parse<NumberFormatConditionOperator>(op), operand);
        Assert.AreEqual(expected, section.Condition!.Value);
        Assert.IsTrue(parsed.HasConditions);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Condition_Matches_ComparesTheUnroundedValue()
    {
        Assert.IsTrue(new NumberFormatCondition(NumberFormatConditionOperator.Greater, 100).Matches(100.0000001));
        Assert.IsFalse(new NumberFormatCondition(NumberFormatConditionOperator.Greater, 100).Matches(100));
        Assert.IsTrue(new NumberFormatCondition(NumberFormatConditionOperator.GreaterOrEqual, 100).Matches(100));
        Assert.IsTrue(new NumberFormatCondition(NumberFormatConditionOperator.Less, 0).Matches(-0.0001));
        Assert.IsTrue(new NumberFormatCondition(NumberFormatConditionOperator.LessOrEqual, 0).Matches(0));
        Assert.IsTrue(new NumberFormatCondition(NumberFormatConditionOperator.Equal, 0).Matches(-0.0));
        Assert.IsTrue(new NumberFormatCondition(NumberFormatConditionOperator.NotEqual, 5).Matches(4));
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_ThreeSectionsWithConditions_KeepsFirstTwoAndIgnoresTheThird()
    {
        var parsed = NumberFormatCode.Parse("[>100]0.0;[<=-1]0;[>5]0.00");

        Assert.IsEmpty(parsed.Errors);
        Assert.HasCount(3, parsed.Sections);
        Assert.IsTrue(parsed.Sections[0].HasCondition);
        Assert.IsTrue(parsed.Sections[1].HasCondition);
        Assert.IsFalse(parsed.Sections[2].HasCondition);
        Assert.AreEqual("0I . 0F 0F", Dump(parsed.Sections[2]));
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_ColorAndConditionInOneSection_KeepsBoth()
    {
        NumberFormatSection section = NumberFormatCode.Parse("[Red][<0]0").Sections[0];

        Assert.AreEqual(3, section.ColorNumber);
        Assert.IsTrue(section.HasCondition);
    }

    // ---- Locale tags and replacements ----

    [TestMethod]
    [Requirement("FR-CHM-361")]
    [DataRow("[$€-407]#,##0", "L(€|407) #I ,g #I #I 0I")]
    [DataRow("[$$-409]0", "L($|409) 0I")]
    [DataRow("[$-409]0", "L(|409) 0I")]
    [DataRow("[$€]0", "L(€|-1) 0I")]
    [DataRow("[$USD]0", "L(USD|-1) 0I")]
    [DataRow("[$kr-sv]0", "L(kr-sv|-1) 0I")]
    [DataRow("[$-F800]", "L(|F800|D)")]
    [DataRow("[$-f400]", "L(|F400|T)")]
    [DataRow("[$-x-sysdate]", "L(|-1|D)")]
    [DataRow("[$-X-SYSTIME]", "L(|-1|T)")]
    [DataRow("[$-1000409]0", "L(|1000409) 0I")]
    public void Parse_LocaleTags_KeepSymbolAndLcid(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    [TestMethod]
    [Requirement("FR-CHM-361")]
    public void Parse_SystemDateAndTimeTags_MarkTheSectionAsDateTime()
    {
        Assert.IsTrue(NumberFormatCode.Parse("[$-F800]").IsDateTime);
        Assert.IsTrue(NumberFormatCode.Parse("[$-F400]").IsDateTime);
        Assert.IsTrue(NumberFormatCode.Parse("[$-x-sysdate]").IsDateTime);
        Assert.IsFalse(NumberFormatCode.Parse("[$-409]0").IsDateTime);
    }

    [TestMethod]
    [Requirement("FR-CHM-361")]
    [DataRow("[DBNum1]0", "~ 0I")]
    [DataRow("[DBNum4]0", "~ 0I")]
    [DataRow("[dbnum2][$-804]0", "~ L(|804) 0I")]
    [DataRow("[NatNum1]0", "~ 0I")]
    [DataRow("[NatNum12]0", "~ 0I")]
    [DataRow("B1yyyy", "~ Y4")]
    [DataRow("b2d", "~ D1")]
    [DataRow("b3", "\"b3\"")]
    [DataRow("gg", "Era")]
    [DataRow("yyyy ggg", "Y4 \" \" Era")]
    [DataRow("e", "Y4")]
    [DataRow("ee", "Y4")]
    [DataRow("EE", "Y4")]
    [DataRow("aaa", "D3")]
    [DataRow("aaaa", "D4")]
    [DataRow("aaaaa", "D4")]
    public void Parse_UnsupportedTokens_AreReplacedByTheirEquivalents(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    // ---- Dates and times ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow("yyyy-mm-dd", "Y4 \"-\" Mo2 \"-\" D2")]
    [DataRow("y", "Y1")]
    [DataRow("yy", "Y2")]
    [DataRow("yyy", "Y3")]
    [DataRow("YYYY", "Y4")]
    [DataRow("m/d/yyyy", "Mo1 \"/\" D1 \"/\" Y4")]
    [DataRow("d-mmm-yy", "D1 \"-\" Mo3 \"-\" Y2")]
    [DataRow("mmmm", "Mo4")]
    [DataRow("mmmmm", "Mo5")]
    [DataRow("mmmmmm", "Mo6")]
    [DataRow("m", "Mo1")]
    [DataRow("mm", "Mo2")]
    [DataRow("ddd", "D3")]
    [DataRow("dddd", "D4")]
    [DataRow("h:mm", "H1 \":\" Mi2")]
    [DataRow("hh:mm:ss", "H2 \":\" Mi2 \":\" S2")]
    [DataRow("mm:ss", "Mi2 \":\" S2")]
    [DataRow("m:s", "Mi1 \":\" S1")]
    [DataRow("h:m", "H1 \":\" Mi1")]
    [DataRow("h mm", "H1 \" \" Mi2")]
    [DataRow("yyyy m d", "Y4 \" \" Mo1 \" \" D1")]
    [DataRow("h d m", "H1 \" \" D1 \" \" Mo1")]
    [DataRow("mmm h", "Mo3 \" \" H1")]
    [DataRow("mmm:ss", "Mo3 \":\" S2")]
    [DataRow("yyyy-mm-dd hh:mm:ss", "Y4 \"-\" Mo2 \"-\" D2 \" \" H2 \":\" Mi2 \":\" S2")]
    [DataRow("yyyy-mm-dd\\Thh:mm", "Y4 \"-\" Mo2 \"-\" D2 \"T\" H2 \":\" Mi2")]
    [DataRow("h:mm AM/PM", "H1 \":\" Mi2 \" \" AM/PM")]
    [DataRow("h:mm am/pm", "H1 \":\" Mi2 \" \" am/pm")]
    [DataRow("h:mm A/P", "H1 \":\" Mi2 \" \" A/P")]
    [DataRow("h:mm a/p", "H1 \":\" Mi2 \" \" a/p")]
    [DataRow("h:mm:ss.0", "H1 \":\" Mi2 \":\" S2 FS1")]
    [DataRow("mm:ss.00", "Mi2 \":\" S2 FS2")]
    [DataRow("ss.000", "S2 FS3")]
    [DataRow("[h]:mm:ss", "[h]1 \":\" Mi2 \":\" S2")]
    [DataRow("[hh]:mm", "[h]2 \":\" Mi2")]
    [DataRow("[mm]:ss", "[m]2 \":\" S2")]
    [DataRow("[m]", "[m]1")]
    [DataRow("[s].00", "[s]1 FS2")]
    [DataRow("[H]:MM", "[h]1 \":\" Mi2")]
    [DataRow("[ss]", "[s]2")]
    [DataRow("h:mm:ss\\ AM/PM", "H1 \":\" Mi2 \":\" S2 \" \" AM/PM")]
    public void Parse_DateAndTimeTokens_ResolveMinutesAndFractionalSeconds(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
        Assert.IsTrue(parsed.IsDateTime);
        Assert.AreEqual(NumberFormatSectionKind.DateTime, parsed.Sections[0].Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow("yyyy#", "Y4 \"#\"")]
    [DataRow("0 yyyy", "\"0 \" Y4")]
    [DataRow("yyyy.0", "Y4 \".0\"")]
    [DataRow("d.m.yyyy", "D1 \".\" Mo1 \".\" Y4")]
    [DataRow("d,m", "D1 \",\" Mo1")]
    [DataRow("h:mm.00", "H1 \":\" Mi2 \".00\"")]
    [DataRow("dd/mm", "D2 \"/\" Mo2")]
    [DataRow("yyyy5", "Y4 \"5\"")]
    public void Parse_PlaceholdersInDateSection_AreLiteralsExceptFractionalSeconds(string code, string expected)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
        Assert.AreEqual(expected, Dump(parsed.Sections[0]));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void Parse_TwelveHourDesignator_IsFlagged()
    {
        Assert.IsTrue(NumberFormatCode.Parse("h AM/PM").Sections[0].Has12HourDesignator);
        Assert.IsTrue(NumberFormatCode.Parse("h a/p").Sections[0].Has12HourDesignator);
        Assert.IsFalse(NumberFormatCode.Parse("h:mm").Sections[0].Has12HourDesignator);
    }

    // ---- Invalid codes ----

    [TestMethod]
    [Requirement("FR-CHM-360")]
    [Requirement("FR-CHM-909")]
    [DataRow("0;0;0;0;0", "four sections")]
    [DataRow("0;0;0;0;", "four sections")]
    [DataRow(";;;;", "four sections")]
    [DataRow("\"abc", "quote")]
    [DataRow("0\"", "quote")]
    [DataRow("[Red", "bracket")]
    [DataRow("0[", "bracket")]
    [DataRow("[Reed]0", "[Reed]")]
    [DataRow("[]0", "[]")]
    [DataRow("[Color0]0", "[Color0]")]
    [DataRow("[Color57]0", "[Color57]")]
    [DataRow("[Color]0", "[Color]")]
    [DataRow("[DBNum5]0", "[DBNum5]")]
    [DataRow("[DBNum]0", "[DBNum]")]
    [DataRow("[NatNum]0", "[NatNum]")]
    [DataRow("[NatNum123]0", "[NatNum123]")]
    [DataRow("[hm]", "[hm]")]
    [DataRow("[x]", "[x]")]
    [DataRow("[>]0", "condition")]
    [DataRow("[>abc]0", "condition")]
    [DataRow("[>Infinity]0", "condition")]
    [DataRow("[<=NaN]0", "condition")]
    [DataRow("[=1,5]0", "condition")]
    [DataRow("0;0;0;[>1]@", "condition")]
    [DataRow("0;0;0;[=1]0", "condition")]
    [DataRow("0@", "'@'")]
    [DataRow("@0", "'@'")]
    [DataRow("@ yyyy", "'@'")]
    [DataRow("@;0@", "'@'")]
    [DataRow("0.0E+", "exponent")]
    [DataRow("0.0E-", "exponent")]
    [DataRow("0.0e+ 0", "exponent")]
    [DataRow("0.0E+\"x\"", "exponent")]
    public void Parse_InvalidCode_FormatsAsGeneralWithErrors(string code, string reason)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsNotEmpty(parsed.Errors);
        Assert.IsTrue(
            parsed.Errors.Any(e => e.Contains(reason, StringComparison.Ordinal)),
            "Errors: " + string.Join(" | ", parsed.Errors));
        Assert.IsTrue(parsed.IsGeneral);
        Assert.IsFalse(parsed.IsDateTime);
        Assert.IsFalse(parsed.IsPercent);
        Assert.IsFalse(parsed.IsText);
        Assert.AreEqual(code, parsed.Text);
        Assert.HasCount(1, parsed.Sections);
        Assert.AreEqual("General", Dump(parsed.Sections[0]));
        Assert.IsFalse(parsed.HasConditions);
    }

    [TestMethod]
    [Requirement("FR-CHM-909")]
    public void Parse_CodeOf255Characters_IsValidAndOf256IsNot()
    {
        string at255 = new('0', 255);
        string at256 = new('0', 256);

        var valid = NumberFormatCode.Parse(at255);
        var tooLong = NumberFormatCode.Parse(at256);

        Assert.IsEmpty(valid.Errors);
        Assert.IsFalse(valid.IsGeneral);
        Assert.IsNotEmpty(tooLong.Errors);
        Assert.IsTrue(tooLong.IsGeneral);
        Assert.AreEqual(at256, tooLong.Text);
        StringAssert.Contains(tooLong.Errors[0], "255");
    }

    [TestMethod]
    [Requirement("FR-CHM-909")]
    public void Parse_FourSections_AreValidAndFiveAreNot()
    {
        var four = NumberFormatCode.Parse("0;-0;0;@");
        var five = NumberFormatCode.Parse("0;-0;0;@;0");

        Assert.IsEmpty(four.Errors);
        Assert.HasCount(4, four.Sections);
        Assert.IsNotEmpty(five.Errors);
        Assert.HasCount(1, five.Sections);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_SeparatorsInsideQuotesBracketsAndEscapes_DoNotSplit()
    {
        Assert.HasCount(1, NumberFormatCode.Parse("\"a;b\"0").Sections);
        Assert.HasCount(1, NumberFormatCode.Parse("0\\;0").Sections);
        Assert.HasCount(1, NumberFormatCode.Parse("0_;0").Sections);
        Assert.HasCount(1, NumberFormatCode.Parse("0*;0").Sections);
        Assert.HasCount(1, NumberFormatCode.Parse("[$;-409]0").Sections);
        Assert.HasCount(2, NumberFormatCode.Parse("0;\"x\"").Sections);
        Assert.HasCount(2, NumberFormatCode.Parse("0\\\\;0").Sections);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_EmptySections_AreValid()
    {
        var hideZero = NumberFormatCode.Parse("0;-0;;@");
        var hideAll = NumberFormatCode.Parse(";;;");

        Assert.IsEmpty(hideZero.Errors);
        Assert.HasCount(4, hideZero.Sections);
        Assert.AreEqual(string.Empty, hideZero.Sections[2].Text);
        Assert.AreEqual(string.Empty, Dump(hideZero.Sections[2]));
        Assert.IsEmpty(hideAll.Errors);
        Assert.HasCount(4, hideAll.Sections);
        Assert.IsFalse(hideAll.IsGeneral);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_NullAndEmpty_AreGeneralWithoutErrors()
    {
        var empty = NumberFormatCode.Parse(string.Empty);
        var none = NumberFormatCode.Parse(null!);

        Assert.IsEmpty(empty.Errors);
        Assert.IsTrue(empty.IsGeneral);
        Assert.AreEqual(string.Empty, empty.Text);
        Assert.IsEmpty(none.Errors);
        Assert.IsTrue(none.IsGeneral);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_ManyErrors_ReportsEachSectionsProblem()
    {
        var parsed = NumberFormatCode.Parse("[Reed]0;0@;[x]");

        Assert.IsGreaterThanOrEqualTo(3, parsed.Errors.Count);
        StringAssert.StartsWith(parsed.Errors[0], "Section 1");
        StringAssert.StartsWith(parsed.Errors[1], "Section 2");
        StringAssert.StartsWith(parsed.Errors[2], "Section 3");
    }

    // ---- Classification (section 6.13.2) ----

    [TestMethod]
    [Requirement("FR-CHM-360")]
    [DataRow("General", true)]
    [DataRow("GENERAL", true)]
    [DataRow("general", true)]
    [DataRow("", true)]
    [DataRow("General;General", false)]
    [DataRow("[Red]General", false)]
    [DataRow("General\"x\"", false)]
    [DataRow("0", false)]
    [DataRow("@", false)]
    [DataRow("0;0;0;0;0", true)]
    public void IsGeneral_FollowsTheSpec(string code, bool expected)
    {
        Assert.AreEqual(expected, NumberFormatCode.Parse(code).IsGeneral);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void General_IsTheGeneralCodeWithoutErrors()
    {
        NumberFormatCode general = NumberFormatCode.General;

        Assert.AreEqual("General", general.Text);
        Assert.IsTrue(general.IsGeneral);
        Assert.IsEmpty(general.Errors);
        Assert.HasCount(1, general.Sections);
        Assert.AreSame(general, NumberFormatCode.General);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    [DataRow("yyyy-mm-dd", true)]
    [DataRow("h:mm", true)]
    [DataRow("[h]:mm", true)]
    [DataRow("AM/PM", true)]
    [DataRow("[$-F800]", true)]
    [DataRow("0.00", false)]
    [DataRow("@", false)]
    [DataRow("General", false)]
    [DataRow("0;yyyy", false)]
    [DataRow("yyyy;0", true)]
    [DataRow("\"yyyy\"", false)]
    [DataRow("\\y\\y", false)]
    [DataRow("[Red]d", true)]
    public void IsDateTime_UsesTheFirstSection(string code, bool expected)
    {
        Assert.AreEqual(expected, NumberFormatCode.Parse(code).IsDateTime);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    [DataRow("0%", true)]
    [DataRow("0.00%", true)]
    [DataRow("%", true)]
    [DataRow("0", false)]
    [DataRow("0;0%", false)]
    [DataRow("0%;0", true)]
    [DataRow("0\"%\"", false)]
    [DataRow("0\\%", false)]
    public void IsPercent_UsesTheFirstSection(string code, bool expected)
    {
        Assert.AreEqual(expected, NumberFormatCode.Parse(code).IsPercent);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    [DataRow("@", true)]
    [DataRow("\"x\"@", true)]
    [DataRow("_(@_)", true)]
    [DataRow("[Red]@", true)]
    [DataRow("0;@", false)]
    [DataRow("@;@", false)]
    [DataRow("0", false)]
    [DataRow("General", false)]
    [DataRow("0@", false)]
    public void IsText_NeedsOneSectionWithAtAndNoDigits(string code, bool expected)
    {
        Assert.AreEqual(expected, NumberFormatCode.Parse(code).IsText);
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    public void TextSection_IsTheFourthSectionOrTheOnlyTextSection()
    {
        Assert.IsNull(NumberFormatCode.Parse("0;0").TextSection);
        Assert.IsNull(NumberFormatCode.Parse("0;0;0").TextSection);
        Assert.AreEqual("@", NumberFormatCode.Parse("0;0;0;@").TextSection?.Text);
        Assert.AreEqual("\"x\"@", NumberFormatCode.Parse("\"x\"@").TextSection?.Text);
        Assert.IsNull(NumberFormatCode.Parse("0").TextSection);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Sections_ListTheParsedSectionsInOrderWithTheirText()
    {
        var parsed = NumberFormatCode.Parse("#,##0_);[Red](#,##0);\"zero\";@_)");

        Assert.AreEqual("#,##0_);[Red](#,##0);\"zero\";@_)", parsed.Text);
        Assert.HasCount(4, parsed.Sections);
        Assert.AreEqual("#,##0_)", parsed.Sections[0].Text);
        Assert.AreEqual("[Red](#,##0)", parsed.Sections[1].Text);
        Assert.AreEqual("\"zero\"", parsed.Sections[2].Text);
        Assert.AreEqual("@_)", parsed.Sections[3].Text);
        Assert.AreEqual(3, parsed.Sections[1].ColorNumber);
        Assert.AreEqual("\"(\" #I ,g #I #I 0I \")\"", Dump(parsed.Sections[1]));
        Assert.AreEqual("\"zero\"", Dump(parsed.Sections[2]));
        Assert.AreEqual("@ \" \"", Dump(parsed.Sections[3]));
        Assert.AreEqual("#,##0_);[Red](#,##0);\"zero\";@_)", parsed.ToString());
    }

    // ---- Built-in codes (section 6.13.11) all parse ----

    [TestMethod]
    [Requirement("FR-CHM-368")]
    [DataRow("General")]
    [DataRow("0")]
    [DataRow("0.00")]
    [DataRow("#,##0")]
    [DataRow("#,##0.00")]
    [DataRow("$#,##0_);($#,##0)")]
    [DataRow("$#,##0_);[Red]($#,##0)")]
    [DataRow("$#,##0.00_);($#,##0.00)")]
    [DataRow("$#,##0.00_);[Red]($#,##0.00)")]
    [DataRow("0%")]
    [DataRow("0.00%")]
    [DataRow("0.00E+00")]
    [DataRow("# ?/?")]
    [DataRow("# ??/??")]
    [DataRow("m/d/yyyy")]
    [DataRow("d-mmm-yy")]
    [DataRow("d-mmm")]
    [DataRow("mmm-yy")]
    [DataRow("h:mm AM/PM")]
    [DataRow("h:mm:ss AM/PM")]
    [DataRow("h:mm")]
    [DataRow("h:mm:ss")]
    [DataRow("m/d/yyyy h:mm")]
    [DataRow("#,##0_);(#,##0)")]
    [DataRow("#,##0_);[Red](#,##0)")]
    [DataRow("#,##0.00_);(#,##0.00)")]
    [DataRow("#,##0.00_);[Red](#,##0.00)")]
    [DataRow("_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)")]
    [DataRow("_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)")]
    [DataRow("_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)")]
    [DataRow("_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)")]
    [DataRow("mm:ss")]
    [DataRow("[h]:mm:ss")]
    [DataRow("mm:ss.0")]
    [DataRow("##0.0E+0")]
    [DataRow("@")]
    [DataRow("mm-dd-yy")]
    [DataRow("m/d/yy h:mm")]
    [DataRow("#,##0 ;(#,##0)")]
    [DataRow("dddd, mmmm d, yyyy")]
    [DataRow("h:mm:ss AM/PM;@")]
    public void Parse_BuiltInCodes_AreValid(string code)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsEmpty(parsed.Errors);
    }

    [TestMethod]
    [Requirement("FR-CHM-361")]
    public void Parse_AccountingCode_KeepsFillCharactersAndPaddingSpaces()
    {
        var parsed = NumberFormatCode.Parse("_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)");

        Assert.HasCount(4, parsed.Sections);
        Assert.AreEqual("\" $\" *_ #I ,g #I #I 0I . 0F 0F \" \"", Dump(parsed.Sections[0]));
        Assert.AreEqual("\" $\" *_ \"(\" #I ,g #I #I 0I . 0F 0F \")\"", Dump(parsed.Sections[1]));
        Assert.AreEqual("\" $\" *_ \"-\" ?I ?I \" \"", Dump(parsed.Sections[2]));
        Assert.AreEqual("\" \" @ \" \"", Dump(parsed.Sections[3]));
        Assert.IsFalse(parsed.IsText);
    }

    // ---- Cache and concurrency (FR-CHM-360) ----

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_SameText_ReturnsTheCachedInstance()
    {
        var first = NumberFormatCode.Parse("0.000\"cache-test\"");
        var second = NumberFormatCode.Parse("0.000\"cache-test\"");

        Assert.AreSame(first, second);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_CaseDifferentText_IsADifferentCodeWithItsOwnText()
    {
        var lower = NumberFormatCode.Parse("general");
        var upper = NumberFormatCode.Parse("GENERAL");

        Assert.AreEqual("general", lower.Text);
        Assert.AreEqual("GENERAL", upper.Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_ManyDistinctCodes_KeepsTheCacheBounded()
    {
        for (int i = 0; i < NumberFormatParser.MaxCacheEntries * 3; i++)
        {
            var code = NumberFormatCode.Parse("0\"bounded-" + i.ToString(CultureInfo.InvariantCulture) + "\"");
            Assert.IsEmpty(code.Errors);
        }

        Assert.IsLessThanOrEqualTo(NumberFormatParser.MaxCacheEntries, NumberFormatParser.CacheCount);
    }

    [TestMethod]
    [Requirement("FR-CHM-909")]
    public void Parse_TooLongCodes_AreNotCached()
    {
        int before = NumberFormatParser.CacheCount;
        for (int i = 0; i < 50; i++)
        {
            NumberFormatCode.Parse(new string('0', 256 + i));
        }

        Assert.IsLessThanOrEqualTo(before, NumberFormatParser.CacheCount);
    }

    [TestMethod]
    [Requirement("FR-CHM-360")]
    public void Parse_ConcurrentUse_GivesTheSameResultsAsSequentialUse()
    {
        string[] codes =
        [
            "#,##0.00",
            "0.0%",
            "[Red]#,##0;[Blue]-#,##0",
            "yyyy-mm-dd hh:mm:ss",
            "# ?/?",
            "0.00E+00",
            "@",
            "[>100]0;[<0]-0;0.0",
            "0;0;0;0;0",
            "\"x",
        ];
        string[] expected = new string[codes.Length];
        for (int i = 0; i < codes.Length; i++)
        {
            expected[i] = Summarize(NumberFormatCode.Parse(codes[i]));
        }

        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 4000, n =>
        {
            int k = n % codes.Length;

            // A fresh code now and then drives the cache through insertions while the others read it.
            var extra = NumberFormatCode.Parse("0\"parallel-" + (n % 97).ToString(CultureInfo.InvariantCulture) + "\"");
            var parsed = NumberFormatCode.Parse(codes[k]);
            string actual = Summarize(parsed);
            if (actual != expected[k] || extra.Errors.Count != 0)
            {
                failures.Add(codes[k] + " => " + actual);
            }
        });

        Assert.IsEmpty(failures);
    }

    // ---- Hostile input ----

    [TestMethod]
    [Requirement("FR-CHM-909")]
    [DataRow("[[[[[[[[[[")]
    [DataRow("\"\"\"\"\"\"\"\"\"\"\"\"")]
    [DataRow("\\\\\\\\\\\\\\\\\\\\\\\\\\\\")]
    [DataRow("_____________________")]
    [DataRow("*****************")]
    [DataRow(";;;;;;;;;;;;;;;;;;;;;;;;")]
    [DataRow("yyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyy")]
    [DataRow("mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmm")]
    [DataRow(".....,,,,,/////00000?????#####")]
    [DataRow("E+E+E+E+E+E+E+E+E+E+")]
    [DataRow("[$-][$-][$-][$-][$-]")]
    [DataRow("[>1][>2][>3][>4][>5]0")]
    [DataRow("0/0/0/0/0/0/0/0/0")]
    [DataRow("0/1111111111111111")]
    [DataRow("ss.0000000000000000000000")]
    [DataRow("[$€-FFFFFFFFFFFFFFFF]")]
    [DataRow("0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000.00000000000000000000000000000000000000000000000000000000000000000000000000000000")]
    public void Parse_HostileCodes_NeverThrow(string code)
    {
        var parsed = NumberFormatCode.Parse(code);

        Assert.IsNotNull(parsed);
        Assert.IsNotEmpty(parsed.Sections);
        Assert.AreEqual(code, parsed.Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-909")]
    public void Parse_FixedDenominatorWithManyDigits_ReadsAtMostNineDigits()
    {
        NumberFormatSection section = NumberFormatCode.Parse("0/1111111111111111").Sections[0];

        Assert.AreEqual("0N /111111111 \"1111111\"", Dump(section));
    }

    [TestMethod]
    [Requirement("FR-CHM-909")]
    public void Parse_FractionalSecondsWithManyZeros_ReadsAtMostNineDigits()
    {
        NumberFormatSection section = NumberFormatCode.Parse("ss.00000000000").Sections[0];

        Assert.AreEqual("S2 FS9 \"00\"", Dump(section));
    }

    [TestMethod]
    [Requirement("FR-CHM-909")]
    public void Parse_RandomCodesFromAFixedSeed_NeverThrowAndKeepTheInvariants()
    {
        const string Alphabet = "0#?.,;%/_*\\\"[]$@ yYmMdDhHsSeEgGaAbB+-<>=()-:1259PpMmaAxXFfBlueRedGeneral";
        var random = new Random(20261211);
        for (int i = 0; i < 20000; i++)
        {
            int length = random.Next(0, 60);
            var builder = new StringBuilder(length);
            for (int j = 0; j < length; j++)
            {
                builder.Append(Alphabet[random.Next(Alphabet.Length)]);
            }

            string code = builder.ToString();
            var parsed = NumberFormatCode.Parse(code);

            Assert.AreEqual(code, parsed.Text);
            Assert.IsInRange(1, 4, parsed.Sections.Count);
            if (parsed.Errors.Count > 0)
            {
                Assert.IsTrue(parsed.IsGeneral, code);
                Assert.AreEqual("General", Dump(parsed.Sections[0]), code);
            }
            else
            {
                foreach (NumberFormatSection section in parsed.Sections)
                {
                    foreach (NumberFormatToken token in section.Tokens)
                    {
                        Assert.IsLessThan((int)NumberFormatTokenKind.RawDot, (int)token.Kind, code + " has an unresolved token");
                    }
                }
            }
        }
    }

    private static string Summarize(NumberFormatCode code)
    {
        var builder = new StringBuilder();
        builder.Append(code.IsGeneral).Append('|').Append(code.IsDateTime).Append('|').Append(code.IsPercent).Append('|').Append(code.IsText).Append('|').Append(code.Errors.Count);
        foreach (NumberFormatSection section in code.Sections)
        {
            builder.Append('|').Append(Dump(section)).Append('#').Append(section.ColorNumber).Append('#').Append(section.HasCondition);
        }

        return builder.ToString();
    }

    /// <summary>Writes the tokens of a section on one line (see the class remarks).</summary>
    internal static string Dump(NumberFormatSection section)
    {
        var parts = new List<string>();
        foreach (NumberFormatToken token in section.Tokens)
        {
            parts.Add(Dump(token));
        }

        return string.Join(' ', parts);
    }

    private static string Dump(NumberFormatToken token)
    {
        string count = token.Count.ToString(CultureInfo.InvariantCulture);
        return token.Kind switch
        {
            NumberFormatTokenKind.Literal => "\"" + token.Text + "\"",
            NumberFormatTokenKind.Digit => token.Char + PartLetter(token.Part),
            NumberFormatTokenKind.DecimalPoint => ".",
            NumberFormatTokenKind.Grouping => ",g",
            NumberFormatTokenKind.Scaling => ",s",
            NumberFormatTokenKind.Percent => "%",
            NumberFormatTokenKind.Exponent => token.Char + (token.Count == 1 ? "+" : "-"),
            NumberFormatTokenKind.FractionSlash => token.Count == 0 ? "/" : "/" + count,
            NumberFormatTokenKind.Fill => "*" + (token.Char == '\0' ? string.Empty : token.Char == ' ' ? "_" : token.Char.ToString()),
            NumberFormatTokenKind.TextValue => "@",
            NumberFormatTokenKind.General => "General",
            NumberFormatTokenKind.Year => "Y" + count,
            NumberFormatTokenKind.Month => "Mo" + count,
            NumberFormatTokenKind.Minute => "Mi" + count,
            NumberFormatTokenKind.Day => "D" + count,
            NumberFormatTokenKind.Hour => "H" + count,
            NumberFormatTokenKind.Second => "S" + count,
            NumberFormatTokenKind.FractionalSeconds => "FS" + count,
            NumberFormatTokenKind.AmPm => token.Count == 2 ? (token.Char == 'a' ? "am/pm" : "AM/PM") : (token.Char == 'a' ? "a/p" : "A/P"),
            NumberFormatTokenKind.Elapsed => "[" + token.Char + "]" + count,
            NumberFormatTokenKind.Locale => DumpLocale(token),
            NumberFormatTokenKind.Ignored => "~",
            NumberFormatTokenKind.EraName => "Era",
            _ => "?" + token.Kind,
        };
    }

    private static string DumpLocale(NumberFormatToken token)
    {
        string lcid = token.Count < 0 ? "-1" : token.Count.ToString("X", CultureInfo.InvariantCulture);
        return "L(" + token.Text + "|" + lcid + (token.Char != '\0' ? "|" + token.Char : string.Empty) + ")";
    }

    private static string PartLetter(NumberFormatDigitPart part)
    {
        return part switch
        {
            NumberFormatDigitPart.Integer => "I",
            NumberFormatDigitPart.Fraction => "F",
            NumberFormatDigitPart.Numerator => "N",
            NumberFormatDigitPart.Denominator => "D",
            NumberFormatDigitPart.Exponent => "X",
            _ => string.Empty,
        };
    }
}
