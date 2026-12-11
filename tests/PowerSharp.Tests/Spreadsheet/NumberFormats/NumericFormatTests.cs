// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of section selection, numeric sections, colors and the formatter API (T16.24.03, FR-CHM-362, FR-CHM-371, IR-CHM-006,
/// spec 16 sections 6.13.3, 6.13.4 and 6.13.10). Expected texts come from the pair files of <c>corpus/charts/numfmt/</c>, from rows
/// derived by hand from the spec rules, and from a reference below that formats with <see cref="decimal"/> arithmetic and never
/// touches <see cref="DecimalDigits"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NumericFormatTests
{
    // The section kinds that T16.24.03 formats. Scientific, fraction and date sections follow in T16.24.04 and T16.24.06.
    private static readonly NumberFormatContext s_chart = new(NumberFormatCulture.Invariant);

    public TestContext TestContext { get; set; } = null!;

    // ---- The pair files ----

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("FR-CHM-371")]
    [Requirement("TR-CHM-013")]
    public void CorpusPairsOfTheCoveredCategories_GiveTheTextOfExcel()
    {
        var failures = new List<string>();
        var run = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (FormatPair pair in FormatPairs.LoadAll())
        {
            if (!IsCovered(pair))
            {
                skipped[pair.File] = skipped.GetValueOrDefault(pair.File) + 1;
                continue;
            }

            run[pair.File] = run.GetValueOrDefault(pair.File) + 1;
            FormattedValue actual = FormatPairWithFormatter(pair);
            if (actual.Text != pair.Expected)
            {
                failures.Add(pair.Name + ": expected '" + pair.Expected + "' but was '" + actual.Text + "'");
            }
        }

        foreach ((string file, int count) in run)
        {
            TestContext.WriteLine(file + ": " + count.ToString(CultureInfo.InvariantCulture) + " pairs run, " + skipped.GetValueOrDefault(file).ToString(CultureInfo.InvariantCulture) + " left to T16.24.04 and T16.24.06");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
        Assert.AreEqual(59, run["numeric.tsv"]);
        Assert.AreEqual(40, run["sections.tsv"]);
        Assert.AreEqual(35, run["conditions.tsv"]);
        Assert.AreEqual(16, run["colors.tsv"]);   // the [White]yyyy pair belongs to T16.24.06
        Assert.AreEqual(12, run["text.tsv"]);
        Assert.AreEqual(24, run["rounding.tsv"]);
        Assert.AreEqual(30, run["general-chart.tsv"]);
        Assert.AreEqual(19, run["general-cell.tsv"]);
        Assert.AreEqual(9, run["invalid.tsv"]);
        Assert.AreEqual(4, run["locale.tsv"]);   // the currency tags; the locale names of the date pairs belong to T16.24.06 and T16.24.08
    }

    [TestMethod]
    [Requirement("FR-CHM-367")]
    public void RoundingPairsOfTheCorpus_GiveTheTextOfExcelThroughTheFormatter()
    {
        int run = 0;
        foreach (FormatPair pair in FormatPairs.LoadAll().Where(p => p.Category == "rounding"))
        {
            Assert.AreEqual(pair.Expected, FormatPairWithFormatter(pair).Text, pair.Name);
            run++;
        }

        Assert.AreEqual(24, run);
    }

    // ---- Rows derived by hand from sections 6.13.3 and 6.13.4 ----

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("TR-CHM-013")]
    public void Placeholders_GiveTheDigitsOfSection6134()
    {
        Case[] cases =
        [
            new("0", 0, "0"), new("00", 5, "05"), new("00", 123, "123"), new("000", 0, "000"), new("0000", 12, "0012"), new("000", 1234.5, "1235"),
            new("#", 5, "5"), new("#", 0, ""), new("##", 12, "12"), new("##", 0.4, ""), new("#", -0.4, "-"), new("?", 5, "5"), new("?", 0, " "),
            new("0.0", 0, "0.0"), new("0.0", 1, "1.0"), new("0.0", 0.05, "0.1"), new("0.0", -0.05, "-0.1"), new("0.0", 0.04, "0.0"), new("0.0", -0.04, "-0.0"),
            new("0.##", 1.5, "1.5"), new("0.##", 1, "1."), new("0.##", 1.234, "1.23"), new("0.##", 0, "0."), new("0.##", 0.1, "0.1"), new("0.##", 1.996, "2."),
            new("0.#0", 1, "1.0"), new("0.#0", 1.05, "1.05"), new("0.#0", 1.5, "1.50"), new("0.0#", 1, "1.0"), new("0.0#", 1.25, "1.25"),
            new("0.0#", 1.256, "1.26"), new("0.0#", 1.5, "1.5"), new("#.#", 0.25, ".3"), new("#.#", 3, "3."), new("#.#", 0, "."), new("#.#", 0.04, "."),
            new("0.?", 1, "1. "), new("0.??", 1.5, "1.5 "), new("0.??", 1.25, "1.25"), new("0.??", 1, "1.  "), new("?0.0", 5, " 5.0"), new("??0", 7, "  7"),
            new("??0", 1234, "1234"), new("00.##", 3.14159, "03.14"), new("#0.0", 0.04, "0.0"), new("#0.0", 0.05, "0.1"), new("0.00", 0.005, "0.01"),
            new("0.00", 0.004999, "0.00"), new("0.00", 0.995, "1.00"), new("0.00", 99.999, "100.00"), new(".00", 12.345, "12.35"), new(".0", 0.25, ".3"),
            new(".0", 12.5, "12.5"), new("#.00", 12.5, "12.50"), new("#.00", 0.5, ".50"), new("#.00", 0, ".00"), new("0.0000", 1, "1.0000"), new("0.000000", 1.0000005, "1.000001"),
            new("0.0", 0.95, "1.0"), new("0.0", 9.95, "10.0"), new("0.0", 99.95, "100.0"), new("0.00", 1.345, "1.35"), new("0.00", 1.355, "1.36"), new("0", 0.5, "1"), new("0", -0.5, "-1"),
            new("0", 2.5, "3"), new("0", 1e15, "1000000000000000"), new("0", 999999999999999.9, "1000000000000000"), new("0", 1e21, "1000000000000000000000"),
            new("0.00", 1e-10, "0.00"), new("0.00", -1e-10, "-0.00"), new("#", 1e-10, ""), new("0.0#", 0.001, "0.0"), new("0.0#", 0.0051, "0.01"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("TR-CHM-013")]
    public void Literals_StayWhereTheyAreAndDigitsKeepTheirPositionsAcrossThem()
    {
        Case[] cases =
        [
            new("0 \"kg\"", 5, "5 kg"), new("\"$\"0", 5, "$5"), new("0\"%\"", 50, "50%"), new("0 %", 0.5, "50 %"), new("\"x\"0\"y\"0", 12, "x1y2"),
            new("0-0", 12, "1-2"), new("0-0", 5, "0-5"), new("0-0", 123, "12-3"), new("00-00", 12345, "123-45"), new("(0)", 5, "(5)"), new("0_)", 5, "5 "),
            new("_(0_)", 5, " 5 "), new("*-0", 5, "5"), new("0*-", 5, "5"), new("0 \\x", 5, "5 x"), new("\\x0", 5, "x5"), new("0\\-0", 12, "1-2"),
            new("000\\-00\\-0000", 123456789, "123-45-6789"), new("0 0 0", 123, "1 2 3"), new("0 0 0", 12345, "123 4 5"), new("0 0 0", 5, "0 0 5"), new("#-#-#", 5, "--5"),
            new("#-#-#", 123, "1-2-3"), new("#-#-#", 12, "-1-2"), new("0\" \"0", 99, "9 9"), new("0abc", 7, "7abc"), new("a0", 7, "a7"), new("0$", 7, "7$"),
            new("$0.00", 3, "$3.00"), new("$#,##0.00", -3, "-$3.00"), new("0.00\" USD\"", 2.5, "2.50 USD"), new("\"Total\" #,##0", 1234, "Total 1,234"),
            new("\"\"0", 5, "5"), new("0\"\"", 5, "5"), new("0.0\" \"", 1.5, "1.5 "), new("\"[\"0\"]\"", 5, "[5]"), new("0;\"x\"", -5, "x"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("TR-CHM-013")]
    public void Grouping_InsertsTheSeparatorBetweenShownDigitsOnly()
    {
        Case[] cases =
        [
            new("#,##0", 0, "0"), new("#,##0", 999, "999"), new("#,##0", 1000, "1,000"), new("#,##0", 999999, "999,999"), new("#,##0", 1000000, "1,000,000"),
            new("#,##0", 1e9, "1,000,000,000"), new("#,##0", 123456789, "123,456,789"), new("#,##0", -1000, "-1,000"), new("#,##0", 999.5, "1,000"),
            new("#,##0", 999999.5, "1,000,000"), new("#,###.00", 1234.5, "1,234.50"), new("#,###.00", 0.5, ".50"), new("0,000", 5, "0,005"), new("0,000", 1234, "1,234"),
            new("0,000", 12345, "12,345"), new("#,#", 1234, "1,234"), new("#,#", 5, "5"), new("#,##0.0", 1234567.89, "1,234,567.9"), new("0,0", 1234, "1,234"),
            new("0,0", 5, "05"), new("#,##0.00", 1234567.891, "1,234,567.89"), new("#,##0.000", 0.0005, "0.001"), new("#,##0.00", 999.995, "1,000.00"),
            new("#,##0.00", -0.001, "-0.00"), new("#,##0", 12, "12"), new("#,##0", 123, "123"), new("#,##0", 1234, "1,234"), new("#,##0", 12345, "12,345"),
            new("#,##0", 123456, "123,456"), new("#,##0", 1234567, "1,234,567"), new("#,##0", 12345678, "12,345,678"), new("#,##0", 123456789012, "123,456,789,012"),
            new("#,##0 \"x\"", 1234, "1,234 x"), new("\"x\" #,##0", 1234, "x 1,234"), new("$#,##0", 1234, "$1,234"), new("#,##0_);(#,##0)", 1234, "1,234 "),
            new("#,##0_);(#,##0)", -1234, "(1,234)"), new("#,###", 0, ""), new("#,###", 1234, "1,234"), new("#,###", 12, "12"), new("#,###,###", 1234567, "1,234,567"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("TR-CHM-013")]
    public void ScalingCommasAndPercent_ScaleTheValueBeforeRounding()
    {
        Case[] cases =
        [
            new("0,", 1500, "2"), new("0,", 1499, "1"), new("0,", 1000, "1"), new("0,", 0, "0"), new("0,", -1500, "-2"), new("0.0,", 12345, "12.3"),
            new("#,##0,", 1234567, "1,235"), new("0,,", 1500000, "2"), new("0,,", 499999, "0"), new("0.0,,", 1234567, "1.2"), new("0.0,,", 500000, "0.5"),
            new("0.0,\"K\"", 12345, "12.3K"), new("0,\"K\"", 1500, "2K"), new("0.00,,\"M\"", 5500000, "5.50M"), new("#,##0.00,", 1234567, "1,234.57"),
            new("0,,,", 1.5e9, "2"), new("0.0,", 999950, "1000.0"), new("0.0,", 999949, "999.9"), new("0.00,", 0.5, "0.00"), new("0.00,", 5, "0.01"),
            new("0%", 0.123, "12%"), new("0%", 0.125, "13%"), new("0%", 1.5, "150%"), new("0%", -0.5, "-50%"), new("0%", 0, "0%"), new("0%", 0.005, "1%"),
            new("0%", 0.0049, "0%"), new("0.00%", 0.12345, "12.35%"), new("0.0%", 1, "100.0%"), new("%0", 0.5, "%50"), new("0%%", 0.01, "100%%"), new("#%", 0, "%"),
            new("0% \"done\"", 0.5, "50% done"), new("0.0%", 0.99995, "100.0%"), new("0.0%", -0.00004, "-0.0%"), new("#,##0%", 12.345, "1,235%"), new("0.00%", 0.000005, "0.00%"),
            new("0.00%", 0.0000051, "0.00%"), new("0.000%", 0.0000051, "0.001%"), new("0%", 1e-3, "0%"), new("0 %", 1, "100 %"), new("0.0 %", 0.256, "25.6 %"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("FR-CHM-371")]
    [Requirement("TR-CHM-013")]
    public void Sections_AreSelectedBySignAndCondition()
    {
        Case[] cases =
        [
            new("0.0;-0.0", 1.25, "1.3"), new("0.0;-0.0", -1.25, "-1.3"), new("0.0;-0.0", 0, "0.0"), new("0;(0);\"-\"", 0, "-"), new("0;(0);\"-\"", 1, "1"),
            new("0;(0);\"-\"", -1, "(1)"), new("#,##0;[Red]-#,##0", -1500, "-1,500"), new(";;;", 0, ""), new(";0", 5, ""), new(";0", -5, "5"), new(";0", 0, ""),
            new("\"a\";\"b\";\"c\"", 1, "a"), new("\"a\";\"b\";\"c\"", -1, "b"), new("\"a\";\"b\";\"c\"", 0, "c"), new("\"a\";\"b\"", 0, "a"), new("\"a\";\"b\"", -0.0, "a"),
            new("\"a\";\"b\"", -1e-300, "b"), new("0;-0;\"zero\"", 0.4, "0"), new("0;-0;\"zero\"", -0.4, "-0"), new("0;(0);\"zero\"", -0.4, "(0)"), new("0;(0)", -0.2, "(0)"),
            new("0;-0;", 0, ""), new("0;-0;", 5, "5"), new("\"+\"0;\"-\"0", 5, "+5"), new("\"+\"0;\"-\"0", -5, "-5"), new("\"+\"0;\"-\"0", 0, "+0"),
            new("0.0\" up\";0.0\" down\";\"flat\"", 1.25, "1.3 up"), new("0.0\" up\";0.0\" down\";\"flat\"", -1.25, "1.3 down"), new("0.0\" up\";0.0\" down\";\"flat\"", 0, "flat"),
            new("0;(0);0;@", 5, "5"), new("0;0;0;\"txt\"", 5, "5"),
            new("[>0]\"pos\";[<0]\"neg\";\"zero\"", 5, "pos"), new("[>0]\"pos\";[<0]\"neg\";\"zero\"", 0, "zero"), new("[>0]\"pos\";[<0]\"neg\";\"zero\"", -5, "-neg"),
            new("[=1]\"one\";[=2]\"two\"", 1, "one"), new("[=1]\"one\";[=2]\"two\"", 2, "two"), new("[=1]\"one\";[=2]\"two\"", 3, "3"), new("[<=5]0.0;0", 5, "5.0"),
            new("[<=5]0.0;0", 6, "6"), new("[<=5]0.0;0", -6, "-6.0"), new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", 2500000, "2.5M"),
            new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", 2500, "2.5K"), new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", 250, "250"),
            new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", 999, "999"), new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", 1e6, "1.0M"),
            new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", 999999, "1000.0K"), new("[>=1000000]0.0,,\"M\";[>=1000]0.0,\"K\";0", -2500, "-2500"),
            new("[<0]\"neg\";[>0]\"pos\"", 0, "0"), new("[<0]\"neg\";[>0]\"pos\"", 1, "pos"), new("[<0]\"neg\";[>0]\"pos\"", -1, "-neg"),
            new("[<0]0.0;0", -2.25, "-2.3"), new("[<0]0.0;0", 2.25, "2"), new("0;[<0]0.0", 2.25, "2"), new("0;[<0]0.0", -2.25, "-2.3"), new("0;[<0]0.0", 0, "0"),
            new("[>10]0;0.0", 11, "11"), new("[>10]0;0.0", 10, "10.0"), new("[>10]0;0.0", -10, "-10.0"), new("[<>5]0;\"five\"", 5, "five"), new("[<>5]0;\"five\"", 6, "6"),
            new("[>100]0", 100, "100"), new("[>100]0", 100.5, "101"), new("[>100]0", 101, "101"), new("[>100]0", -3, "-3"), new("[>100]0", 2.5, "2.5"),
            new("[>5]0;[>3]0.0;0.00", 6, "6"), new("[>5]0;[>3]0.0;0.00", 4, "4.0"), new("[>5]0;[>3]0.0;0.00", 3, "3.00"), new("[>5]0;[>3]0.0;0.00", -3, "-3.00"),
            new("0;[>3]0.0;0.00", 5, "5.0"), new("0;0;[>3]0.0", 5, "5"), new("0;0;[>3]0.0", -5, "5"), new("0;0;[>3]0.0", 0, "0.0"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void OverflowAndTheSelectedColor_FollowTheSection()
    {
        // No section applies: General text, no color and Overflow set.
        FormattedValue none = Format("[Red][>100]0", 50);
        Assert.AreEqual("50", none.Text);
        Assert.IsNull(none.Color);
        Assert.IsTrue(none.IsNumber);
        Assert.IsTrue(none.Overflow);

        FormattedValue second = Format("[<0][Red]0;[>0][Green]0", 0);
        Assert.AreEqual("0", second.Text);
        Assert.IsTrue(second.Overflow);
        Assert.IsNull(second.Color);

        FormattedValue negative = Format("[>0]0;[>5]0", -2.5);
        Assert.AreEqual("-2.5", negative.Text);
        Assert.IsTrue(negative.Overflow);

        FormattedValue cell = NumberFormatter.Format(1.0 / 3, NumberFormatCode.Parse("[>1]0"), new NumberFormatContext(NumberFormatCulture.Invariant, DateSystem.Excel1900, GeneralFormatMode.Cell));
        Assert.AreEqual("0.333333333", cell.Text);
        Assert.IsTrue(cell.Overflow);

        FormattedValue matched = Format("[Red][>100]0;[Blue]0.0", 150);
        Assert.AreEqual("150", matched.Text);
        Assert.AreEqual(new NumberFormatColor(3), matched.Color);
        Assert.IsFalse(matched.Overflow);
        Assert.IsTrue(matched.IsNumber);

        Assert.AreEqual(new NumberFormatColor(5), Format("[Red][>100]0;[Blue]0.0", 50).Color);
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void SectionColors_FollowSignAndZero()
    {
        const string Code = "[Red]0;[Blue]0;[Green]0;[Yellow]@";

        Assert.AreEqual(new NumberFormatColor(3), Format(Code, 5).Color);
        Assert.AreEqual(new NumberFormatColor(5), Format(Code, -5).Color);
        Assert.AreEqual(new NumberFormatColor(4), Format(Code, 0).Color);
        Assert.AreEqual(new NumberFormatColor(4), Format(Code, -0.0).Color);
        Assert.AreEqual(new NumberFormatColor(3), Format(Code, 0.4).Color);
        Assert.AreEqual(new NumberFormatColor(5), Format(Code, -0.4).Color);
        Assert.AreEqual("-0", Format("[Red]0;[Blue]-0", -0.4).Text);

        FormattedValue text = NumberFormatter.FormatText("hi", NumberFormatCode.Parse(Code), s_chart);
        Assert.AreEqual("hi", text.Text);
        Assert.AreEqual(new NumberFormatColor(6), text.Color);
        Assert.IsFalse(text.IsNumber);
        Assert.IsFalse(text.Overflow);

        // A code without a text section shows text unchanged and without color.
        FormattedValue plain = NumberFormatter.FormatText("hi", NumberFormatCode.Parse("[Red]0;[Blue]0"), s_chart);
        Assert.AreEqual("hi", plain.Text);
        Assert.IsNull(plain.Color);

        // The only section of a text code is the text section.
        Assert.AreEqual(new NumberFormatColor(3), NumberFormatter.FormatText("hi", NumberFormatCode.Parse("[Red]@"), s_chart).Color);
        Assert.IsNull(NumberFormatter.FormatText("hi", NumberFormatCode.Parse("General"), s_chart).Color);
        Assert.IsNull(Format("General", 5).Color);
        Assert.AreEqual(new NumberFormatColor(3), Format("[Red]General", 5).Color);
        Assert.AreEqual("-1.5", Format("[Red]General", -1.5).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    [DataRow("[Black]0", 1, "Black")]
    [DataRow("[White]0", 2, "White")]
    [DataRow("[Red]0", 3, "Red")]
    [DataRow("[Green]0", 4, "Green")]
    [DataRow("[Blue]0", 5, "Blue")]
    [DataRow("[Yellow]0", 6, "Yellow")]
    [DataRow("[Magenta]0", 7, "Magenta")]
    [DataRow("[Cyan]0", 8, "Cyan")]
    [DataRow("[BLUE]0", 5, "Blue")]
    [DataRow("[green]0", 4, "Green")]
    [DataRow("[Color1]0", 1, "Black")]
    [DataRow("[Color8]0", 8, "Cyan")]
    [DataRow("[Color9]0", 9, null)]
    [DataRow("[Color56]0", 56, null)]
    [DataRow("0[Magenta]", 7, "Magenta")]
    public void ColorTokens_MapToThePaletteNumber(string code, int number, string? name)
    {
        FormattedValue value = Format(code, 7);

        Assert.AreEqual(new NumberFormatColor(number), value.Color);
        Assert.AreEqual(name, value.Color!.Value.Name);
        Assert.AreEqual("7", value.Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void ColorTokens_AllFiftySixColorsAreSelectedAndMapToTheIndexedTable()
    {
        for (int n = 1; n <= 56; n++)
        {
            string code = "[Color" + n.ToString(CultureInfo.InvariantCulture) + "]0.0";
            FormattedValue value = Format(code, 1.25);

            Assert.AreEqual("1.3", value.Text, code);
            Assert.AreEqual(n, value.Color!.Value.Number, code);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void GetRgb_UsesTheDefaultIndexedColorsAndTheWorkbookPaletteWhenGiven()
    {
        Assert.AreEqual(new Rgb24(0, 0, 0), new NumberFormatColor(1).GetRgb());
        Assert.AreEqual(new Rgb24(255, 255, 255), new NumberFormatColor(2).GetRgb());
        Assert.AreEqual(new Rgb24(255, 0, 0), new NumberFormatColor(3).GetRgb());
        Assert.AreEqual(new Rgb24(0, 255, 0), new NumberFormatColor(4).GetRgb());
        Assert.AreEqual(new Rgb24(0, 0, 255), new NumberFormatColor(5).GetRgb());
        Assert.AreEqual(new Rgb24(255, 255, 0), new NumberFormatColor(6).GetRgb());
        Assert.AreEqual(new Rgb24(255, 0, 255), new NumberFormatColor(7).GetRgb());
        Assert.AreEqual(new Rgb24(0, 255, 255), new NumberFormatColor(8).GetRgb());

        // [Color9] is indexed color 16 (800000), [Color17] is 24 (9999FF), [Color56] is 63 (333333).
        Assert.AreEqual(new Rgb24(0x80, 0, 0), new NumberFormatColor(9).GetRgb());
        Assert.AreEqual(new Rgb24(0x99, 0x99, 0xFF), new NumberFormatColor(17).GetRgb());
        Assert.AreEqual(new Rgb24(0x33, 0x33, 0x33), new NumberFormatColor(56).GetRgb());
        Assert.AreEqual(new Rgb24(0xC0, 0xC0, 0xC0), new NumberFormatColor(15).GetRgb());

        var palette = new Rgb24[64];
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = new Rgb24((byte)i, (byte)(i + 1), (byte)(i + 2));
        }

        Assert.AreEqual(new Rgb24(8, 9, 10), new NumberFormatColor(1).GetRgb(palette));
        Assert.AreEqual(new Rgb24(63, 64, 65), new NumberFormatColor(56).GetRgb(palette));

        // A palette that is too short for the number falls back to the default table.
        Assert.AreEqual(new Rgb24(255, 0, 0), new NumberFormatColor(3).GetRgb(new Rgb24[5]));
        Assert.AreEqual(new Rgb24(255, 0, 0), new NumberFormatColor(3).GetRgb([]));
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void NumberFormatColor_NumbersOutsideThePaletteHaveNoNameAndNoRgb()
    {
        Assert.IsNull(new NumberFormatColor(0).Name);
        Assert.IsNull(new NumberFormatColor(9).Name);
        Assert.IsNull(default(NumberFormatColor).Name);
        Assert.ThrowsExactly<InvalidOperationException>(() => new NumberFormatColor(0).GetRgb());
        Assert.ThrowsExactly<InvalidOperationException>(() => new NumberFormatColor(57).GetRgb());
        Assert.ThrowsExactly<InvalidOperationException>(() => default(NumberFormatColor).GetRgb());
    }

    // ---- Values that are not numbers ----

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void TextBooleansAndErrors_UseTheTextSectionOrShowUnchanged()
    {
        FormattedValue word = NumberFormatter.FormatText("abc", NumberFormatCode.Parse("0.00"), s_chart);
        Assert.AreEqual("abc", word.Text);
        Assert.IsFalse(word.IsNumber);
        Assert.IsFalse(word.Overflow);
        Assert.IsNull(word.Color);

        Assert.AreEqual("[abc]", NumberFormatter.FormatText("abc", NumberFormatCode.Parse("0;0;0;\"[\"@\"]\""), s_chart).Text);
        Assert.AreEqual("abcabc", NumberFormatter.FormatText("abc", NumberFormatCode.Parse("@@"), s_chart).Text);
        Assert.AreEqual(string.Empty, NumberFormatter.FormatText("abc", NumberFormatCode.Parse(";;;"), s_chart).Text);
        Assert.AreEqual("hidden", NumberFormatter.FormatText("abc", NumberFormatCode.Parse("0;0;0;\"hidden\""), s_chart).Text);
        Assert.AreEqual(string.Empty, NumberFormatter.FormatText(null, NumberFormatCode.Parse("0"), s_chart).Text);
        Assert.AreEqual("abc", NumberFormatter.FormatText("abc", NumberFormatCode.Parse("0;0;0;General"), s_chart).Text);

        FormattedValue yes = NumberFormatter.FormatBoolean(true);
        Assert.AreEqual("TRUE", yes.Text);
        Assert.IsFalse(yes.IsNumber);
        Assert.IsNull(yes.Color);
        Assert.AreEqual("FALSE", NumberFormatter.FormatBoolean(false).Text);

        FormattedValue error = NumberFormatter.FormatError("#DIV/0!");
        Assert.AreEqual("#DIV/0!", error.Text);
        Assert.IsFalse(error.IsNumber);
        Assert.IsFalse(error.Overflow);
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void NumbersInATextCode_ShowAsGeneralInTheTextSection()
    {
        Assert.AreEqual("5", Format("@", 5).Text);
        Assert.AreEqual("-1.5", Format("@", -1.5).Text);
        Assert.AreEqual("x=0.1", Format("\"x=\"@", 0.1).Text);
        Assert.AreEqual("0.333333333", NumberFormatter.Format(1.0 / 3, NumberFormatCode.Parse("@"), new NumberFormatContext(NumberFormatCulture.Invariant, DateSystem.Excel1900, GeneralFormatMode.Cell)).Text);
        Assert.AreEqual("0.3333333333", Format("@", 1.0 / 3).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void NumbersThatAreNotFinite_ShowTheErrorLiteralAsOverflow()
    {
        foreach (double value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            FormattedValue formatted = Format("0.00", value);

            Assert.AreEqual("#NUM!", formatted.Text);
            Assert.IsTrue(formatted.Overflow);
            Assert.IsTrue(formatted.IsNumber);
            Assert.IsNull(formatted.Color);
        }
    }

    // ---- Culture ----

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("FR-CHM-369")]
    public void Separators_ComeFromTheCultureOfTheContext()
    {
        var german = new NumberFormatContext(new NumberFormatCulture { DecimalSeparator = ",", GroupSeparator = "." });

        Assert.AreEqual("1.234.567,89", NumberFormatter.Format(1234567.891, NumberFormatCode.Parse("#,##0.00"), german).Text);
        Assert.AreEqual("12,3%", NumberFormatter.Format(0.1234, NumberFormatCode.Parse("0.0%"), german).Text);
        Assert.AreEqual("1,5", NumberFormatter.Format(1.5, NumberFormatCode.General, german).Text);
        Assert.AreEqual("5,00", NumberFormatter.Format(5, NumberFormatCode.Parse("0.00"), german).Text);
        Assert.AreEqual("1.234", NumberFormatter.Format(1234, NumberFormatCode.Parse("#,##0"), german).Text);
        Assert.AreEqual("5,", NumberFormatter.Format(5, NumberFormatCode.Parse("#.##"), german).Text);
        Assert.AreEqual("-0,5", NumberFormatter.Format(-0.5, NumberFormatCode.Parse("General"), german).Text);
        Assert.AreEqual("1,5", NumberFormatter.Format(1.5, NumberFormatCode.Parse("[>10]0"), german).Text);
        Assert.AreEqual("1,5E-10", NumberFormatter.Format(1.5e-10, NumberFormatCode.General, german).Text);

        var wide = new NumberFormatContext(new NumberFormatCulture { DecimalSeparator = "·", GroupSeparator = " " });

        Assert.AreEqual("1 234 567·5", NumberFormatter.Format(1234567.5, NumberFormatCode.Parse("#,##0.0"), wide).Text);
        Assert.AreEqual("0,000", NumberFormatter.Format(0, NumberFormatCode.Parse("0,000"), new NumberFormatContext(NumberFormatCulture.Invariant)).Text);

        var none = new NumberFormatContext(new NumberFormatCulture { DecimalSeparator = string.Empty, GroupSeparator = string.Empty });

        Assert.AreEqual("1234567", NumberFormatter.Format(1234567, NumberFormatCode.Parse("#,##0"), none).Text);
        Assert.AreEqual("13", NumberFormatter.Format(1.25, NumberFormatCode.Parse("0.0"), none).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void Culture_SeparatorsRejectNullAndDefaultsAreInvariant()
    {
        Assert.AreEqual(".", NumberFormatCulture.Invariant.DecimalSeparator);
        Assert.AreEqual(",", NumberFormatCulture.Invariant.GroupSeparator);
        Assert.AreSame(NumberFormatCulture.Invariant, NumberFormatContext.Default.Culture);
        Assert.AreSame(NumberFormatCulture.Invariant, new NumberFormatContext().Culture);
        Assert.AreEqual(DateSystem.Excel1900, NumberFormatContext.Default.DateSystem);
        Assert.AreEqual(GeneralFormatMode.Chart, NumberFormatContext.Default.GeneralMode);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { DecimalSeparator = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { GroupSeparator = null! });
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    [Requirement("IR-CHM-006")]
    public void Format_IgnoresTheHostCulture()
    {
        // Needs culture data (the InvariantGlobalizationOff configuration); it is inconclusive in the invariant run.
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo originalUi = CultureInfo.CurrentUICulture;
        string[] codes = ["#,##0.00", "0.0%", "General", "0.00;(0.00)", "[>100]#,##0.0;0"];
        double[] values = [1234567.891, -0.1234, 1.5, 1e-7, 150];
        string[] expected = codes.SelectMany(code => values.Select(value => NumberFormatter.Format(value, NumberFormatCode.Parse(code), s_chart).Text)).ToArray();
        var other = new CultureInfo("de-DE");
        try
        {
            CultureInfo.CurrentCulture = other;
            CultureInfo.CurrentUICulture = other;
            string[] actual = codes.SelectMany(code => values.Select(value => NumberFormatter.Format(value, NumberFormatCode.Parse(code), s_chart).Text)).ToArray();

            CollectionAssert.AreEqual(expected, actual);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }

    // ---- Reference oracle ----

    [TestMethod]
    [Requirement("FR-CHM-362")]
    [Requirement("FR-CHM-367")]
    [Requirement("TR-CHM-013")]
    public void FixedNotationCodes_MatchTheDecimalReference()
    {
        string[] values =
        [
            "0", "1", "-1", "0.5", "-0.5", "0.05", "0.005", "-0.005", "0.0005", "0.00049", "0.0049", "0.049", "0.49", "0.999", "0.9995", "1.005", "2.675", "0.285", "1.25", "-1.25",
            "12.345", "99.995", "999.995", "100", "999", "1000", "1234.5678", "-1234.5678", "12345.6789", "999999.5", "123456789.123", "-0.004", "-0.0004", "0.1234", "-0.1234",
            "5551234.5", "1500", "-1500", "499.5", "500", "12345678.9", "0.00001", "7", "-7.5", "65.4321", "0.995",
        ];
        string[] codes =
        [
            "0", "0.0", "0.00", "0.000", "#,##0", "#,##0.00", "0%", "0.0%", "0.00%", "#,##0,", "0.0,", "#,##0.0,,",
        ];
        int checkedPairs = 0;
        var failures = new List<string>();
        foreach (string code in codes)
        {
            var parsed = NumberFormatCode.Parse(code);
            foreach (string value in values)
            {
                string expected = ReferenceFormat(code, decimal.Parse(value, CultureInfo.InvariantCulture));
                string actual = NumberFormatter.Format(double.Parse(value, CultureInfo.InvariantCulture), parsed, s_chart).Text;
                if (expected != actual)
                {
                    failures.Add("'" + code + "' with " + value + ": expected '" + expected + "' but was '" + actual + "'");
                }

                checkedPairs++;
            }
        }

        TestContext.WriteLine("reference pairs: " + checkedPairs.ToString(CultureInfo.InvariantCulture));
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
        Assert.IsGreaterThanOrEqualTo(500, checkedPairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-362")]
    public void NumbersWiderThanTheStackBuffer_FormatCompletely()
    {
        string digits = "1" + new string('0', 300);

        Assert.AreEqual(digits, Format("0", 1e300).Text);
        Assert.AreEqual(digits + ".00", Format("0.00", 1e300).Text);

        var grouped = new StringBuilder("1");
        for (int i = 0; i < 100; i++)
        {
            grouped.Append(",000");
        }

        Assert.AreEqual(grouped.ToString(), Format("#,##0", 1e300).Text);
        Assert.AreEqual("-" + grouped, Format("#,##0", -1e300).Text);
    }

    // ---- TryFormat ----

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void TryFormat_WritesTheTextOfFormat()
    {
        char[] buffer = new char[64];
        foreach ((string code, double value) in new[] { ("#,##0.00", 1234.5), ("0.0%", 0.256), ("[Red]0;[Blue]-0", -5), ("General", 1.0 / 3), ("[>100]0", 5), ("0;;", -1) })
        {
            var parsed = NumberFormatCode.Parse(code);
            FormattedValue expected = NumberFormatter.Format(value, parsed, s_chart);

            Assert.IsTrue(NumberFormatter.TryFormat(value, parsed, s_chart, buffer, out int written, out NumberFormatColor? color, out bool overflow), code);
            Assert.AreEqual(expected.Text, new string(buffer, 0, written), code);
            Assert.AreEqual(expected.Color, color, code);
            Assert.AreEqual(expected.Overflow, overflow, code);

            Assert.IsTrue(NumberFormatter.TryFormat(value, parsed, s_chart, buffer, out int plainWritten), code);
            Assert.AreEqual(written, plainWritten);
        }
    }

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void TryFormat_ABufferThatIsTooSmallReturnsFalseAndWritesNothing()
    {
        var code = NumberFormatCode.Parse("#,##0.00");
        string expected = NumberFormatter.Format(1234567.891, code, s_chart).Text;

        foreach (int length in new[] { 0, 1, 5, expected.Length - 1 })
        {
            char[] buffer = new char[length];

            Assert.IsFalse(NumberFormatter.TryFormat(1234567.891, code, s_chart, buffer, out int written));
            Assert.AreEqual(0, written);
        }

        char[] exact = new char[expected.Length];
        Assert.IsTrue(NumberFormatter.TryFormat(1234567.891, code, s_chart, exact, out int exactWritten));
        Assert.AreEqual(expected.Length, exactWritten);
        Assert.AreEqual(expected, new string(exact));
        Assert.IsTrue(NumberFormatter.TryFormat(1234567.891, code, s_chart, new char[expected.Length + 10], out int roomy));
        Assert.AreEqual(expected.Length, roomy);

        // An empty result fits an empty buffer.
        Assert.IsTrue(NumberFormatter.TryFormat(5, NumberFormatCode.Parse(";;;"), s_chart, [], out int empty));
        Assert.AreEqual(0, empty);
    }

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void TryFormat_Text_WritesTheTextSection()
    {
        char[] buffer = new char[16];
        var code = NumberFormatCode.Parse("0;0;0;[Red]\"<\"@\">\"");

        Assert.IsTrue(NumberFormatter.TryFormat("abc".AsSpan(), code, s_chart, buffer, out int written, out NumberFormatColor? color));
        Assert.AreEqual("<abc>", new string(buffer, 0, written));
        Assert.AreEqual(new NumberFormatColor(3), color);

        Assert.IsFalse(NumberFormatter.TryFormat("abc".AsSpan(), code, s_chart, new char[3], out int small));
        Assert.AreEqual(0, small);
        Assert.IsTrue(NumberFormatter.TryFormat("abc".AsSpan(), NumberFormatCode.Parse("0"), s_chart, buffer, out int plain));
        Assert.AreEqual("abc", new string(buffer, 0, plain));
    }

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void TryFormat_DoesNotAllocate()
    {
        string[] codes = ["General", "0", "0.00", "#,##0.00", "0.0%", "#,##0,", "0;(0);\"-\"", "[Red]0.0;[Blue]-0.0", "[>100]0;0.0", "[>5]0", "000-00-0000", "0.0,,\"M\"", "?.??", "\"x\"0\"y\"0"];
        double[] values = [0, 1, -1.5, 0.1 + 0.2, 1.0 / 3, 123456789, 1234.5, -0.004, 1e-10, 1e100, 2.675, 99999.5, 0.256];
        NumberFormatCode[] parsed = codes.Select(NumberFormatCode.Parse).ToArray();
        char[] buffer = new char[512];
        var cell = new NumberFormatContext(NumberFormatCulture.Invariant, DateSystem.Excel1904, GeneralFormatMode.Cell);
        var textCode = NumberFormatCode.Parse("0;0;0;[Red]\"<\"@\">\"");

        // Warm up the JIT and the static tables.
        for (int i = 0; i < 2; i++)
        {
            foreach (NumberFormatCode code in parsed)
            {
                foreach (double value in values)
                {
                    NumberFormatter.TryFormat(value, code, s_chart, buffer, out _, out _, out _);
                    NumberFormatter.TryFormat(value, code, cell, buffer, out _);
                }
            }

            NumberFormatter.TryFormat("abc".AsSpan(), textCode, s_chart, buffer, out _, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 20; round++)
        {
            foreach (NumberFormatCode code in parsed)
            {
                foreach (double value in values)
                {
                    NumberFormatter.TryFormat(value, code, s_chart, buffer, out _, out _, out _);
                    NumberFormatter.TryFormat(value, code, cell, buffer, out _);
                }
            }

            NumberFormatter.TryFormat("abc".AsSpan(), textCode, s_chart, buffer, out _, out _);
            NumberFormatter.TryFormat("abc".AsSpan(), textCode, s_chart, buffer, out _);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void Format_ConcurrentUse_GivesTheSameTexts()
    {
        string[] codes = ["#,##0.00", "0.0%", "General", "0;(0);\"zero\"", "[>100]0.0,\"K\";0", "000-00-0000", "[Red]0.00"];
        var random = new Random(4711);
        double[] values = Enumerable.Range(0, 3000).Select(_ => (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-6, 12))).ToArray();
        NumberFormatCode[] parsed = codes.Select(NumberFormatCode.Parse).ToArray();
        string[] expected = new string[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            expected[i] = Describe(NumberFormatter.Format(values[i], parsed[i % parsed.Length], s_chart));
        }

        string[] actual = new string[values.Length];
        Parallel.For(0, values.Length, i => actual[i] = Describe(NumberFormatter.Format(values[i], NumberFormatCode.Parse(codes[i % codes.Length]), s_chart)));

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void Format_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatter.Format(1, null!, s_chart));
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatter.Format(1, NumberFormatCode.General, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatter.Format(1, NumberFormatCode.General, s_chart with { Culture = null! }));
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatter.TryFormat(1, null!, s_chart, new char[4], out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatter.TryFormat("a".AsSpan(), NumberFormatCode.General, null!, new char[4], out _));
    }

    [TestMethod]
    [Requirement("FR-CHM-371")]
    public void InvalidCodes_FormatAsGeneralWithoutColorOrOverflow()
    {
        foreach (string code in new[] { "0;0;0;0;0", "\"abc", "[Reed]0", "0@", "[Red", "0;0;0;[=1]@" })
        {
            FormattedValue value = Format(code, 1234.5);

            Assert.AreEqual("1234.5", value.Text, code);
            Assert.IsNull(value.Color, code);
            Assert.IsFalse(value.Overflow, code);
            Assert.IsTrue(value.IsNumber, code);
        }
    }

    // ---- Helpers ----

    private static FormattedValue Format(string code, double value)
    {
        return NumberFormatter.Format(value, NumberFormatCode.Parse(code), s_chart);
    }

    private static string Describe(FormattedValue value)
    {
        return value.Text + "|" + (value.Color?.Number.ToString(CultureInfo.InvariantCulture) ?? "-") + "|" + value.IsNumber.ToString() + "|" + value.Overflow.ToString();
    }

    private static void AssertCases(Case[] cases)
    {
        var failures = new List<string>();
        foreach (Case item in cases)
        {
            string actual = Format(item.Code, item.Value).Text;
            if (actual != item.Expected)
            {
                failures.Add("'" + item.Code + "' with " + item.Value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + item.Expected + "' but was '" + actual + "'");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static bool IsCovered(FormatPair pair)
    {
        if (pair.Culture != "Invariant")
        {
            return false;
        }

        foreach (NumberFormatSection section in NumberFormatCode.Parse(pair.Code).Sections)
        {
            if (section.Kind is NumberFormatSectionKind.Scientific or NumberFormatSectionKind.Fraction or NumberFormatSectionKind.DateTime)
            {
                return false;
            }
        }

        return true;
    }

    private static FormattedValue FormatPairWithFormatter(FormatPair pair)
    {
        var code = NumberFormatCode.Parse(pair.Code);
        var context = new NumberFormatContext(
            NumberFormatCulture.Invariant,
            pair.DateSystem,
            pair.Mode == "Cell" ? GeneralFormatMode.Cell : GeneralFormatMode.Chart);
        return pair.Value.Kind switch
        {
            FormatPairValueKind.Number => NumberFormatter.Format(pair.Value.Number, code, context),
            FormatPairValueKind.Text => NumberFormatter.FormatText(pair.Value.Text, code, context),
            FormatPairValueKind.Boolean => NumberFormatter.FormatBoolean(pair.Value.Boolean),
            FormatPairValueKind.Error => NumberFormatter.FormatError(pair.Value.Text!),
            _ => throw new InvalidOperationException("Unknown value kind."),
        };
    }

    /// <summary>
    /// Formats with <see cref="decimal"/> arithmetic: the value is exact in a decimal, a percent sign multiplies by 100 and a scaling
    /// comma divides by 1,000 exactly, rounding is half away from zero, and a negative value keeps its minus sign when it rounds to zero.
    /// Only the codes of the oracle test (one integer run, an optional fraction of zeros, optional commas and a percent sign) are supported.
    /// </summary>
    private static string ReferenceFormat(string code, decimal value)
    {
        bool grouping = code.StartsWith("#,##0", StringComparison.Ordinal);
        int dot = code.IndexOf('.', StringComparison.Ordinal);
        int decimals = 0;
        if (dot >= 0)
        {
            while (dot + 1 + decimals < code.Length && code[dot + 1 + decimals] == '0')
            {
                decimals++;
            }
        }

        string tail = code[(dot >= 0 ? dot + 1 + decimals : (grouping ? 5 : 1))..];
        int scaling = tail.Count(c => c == ',');
        int percents = tail.Count(c => c == '%');
        decimal scaled = Math.Abs(value);
        for (int i = 0; i < percents; i++)
        {
            scaled *= 100m;
        }

        for (int i = 0; i < scaling; i++)
        {
            scaled /= 1000m;
        }

        decimal rounded = Math.Round(scaled, decimals, MidpointRounding.AwayFromZero);
        string digits = rounded.ToString((grouping ? "N" : "F") + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return (value < 0 ? "-" : string.Empty) + digits + new string('%', percents);
    }

    private readonly record struct Case(string Code, double Value, string Expected);
}
