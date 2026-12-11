// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of date and time sections (T16.24.06, FR-CHM-365, TR-CHM-013, spec 16 sections 6.13.9 and 6.14). Expected texts come from
/// the pair files of <c>corpus/charts/numfmt/</c>, from rows derived by hand from the rules of the spec (each group names the
/// rule), and from a reference that shares no code with the formatter: a tokenizer of its own, the 15-digit serial as a
/// <see cref="decimal"/>, and civil-calendar arithmetic on day counts with the two quirks of the 1900 system (serial 0 and the
/// serial 60) added by hand. No <see cref="DateTime"/> is involved.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DateTimeFormatTests
{
    private const double Limit1900 = 2_958_466;
    private const double Limit1904 = 2_957_004;

    private static readonly string[] s_monthNames = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] s_dayNames = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    private static readonly NumberFormatContext s_context1900 = new(NumberFormatCulture.Invariant, DateSystem.Excel1900);
    private static readonly NumberFormatContext s_context1904 = new(NumberFormatCulture.Invariant, DateSystem.Excel1904);

    private enum RefKind
    {
        Literal,
        Year,
        Month,
        Day,
        Hour,
        Minute,
        Second,
        Fraction,
        AmPm,
        Elapsed,
    }

    public TestContext TestContext { get; set; } = null!;

    // ---- The pair files ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void CorpusPairs_GiveTheTextOfExcel()
    {
        // The pairs with a locale tag for another language than en-US need the name tables of T16.24.07 and the tag selection of
        // T16.24.08: locale.tsv has six of them, [$-407], [$-40C] and [$-C0A] with mmmm and dddd, which are left to those tasks.
        var perFile = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var dates = FormatPairs.LoadAll().Where(p => PairFormatting.HasSection(p, NumberFormatSectionKind.DateTime)).ToList();
        var covered = dates.Where(p => !p.Code.StartsWith("[$-", StringComparison.Ordinal) || p.Code.StartsWith("[$-409]", StringComparison.Ordinal)).ToList();
        List<string> failures = PairFormatting.Run(covered, perFile);
        foreach ((string file, int count) in perFile)
        {
            TestContext.WriteLine(file + ": " + count.ToString(CultureInfo.InvariantCulture) + " pairs run");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
        Assert.AreEqual(6, dates.Count - covered.Count);
        Assert.AreEqual(1, perFile["colors.tsv"]);
        Assert.AreEqual(83, perFile["dates-1900.tsv"]);
        Assert.AreEqual(21, perFile["dates-1904.tsv"]);
        Assert.AreEqual(24, perFile["elapsed.tsv"]);
        Assert.AreEqual(2, perFile["locale.tsv"]);
    }

    // ---- Dates derived by hand from sections 6.13.9 and 6.14 ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void Dates1900_AreTheCalendarDateOfTheSerial()
    {
        // Section 6.14.2: serial 0 is 1900-01-00, serial 60 is the day 1900-02-29 that did not exist, and from 61 on
        // the serial counts days from 1900-03-01 (61).
        Case[] cases =
        [
            new("yyyy-mm-dd", 0, "1900-01-00"), new("yyyy-mm-dd", 1, "1900-01-01"), new("yyyy-mm-dd", 2, "1900-01-02"), new("yyyy-mm-dd", 31, "1900-01-31"),
            new("yyyy-mm-dd", 32, "1900-02-01"), new("yyyy-mm-dd", 59, "1900-02-28"), new("yyyy-mm-dd", 60, "1900-02-29"), new("yyyy-mm-dd", 61, "1900-03-01"),
            new("yyyy-mm-dd", 62, "1900-03-02"), new("yyyy-mm-dd", 91, "1900-03-31"), new("yyyy-mm-dd", 92, "1900-04-01"), new("yyyy-mm-dd", 365, "1900-12-30"),
            new("yyyy-mm-dd", 366, "1900-12-31"), new("yyyy-mm-dd", 367, "1901-01-01"), new("yyyy-mm-dd", 731, "1901-12-31"), new("yyyy-mm-dd", 732, "1902-01-01"),
            new("yyyy-mm-dd", 1461, "1903-12-31"), new("yyyy-mm-dd", 1462, "1904-01-01"), new("yyyy-mm-dd", 1827, "1904-12-31"), new("yyyy-mm-dd", 1828, "1905-01-01"),
            new("yyyy-mm-dd", 25569, "1970-01-01"), new("yyyy-mm-dd", 36525, "1999-12-31"), new("yyyy-mm-dd", 36526, "2000-01-01"), new("yyyy-mm-dd", 36585, "2000-02-29"),
            new("yyyy-mm-dd", 36586, "2000-03-01"), new("yyyy-mm-dd", 36891, "2000-12-31"), new("yyyy-mm-dd", 36892, "2001-01-01"), new("yyyy-mm-dd", 40000, "2009-07-06"),
            new("yyyy-mm-dd", 43831, "2020-01-01"), new("yyyy-mm-dd", 44197, "2021-01-01"), new("yyyy-mm-dd", 44562, "2022-01-01"), new("yyyy-mm-dd", 44927, "2023-01-01"),
            new("yyyy-mm-dd", 45000, "2023-03-15"), new("yyyy-mm-dd", 45351, "2024-02-29"), new("yyyy-mm-dd", 47484, "2030-01-01"), new("yyyy-mm-dd", 73050, "2099-12-31"),
            new("yyyy-mm-dd", 73051, "2100-01-01"), new("yyyy-mm-dd", 73109, "2100-02-28"), new("yyyy-mm-dd", 73110, "2100-03-01"), new("yyyy-mm-dd", 2958464, "9999-12-30"),
            new("yyyy-mm-dd", 2958465, "9999-12-31"), new("yyyy-mm-dd", 2958465.4, "9999-12-31"), new("yyyy-mm-dd", 0.4, "1900-01-00"), new("yyyy-mm-dd", 59.6, "1900-02-28"),
            new("yyyy-mm-dd", 60.5, "1900-02-29"), new("yyyy-mm-dd", 45000.999, "2023-03-15"), new("yyyy-mm-dd", 45000.99999, "2023-03-15"), new("yyyy-mm-dd", 45000.999999, "2023-03-16"),
        ];

        AssertCases(DateSystem.Excel1900, cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void Dates1904_AreTheCalendarDateOfTheSerial()
    {
        // Section 6.14.1: serial 0 is 1904-01-01 and the limit is 2,957,004 (9999-12-31 is 2,957,003).
        Case[] cases =
        [
            new("yyyy-mm-dd", 0, "1904-01-01"), new("yyyy-mm-dd", 1, "1904-01-02"), new("yyyy-mm-dd", 30, "1904-01-31"), new("yyyy-mm-dd", 31, "1904-02-01"),
            new("yyyy-mm-dd", 58, "1904-02-28"), new("yyyy-mm-dd", 59, "1904-02-29"), new("yyyy-mm-dd", 60, "1904-03-01"), new("yyyy-mm-dd", 365, "1904-12-31"),
            new("yyyy-mm-dd", 366, "1905-01-01"), new("yyyy-mm-dd", 730, "1905-12-31"), new("yyyy-mm-dd", 731, "1906-01-01"), new("yyyy-mm-dd", 1460, "1907-12-31"),
            new("yyyy-mm-dd", 1461, "1908-01-01"), new("yyyy-mm-dd", 1462, "1908-01-02"), new("yyyy-mm-dd", 24107, "1970-01-01"), new("yyyy-mm-dd", 35063, "1999-12-31"),
            new("yyyy-mm-dd", 35064, "2000-01-01"), new("yyyy-mm-dd", 35123, "2000-02-29"), new("yyyy-mm-dd", 35124, "2000-03-01"), new("yyyy-mm-dd", 43465, "2023-01-01"),
            new("yyyy-mm-dd", 43538, "2023-03-15"), new("yyyy-mm-dd", 71589, "2100-01-01"), new("yyyy-mm-dd", 71648, "2100-03-01"), new("yyyy-mm-dd", 2957002, "9999-12-30"),
            new("yyyy-mm-dd", 2957003, "9999-12-31"), new("yyyy-mm-dd", 2957003.4, "9999-12-31"), new("yyyy-mm-dd", 0.6, "1904-01-01"), new("yyyy-mm-dd", 43465.99999, "2023-01-01"),
            new("yyyy-mm-dd", 43465.999999, "2023-01-02"),
        ];

        AssertCases(DateSystem.Excel1904, cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void DateTokens_GiveTheFormsOfTheTable()
    {
        // Section 6.13.9, step 4: y and yy are two digits, yyy and longer four; m and d without or with a leading zero; names.
        Case[] cases =
        [
            new("y", 36526, "00"), new("yy", 36526, "00"), new("yyy", 36526, "2000"), new("yyyy", 36526, "2000"), new("yyyyy", 36526, "2000"), new("yy", 45000, "23"),
            new("y", 28000, "76"), new("yyyy", 1, "1900"), new("yyyy", 2958465, "9999"), new("yy", 2958465, "99"),
            new("m", 45000, "3"), new("mm", 45000, "03"), new("mmm", 45000, "Mar"), new("mmmm", 45000, "March"), new("mmmmm", 45000, "M"), new("mmmmmm", 45000, "March"),
            new("mmmmmmm", 45000, "March"), new("m", 45283, "12"), new("mmmm", 45283, "December"), new("mmmmm", 45283, "D"), new("mmm", 44927, "Jan"), new("mmmmm", 44927, "J"),
            new("mmmmm", 45017, "A"), new("mmm", 45170, "Sep"), new("mmmm", 45170, "September"),
            new("d", 45000, "15"), new("d", 44928, "2"), new("dd", 44928, "02"), new("dd", 45000, "15"), new("d", 44957, "31"), new("dd", 0, "00"), new("d", 0, "0"),
            new("ddd", 45000, "Wed"), new("dddd", 45000, "Wednesday"), new("ddddd", 45000, "Wednesday"), new("ddd", 44927, "Sun"), new("dddd", 44927, "Sunday"),
            new("dddd", 36526, "Saturday"), new("ddd", 36526, "Sat"), new("dddd", 25569, "Thursday"), new("dddd", 2958465, "Friday"),
            new("dddd", 0, "Saturday"), new("dddd", 1, "Sunday"), new("dddd", 2, "Monday"), new("dddd", 3, "Tuesday"), new("dddd", 4, "Wednesday"), new("dddd", 5, "Thursday"),
            new("dddd", 6, "Friday"), new("dddd", 7, "Saturday"), new("dddd", 59, "Tuesday"), new("dddd", 60, "Wednesday"), new("dddd", 61, "Thursday"), new("ddd", 60, "Wed"),
            new("d/m/yy", 45000, "15/3/23"), new("dd/mm/yy", 45000, "15/03/23"), new("m/d/yyyy", 45000, "3/15/2023"), new("mmm d, yyyy", 45000, "Mar 15, 2023"),
            new("dddd, mmmm d, yyyy", 45000, "Wednesday, March 15, 2023"), new("d-mmm-yy", 45000, "15-Mar-23"), new("yyyy\"/\"mm", 45000, "2023/03"),
            new("yyyy\\-mm\\-dd", 45000, "2023-03-15"), new("d\" of \"mmmm", 45000, "15 of March"), new("yyyy-mm-dd\\Thh:mm:ss", 45000.5, "2023-03-15T12:00:00"),
            new("[Red]yyyy", 45000, "2023"), new("[Red]d/m", 45000, "15/3"),
        ];

        AssertCases(DateSystem.Excel1900, cases);
        Assert.AreEqual("Friday", NumberFormatter.Format(0, NumberFormatCode.Parse("dddd"), s_context1904).Text);
        Assert.AreEqual("Saturday", NumberFormatter.Format(1, NumberFormatCode.Parse("dddd"), s_context1904).Text);
        Assert.AreEqual("Sunday", NumberFormatter.Format(2, NumberFormatCode.Parse("dddd"), s_context1904).Text);
        Assert.AreEqual("Friday", NumberFormatter.Format(2957003, NumberFormatCode.Parse("dddd"), s_context1904).Text);
        Assert.AreEqual("Sat", NumberFormatter.Format(35064, NumberFormatCode.Parse("ddd"), s_context1904).Text);
    }

    // ---- Times derived by hand from section 6.13.9 ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void Times_RoundToTheSecondAndCarry()
    {
        // Step 2: the serial rounds to the nearest second (half away from zero) and the carry runs into minutes, hours and days.
        Case[] cases =
        [
            new("hh:mm:ss", 0, "00:00:00"), new("hh:mm:ss", 0.5, "12:00:00"), new("hh:mm:ss", 0.25, "06:00:00"), new("hh:mm:ss", 0.75, "18:00:00"), new("h:mm:ss", 0.1, "2:24:00"),
            new("hh:mm:ss", 1.0 / 3, "08:00:00"), new("h:mm:ss", 0.9, "21:36:00"), new("hh:mm:ss", 1.0 / 86400, "00:00:01"), new("hh:mm:ss", 0.5 / 86400, "00:00:01"),
            new("hh:mm:ss", 0.4 / 86400, "00:00:00"), new("hh:mm:ss", 0.00001, "00:00:01"), new("hh:mm:ss", 0.000005, "00:00:00"), new("hh:mm:ss", 59.0 / 86400, "00:00:59"),
            new("hh:mm:ss", 60.0 / 86400, "00:01:00"), new("hh:mm:ss", 3599.0 / 86400, "00:59:59"), new("hh:mm:ss", 3600.0 / 86400, "01:00:00"), new("hh:mm:ss", 86399.0 / 86400, "23:59:59"),
            new("hh:mm:ss", 86399.4 / 86400, "23:59:59"), new("hh:mm:ss", 86399.6 / 86400, "00:00:00"), new("hh:mm:ss", 0.99999999, "00:00:00"), new("hh:mm:ss", 1.5, "12:00:00"),
            new("hh:mm:ss", 45000.75, "18:00:00"), new("h", 0.5, "12"), new("h", 0.0, "0"), new("hh", 0.0, "00"), new("h", 0.999, "23"), new("m", 0.0, "1"),
            new("h:m", 0.51, "12:14"), new("h:mm", (10.0 / 24) + (29.0 / 1440) + (59.0 / 86400), "10:29"), new("h:mm", (10.0 / 24) + (29.0 / 1440) + (59.6 / 86400), "10:30"),
            new("h:mm:ss", (10.0 / 24) + (29.0 / 1440) + (59.6 / 86400), "10:30:00"), new("mm:ss", 0.0001, "00:09"), new("m:ss", 0.005, "7:12"), new("[Blue]hh:mm", 0.5, "12:00"),
            new("yyyy-mm-dd hh:mm:ss", 44926.99999999, "2023-01-01 00:00:00"), new("yyyy-mm-dd hh:mm:ss", 44926.9999999, "2023-01-01 00:00:00"),
            new("yyyy-mm-dd hh:mm:ss", 44926.999, "2022-12-31 23:58:34"), new("yyyy-mm-dd hh:mm:ss", 59.99999999, "1900-02-29 00:00:00"), new("yyyy-mm-dd hh:mm:ss", 60.99999999, "1900-03-01 00:00:00"),
            new("yyyy-mm-dd hh:mm:ss", 365.99999999, "1900-12-31 00:00:00"), new("yyyy-mm-dd hh:mm:ss", 2958465.5, "9999-12-31 12:00:00"),
            new("yyyy-mm-dd hh:mm:ss", 2958465.99999999, "9999-12-31 23:59:59"), new("yyyy-mm-dd hh:mm:ss.00", 2958465.99999999, "9999-12-31 23:59:59.99"),
            new("yyyy-mm-dd hh:mm:ss", 2958465.9999999, "9999-12-31 23:59:59"),
        ];

        AssertCases(DateSystem.Excel1900, cases);
        Assert.AreEqual("9999-12-31 23:59:59", NumberFormatter.Format(2957003.99999999, NumberFormatCode.Parse("yyyy-mm-dd hh:mm:ss"), s_context1904).Text);
        Assert.AreEqual("1904-01-02 00:00:00", NumberFormatter.Format(0.99999999, NumberFormatCode.Parse("yyyy-mm-dd hh:mm:ss"), s_context1904).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void TwelveHourClock_UsesTheDesignatorsOfTheCulture()
    {
        // Under a 12-hour designator the hour is 1 to 12; noon is 12 PM and midnight 12 AM; am/pm and a/p keep the case written.
        Case[] cases =
        [
            new("h:mm AM/PM", 0, "12:00 AM"), new("h:mm AM/PM", 0.5, "12:00 PM"), new("h:mm AM/PM", 0.25, "6:00 AM"), new("h:mm AM/PM", 0.75, "6:00 PM"),
            new("hh:mm AM/PM", 0.75, "06:00 PM"), new("hh:mm:ss AM/PM", 0.999999, "12:00:00 AM"), new("hh:mm:ss AM/PM", 86399.0 / 86400, "11:59:59 PM"),
            new("h:mm AM/PM", 0.4999999, "12:00 PM"), new("h:mm AM/PM", 0.49999, "11:59 AM"), new("h AM/PM", 0.5, "12 PM"), new("h AM/PM", 1.0 / 24, "1 AM"),
            new("h AM/PM", 13.0 / 24, "1 PM"), new("h AM/PM", 11.0 / 24, "11 AM"), new("h AM/PM", 23.0 / 24, "11 PM"), new("hh AM/PM", 1.0 / 24, "01 AM"),
            new("AM/PM h", 0.75, "PM 6"), new("h:mm A/P", 0.25, "6:00 A"), new("h:mm A/P", 0.75, "6:00 P"), new("h:mm a/p", 0.25, "6:00 a"), new("h:mm a/p", 0.75, "6:00 p"),
            new("h:mm am/pm", 0.25, "6:00 am"), new("h:mm am/pm", 0.75, "6:00 pm"), new("h:mm AM/PM", 45000.75, "6:00 PM"), new("m/d/yyyy h:mm AM/PM", 45000.75, "3/15/2023 6:00 PM"),
            new("mm AM/PM", 0.5, "01 PM"), new("h:mm:ss.0 AM/PM", 0.5, "12:00:00.0 PM"), new("h:mm:ss.00 AM/PM", 0.99999999, "12:00:00.00 AM"),
        ];

        AssertCases(DateSystem.Excel1900, cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void FractionalSeconds_RoundToTheLastDigitShown()
    {
        // Step 2: with k fractional-second digits the serial rounds to 10^-k second, and the digits are those of the rounded value.
        Case[] cases =
        [
            new("h:mm:ss.0", 0.123456789, "2:57:46.7"), new("h:mm:ss.00", 0.123456789, "2:57:46.67"), new("h:mm:ss.000", 0.123456789, "2:57:46.667"),
            new("h:mm:ss.0000", 0.123456789, "2:57:46.6666"), new("h:mm:ss.000000", 0.123456789, "2:57:46.666570"), new("mm:ss.0", 1.0 / 86400, "00:01.0"),
            new("mm:ss.00", 1.5 / 86400, "00:01.50"), new("mm:ss.000", 1.5 / 86400, "00:01.500"), new("mm:ss.0", 0.04 / 86400, "00:00.0"), new("mm:ss.0", 0.05 / 86400, "00:00.1"),
            new("mm:ss.0", 0.06 / 86400, "00:00.1"), new("mm:ss.00", 0.005 / 86400, "00:00.01"), new("mm:ss.00", 0.004 / 86400, "00:00.00"), new("mm:ss.000", 0.0005 / 86400, "00:00.001"),
            new("hh:mm:ss.0", 0.99999999, "00:00:00.0"), new("hh:mm:ss.00", 0.99999999, "00:00:00.00"), new("hh:mm:ss.000", 0.99999999, "23:59:59.999"),
            new("hh:mm:ss.0", 86399.96 / 86400, "00:00:00.0"), new("hh:mm:ss.0", 86399.94 / 86400, "23:59:59.9"), new("hh:mm:ss.00", 86399.996 / 86400, "00:00:00.00"),
            new("hh:mm:ss.00", 86399.994 / 86400, "23:59:59.99"), new("ss.000", 0.5, "00.000"), new("ss.0", 0.0000115740740740741, "01.0"), new("s.0", 5.0 / 86400, "5.0"),
            new("yyyy-mm-dd hh:mm:ss.0", 44926.99999999, "2023-01-01 00:00:00.0"), new("yyyy-mm-dd hh:mm:ss.000", 44926.99999999, "2022-12-31 23:59:59.999"),
            new("hh:mm:ss.0 \"s\"", 0.5, "12:00:00.0 s"),
        ];

        AssertCases(DateSystem.Excel1900, cases);
        var comma = new NumberFormatContext(new NumberFormatCulture { DecimalSeparator = "," }, DateSystem.Excel1900);
        Assert.AreEqual("2:57:46,667", NumberFormatter.Format(0.123456789, NumberFormatCode.Parse("h:mm:ss.000"), comma).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void ElapsedTimes_AreTruncatedTotalsAndTheRestShowsTheRemainder()
    {
        // [h], [m] and [s] are totals, truncated after the rounding of step 2; later m and s tokens show the remainder.
        Case[] cases =
        [
            new("[h]:mm", 1.5, "36:00"), new("[h]:mm:ss", 45000.5, "1080012:00:00"), new("[h]", 0.5, "12"), new("[h]", 0, "0"), new("[hh]", 0, "00"), new("[hhh]", 0.5, "012"),
            new("[h]", 1, "24"), new("[h]", 0.99999999, "24"), new("[h]", 0.9999, "23"), new("[m]", 0.5, "720"), new("[m]", (1.0 / 1440) - (0.1 / 86400), "1"), new("[mm]", 0.0001, "00"),
            new("[s]", 1, "86400"), new("[s]", 0.5 / 86400, "1"), new("[s]", 0.4 / 86400, "0"), new("[ss]", 0.5, "43200"), new("[ssssss]", 0.5, "043200"),
            new("[mm]:ss", 0.0001, "00:09"), new("[m]:ss", 0.5, "720:00"), new("[m]:ss", (1.0 / 1440) + (5.0 / 86400), "1:05"), new("[hh]:mm:ss", 1.0001, "24:00:09"),
            new("[h]:mm:ss", 0.99999999, "24:00:00"), new("[h]:mm", (10.0 / 24) + (29.0 / 1440) + (59.6 / 86400), "10:30"), new("[h]:mm:ss.0", 1.0 / 3, "8:00:00.0"),
            new("[s].00", 1.0 / 86400, "1.00"), new("[s].0", 1.56 / 86400, "1.6"), new("[h]\" h\"", 2, "48 h"), new("[Red][h]:mm", 0.5, "12:00"),
            new("[h]:mm:ss", 1e10, "240000000000:00:00"), new("[h]", 1e15, "24000000000000000"), new("[h]", 1e17, "2400000000000000000"), new("[m]", 1e17, "144000000000000000000"),
            new("[s]", 1e17, "8640000000000000000000"), new("[h]", 123456789012, "2962962936288"), new("[s]", 1234567.25, "106666610400"),
            new("[h]:mm", 2958466, "71003184:00"), new("[h]:mm", 5000000, "120000000:00"),
        ];

        AssertCases(DateSystem.Excel1900, cases);
        AssertCases(DateSystem.Excel1904, [new("[h]:mm", 1.5, "36:00"), new("[h]", 5000000, "120000000"), new("[s]", 0.5, "43200")]);
    }

    // ---- Overflow ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void SerialsOutsideTheDateSystem_ShowAsGeneralWithOverflow()
    {
        // Step 1: a serial below 0 or at or above the limit is shown as General and sets Overflow; no color applies.
        (string Code, double Value, DateSystem System, string Expected)[] cases =
        [
            ("yyyy-mm-dd", -1, DateSystem.Excel1900, "-1"), ("yyyy-mm-dd", -0.5, DateSystem.Excel1900, "-0.5"), ("hh:mm:ss", -0.25, DateSystem.Excel1900, "-0.25"),
            ("yyyy-mm-dd", 2958466, DateSystem.Excel1900, "2958466"), ("yyyy-mm-dd", 2958466.5, DateSystem.Excel1900, "2958466.5"), ("yyyy-mm-dd", 1e10, DateSystem.Excel1900, "1E+10"),
            ("h:mm", 2958466, DateSystem.Excel1900, "2958466"), ("[Red]yyyy", -3, DateSystem.Excel1900, "-3"), ("yyyy-mm-dd", 2957004, DateSystem.Excel1904, "2957004"),
            ("yyyy-mm-dd", 2958465, DateSystem.Excel1904, "2958465"), ("yyyy-mm-dd", -1, DateSystem.Excel1904, "-1"), ("dddd", 3000000, DateSystem.Excel1904, "3000000"),
            ("[h]:mm:ss yyyy", 2958466, DateSystem.Excel1900, "2958466"), ("[h]:mm yyyy", -1, DateSystem.Excel1900, "-1"), ("[h]", -1, DateSystem.Excel1900, "-1"), ("[s]", -0.5, DateSystem.Excel1904, "-0.5"),
        ];

        foreach ((string code, double value, DateSystem system, string expected) in cases)
        {
            FormattedValue result = NumberFormatter.Format(value, NumberFormatCode.Parse(code), system == DateSystem.Excel1900 ? s_context1900 : s_context1904);
            Assert.AreEqual(expected, result.Text, code + " " + value.ToString("R", CultureInfo.InvariantCulture));
            Assert.IsTrue(result.Overflow, code);
            Assert.IsNull(result.Color, code);
        }

        // An elapsed-only section accepts any serial of 0 or more that its 128-bit arithmetic holds: below 10^18.
        FormattedValue elapsedLimit = NumberFormatter.Format(1e18, NumberFormatCode.Parse("[h]"), s_context1900);
        Assert.IsTrue(elapsedLimit.Overflow);
        Assert.IsFalse(NumberFormatter.Format(9e17, NumberFormatCode.Parse("[h]"), s_context1900).Overflow);

        // The limits are exclusive: the last serial shows, the next is Overflow.
        Assert.IsFalse(NumberFormatter.Format(2958465.4, NumberFormatCode.Parse("yyyy"), s_context1900).Overflow);
        Assert.IsFalse(NumberFormatter.Format(2957003.4, NumberFormatCode.Parse("yyyy"), s_context1904).Overflow);
        Assert.IsFalse(NumberFormatter.Format(0, NumberFormatCode.Parse("yyyy"), s_context1900).Overflow);
        Assert.IsFalse(NumberFormatter.Format(-0.0, NumberFormatCode.Parse("yyyy"), s_context1900).Overflow);
        Assert.IsTrue(NumberFormatter.Format(Limit1900, NumberFormatCode.Parse("yyyy"), s_context1900).Overflow);
        Assert.IsTrue(NumberFormatter.Format(Limit1904, NumberFormatCode.Parse("yyyy"), s_context1904).Overflow);

        // A color applies to a value that fits.
        FormattedValue green = NumberFormatter.Format(45000, NumberFormatCode.Parse("[Green]yyyy"), s_context1900);
        Assert.AreEqual("2023", green.Text);
        Assert.AreEqual(new NumberFormatColor(4), green.Color);
        Assert.IsFalse(green.Overflow);
    }

    // ---- Cultures ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void Names_ComeFromTheCultureOfTheContext()
    {
        var culture = new NumberFormatCulture
        {
            MonthNames = ["jan", "feb", "mar", "apr", "mai", "jun", "jul", "aug", "sep", "okt", "nov", "des"],
            AbbreviatedMonthNames = ["ja", "fe", "ma", "ap", "mi", "ju", "jl", "au", "se", "ok", "no", "de"],
            DayNames = ["sondag", "mandag", "tirsdag", "onsdag", "torsdag", "fredag", "lordag"],
            AbbreviatedDayNames = ["so", "ma", "ti", "on", "to", "fr", "lo"],
            AMDesignator = "fm",
            PMDesignator = "em",
        };
        var context = new NumberFormatContext(culture, DateSystem.Excel1900);
        Assert.AreEqual("onsdag 15 mar (ma) 2023 6:00 em", NumberFormatter.Format(45000.75, NumberFormatCode.Parse("dddd d mmmm (mmm) yyyy h:mm AM/PM"), context).Text);
        Assert.AreEqual("on m 12:00 fm", NumberFormatter.Format(45000, NumberFormatCode.Parse("ddd mmmmm h:mm AM/PM"), context).Text);
        Assert.AreEqual("ma", NumberFormatter.Format(45000, NumberFormatCode.Parse("mmm"), context).Text);
        Assert.AreEqual("m", NumberFormatter.Format(45000, NumberFormatCode.Parse("mmmmm"), context).Text);
        Assert.AreEqual("6:00 pm", NumberFormatter.Format(0.75, NumberFormatCode.Parse("h:mm am/pm"), context).Text);
        Assert.AreEqual("6:00 P", NumberFormatter.Format(0.75, NumberFormatCode.Parse("h:mm A/P"), context).Text);
        Assert.AreEqual("12:00 fm", NumberFormatter.Format(0, NumberFormatCode.Parse("h:mm AM/PM"), context).Text);

        // The fifth form takes the first letter of the full name, also when the letter is a surrogate pair.
        var pairs = new NumberFormatCulture
        {
            MonthNames = ["\U00010400a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l"],
        };
        Assert.AreEqual("\U00010400", NumberFormatter.Format(44927, NumberFormatCode.Parse("mmmmm"), new NumberFormatContext(pairs)).Text);

        // An empty designator is allowed.
        var empty = new NumberFormatCulture { AMDesignator = string.Empty, PMDesignator = string.Empty };
        Assert.AreEqual("12:00 ", NumberFormatter.Format(0, NumberFormatCode.Parse("h:mm AM/PM"), new NumberFormatContext(empty)).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void Culture_NameListsAreValidatedCopiedAndDefaultToEnglish()
    {
        NumberFormatCulture invariant = NumberFormatCulture.Invariant;
        CollectionAssert.AreEqual(s_monthNames, invariant.MonthNames.ToArray());
        CollectionAssert.AreEqual(s_dayNames, invariant.DayNames.ToArray());
        CollectionAssert.AreEqual(s_monthNames.Select(n => n[..3]).ToArray(), invariant.AbbreviatedMonthNames.ToArray());
        CollectionAssert.AreEqual(s_dayNames.Select(n => n[..3]).ToArray(), invariant.AbbreviatedDayNames.ToArray());
        Assert.AreEqual("AM", invariant.AMDesignator);
        Assert.AreEqual("PM", invariant.PMDesignator);

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { MonthNames = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { AbbreviatedMonthNames = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { DayNames = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { AbbreviatedDayNames = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { AMDesignator = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { PMDesignator = null! });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { MonthNames = s_monthNames.Take(11).ToArray() });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { AbbreviatedMonthNames = new string[13] });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { DayNames = s_dayNames.Take(6).ToArray() });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new NumberFormatCulture { AbbreviatedDayNames = [] });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NumberFormatCulture { DayNames = ["a", "b", "c", "d", "e", "f", null!] });

        // A list that the caller changes afterwards does not change the culture.
        string[] mine = [.. s_monthNames];
        var culture = new NumberFormatCulture { MonthNames = mine };
        mine[0] = "changed";
        Assert.AreEqual("January", culture.MonthNames[0]);
        Assert.AreEqual(12, culture.MonthNames.Count);
        Assert.AreEqual("January", NumberFormatter.Format(36526, NumberFormatCode.Parse("mmmm"), new NumberFormatContext(culture)).Text);
    }

    // ---- The reference ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void ReferenceCalendar_AgreesWithTheWeekdayFormulaAndKnownDates()
    {
        // The weekday formula of section 6.14.5 equals the weekday of the civil calendar from serial 61 on.
        for (int n = 61; n < 200_000; n += 7)
        {
            Assert.AreEqual(((n + 6) % 7) + 1, ReferenceCalendar(DateSystem.Excel1900, n).Weekday + 1, "serial " + n.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(((n + 1462 + 6) % 7) + 1, ReferenceCalendar(DateSystem.Excel1904, n).Weekday + 1, "serial " + n.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual((2000, 1, 1, 6), ReferenceCalendar(DateSystem.Excel1900, 36526));
        Assert.AreEqual((1900, 2, 29, 3), ReferenceCalendar(DateSystem.Excel1900, 60));
        Assert.AreEqual((9999, 12, 31, 5), ReferenceCalendar(DateSystem.Excel1900, 2958465));
        Assert.AreEqual((9999, 12, 31, 5), ReferenceCalendar(DateSystem.Excel1904, 2957003));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [Requirement("TR-CHM-013")]
    public void BothDateSystems_MatchTheCalendarReference()
    {
        string[] codes =
        [
            "yyyy-mm-dd", "dd/mm/yy", "m/d/yyyy", "d-mmm-yy", "dddd, mmmm d, yyyy", "ddd mmm dd yyyy", "mmmmm", "yy", "y", "yyy", "dd", "d", "mmm", "mmmm", "ddd", "dddd", "m", "mm",
            "h:mm", "hh:mm:ss", "h:mm AM/PM", "hh:mm:ss AM/PM", "h:mm:ss a/p", "h:mm:ss A/P", "h:mm am/pm", "[h]:mm:ss", "[hh]:mm", "[m]:ss", "[mm]:ss", "[s]", "[ss]", "[h]",
            "h:mm:ss.0", "h:mm:ss.00", "mm:ss.000", "hh:mm:ss.0000", "yyyy-mm-dd hh:mm:ss", "yyyy-mm-dd hh:mm:ss.000", "m/d/yy h:mm AM/PM", "d mmmm yyyy h:mm", "[h]:mm:ss.00",
            "h:m", "s", "ss.0", "yyyy-mm-dd\\Thh:mm:ss", "d\" of \"mmmm yyyy", "[Red]hh:mm:ss", "mmm-yy", "dddd h AM/PM", "h", "hh", "[m]", "[s].000",
        ];
        var failures = new List<string>();
        int checkedPairs = 0;
        foreach (DateSystem system in new[] { DateSystem.Excel1900, DateSystem.Excel1904 })
        {
            NumberFormatContext context = system == DateSystem.Excel1900 ? s_context1900 : s_context1904;
            double[] serials = Serials(system, system == DateSystem.Excel1900 ? 1900 : 1904);
            foreach (string code in codes)
            {
                var parsed = NumberFormatCode.Parse(code);
                Assert.IsEmpty(parsed.Errors, code);
                Assert.AreEqual(NumberFormatSectionKind.DateTime, parsed.Sections[0].Kind, code);
                List<RefToken> tokens = Tokenize(code);
                foreach (double serial in serials)
                {
                    string expected = Render(tokens, serial, system);
                    string actual = NumberFormatter.Format(serial, parsed, context).Text;
                    if (expected != actual)
                    {
                        failures.Add(system + " '" + code + "' with " + serial.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + expected + "' but was '" + actual + "'");
                    }

                    checkedPairs++;
                }
            }
        }

        TestContext.WriteLine("calendar reference pairs: " + checkedPairs.ToString(CultureInfo.InvariantCulture));
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(40)));
        Assert.IsGreaterThanOrEqualTo(10_000, checkedPairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void EveryDay_OfTheFirstYearsAndTheLastYears_MatchesTheReference()
    {
        var failures = new List<string>();
        var parsed = NumberFormatCode.Parse("yyyy-mm-dd dddd");
        List<RefToken> tokens = Tokenize("yyyy-mm-dd dddd");
        int days = 0;
        foreach (DateSystem system in new[] { DateSystem.Excel1900, DateSystem.Excel1904 })
        {
            double limit = system == DateSystem.Excel1900 ? Limit1900 : Limit1904;
            NumberFormatContext context = system == DateSystem.Excel1900 ? s_context1900 : s_context1904;
            for (long n = 0; n < limit; n += n < 20_000 || n > limit - 5_000 ? 1 : 997)
            {
                string expected = Render(tokens, n, system);
                string actual = NumberFormatter.Format(n, parsed, context).Text;
                if (expected != actual)
                {
                    failures.Add(system + " " + n.ToString(CultureInfo.InvariantCulture) + ": expected '" + expected + "' but was '" + actual + "'");
                }

                days++;
            }
        }

        TestContext.WriteLine("day reference pairs: " + days.ToString(CultureInfo.InvariantCulture));
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(40)));
        Assert.IsGreaterThanOrEqualTo(50_000, days);
    }

    // ---- TryFormat ----

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void TryFormat_DateTimeCodes_AgreeWithFormatAndDoNotAllocate()
    {
        string[] codes = ["yyyy-mm-dd", "dddd, mmmm d, yyyy", "h:mm:ss AM/PM", "[h]:mm:ss.000", "yyyy-mm-dd hh:mm:ss.00", "mmmmm", "[Red]d-mmm-yy;[Blue]General", "[m]:ss"];
        double[] values = [0, 1, 59.5, 60.25, 0.5, 0.123456789, 44926.99999999, 45000.75, 2958465.99999999, 36526, -1, 3000000];
        NumberFormatCode[] parsed = codes.Select(NumberFormatCode.Parse).ToArray();
        char[] buffer = new char[256];
        foreach (NumberFormatContext context in new[] { s_context1900, s_context1904 })
        {
            foreach (NumberFormatCode code in parsed)
            {
                foreach (double value in values)
                {
                    FormattedValue expected = NumberFormatter.Format(value, code, context);
                    Assert.IsTrue(NumberFormatter.TryFormat(value, code, context, buffer, out int written, out NumberFormatColor? color, out bool overflow), code.Text);
                    Assert.AreEqual(expected.Text, new string(buffer, 0, written), code.Text);
                    Assert.AreEqual(expected.Color, color, code.Text);
                    Assert.AreEqual(expected.Overflow, overflow, code.Text);
                    if (expected.Text.Length > 0)
                    {
                        Assert.IsFalse(NumberFormatter.TryFormat(value, code, context, new char[expected.Text.Length - 1], out int none), code.Text);
                        Assert.AreEqual(0, none);
                    }
                }
            }
        }

        for (int i = 0; i < 2; i++)
        {
            foreach (NumberFormatCode code in parsed)
            {
                foreach (double value in values)
                {
                    NumberFormatter.TryFormat(value, code, s_context1900, buffer, out _, out _, out _);
                }
            }
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 20; round++)
        {
            foreach (NumberFormatCode code in parsed)
            {
                foreach (double value in values)
                {
                    NumberFormatter.TryFormat(value, code, s_context1900, buffer, out _, out _, out _);
                    NumberFormatter.TryFormat(value, code, s_context1904, buffer, out _, out _, out _);
                }
            }
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ---- Helpers ----

    private static void AssertCases(DateSystem system, Case[] cases)
    {
        NumberFormatContext context = system == DateSystem.Excel1900 ? s_context1900 : s_context1904;
        var failures = new List<string>();
        foreach (Case item in cases)
        {
            string actual = NumberFormatter.Format(item.Value, NumberFormatCode.Parse(item.Code), context).Text;
            if (actual != item.Expected)
            {
                failures.Add(system + " '" + item.Code + "' with " + item.Value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + item.Expected + "' but was '" + actual + "'");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    /// <summary>Serials around the interesting days of a date system, with times at and around the rounding boundaries, and random ones from a fixed seed.</summary>
    private static double[] Serials(DateSystem system, int seed)
    {
        double limit = system == DateSystem.Excel1900 ? Limit1900 : Limit1904;
        var days = new List<long>();
        if (system == DateSystem.Excel1900)
        {
            days.AddRange([0, 1, 2, 7, 31, 32, 58, 59, 60, 61, 62, 365, 366, 367, 1461, 1462, 25569, 36524, 36525, 36526, 36585, 36586, 44926, 44927, 45000, 73050, 73051, 2958464, 2958465]);
        }
        else
        {
            days.AddRange([0, 1, 2, 7, 30, 31, 58, 59, 60, 365, 366, 1461, 1462, 35063, 35064, 35123, 35124, 43465, 71589, 2957002, 2957003]);
        }

        var random = new Random(seed);
        for (int i = 0; i < 45; i++)
        {
            days.Add(random.NextInt64(0, (long)limit));
        }

        long[] edgeTimes = [0, 1, 499, 500, 501, 999, 1000, 3_599_999, 3_600_000, 43_199_999, 43_200_000, 43_200_500, 86_399_000, 86_399_499, 86_399_500, 86_399_949, 86_399_950, 86_399_999];
        var serials = new List<double>();
        foreach (long day in days)
        {
            serials.Add(day);
            serials.Add(day + (random.NextInt64(0, 86_400_000) / 86_400_000.0));
            serials.Add(day + (edgeTimes[random.Next(edgeTimes.Length)] / 86_400_000.0));
        }

        serials.AddRange(edgeTimes.Select(t => t / 86_400_000.0));
        return serials.ToArray();
    }

    /// <summary>A tokenizer for the codes of these tests, written from the table of section 6.13.9 and not from the parser.</summary>
    private static List<RefToken> Tokenize(string code)
    {
        var tokens = new List<RefToken>();
        int i = 0;
        while (i < code.Length)
        {
            char c = code[i];
            ReadOnlySpan<char> rest = code.AsSpan(i);
            if (rest.StartsWith("AM/PM", StringComparison.Ordinal) || rest.StartsWith("am/pm", StringComparison.Ordinal))
            {
                tokens.Add(new RefToken(RefKind.AmPm, 2, code.Substring(i, 5)));
                i += 5;
            }
            else if (rest.StartsWith("A/P", StringComparison.Ordinal) || rest.StartsWith("a/p", StringComparison.Ordinal))
            {
                tokens.Add(new RefToken(RefKind.AmPm, 1, code.Substring(i, 3)));
                i += 3;
            }
            else if (c == '"')
            {
                int end = code.IndexOf('"', i + 1);
                tokens.Add(new RefToken(RefKind.Literal, 0, code[(i + 1)..end]));
                i = end + 1;
            }
            else if (c == '\\')
            {
                tokens.Add(new RefToken(RefKind.Literal, 0, code[i + 1].ToString()));
                i += 2;
            }
            else if (c == '[')
            {
                int end = code.IndexOf(']', i);
                string inner = code[(i + 1)..end];
                bool elapsed = inner[0] is 'h' or 'm' or 's';
                tokens.Add(elapsed
                    ? new RefToken(RefKind.Elapsed, inner.Length, inner[0].ToString())
                    : new RefToken(RefKind.Literal, 0, string.Empty));
                i = end + 1;
            }
            else if (c is 'y' or 'm' or 'd' or 'h' or 's')
            {
                int end = i;
                while (end < code.Length && code[end] == c)
                {
                    end++;
                }

                RefKind kind = c switch { 'y' => RefKind.Year, 'm' => RefKind.Month, 'd' => RefKind.Day, 'h' => RefKind.Hour, _ => RefKind.Second };
                tokens.Add(new RefToken(kind, end - i, c.ToString()));
                i = end;
            }
            else if (c == '.' && i + 1 < code.Length && code[i + 1] == '0' && tokens.Count > 0 && (tokens[^1].Kind == RefKind.Second || (tokens[^1].Kind == RefKind.Elapsed && tokens[^1].Text == "s")))
            {
                int end = i + 1;
                while (end < code.Length && code[end] == '0')
                {
                    end++;
                }

                tokens.Add(new RefToken(RefKind.Fraction, end - i - 1, string.Empty));
                i = end;
            }
            else
            {
                tokens.Add(new RefToken(RefKind.Literal, 0, c.ToString()));
                i++;
            }
        }

        // An m is a minute when the nearest date or time token before it is an hour, or the nearest one after it is a seconds token.
        for (int t = 0; t < tokens.Count; t++)
        {
            if (tokens[t].Kind != RefKind.Month)
            {
                continue;
            }

            int before = t - 1;
            while (before >= 0 && tokens[before].Kind is RefKind.Literal or RefKind.Fraction)
            {
                before--;
            }

            int after = t + 1;
            while (after < tokens.Count && tokens[after].Kind is RefKind.Literal or RefKind.Fraction)
            {
                after++;
            }

            bool afterHour = before >= 0 && (tokens[before].Kind == RefKind.Hour || (tokens[before].Kind == RefKind.Elapsed && tokens[before].Text == "h"));
            bool beforeSecond = after < tokens.Count && (tokens[after].Kind == RefKind.Second || (tokens[after].Kind == RefKind.Elapsed && tokens[after].Text == "s"));
            if (afterHour || beforeSecond)
            {
                tokens[t] = tokens[t] with { Kind = RefKind.Minute };
            }
        }

        return tokens;
    }

    /// <summary>The year, month, day and weekday (0 is Sunday) of a whole serial, by civil-calendar arithmetic.</summary>
    private static (int Year, int Month, int Day, int Weekday) ReferenceCalendar(DateSystem system, long serial)
    {
        if (system == DateSystem.Excel1904)
        {
            return FromCivilDays(DaysFromCivil(1904, 1, 1) + serial, null);
        }

        // The 1900 system: serial 0 and the serial 60 are the two days of the quirks; the weekday of the days up to 60 is the formula of 6.14.5.
        int formulaWeekday = (int)((serial + 6) % 7);
        if (serial == 0)
        {
            return (1900, 1, 0, formulaWeekday);
        }

        if (serial == 60)
        {
            return (1900, 2, 29, formulaWeekday);
        }

        return serial < 60
            ? FromCivilDays(DaysFromCivil(1899, 12, 31) + serial, formulaWeekday)
            : FromCivilDays(DaysFromCivil(1899, 12, 30) + serial, null);
    }

    private static (int Year, int Month, int Day, int Weekday) FromCivilDays(long days, int? weekdayOverride)
    {
        // Civil from days (proleptic Gregorian, eras of 400 years), the days counted from 1970-01-01, a Thursday.
        long z = days + 719_468;
        long era = (z >= 0 ? z : z - 146_096) / 146_097;
        long dayOfEra = z - (era * 146_097);
        long yearOfEra = (dayOfEra - (dayOfEra / 1460) + (dayOfEra / 36_524) - (dayOfEra / 146_096)) / 365;
        long dayOfYear = dayOfEra - ((365 * yearOfEra) + (yearOfEra / 4) - (yearOfEra / 100));
        long monthPart = ((5 * dayOfYear) + 2) / 153;
        int day = (int)(dayOfYear - (((153 * monthPart) + 2) / 5) + 1);
        int month = (int)(monthPart < 10 ? monthPart + 3 : monthPart - 9);
        int year = (int)(yearOfEra + (era * 400) + (month <= 2 ? 1 : 0));
        int weekday = weekdayOverride ?? (int)((((days + 4) % 7) + 7) % 7);
        return (year, month, day, weekday);
    }

    private static long DaysFromCivil(int year, int month, int day)
    {
        long y = year - (month <= 2 ? 1 : 0);
        long era = (y >= 0 ? y : y - 399) / 400;
        long yearOfEra = y - (era * 400);
        long dayOfYear = (((153 * (month + (month > 2 ? -3 : 9))) + 2) / 5) + day - 1;
        long dayOfEra = (yearOfEra * 365) + (yearOfEra / 4) - (yearOfEra / 100) + dayOfYear;
        return (era * 146_097) + dayOfEra - 719_468;
    }

    /// <summary>The text of a serial by section 6.13.9 on the 15-digit decimal of the serial.</summary>
    private static string Render(List<RefToken> tokens, double serial, DateSystem system)
    {
        // The serial as the 15 significant digits of the exact value (section 6.13.8).
        decimal value = decimal.Parse(serial.ToString("E14", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        int digits = tokens.Where(t => t.Kind == RefKind.Fraction).Select(t => Math.Min(t.Count, 9)).DefaultIfEmpty(0).Max();
        decimal unit = 1;
        for (int i = 0; i < digits; i++)
        {
            unit *= 10;
        }

        decimal ticks = Math.Round(value * 86_400m * unit, 0, MidpointRounding.AwayFromZero);
        decimal totalSeconds = decimal.Floor(ticks / unit);
        long fraction = (long)(ticks - (totalSeconds * unit));
        long day = (long)decimal.Floor(totalSeconds / 86_400m);
        int secondOfDay = (int)(totalSeconds - (day * 86_400m));

        bool calendar = tokens.Any(t => t.Kind is RefKind.Year or RefKind.Month or RefKind.Day);
        double limit = system == DateSystem.Excel1900 ? Limit1900 : Limit1904;
        if (calendar && day >= limit)
        {
            // A carry past the last day stays at the last instant of that day.
            day = (long)limit - 1;
            secondOfDay = 86_399;
            fraction = (long)unit - 1;
            totalSeconds = (day * 86_400m) + secondOfDay;
        }

        (int year, int month, int dayOfMonth, int weekday) = calendar ? ReferenceCalendar(system, day) : (0, 0, 0, 0);
        bool twelve = tokens.Any(t => t.Kind == RefKind.AmPm);
        var text = new StringBuilder();
        foreach (RefToken token in tokens)
        {
            switch (token.Kind)
            {
                case RefKind.Literal:
                    text.Append(token.Text);
                    break;
                case RefKind.Year:
                    text.Append(token.Count <= 2 ? (year % 100).ToString("00", CultureInfo.InvariantCulture) : year.ToString("0000", CultureInfo.InvariantCulture));
                    break;
                case RefKind.Month:
                    text.Append(token.Count switch
                    {
                        1 => month.ToString(CultureInfo.InvariantCulture),
                        2 => month.ToString("00", CultureInfo.InvariantCulture),
                        3 => s_monthNames[month - 1][..3],
                        5 => s_monthNames[month - 1][..1],
                        _ => s_monthNames[month - 1],
                    });
                    break;
                case RefKind.Day:
                    text.Append(token.Count switch
                    {
                        1 => dayOfMonth.ToString(CultureInfo.InvariantCulture),
                        2 => dayOfMonth.ToString("00", CultureInfo.InvariantCulture),
                        3 => s_dayNames[weekday][..3],
                        _ => s_dayNames[weekday],
                    });
                    break;
                case RefKind.Hour:
                    {
                        int hour = secondOfDay / 3600;
                        if (twelve)
                        {
                            hour = hour % 12 == 0 ? 12 : hour % 12;
                        }

                        text.Append(hour.ToString(token.Count >= 2 ? "00" : "0", CultureInfo.InvariantCulture));
                        break;
                    }

                case RefKind.Minute:
                    text.Append((secondOfDay / 60 % 60).ToString(token.Count >= 2 ? "00" : "0", CultureInfo.InvariantCulture));
                    break;
                case RefKind.Second:
                    text.Append((secondOfDay % 60).ToString(token.Count >= 2 ? "00" : "0", CultureInfo.InvariantCulture));
                    break;
                case RefKind.Fraction:
                    text.Append('.').Append(fraction.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')[..Math.Min(token.Count, digits)]);
                    break;
                case RefKind.AmPm:
                    {
                        bool morning = secondOfDay < 43_200;
                        text.Append(token.Text switch
                        {
                            "AM/PM" => morning ? "AM" : "PM",
                            "am/pm" => morning ? "am" : "pm",
                            "A/P" => morning ? "A" : "P",
                            _ => morning ? "a" : "p",
                        });
                        break;
                    }

                case RefKind.Elapsed:
                    {
                        decimal divisor = token.Text == "h" ? 3600m : token.Text == "m" ? 60m : 1m;
                        text.Append(decimal.Floor(totalSeconds / divisor).ToString("F0", CultureInfo.InvariantCulture).PadLeft(token.Count, '0'));
                        break;
                    }

                default:
                    throw new InvalidOperationException();
            }
        }

        return text.ToString();
    }

    private readonly record struct RefToken(RefKind Kind, int Count, string Text);

    private readonly record struct Case(string Code, double Value, string Expected);
}
