// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of the built-in number formats, <see cref="NumberFormatCulture.Invariant"/> and <see cref="NumberFormatCulture.FromCultureInfo"/>
/// (T16.24.07, FR-CHM-368, FR-CHM-369, spec 16 sections 6.13.11 and 6.13.12). The expected codes are the table of section 6.13.11
/// (ECMA-376-1:2016 section 18.8.30). The conversion of .NET patterns is tested on the patterns of de-DE, ja-JP and en-GB as plain data,
/// so that it runs without culture data; the tests that read a real <see cref="CultureInfo"/> need the InvariantGlobalizationOff configuration.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BuiltInFormatTests
{
    private const double Serial20230315 = 45000d;

    private static readonly string[] s_englishMonths = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] s_englishShortMonths = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] s_englishDays = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    private static readonly string[] s_englishShortDays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly int[] s_idsWithCode27 = [5, 6, 7, 8, 14, 22, 27, 41, 42, 43, 44];

    // The en-US codes of section 6.13.11 for every ID that has one.
    private static readonly Dictionary<int, string> s_invariantCodes = new()
    {
        [0] = "General",
        [1] = "0",
        [2] = "0.00",
        [3] = "#,##0",
        [4] = "#,##0.00",
        [5] = "$#,##0_);($#,##0)",
        [6] = "$#,##0_);[Red]($#,##0)",
        [7] = "$#,##0.00_);($#,##0.00)",
        [8] = "$#,##0.00_);[Red]($#,##0.00)",
        [9] = "0%",
        [10] = "0.00%",
        [11] = "0.00E+00",
        [12] = "# ?/?",
        [13] = "# ??/??",
        [14] = "m/d/yyyy",
        [15] = "d-mmm-yy",
        [16] = "d-mmm",
        [17] = "mmm-yy",
        [18] = "h:mm AM/PM",
        [19] = "h:mm:ss AM/PM",
        [20] = "h:mm",
        [21] = "h:mm:ss",
        [22] = "m/d/yyyy h:mm",
        [37] = "#,##0_);(#,##0)",
        [38] = "#,##0_);[Red](#,##0)",
        [39] = "#,##0.00_);(#,##0.00)",
        [40] = "#,##0.00_);[Red](#,##0.00)",
        [41] = "_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)",
        [42] = "_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)",
        [43] = "_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)",
        [44] = "_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)",
        [45] = "mm:ss",
        [46] = "[h]:mm:ss",
        [47] = "mm:ss.0",
        [48] = "##0.0E+0",
        [49] = "@",
    };

    // The data of de-DE, ja-JP and en-GB as .NET reports them (ICU 7x and later; the symbols differ between NLS and ICU, so these rows are data, not reads).
    private static readonly DotNetCultureData s_de = new(
        ",",
        ".",
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"],
        ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"],
        ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"],
        ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"],
        "AM",
        "PM",
        "€",
        3,
        8,
        "dd.MM.yyyy",
        "dddd, d. MMMM yyyy",
        "HH:mm:ss",
        ".",
        ":");

    private static readonly DotNetCultureData s_ja = new(
        ".",
        ",",
        ["1月", "2月", "3月", "4月", "5月", "6月", "7月", "8月", "9月", "10月", "11月", "12月"],
        ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12"],
        ["日曜日", "月曜日", "火曜日", "水曜日", "木曜日", "金曜日", "土曜日"],
        ["日", "月", "火", "水", "木", "金", "土"],
        "午前",
        "午後",
        "¥",
        0,
        1,
        "yyyy/MM/dd",
        "yyyy'年'M'月'd'日'",
        "H:mm:ss",
        "/",
        ":");

    private static readonly DotNetCultureData s_gb = new(
        ".",
        ",",
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sept", "Oct", "Nov", "Dec"],
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
        ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"],
        "am",
        "pm",
        "£",
        0,
        1,
        "dd/MM/yyyy",
        "dd MMMM yyyy",
        "HH:mm:ss",
        "/",
        ":");

    // ---- GetCode ----

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void GetCode_ForInvariant_ReturnsTheTableOfSection61311_ForEveryId()
    {
        for (int id = -5; id <= 120; id++)
        {
            string? expected = s_invariantCodes.GetValueOrDefault(id);

            Assert.AreEqual(expected, BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant), "ID " + id.ToString(CultureInfo.InvariantCulture));
        }

        Assert.IsNull(BuiltInNumberFormats.GetCode(int.MinValue, NumberFormatCulture.Invariant));
        Assert.IsNull(BuiltInNumberFormats.GetCode(int.MaxValue, NumberFormatCulture.Invariant));
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void GetCode_ForReservedIds_ReturnsNull_AndForCultureReservedIdsOnlyWhenTheCultureDefinesThem()
    {
        for (int id = 23; id <= 26; id++)
        {
            Assert.IsNull(BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant), "ID " + id.ToString(CultureInfo.InvariantCulture));
        }

        var culture = new NumberFormatCulture
        {
            BuiltInCodes = new Dictionary<int, string> { [27] = "[$-411]ge.m.d", [36] = "[$-404]e/m/d", [50] = "[$-411]ge.m.d", [81] = "d/m/bb" },
        };

        Assert.AreEqual("[$-411]ge.m.d", BuiltInNumberFormats.GetCode(27, culture));
        Assert.AreEqual("[$-404]e/m/d", BuiltInNumberFormats.GetCode(36, culture));
        Assert.AreEqual("[$-411]ge.m.d", BuiltInNumberFormats.GetCode(50, culture));
        Assert.AreEqual("d/m/bb", BuiltInNumberFormats.GetCode(81, culture));
        Assert.IsNull(BuiltInNumberFormats.GetCode(28, culture));
        Assert.IsNull(BuiltInNumberFormats.GetCode(51, culture));
        Assert.IsNull(BuiltInNumberFormats.GetCode(82, culture));
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void GetCode_IgnoresCodesOfFixedIdsInTheCultureOnly_AndThrowsForNullCulture()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => BuiltInNumberFormats.GetCode(0, null!));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { BuiltInCodes = new Dictionary<int, string> { [2] = "0.0" } });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { BuiltInCodes = new Dictionary<int, string> { [23] = "0" } });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { BuiltInCodes = new Dictionary<int, string> { [82] = "0" } });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { BuiltInCodes = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { BuiltInCodes = new Dictionary<int, string> { [27] = null! } });
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void EveryBuiltInCode_Parses_WithoutErrors_InAllCultures()
    {
        NumberFormatCulture[] cultures = [NumberFormatCulture.Invariant, NumberFormatCulture.FromData(s_de), NumberFormatCulture.FromData(s_ja), NumberFormatCulture.FromData(s_gb)];
        foreach (NumberFormatCulture culture in cultures)
        {
            for (int id = 0; id <= 81; id++)
            {
                string? code = BuiltInNumberFormats.GetCode(id, culture);
                if (code is null)
                {
                    continue;
                }

                var parsed = NumberFormatCode.Parse(code);

                Assert.AreEqual(0, parsed.Errors.Count, "ID " + id.ToString(CultureInfo.InvariantCulture) + " " + code + ": " + string.Join("; ", parsed.Errors));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void BuiltInCodes_ForInvariant_HoldTheCultureCodes_AndNothingElse()
    {
        IReadOnlyDictionary<int, string> codes = NumberFormatCulture.Invariant.BuiltInCodes;

        int[] expectedIds = [5, 6, 7, 8, 14, 22, 41, 42, 43, 44];
        CollectionAssert.AreEqual(expectedIds, codes.Keys.ToArray());
        foreach (int id in expectedIds)
        {
            Assert.AreEqual(s_invariantCodes[id], codes[id], "ID " + id.ToString(CultureInfo.InvariantCulture));
        }
    }

    // ---- Formatting with the built-in codes ----

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void BuiltInCodes_FormatLikeExcel_ForInvariant()
    {
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);
        (int Id, double Value, string Expected)[] rows =
        [
            (0, 1234.5, "1234.5"),
            (1, 1234.5, "1235"),
            (2, 1234.5, "1234.50"),
            (3, 1234.5, "1,235"),
            (4, 1234.5, "1,234.50"),
            (5, 1234.5, "$1,235 "),
            (5, -1234.5, "($1,235)"),
            (6, -1234.5, "($1,235)"),
            (7, 1234.5, "$1,234.50 "),
            (8, -1234.5, "($1,234.50)"),
            (9, 0.256, "26%"),
            (10, 0.256, "25.60%"),
            (11, 12345.678, "1.23E+04"),
            (12, 1.5, "1 1/2"),
            (13, 1.25, "1  1/4 "),
            (14, Serial20230315, "3/15/2023"),
            (15, Serial20230315, "15-Mar-23"),
            (16, Serial20230315, "15-Mar"),
            (17, Serial20230315, "Mar-23"),
            (18, Serial20230315 + 0.5625, "1:30 PM"),
            (19, Serial20230315 + 0.5625, "1:30:00 PM"),
            (20, Serial20230315 + 0.5625, "13:30"),
            (21, Serial20230315 + 0.5625, "13:30:00"),
            (22, Serial20230315 + 0.5625, "3/15/2023 13:30"),
            (37, 1234.5, "1,235 "),
            (37, -1234.5, "(1,235)"),
            (38, -1234.5, "(1,235)"),
            (39, 1234.5, "1,234.50 "),
            (40, -1234.5, "(1,234.50)"),
            (45, 0.0123, "17:43"),
            (46, 1.5, "36:00:00"),
            (47, 0.0123, "17:42.7"),
            (48, 12345.678, "12.3E+3"),
        ];
        foreach ((int id, double value, string expected) in rows)
        {
            string code = BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant)!;
            FormattedValue result = NumberFormatter.Format(value, NumberFormatCode.Parse(code), context);

            Assert.AreEqual(expected, result.Text, "ID " + id.ToString(CultureInfo.InvariantCulture) + " " + code + " value " + value.ToString("R", CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void RedBuiltInCodes_ColorNegativeValues()
    {
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);
        foreach (int id in new[] { 6, 8, 38, 40 })
        {
            var code = NumberFormatCode.Parse(BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant)!);

            Assert.AreEqual("Red", NumberFormatter.Format(-5d, code, context).Color?.Name, "ID " + id.ToString(CultureInfo.InvariantCulture));
            Assert.IsNull(NumberFormatter.Format(5d, code, context).Color, "ID " + id.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void AccountingCodes_ShowPaddingInsteadOfFill_AndDashForZero()
    {
        // The fill character has no width in plain text, so the output keeps only the padding of "_(" and "_)".
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);
        (int Id, double Value, string Expected)[] rows =
        [
            (41, 1234.5, " 1,235 "),
            (41, -1234.5, " (1,235)"),
            (41, 0, " - "),
            (42, 1234.5, " $1,235 "),
            (42, -1234.5, " $(1,235)"),
            (42, 0, " $- "),
            (43, 1234.5, " 1,234.50 "),
            (43, -1234.5, " (1,234.50)"),
            (43, 0, " -   "),
            (44, 1234.5, " $1,234.50 "),
            (44, -1234.5, " $(1,234.50)"),
            (44, 0, " $-   "),
        ];
        foreach ((int id, double value, string expected) in rows)
        {
            var code = NumberFormatCode.Parse(BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant)!);

            Assert.AreEqual(expected, NumberFormatter.Format(value, code, context).Text, "ID " + id.ToString(CultureInfo.InvariantCulture) + " value " + value.ToString("R", CultureInfo.InvariantCulture));
        }

        char[] buffer = new char[32];
        Assert.IsTrue(NumberFormatter.TryFormat("text", NumberFormatCode.Parse(BuiltInNumberFormats.GetCode(41, NumberFormatCulture.Invariant)!), context, buffer.AsSpan(), out int written));
        Assert.AreEqual(" text ", new string(buffer, 0, written));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void InvariantLongPatterns_FormatLikeTheSystemTags()
    {
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);

        Assert.AreEqual("Wednesday, March 15, 2023", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(NumberFormatCulture.Invariant.LongDatePattern), context).Text);
        Assert.AreEqual("1:30:00 PM", NumberFormatter.Format(Serial20230315 + 0.5625, NumberFormatCode.Parse(NumberFormatCulture.Invariant.LongTimePattern), context).Text);
    }
    // ---- Invariant ----

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void Invariant_HoldsTheValuesOfSection61312()
    {
        NumberFormatCulture culture = NumberFormatCulture.Invariant;

        Assert.AreEqual(".", culture.DecimalSeparator);
        Assert.AreEqual(",", culture.GroupSeparator);
        CollectionAssert.AreEqual(s_englishMonths, culture.MonthNames.ToArray());
        CollectionAssert.AreEqual(s_englishShortMonths, culture.AbbreviatedMonthNames.ToArray());
        CollectionAssert.AreEqual(s_englishDays, culture.DayNames.ToArray());
        CollectionAssert.AreEqual(s_englishShortDays, culture.AbbreviatedDayNames.ToArray());
        Assert.AreEqual("AM", culture.AMDesignator);
        Assert.AreEqual("PM", culture.PMDesignator);
        Assert.AreEqual("$", culture.CurrencySymbol);
        Assert.AreEqual("m/d/yyyy", culture.ShortDatePattern);
        Assert.AreEqual("dddd, mmmm d, yyyy", culture.LongDatePattern);
        Assert.AreEqual("h:mm:ss AM/PM", culture.LongTimePattern);
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void Invariant_IsTheDefaultOfTheContext_AndOfANewCulture()
    {
        Assert.AreSame(NumberFormatCulture.Invariant, new NumberFormatContext().Culture);
        Assert.AreSame(NumberFormatCulture.Invariant, NumberFormatContext.Default.Culture);
        Assert.AreEqual(NumberFormatCulture.Invariant, new NumberFormatCulture());
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void Equality_ComparesNamesAndCodesByValue()
    {
        var first = new NumberFormatCulture { MonthNames = ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l"], BuiltInCodes = new Dictionary<int, string> { [27] = "m/d" } };
        var second = new NumberFormatCulture { MonthNames = ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l"], BuiltInCodes = new Dictionary<int, string> { [27] = "m/d" } };

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.IsTrue(first == second);
        Assert.AreNotEqual(first, NumberFormatCulture.Invariant);
        Assert.AreNotEqual(first, first with { BuiltInCodes = new Dictionary<int, string> { [27] = "d/m" } });
        Assert.AreNotEqual(NumberFormatCulture.Invariant, NumberFormatCulture.Invariant with { CurrencySymbol = "€" });
        Assert.AreNotEqual(NumberFormatCulture.Invariant, NumberFormatCulture.Invariant with { DayNames = ["a", "b", "c", "d", "e", "f", "g"] });
        Assert.AreEqual(new NumberFormatContext(first), new NumberFormatContext(second));
        Assert.IsFalse(first.Equals((NumberFormatCulture?)null));
        Assert.IsFalse(first.Equals((object?)"text"));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void With_RecomputesTheDerivedCodes()
    {
        NumberFormatCulture euro = NumberFormatCulture.Invariant with { CurrencySymbol = "€" };
        NumberFormatCulture german = NumberFormatCulture.Invariant with { ShortDatePattern = "dd.mm.yyyy" };

        // Reading BuiltInCodes first would cache the codes of the source; the copy must not keep them.
        Assert.AreEqual("$#,##0_);($#,##0)", NumberFormatCulture.Invariant.BuiltInCodes[5]);
        Assert.AreEqual("\"€\"#,##0_);(\"€\"#,##0)", BuiltInNumberFormats.GetCode(5, euro));
        Assert.AreEqual("\"€\"#,##0_);[Red](\"€\"#,##0)", euro.BuiltInCodes[6]);
        Assert.AreEqual("_(\"€\"* #,##0.00_);_(\"€\"* (#,##0.00);_(\"€\"* \"-\"??_);_(@_)", BuiltInNumberFormats.GetCode(44, euro));
        Assert.AreEqual("dd.mm.yyyy", BuiltInNumberFormats.GetCode(14, german));
        Assert.AreEqual("dd.mm.yyyy h:mm", german.BuiltInCodes[22]);
        Assert.AreEqual("m/d/yyyy", BuiltInNumberFormats.GetCode(14, NumberFormatCulture.Invariant));
        Assert.AreEqual("$#,##0_);($#,##0)", BuiltInNumberFormats.GetCode(5, german));
    }

    [TestMethod]
    [Requirement("FR-CHM-368")]
    public void ASetCode_ReplacesTheDerivedOne_AndLeavesTheOthers()
    {
        NumberFormatCulture culture = NumberFormatCulture.Invariant with { BuiltInCodes = new Dictionary<int, string> { [14] = "yyyy-mm-dd", [27] = "ge" } };

        Assert.AreEqual("yyyy-mm-dd", BuiltInNumberFormats.GetCode(14, culture));
        Assert.AreEqual("m/d/yyyy h:mm", BuiltInNumberFormats.GetCode(22, culture));
        Assert.AreEqual("ge", culture.BuiltInCodes[27]);
        CollectionAssert.AreEqual(s_idsWithCode27, culture.BuiltInCodes.Keys.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void SharedCultures_AreSafeForConcurrentUse()
    {
        NumberFormatCulture shared = NumberFormatCulture.Invariant with { CurrencySymbol = "kr." };
        string expected = "\"kr.\"#,##0_);(\"kr.\"#,##0)|\"kr.\"#,##0.00_);(\"kr.\"#,##0.00)";
        string?[] results = new string?[64];

        Parallel.For(0, results.Length, i => results[i] = BuiltInNumberFormats.GetCode(5, shared) + "|" + shared.BuiltInCodes[7]);

        Assert.IsTrue(results.All(result => result == expected));
    }

    // ---- Conversion of .NET patterns ----

    [TestMethod]
    [Requirement("FR-CHM-369")]
    [DataRow("M/d/yyyy", "/", ":", "m/d/yyyy")]
    [DataRow("MM/dd/yyyy", "/", ":", "mm/dd/yyyy")]
    [DataRow("dd/MM/yyyy", "/", ":", "dd/mm/yyyy")]
    [DataRow("yyyy/MM/dd", "/", ":", "yyyy/mm/dd")]
    [DataRow("yyyy-MM-dd", "/", ":", "yyyy-mm-dd")]
    [DataRow("dd.MM.yyyy", ".", ":", "dd\".\"mm\".\"yyyy")]
    [DataRow("d.M.yy", ".", ":", "d\".\"m\".\"yy")]
    [DataRow("dd-MMM-yyyy", "/", ":", "dd-mmm-yyyy")]
    [DataRow("dddd, d. MMMM yyyy", ".", ":", "dddd, d\". \"mmmm yyyy")]
    [DataRow("ddd d MMM y", "/", ":", "ddd d mmm yy")]
    [DataRow("yyyy'年'M'月'd'日'", "/", ":", "yyyy\"年\"m\"月\"d\"日\"")]
    [DataRow("yyyy'년' M'월' d'일'", "/", ":", "yyyy\"년 \"m\"월 \"d\"일\"")]
    [DataRow("dd 'de' MMMM 'de' yyyy", "/", ":", "dd\" de \"mmmm\" de \"yyyy")]
    [DataRow("HH:mm:ss", "/", ":", "hh:mm:ss")]
    [DataRow("H:mm:ss", "/", ":", "h:mm:ss")]
    [DataRow("h:mm:ss tt", "/", ":", "h:mm:ss AM/PM")]
    [DataRow("hh:mm tt", "/", ":", "hh:mm AM/PM")]
    [DataRow("h:mm t", "/", ":", "h:mm A/P")]
    [DataRow("h:mm", "/", ":", "h:mm AM/PM")]
    [DataRow("H.mm.ss", "/", ".", "h\".\"mm\".\"ss")]
    [DataRow("H:mm:ss", "/", ".", "h\".\"mm\".\"ss")]
    [DataRow("HH:mm:ss.fff", "/", ":", "hh:mm:ss.000")]
    [DataRow("HH:mm:ss.FF", "/", ":", "hh:mm:ss.00")]
    [DataRow("HH:mm:ss.ffffff", "/", ":", "hh:mm:ss.000")]
    [DataRow("HH:mm:ss zzz", "/", ":", "hh:mm:ss ")]
    [DataRow("gg yyyy", "/", ":", " yyyy")]
    [DataRow("d\\.M", "/", ":", "d\".\"m")]
    [DataRow("'a\"b' d", "/", ":", "\\a\\\"\\b\\ d")]
    [DataRow("%d", "/", ":", "d")]
    [DataRow("", "/", ":", "")]
    public void ConvertDatePattern_MapsDotNetTokensToFormatTokens(string pattern, string dateSeparator, string timeSeparator, string expected)
    {
        Assert.AreEqual(expected, CulturePatternConverter.ConvertDatePattern(pattern, dateSeparator, timeSeparator));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void ConvertDatePattern_ThrowsForNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CulturePatternConverter.ConvertDatePattern(null!, "/", ":"));
        Assert.ThrowsExactly<ArgumentNullException>(() => CulturePatternConverter.ConvertDatePattern("d", null!, ":"));
        Assert.ThrowsExactly<ArgumentNullException>(() => CulturePatternConverter.ConvertDatePattern("d", "/", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatCulture.FromCultureInfo(null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void ConvertedPatterns_AlwaysParseWithoutErrors()
    {
        string[] patterns =
        [
            "M/d/yyyy", "dd.MM.yyyy", "dddd, d. MMMM yyyy", "yyyy'年'M'月'd'日'", "yyyy'년' M'월' d'일'", "H.mm.ss", "h:mm:ss tt", "HH:mm:ss.fff", "d 'de' MMMM 'de' yyyy",
            "'a\"b' d", "dd/MM/yyyy HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "d MMMM yyyy 'г.'", "gg y MM dd",
        ];
        foreach (string pattern in patterns)
        {
            foreach (string separator in new[] { "/", ".", "-", "" })
            {
                string code = CulturePatternConverter.ConvertDatePattern(pattern, separator, ":");

                Assert.AreEqual(0, NumberFormatCode.Parse(code).Errors.Count, pattern + " -> " + code);
            }
        }
    }

    // ---- FromCultureInfo conversion on plain data: de-DE, ja-JP, en-GB ----

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromData_ForGermany_ConvertsPatternsAndCurrency()
    {
        var culture = NumberFormatCulture.FromData(s_de);

        Assert.AreEqual(",", culture.DecimalSeparator);
        Assert.AreEqual(".", culture.GroupSeparator);
        Assert.AreEqual("März", culture.MonthNames[2]);
        Assert.AreEqual("Mär", culture.AbbreviatedMonthNames[2]);
        Assert.AreEqual("Mittwoch", culture.DayNames[3]);
        Assert.AreEqual("Mi", culture.AbbreviatedDayNames[3]);
        Assert.AreEqual("dd\".\"mm\".\"yyyy", culture.ShortDatePattern);
        Assert.AreEqual("dddd, d\". \"mmmm yyyy", culture.LongDatePattern);
        Assert.AreEqual("hh:mm:ss", culture.LongTimePattern);
        Assert.AreEqual("dd\".\"mm\".\"yyyy", BuiltInNumberFormats.GetCode(14, culture));
        Assert.AreEqual("dd\".\"mm\".\"yyyy h:mm", BuiltInNumberFormats.GetCode(22, culture));
        Assert.AreEqual("#,##0 \"€\";-#,##0 \"€\"", BuiltInNumberFormats.GetCode(5, culture));
        Assert.AreEqual("#,##0 \"€\";[Red]-#,##0 \"€\"", BuiltInNumberFormats.GetCode(6, culture));
        Assert.AreEqual("#,##0.00 \"€\";-#,##0.00 \"€\"", BuiltInNumberFormats.GetCode(7, culture));
        Assert.AreEqual("#,##0.00 \"€\";[Red]-#,##0.00 \"€\"", BuiltInNumberFormats.GetCode(8, culture));
        Assert.AreEqual("_-* #,##0_-;-* #,##0_-;_-* \"-\"_-;_-@_-", BuiltInNumberFormats.GetCode(41, culture));
        Assert.AreEqual("_-* #,##0 \"€\"_-;-* #,##0 \"€\"_-;_-* \"-\" \"€\"_-;_-@_-", BuiltInNumberFormats.GetCode(42, culture));
        Assert.AreEqual("_-* #,##0.00_-;-* #,##0.00_-;_-* \"-\"??_-;_-@_-", BuiltInNumberFormats.GetCode(43, culture));
        Assert.AreEqual("_-* #,##0.00 \"€\"_-;-* #,##0.00 \"€\"_-;_-* \"-\"?? \"€\"_-;_-@_-", BuiltInNumberFormats.GetCode(44, culture));
        Assert.AreEqual("0", BuiltInNumberFormats.GetCode(1, culture));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromData_ForGermany_FormatsWithTheConvertedCodes()
    {
        var context = new NumberFormatContext(NumberFormatCulture.FromData(s_de));
        string Format(string code, double value)
        {
            return NumberFormatter.Format(value, NumberFormatCode.Parse(code), context).Text;
        }

        string Built(int id)
        {
            return BuiltInNumberFormats.GetCode(id, context.Culture)!;
        }

        Assert.AreEqual("1.234,50", Format(Built(4), 1234.5));
        Assert.AreEqual("1.234,50 €", Format(Built(7), 1234.5));
        Assert.AreEqual("-1.234,50 €", Format(Built(7), -1234.5));
        Assert.AreEqual("15.03.2023", Format(Built(14), Serial20230315));
        Assert.AreEqual("15.03.2023 13:30", Format(Built(22), Serial20230315 + 0.5625));
        Assert.AreEqual("Mittwoch, 15. März 2023", Format(context.Culture.LongDatePattern, Serial20230315));
        Assert.AreEqual("13:30:00", Format(context.Culture.LongTimePattern, Serial20230315 + 0.5625));
        Assert.AreEqual("15-Mär-23", Format(Built(15), Serial20230315));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromData_ForJapan_ConvertsPatternsAndCurrency()
    {
        var culture = NumberFormatCulture.FromData(s_ja);

        Assert.AreEqual("午前", culture.AMDesignator);
        Assert.AreEqual("午後", culture.PMDesignator);
        Assert.AreEqual("yyyy/mm/dd", culture.ShortDatePattern);
        Assert.AreEqual("yyyy\"年\"m\"月\"d\"日\"", culture.LongDatePattern);
        Assert.AreEqual("h:mm:ss", culture.LongTimePattern);
        Assert.AreEqual("yyyy/mm/dd h:mm", BuiltInNumberFormats.GetCode(22, culture));
        Assert.AreEqual("\"¥\"#,##0;-\"¥\"#,##0", BuiltInNumberFormats.GetCode(5, culture));
        Assert.AreEqual("\"¥\"#,##0.00;[Red]-\"¥\"#,##0.00", BuiltInNumberFormats.GetCode(8, culture));
        Assert.AreEqual("_-\"¥\"* #,##0_-;-\"¥\"* #,##0_-;_-\"¥\"* \"-\"_-;_-@_-", BuiltInNumberFormats.GetCode(42, culture));
        Assert.AreEqual("_-* #,##0.00_-;-* #,##0.00_-;_-* \"-\"??_-;_-@_-", BuiltInNumberFormats.GetCode(43, culture));

        var context = new NumberFormatContext(culture);

        Assert.AreEqual("2023/03/15", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(culture.ShortDatePattern), context).Text);
        Assert.AreEqual("2023年3月15日", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(culture.LongDatePattern), context).Text);
        Assert.AreEqual("1:30 午後", NumberFormatter.Format(Serial20230315 + 0.5625, NumberFormatCode.Parse("h:mm AM/PM"), context).Text);
        Assert.AreEqual("¥1,235", NumberFormatter.Format(1234.5, NumberFormatCode.Parse(BuiltInNumberFormats.GetCode(5, culture)!), context).Text.Replace("\"", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromData_ForBritain_ConvertsPatternsAndCurrency()
    {
        var culture = NumberFormatCulture.FromData(s_gb);

        Assert.AreEqual("dd/mm/yyyy", culture.ShortDatePattern);
        Assert.AreEqual("dd mmmm yyyy", culture.LongDatePattern);
        Assert.AreEqual("hh:mm:ss", culture.LongTimePattern);
        Assert.AreEqual("dd/mm/yyyy", BuiltInNumberFormats.GetCode(14, culture));
        Assert.AreEqual("dd/mm/yyyy h:mm", BuiltInNumberFormats.GetCode(22, culture));
        Assert.AreEqual("\"£\"#,##0;-\"£\"#,##0", BuiltInNumberFormats.GetCode(5, culture));
        Assert.AreEqual("\"£\"#,##0.00;-\"£\"#,##0.00", BuiltInNumberFormats.GetCode(7, culture));
        Assert.AreEqual("_-\"£\"* #,##0.00_-;-\"£\"* #,##0.00_-;_-\"£\"* \"-\"??_-;_-@_-", BuiltInNumberFormats.GetCode(44, culture));

        var context = new NumberFormatContext(culture);

        Assert.AreEqual("15/03/2023", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(BuiltInNumberFormats.GetCode(14, culture)!), context).Text);
        Assert.AreEqual("15 March 2023", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(culture.LongDatePattern), context).Text);
        Assert.AreEqual("1:30 pm", NumberFormatter.Format(Serial20230315 + 0.5625, NumberFormatCode.Parse("h:mm AM/PM"), context).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromData_ForUnitedStates_EqualsInvariant()
    {
        var us = new DotNetCultureData(
            ".",
            ",",
            NumberFormatCulture.Invariant.MonthNames,
            NumberFormatCulture.Invariant.AbbreviatedMonthNames,
            NumberFormatCulture.Invariant.DayNames,
            NumberFormatCulture.Invariant.AbbreviatedDayNames,
            "AM",
            "PM",
            "$",
            0,
            0,
            "M/d/yyyy",
            "dddd, MMMM d, yyyy",
            "h:mm:ss tt",
            "/",
            ":");

        Assert.AreEqual(NumberFormatCulture.Invariant, NumberFormatCulture.FromData(us));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromData_QuotesTheCurrencySymbol_UnlessItIsTheDollarSign()
    {
        DotNetCultureData data = s_gb with { CurrencySymbol = "US$", CurrencyPositivePattern = 0, CurrencyNegativePattern = 1 };

        Assert.AreEqual("\"US$\"#,##0;-\"US$\"#,##0", BuiltInNumberFormats.GetCode(5, NumberFormatCulture.FromData(data)));
        Assert.AreEqual("$#,##0;-$#,##0", BuiltInNumberFormats.GetCode(5, NumberFormatCulture.FromData(data with { CurrencySymbol = "$" })));
        Assert.AreEqual("#,##0;-#,##0", BuiltInNumberFormats.GetCode(5, NumberFormatCulture.FromData(data with { CurrencySymbol = string.Empty })));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    [DataRow(0, "$#,##0_);($#,##0)")]
    [DataRow(1, "$#,##0;-$#,##0")]
    [DataRow(2, "$#,##0;$-#,##0")]
    [DataRow(3, "$#,##0;$#,##0-")]
    [DataRow(4, "$#,##0_);(#,##0$)")]
    [DataRow(5, "$#,##0;-#,##0$")]
    [DataRow(6, "$#,##0;#,##0-$")]
    [DataRow(7, "$#,##0;#,##0$-")]
    [DataRow(8, "$#,##0;-#,##0 $")]
    [DataRow(9, "$#,##0;-$ #,##0")]
    [DataRow(10, "$#,##0;#,##0 $-")]
    [DataRow(11, "$#,##0;$ #,##0-")]
    [DataRow(12, "$#,##0;$ -#,##0")]
    [DataRow(13, "$#,##0;#,##0- $")]
    [DataRow(14, "$#,##0_);($ #,##0)")]
    [DataRow(15, "$#,##0_);(#,##0 $)")]
    [DataRow(16, "$#,##0_);($#,##0)")]
    [DataRow(-1, "$#,##0_);($#,##0)")]
    public void CurrencyCode_RendersEveryNegativePattern(int negativePattern, string expected)
    {
        // A "$" symbol keeps its plain form; the positive pattern 0 puts it first.
        Assert.AreEqual(expected, CulturePatternConverter.CurrencyCode(5, "$", 0, negativePattern));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void CurrencyCode_RendersEveryPositivePattern_AndRejectsOtherIds()
    {
        Assert.AreEqual("$#,##0;-#,##0$", CulturePatternConverter.CurrencyCode(5, "$", 0, 5));
        Assert.AreEqual("#,##0$;-#,##0$", CulturePatternConverter.CurrencyCode(5, "$", 1, 5));
        Assert.AreEqual("$ #,##0;-#,##0$", CulturePatternConverter.CurrencyCode(5, "$", 2, 5));
        Assert.AreEqual("#,##0 $;-#,##0$", CulturePatternConverter.CurrencyCode(5, "$", 3, 5));
        Assert.AreEqual("$#,##0;-#,##0$", CulturePatternConverter.CurrencyCode(5, "$", 9, 5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CulturePatternConverter.CurrencyCode(9, "$", 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CulturePatternConverter.CurrencyCode(40, "$", 0, 0));
    }

    // ---- Real CultureInfo (the InvariantGlobalizationOff configuration) ----

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromCultureInfo_ForTheInvariantCulture_ReadsTheDotNetInvariantData()
    {
        var culture = NumberFormatCulture.FromCultureInfo(CultureInfo.InvariantCulture);

        Assert.AreEqual(".", culture.DecimalSeparator);
        Assert.AreEqual(",", culture.GroupSeparator);
        Assert.AreEqual("January", culture.MonthNames[0]);
        Assert.AreEqual("Dec", culture.AbbreviatedMonthNames[11]);
        Assert.AreEqual("Sunday", culture.DayNames[0]);
        Assert.AreEqual("Sat", culture.AbbreviatedDayNames[6]);
        Assert.AreEqual("AM", culture.AMDesignator);
        Assert.AreEqual("PM", culture.PMDesignator);
        Assert.AreEqual("mm/dd/yyyy", culture.ShortDatePattern);
        Assert.AreEqual("dddd, dd mmmm yyyy", culture.LongDatePattern);
        Assert.AreEqual("hh:mm:ss", culture.LongTimePattern);
        Assert.AreEqual("\"¤\"#,##0_);(\"¤\"#,##0)", BuiltInNumberFormats.GetCode(5, culture));
        Assert.AreEqual(CultureInfo.InvariantCulture.NumberFormat.CurrencySymbol, culture.CurrencySymbol);
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromCultureInfo_ForGermanyJapanAndBritain_ConvertsThePatterns()
    {
        TestGlobalization.RequireCultureData();
        var de = NumberFormatCulture.FromCultureInfo(new CultureInfo("de-DE"));
        var ja = NumberFormatCulture.FromCultureInfo(new CultureInfo("ja-JP"));
        var gb = NumberFormatCulture.FromCultureInfo(new CultureInfo("en-GB"));

        Assert.AreEqual(",", de.DecimalSeparator);
        Assert.AreEqual(".", de.GroupSeparator);
        Assert.AreEqual("März", de.MonthNames[2]);
        Assert.AreEqual("dd\".\"mm\".\"yyyy", de.ShortDatePattern);
        Assert.AreEqual("dd\".\"mm\".\"yyyy", BuiltInNumberFormats.GetCode(14, de));
        Assert.AreEqual("hh:mm:ss", de.LongTimePattern);
        StringAssert.Contains(BuiltInNumberFormats.GetCode(7, de)!, "\"€\"");
        Assert.AreEqual("yyyy/mm/dd", ja.ShortDatePattern);
        StringAssert.StartsWith(ja.LongDatePattern, "yyyy\"年\"m\"月\"d\"日\"", StringComparison.Ordinal);
        Assert.AreEqual("dd/mm/yyyy", gb.ShortDatePattern);
        Assert.AreEqual("dd/mm/yyyy h:mm", BuiltInNumberFormats.GetCode(22, gb));
        StringAssert.Contains(BuiltInNumberFormats.GetCode(5, gb)!, "\"£\"");

        var context = new NumberFormatContext(de);

        Assert.AreEqual("15.03.2023", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(BuiltInNumberFormats.GetCode(14, de)!), context).Text);
        Assert.AreEqual("Mittwoch, 15. März 2023", NumberFormatter.Format(Serial20230315, NumberFormatCode.Parse(de.LongDatePattern), context).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    public void FromCultureInfo_ForEveryInstalledCulture_ProducesCodesThatParse()
    {
        TestGlobalization.RequireCultureData();
        var failures = new List<string>();
        foreach (CultureInfo info in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            var culture = NumberFormatCulture.FromCultureInfo(info);
            for (int id = 0; id <= 81; id++)
            {
                string? code = BuiltInNumberFormats.GetCode(id, culture);
                if (code is not null && NumberFormatCode.Parse(code).Errors.Count > 0)
                {
                    failures.Add(info.Name + " ID " + id.ToString(CultureInfo.InvariantCulture) + ": " + code);
                }
            }

            foreach (string code in new[] { culture.LongDatePattern, culture.LongTimePattern })
            {
                if (NumberFormatCode.Parse(code).Errors.Count > 0)
                {
                    failures.Add(info.Name + ": " + code);
                }
            }
        }

        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures.Take(20)));
    }

    [TestMethod]
    [Requirement("FR-CHM-369")]
    [Requirement("IR-CHM-006")]
    public void BuiltInCodesAndFormatting_IgnoreTheHostCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo originalUi = CultureInfo.CurrentUICulture;
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);
        string Snapshot()
        {
            var lines = new List<string>();
            for (int id = 0; id <= 100; id++)
            {
                string? code = BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant);
                lines.Add(code is null ? "null" : code + " => " + NumberFormatter.Format(Serial20230315 + 0.5625, NumberFormatCode.Parse(code), context).Text + " | " + NumberFormatter.Format(-1234.5678, NumberFormatCode.Parse(code), context).Text);
            }

            lines.Add(NumberFormatCulture.FromCultureInfo(new CultureInfo("de-DE")).ToString());
            lines.Add(string.Join("|", NumberFormatCulture.FromCultureInfo(new CultureInfo("ja-JP")).BuiltInCodes.Values));
            return string.Join("\n", lines);
        }

        string expected = Snapshot();
        try
        {
            foreach (string name in new[] { "de-DE", "ja-JP", "ar-SA", "th-TH" })
            {
                var other = new CultureInfo(name);
                CultureInfo.CurrentCulture = other;
                CultureInfo.CurrentUICulture = other;

                Assert.AreEqual(expected, Snapshot(), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }
}
