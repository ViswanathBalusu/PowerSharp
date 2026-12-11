// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of scientific notation and fractions (T16.24.04, FR-CHM-363, FR-CHM-364, TR-CHM-013, spec 16 sections 6.13.5 and 6.13.6).
/// Expected texts come from the pair files of <c>corpus/charts/numfmt/</c>, from rows derived by hand from the spec rules (each
/// group names the rule), and from two references that share no code with the formatter: a scientific formatter on
/// <see cref="BigInteger"/> digits, and a fraction formatter that finds the best denominator by trying every one, with exact
/// rational comparison.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ScientificAndFractionTests
{
    private static readonly NumberFormatContext s_context = new(NumberFormatCulture.Invariant);

    public TestContext TestContext { get; set; } = null!;

    // ---- The pair files ----

    [TestMethod]
    [Requirement("FR-CHM-363")]
    [Requirement("FR-CHM-364")]
    [Requirement("TR-CHM-013")]
    public void CorpusPairs_GiveTheTextOfExcel()
    {
        var perFile = new SortedDictionary<string, int>(StringComparer.Ordinal);
        List<string> failures = PairFormatting.Run(
            FormatPairs.LoadAll().Where(p => PairFormatting.HasSection(p, NumberFormatSectionKind.Scientific, NumberFormatSectionKind.Fraction)),
            perFile);
        foreach ((string file, int count) in perFile)
        {
            TestContext.WriteLine(file + ": " + count.ToString(CultureInfo.InvariantCulture) + " pairs run");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
        Assert.AreEqual(25, perFile["scientific.tsv"]);
        Assert.AreEqual(24, perFile["fractions.tsv"]);
    }

    // ---- Scientific rows derived by hand from section 6.13.5 ----

    [TestMethod]
    [Requirement("FR-CHM-363")]
    [Requirement("TR-CHM-013")]
    public void Scientific_ZeroPlaceholders_GiveExactlyKIntegerDigits()
    {
        // Rule 2: the exponent is E - (k - 1); rule 5: the mantissa rounds half away from zero on decimal digits.
        Case[] cases =
        [
            new("0.00E+00", 1234, "1.23E+03"), new("0.00E+00", 999.5, "1.00E+03"), new("0.00E+00", 0.000999, "9.99E-04"),
            new("0.00E+00", 0.0000999999, "1.00E-04"), new("0.00E+00", -0.5, "-5.00E-01"), new("0.00E+00", 0, "0.00E+00"),
            new("0.00E+00", 1.005, "1.01E+00"), new("0.00E+00", 1.995, "2.00E+00"), new("0.00E+00", 9.995, "1.00E+01"),
            new("0.00E+00", 99.5, "9.95E+01"), new("0.00E+00", 0.1, "1.00E-01"), new("0.00E+00", 10, "1.00E+01"),
            new("0.00E+00", 1e15, "1.00E+15"), new("0.00E+00", 1.5e-300, "1.50E-300"), new("0.00E+00", double.MaxValue, "1.80E+308"),
            new("0.0E+0", 1e10, "1.0E+10"), new("0.0E+0", 1.25e-5, "1.3E-5"), new("0.0E+0", 1.35, "1.4E+0"), new("0.0E+0", double.Epsilon, "4.9E-324"),
            new("0.0E+0", 0, "0.0E+0"), new("0.0E+0", 9.95, "1.0E+1"), new("0.0E+0", 9.949, "9.9E+0"), new("0.0E+0", 0.99999, "1.0E+0"),
            new("0.00E+000", 1234, "1.23E+003"), new("0.00E+000", 1e-5, "1.00E-005"), new("0.00E+0000", 12, "1.20E+0001"),
            new("0.0E-0", 12345, "1.2E4"), new("0.0E-0", 0.00012, "1.2E-4"), new("0.0E-00", 1.5e-7, "1.5E-07"), new("0.0E-00", 1.5e7, "1.5E07"),
            new("0.0e+0", 12345, "1.2e+4"), new("0.0e-00", 1.5e-7, "1.5e-07"), new("0.0e-00", 1.5e7, "1.5e07"), new("0.0e+00", 0, "0.0e+00"),
            new("00.0E+0", 12345, "12.3E+3"), new("00.0E+0", 5, "50.0E-1"), new("00.0E+0", 0, "00.0E+0"), new("00.0E+0", 99.96, "10.0E+1"),
            new("000E+0", 123456, "123E+3"), new("000E+0", 5, "500E-2"), new("000E+0", 999.5, "100E+1"), new("0E+0", 5, "5E+0"), new("0E+0", 12345, "1E+4"),
            new("0E+0", 9.5, "1E+1"), new("0E+0", 0.5, "5E-1"),
            new("0.0E+0;-0.0E+0", -12345, "-1.2E+4"), new("0.00E+00;(0.00E+00)", -5, "(5.00E+00)"), new("0.00E+00;(0.00E+00)", 5, "5.00E+00"),
            new("0.0E+0;0.0E-0;\"zero\"", 0, "zero"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-363")]
    [Requirement("TR-CHM-013")]
    public void Scientific_PlaceholdersOtherThanZero_GiveEngineeringExponents()
    {
        // Rule 3: with # or ? among the k integer placeholders the exponent is the largest multiple of k that is not above E.
        Case[] cases =
        [
            new("##0.0E+0", 0, "0.0E+0"), new("##0.0E+0", 1, "1.0E+0"), new("##0.0E+0", 12, "12.0E+0"), new("##0.0E+0", 123, "123.0E+0"), new("##0.0E+0", 1234.5, "1.2E+3"),
            new("##0.0E+0", 12345, "12.3E+3"), new("##0.0E+0", 123456, "123.5E+3"), new("##0.0E+0", 999.96, "1.0E+3"), new("##0.0E+0", 999.94, "999.9E+0"),
            new("##0.0E+0", 0.0123, "12.3E-3"), new("##0.0E+0", 0.001, "1.0E-3"), new("##0.0E+0", 0.000999, "999.0E-6"), new("##0.0E+0", 0.5, "500.0E-3"),
            new("##0.0E+0", 999999.96, "1.0E+6"), new("##0.0E+0", -12345, "-12.3E+3"), new("##0.0E+0", 1e100, "10.0E+99"), new("##0.0E+0", 1e-100, "100.0E-102"),
            new("#0.0E+0", 12345, "1.2E+4"), new("#0.0E+0", 123456, "12.3E+4"), new("#0.0E+0", 5, "5.0E+0"), new("#0.0E+0", 50, "50.0E+0"), new("#0.0E+0", 500, "5.0E+2"),
            new("#0.0E+0", 99.96, "1.0E+2"), new("#.0E+0", 12345, "1.2E+4"), new("#.0E+0", 0.5, "5.0E-1"), new("#.0E+0", 9.96, "1.0E+1"),
            new("?0.0E+0", 5, " 5.0E+0"), new("?0.0E+0", 12345, " 1.2E+4"), new("??0.0E+0", 12, " 12.0E+0"), new("0#.0E+0", 5, "05.0E+0"),
            new("#.##E+0", 12345, "1.23E+4"), new("#.##E+0", 10000, "1.E+4"), new("###E+0", 123456, "123E+3"), new("###E+0", 1234567, "1E+6"), new("###E+0", 1500000, "2E+6"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-363")]
    [Requirement("TR-CHM-013")]
    public void Scientific_FractionPlaceholdersAndLiterals_FollowSection6134()
    {
        Case[] cases =
        [
            new("0.###E+0", 1234, "1.234E+3"), new("0.###E+0", 1200, "1.2E+3"), new("0.###E+0", 1000, "1.E+3"), new("0.###E+0", 1.2345678, "1.235E+0"),
            new("0.0#E+0", 1000, "1.0E+3"), new("0.0#E+0", 1234, "1.23E+3"), new("0.0#E+0", 1200, "1.2E+3"),
            new("0.0?E+0", 1000, "1.0 E+3"), new("0.0?E+0", 1234, "1.23E+3"), new("0.0?E+0", 1200, "1.2 E+3"), new("0.??E+0", 1000, "1.  E+3"),
            new("0.E+0", 12345, "1.E+4"), new("0.E+0", 15000, "2.E+4"),
            new(".00E+00", 12345, ".12E+05"), new(".00E+00", 0.5, ".50E+00"), new(".00E+00", 0.9996, ".10E+01"), new(".00E+00", 0.0123, ".12E-01"),
            new("0.0E+0\" m\"", 12345, "1.2E+4 m"), new("\"x\"0.0E+0", 12345, "x1.2E+4"), new("\"(\"0.0E+0\")\"", 12345, "(1.2E+4)"), new("0.0E+0 \"u\"", 0.5, "5.0E-1 u"),
            new("0.0E+0_)", 12345, "1.2E+4 "), new("0.0E+0\\!", 12345, "1.2E+4!"), new("[Red]0.0E+0", 12345, "1.2E+4"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-363")]
    public void Scientific_ExponentPlaceholdersPadAndSign()
    {
        // The exponent shows at least as many digits as it has 0 placeholders; # shows no padding; ? pads with spaces;
        // a plus sign appears only for E+ and e+.
        Case[] cases =
        [
            new("0.0E+#", 12345, "1.2E+4"), new("0.0E+#", 1.2e10, "1.2E+10"), new("0.0E+#0", 12345, "1.2E+4"), new("0.0E+#0", 12e-8, "1.2E-7"),
            new("0.0E+?0", 12345, "1.2E+ 4"), new("0.0E+000", 5e-100, "5.0E-100"), new("0.0E-000", 5e100, "5.0E100"), new("0.0E-0", 5, "5.0E0"),
            new("0.0E+0", 5, "5.0E+0"), new("0.0E-0", 0, "0.0E0"), new("0.0e-#", 0.5, "5.0e-1"), new("0.0E+##", 1e-5, "1.0E-5"),
        ];

        AssertCases(cases);
    }

    // ---- Scientific reference ----

    [TestMethod]
    [Requirement("FR-CHM-363")]
    [Requirement("TR-CHM-013")]
    public void Scientific_MatchesTheBigIntegerReference()
    {
        string[] integers = ["0", "00", "000", "#", "##0", "#0", "###", "?0", "??0", ""];
        string[] fractions = ["", "0", "00", "000", "#", "##", "0#", "?", "0?", "###"];
        string[] exponents = ["E+0", "E+00", "E-0", "E-00", "e+0", "e-00", "E+000", "E+#0"];
        string[] exponentPlaceholders = ["0", "00", "0", "00", "0", "00", "000", "#0"];
        double[] values = ScientificValues();
        int checkedPairs = 0;
        var failures = new List<string>();
        var random = new Random(20240417);
        for (int ci = 0; ci < 400; ci++)
        {
            int ii = random.Next(integers.Length);
            int fi = random.Next(fractions.Length);
            int ei = random.Next(exponents.Length);
            bool point = fractions[fi].Length > 0 || integers[ii].Length == 0 || random.Next(2) == 0;
            string code = integers[ii] + (point ? "." : string.Empty) + fractions[fi] + exponents[ei];
            var parsed = NumberFormatCode.Parse(code);
            Assert.IsEmpty(parsed.Errors, code);
            for (int vi = 0; vi < 12; vi++)
            {
                double value = values[random.Next(values.Length)];
                string expected = ReferenceScientific(value, integers[ii], point, fractions[fi], exponents[ei], exponentPlaceholders[ei]);
                string actual = NumberFormatter.Format(value, parsed, s_context).Text;
                if (expected != actual)
                {
                    failures.Add("'" + code + "' with " + value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + expected + "' but was '" + actual + "'");
                }

                checkedPairs++;
            }
        }

        // Every value with a fixed set of codes, so that the boundaries of the carry are all visited.
        foreach (string code in new[] { "0.00E+00", "##0.0E+0", "0.0E+0", "00.0E+00", "#0.###E+0", ".00E+00", "000E+0" })
        {
            string[] split = SplitScientific(code);
            var parsed = NumberFormatCode.Parse(code);
            foreach (double value in values)
            {
                string expected = ReferenceScientific(value, split[0], split[1] == "." || split[2].Length > 0, split[2], split[3], split[4]);
                string actual = NumberFormatter.Format(value, parsed, s_context).Text;
                if (expected != actual)
                {
                    failures.Add("'" + code + "' with " + value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + expected + "' but was '" + actual + "'");
                }

                checkedPairs++;
            }
        }

        TestContext.WriteLine("scientific reference pairs: " + checkedPairs.ToString(CultureInfo.InvariantCulture));
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(40)));
        Assert.IsGreaterThanOrEqualTo(2500, checkedPairs);
    }

    // ---- Fraction rows derived by hand from section 6.13.6 ----

    [TestMethod]
    [Requirement("FR-CHM-364")]
    [Requirement("TR-CHM-013")]
    public void Fractions_VariableDenominators_TakeTheClosestFraction()
    {
        // Rule 3: the closest fraction with a denominator of at most 10^d - 1; rule 4: a fraction of 1 carries into the whole part;
        // rules 5 to 7: the whole part of zero is omitted under #, a zero fraction is blank (0 and blank when no whole part shows).
        Case[] cases =
        [
            new("# ?/?", 0.5, " 1/2"), new("# ?/?", 1.5, "1 1/2"), new("# ?/?", 1.05, "1" + Sp(4)), new("# ?/?", 1.06, "1 1/9"), new("# ?/?", 1.04, "1" + Sp(4)),
            new("# ?/?", 1, "1" + Sp(4)), new("# ?/?", 2.999999, "3" + Sp(4)), new("# ?/?", 2.5, "2 1/2"), new("# ?/?", 0.3333, " 1/3"), new("# ?/?", 0.6667, " 2/3"),
            new("# ?/?", 0.9, " 8/9"), new("# ?/?", 0.95, "1" + Sp(4)), new("# ?/?", 0.94, " 8/9"), new("# ?/?", 4.1, "4 1/9"), new("# ?/?", 4.9, "4 8/9"),
            new("# ?/?", 4.96, "5" + Sp(4)), new("# ?/?", -2.25, "-2 1/4"), new("# ?/?", -0.5, "- 1/2"), new("# ?/?", -3, "-3" + Sp(4)),
            new("# ??/??", 0.333333333333333, "  1/3 "), new("# ??/??", 0.125, "  1/8 "), new("# ??/??", 3.14159, "3 14/99"), new("# ??/??", 0.5, "  1/2 "),
            new("# ??/??", 2.01, "2  1/99"), new("# ??/??", 2.995, "3" + Sp(6)), new("# ??/??", 1.2, "1  1/5 "),
            new("# ???/???", 3.14159265, "3  16/113"), new("# ???/???", 0.001, "   1/999"), new("# ???/???", 0.0004, "0" + Sp(8)),
            new("0 ?/?", 0.5, "0 1/2"), new("0 ?/?", 0, "0" + Sp(4)), new("0 ?/?", 2.5, "2 1/2"), new("0 ?/?", 2.999999, "3" + Sp(4)),
            new("? ?/?", 0.5, "  1/2"), new("? ?/?", 1.5, "1 1/2"), new("? ?/?", 0, Sp(5)),
            new("00 ?/?", 5.5, "05 1/2"), new("# ?/?", 0, "0" + Sp(4)), new("#  ?/?", 1.5, "1  1/2"), new("#\" and \"?/?", 1.5, "1 and 1/2"),
            new("#,##0 ?/?", 1234.5, "1,234 1/2"), new("#,##0 ?/?", 1234567.25, "1,234,567 1/4"), new("# ?/?", 123456789.25, "123456789 1/4"),
            new("# ?/?", 1e15, "1000000000000000" + Sp(4)), new("# ?/?", 1e15 + 0.5, "1000000000000000" + Sp(4)),
            new("?/?", 0.5, "1/2"), new("?/?", 0.25, "1/4"), new("?/?", 1.5, "3/2"), new("?/?", 3, "3/1"), new("?/?", 0, "0" + Sp(3)), new("?/?", 0.01, "0" + Sp(3)),
            new("?/?", 3.14159, "22/7"), new("?/?", 1, "1/1"), new("?/?", 0.95, "1/1"), new("?/?", 10.5, "21/2"), new("?/?", -0.5, "-1/2"), new("?/?", -2, "-2/1"),
            new("?/??", 3.14159, "311/99"), new("?/???", 3.14159265, "355/113"), new("?/???", 0.5, "1/2" + Sp(2)), new("?/??", 0.25, "1/4" + Sp(1)),
            new("??/??", 0.25, " 1/4" + Sp(1)), new("???/???", 0.25, "  1/4" + Sp(2)), new("#/#", 0.5, "1/2"), new("#/#", 1.5, "3/2"), new("#/#", 0, "0" + Sp(3)),
            new("# #/#", 1.5, "1 1/2"), new("# #/#", 1, "1" + Sp(4)), new("?/?%", 0.5, "50/1%"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-364")]
    [Requirement("TR-CHM-013")]
    public void Fractions_FixedDenominators_RoundTheNumeratorHalfAwayFromZero()
    {
        // Rule 2: n = r * D rounded half away from zero (exact on the 15-digit decimal), then the layout of rules 5 to 7.
        Case[] cases =
        [
            new("# ?/2", 1.3, "1 1/2"), new("# ?/2", 1.2, "1" + Sp(4)), new("# ?/2", 1.25, "1 1/2"), new("# ?/2", 1.75, "2" + Sp(4)), new("# ?/2", 0.25, " 1/2"),
            new("# ?/4", 2.9, "3" + Sp(4)), new("# ?/4", 2.1, "2" + Sp(4)), new("# ?/4", 2.13, "2 1/4"), new("# ?/4", 2.625, "2 3/4"), new("# ?/8", 1.0625, "1 1/8"),
            new("# ?/8", 1.5, "1 4/8"), new("# ?/8", 2.25, "2 2/8"), new("# ?/8", 1.9375, "2" + Sp(4)), new("# ?/8", 1.0624, "1" + Sp(4)), new("# ?/8", 0, "0" + Sp(4)),
            new("# ?/10", 0.5, " 5/10"), new("# ??/10", 0.25, "  3/10"), new("# ?/16", 1.5, "1 8/16"), new("# ?/16", 1.96875, "2" + Sp(5)), new("# ?/16", 1.96874, "1 15/16"),
            new("?/16", 0.3333, "5/16"), new("?/100", 0.5, "50/100"), new("?/100", 0.333, "33/100"), new("?/100", 0.335, "34/100"), new("?/100", 0.3349999, "33/100"),
            new("?/8", 0.5, "4/8"), new("?/8", 1.5, "12/8"), new("?/8", 0, "0" + Sp(3)), new("?/8", 3, "24/8"), new("??/100", 0.5, "50/100"), new("???/100", 0.5, " 50/100"),
            new("# ?/100", 1.005, "1 1/100"), new("# ?/100", 1.004, "1" + Sp(6)), new("# ??/100", 12.5, "12 50/100"), new("00 ?/8", 1.5, "01 4/8"),
            new("# ?/1000", 0.0005, " 1/1000"), new("# ?/1000", 0.0004, "0" + Sp(7)), new("-0 ?/2", 0.5, "-0 1/2"),
        ];

        AssertCases(cases);
    }

    [TestMethod]
    [Requirement("FR-CHM-364")]
    public void Fractions_SectionsColorsAndTheStackBuffer()
    {
        Assert.AreEqual("(1 1/2)", NumberFormatter.Format(-1.5, NumberFormatCode.Parse("# ?/?;(# ?/?)"), s_context).Text);
        Assert.AreEqual("zero", NumberFormatter.Format(0, NumberFormatCode.Parse("# ?/?;# ?/?;\"zero\""), s_context).Text);
        FormattedValue red = NumberFormatter.Format(0.5, NumberFormatCode.Parse("[Red]# ?/?"), s_context);
        Assert.AreEqual(" 1/2", red.Text);
        Assert.AreEqual(new NumberFormatColor(3), red.Color);
        Assert.IsFalse(red.Overflow);

        // Values wider than the stack buffer of the formatter.
        Assert.AreEqual("1" + new string('0', 300) + Sp(4), NumberFormatter.Format(1e300, NumberFormatCode.Parse("# ?/?"), s_context).Text);
        Assert.AreEqual("1" + new string('0', 300) + "/1", NumberFormatter.Format(1e300, NumberFormatCode.Parse("?/?"), s_context).Text);
        Assert.AreEqual("8" + new string('0', 300) + "/8", NumberFormatter.Format(1e300, NumberFormatCode.Parse("?/8"), s_context).Text);
    }

    // ---- Fraction reference ----

    [TestMethod]
    [Requirement("FR-CHM-364")]
    [Requirement("TR-CHM-013")]
    public void Fractions_MatchTheExhaustiveReference()
    {
        string[] wholes = ["", "#", "0", "?", "00", "#,##0"];
        string[] numerators = ["?", "??", "???", "#", "0", "00"];
        string[] denominators = ["?", "??", "???", "#", "0", "8", "2", "10", "16", "100", "4"];
        double[] values = FractionValues();
        var random = new Random(777);
        var failures = new List<string>();
        int checkedPairs = 0;
        for (int ci = 0; ci < 220; ci++)
        {
            string whole = wholes[random.Next(wholes.Length)];
            string numerator = numerators[random.Next(numerators.Length)];
            string denominator = denominators[random.Next(denominators.Length)];
            string code = (whole.Length > 0 ? whole + " " : string.Empty) + numerator + "/" + denominator;
            var parsed = NumberFormatCode.Parse(code);
            Assert.IsEmpty(parsed.Errors, code);
            Assert.AreEqual(NumberFormatSectionKind.Fraction, parsed.Sections[0].Kind, code);
            for (int vi = 0; vi < 16; vi++)
            {
                double value = values[random.Next(values.Length)];
                string expected = ReferenceFraction(value, whole, numerator, denominator);
                string actual = NumberFormatter.Format(value, parsed, s_context).Text;
                if (expected != actual)
                {
                    failures.Add("'" + code + "' with " + value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + expected + "' but was '" + actual + "'");
                }

                checkedPairs++;
            }
        }

        // Every value with the common codes.
        foreach (string code in new[] { "# ?/?", "# ??/??", "?/???", "# ?/8", "?/100", "0 ?/4", "# ???/???" })
        {
            string[] split = SplitFraction(code);
            var parsed = NumberFormatCode.Parse(code);
            foreach (double value in values)
            {
                string expected = ReferenceFraction(value, split[0], split[1], split[2]);
                string actual = NumberFormatter.Format(value, parsed, s_context).Text;
                if (expected != actual)
                {
                    failures.Add("'" + code + "' with " + value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + expected + "' but was '" + actual + "'");
                }

                checkedPairs++;
            }
        }

        TestContext.WriteLine("fraction reference pairs: " + checkedPairs.ToString(CultureInfo.InvariantCulture));
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(40)));
        Assert.IsGreaterThanOrEqualTo(3000, checkedPairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-364")]
    public void BestApproximation_MatchesTryingEveryDenominator_AlsoOnTies()
    {
        // The remainders j/64 include exact ties between two fractions (1/16 lies half way between 0/1 and 1/8).
        int checkedCases = 0;
        foreach (int maxDenominator in new[] { 1, 2, 3, 5, 8, 9, 20, 99, 100, 999 })
        {
            for (int j = 0; j < 64; j++)
            {
                AssertBest(j, 64, maxDenominator);
                checkedCases++;
            }

            for (int j = 0; j < 100; j++)
            {
                AssertBest(j, 100, maxDenominator);
                AssertBest(j * 10 + 1, 1000, maxDenominator);
                checkedCases += 2;
            }
        }

        // The tie goes to the smaller denominator: 1/16 is as near to 0/1 as to 1/8.
        FractionFormatter.BestApproximation(1, 16, 8, out UInt128 p, out UInt128 q);
        Assert.AreEqual(0, (int)p);
        Assert.AreEqual(1, (int)q);
        FractionFormatter.BestApproximation(3, 16, 8, out p, out q);
        Assert.AreEqual(1, (int)p);
        Assert.AreEqual(5, (int)q);
        Assert.IsGreaterThanOrEqualTo(2000, checkedCases);
    }

    // ---- TryFormat ----

    [TestMethod]
    [Requirement("IR-CHM-006")]
    public void TryFormat_ScientificAndFractionCodes_AgreeWithFormatAndDoNotAllocate()
    {
        string[] codes = ["0.00E+00", "##0.0E+0", "0.0e-00", ".00E+00", "# ?/?", "# ??/??", "?/???", "# ?/8", "#,##0 ?/?", "[Red]0.0E+0;[Blue]-0.0E+0"];
        double[] values = [0, 1, -1.5, 0.1 + 0.2, 1.0 / 3, 123456789, 1234.5, -0.004, 1e-10, 1e100, 2.675, 99999.5, 0.256, 1e15, 3.14159265];
        NumberFormatCode[] parsed = codes.Select(NumberFormatCode.Parse).ToArray();
        char[] buffer = new char[512];
        foreach (NumberFormatCode code in parsed)
        {
            foreach (double value in values)
            {
                string expected = NumberFormatter.Format(value, code, s_context).Text;
                Assert.IsTrue(NumberFormatter.TryFormat(value, code, s_context, buffer, out int written), code.Text);
                Assert.AreEqual(expected, new string(buffer, 0, written), code.Text);
                Assert.IsFalse(NumberFormatter.TryFormat(value, code, s_context, new char[Math.Max(0, expected.Length - 1)], out int none) && expected.Length > 0, code.Text);
                Assert.AreEqual(0, none);
            }
        }

        for (int i = 0; i < 2; i++)
        {
            foreach (NumberFormatCode code in parsed)
            {
                foreach (double value in values)
                {
                    NumberFormatter.TryFormat(value, code, s_context, buffer, out _);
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
                    NumberFormatter.TryFormat(value, code, s_context, buffer, out _, out _, out _);
                }
            }
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ---- Helpers ----

    private static void AssertCases(Case[] cases)
    {
        var failures = new List<string>();
        foreach (Case item in cases)
        {
            string actual = NumberFormatter.Format(item.Value, NumberFormatCode.Parse(item.Code), s_context).Text;
            if (actual != item.Expected)
            {
                failures.Add("'" + item.Code + "' with " + item.Value.ToString("R", CultureInfo.InvariantCulture) + ": expected '" + item.Expected + "' but was '" + actual + "'");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static void AssertBest(int numerator, int denominator, int maxDenominator)
    {
        FractionFormatter.BestApproximation((UInt128)numerator, (UInt128)denominator, (UInt128)maxDenominator, out UInt128 p, out UInt128 q);
        (BigInteger expectedP, BigInteger expectedQ) = BruteForceBest(numerator, denominator, maxDenominator);
        Assert.AreEqual(expectedP, (BigInteger)p, numerator.ToString(CultureInfo.InvariantCulture) + "/" + denominator.ToString(CultureInfo.InvariantCulture) + " with denominators up to " + maxDenominator.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual(expectedQ, (BigInteger)q);
    }

    /// <summary>The fraction p/q with q from 1 to the limit that is closest to a/b, the smaller q on a tie, by comparing exact rationals.</summary>
    private static (BigInteger P, BigInteger Q) BruteForceBest(BigInteger a, BigInteger b, BigInteger maxDenominator)
    {
        BigInteger bestP = 0;
        BigInteger bestQ = 1;
        bool first = true;
        BigInteger bestError = 0;
        for (BigInteger q = 1; q <= maxDenominator; q++)
        {
            var floor = BigInteger.Divide(a * q, b);
            for (BigInteger p = floor; p <= floor + 1; p++)
            {
                // |a/b - p/q| = |a q - p b| / (b q); compare error / (b q) by cross multiplication.
                var error = BigInteger.Abs((a * q) - (p * b));
                if (first || (error * bestQ) < (bestError * q))
                {
                    first = false;
                    bestP = p;
                    bestQ = q;
                    bestError = error;
                }
            }
        }

        return (bestP, bestQ);
    }

    private static double[] ScientificValues()
    {
        var values = new List<double>();
        double[] mantissas = [1, 1.5, 2.675, 5, 9.5, 9.95, 9.995, 9.9995, 9.99995, 9.999995, 9.9999995, 1.2345678, 1.005, 6.0221, 4.9999];
        int[] exponents = [-300, -100, -25, -12, -7, -4, -3, -2, -1, 0, 1, 2, 3, 4, 5, 6, 9, 12, 15, 25, 100, 300];
        foreach (int exponent in exponents)
        {
            foreach (double mantissa in mantissas)
            {
                values.Add(double.Parse(mantissa.ToString("R", CultureInfo.InvariantCulture) + "E" + exponent.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
            }
        }

        values.AddRange([0, 0.5, 0.05, 0.005, 0.99999, 0.999995, 99.5, 99.95, 999.5, 999.95, 999.995, 9999.5, 99999.5, 999999.5, 999999.96, 12345.6789, 0.000123, 123456789]);
        values.AddRange(values.Where(v => v > 0 && values.IndexOf(v) % 7 == 0).Select(v => -v).ToArray());
        return values.ToArray();
    }

    private static double[] FractionValues()
    {
        var values = new List<double>();
        foreach (int whole in new[] { 0, 1, 2, 7, 12, 123, 1234, 1234567 })
        {
            foreach (double remainder in new[] { 0, 0.001, 0.0004, 0.01, 0.0625, 0.05, 0.06, 0.1, 0.125, 0.14159, 0.2, 0.25, 0.3, 0.3333333333, 0.375, 0.4, 0.4999, 0.5, 0.6, 0.6667, 0.75, 0.875, 0.9, 0.9375, 0.94, 0.95, 0.96875, 0.99, 0.999, 0.9999999 })
            {
                values.Add(whole + remainder);
            }
        }

        values.AddRange([3.14159265, 0.0005, 0.000049, 1e-11, 1e-9, 5e-10, 0.00099, 0.00101, 2.675, 0.285, 1e15, 123456789012345, 99999999999999.9, 1234567890.12345]);
        values.AddRange(values.Where(v => values.IndexOf(v) % 11 == 0).Select(v => -v).ToArray());
        return values.ToArray();
    }

    private static string[] SplitScientific(string code)
    {
        int e = code.IndexOfAny(['E', 'e']);
        string mantissa = code[..e];
        int dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        string integer = dot < 0 ? mantissa : mantissa[..dot];
        string fraction = dot < 0 ? string.Empty : mantissa[(dot + 1)..];
        string exponent = code[e..];
        return [integer, dot >= 0 ? "." : string.Empty, fraction, exponent[..2], exponent[2..]];
    }

    private static string[] SplitFraction(string code)
    {
        int slash = code.IndexOf('/', StringComparison.Ordinal);
        int space = code.LastIndexOf(' ', slash);
        string whole = space < 0 ? string.Empty : code[..space];
        string numerator = code[(space + 1)..slash];
        return [whole, numerator, code[(slash + 1)..]];
    }

    /// <summary>The 15 significant digits of a positive value, correctly rounded from its exact binary value, and the decimal exponent of the first digit.</summary>
    private static (BigInteger Digits, int Exponent) Digits15(double value)
    {
        string text = value.ToString("E14", CultureInfo.InvariantCulture);
        int e = text.IndexOf('E', StringComparison.Ordinal);
        var digits = BigInteger.Parse(text[..e].Replace(".", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
        int exponent = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
        return (digits, exponent);
    }

    private static BigInteger RoundHalfUp(BigInteger numerator, BigInteger denominator)
    {
        return BigInteger.Divide((numerator * 2) + denominator, denominator * 2);
    }

    /// <summary>D × 10^power rounded to an integer, half up, for any sign of the power.</summary>
    private static BigInteger ScaleAndRound(BigInteger digits, int power)
    {
        return power >= 0 ? digits * BigInteger.Pow(10, power) : RoundHalfUp(digits, BigInteger.Pow(10, -power));
    }

    private static string ReferenceScientific(double value, string integerPlaceholders, bool point, string fractionPlaceholders, string exponentLetterAndSign, string exponentPlaceholders)
    {
        int k = integerPlaceholders.Length;
        bool allZeros = integerPlaceholders.All(c => c == '0');
        int f = fractionPlaceholders.Length;
        double magnitude = Math.Abs(value);
        BigInteger mantissa = 0;
        int exponent = 0;
        if (magnitude != 0)
        {
            (BigInteger digits, int e) = Digits15(magnitude);
            int step = k == 0 || allZeros ? 1 : k;
            exponent = k == 0 ? e + 1 : allZeros ? e - (k - 1) : (int)Math.Floor(e / (double)k) * k;
            var limit = BigInteger.Pow(10, k + f);
            while (true)
            {
                // The mantissa as an integer times 10^-f: digits × 10^(e - 14 - exponent + f).
                mantissa = ScaleAndRound(digits, e - 14 - exponent + f);
                if (mantissa < limit)
                {
                    break;
                }

                exponent += step;
            }
        }

        var unit = BigInteger.Pow(10, f);
        var integerValue = BigInteger.Divide(mantissa, unit);
        string fractionDigits = f == 0 ? string.Empty : BigInteger.Remainder(mantissa, unit).ToString(CultureInfo.InvariantCulture).PadLeft(f, '0');
        var text = new StringBuilder();
        if (value < 0)
        {
            text.Append('-');
        }

        // The integer part: digits from the right, a placeholder without a digit shows 0, a space or nothing.
        string integerDigits = integerValue.IsZero ? string.Empty : integerValue.ToString(CultureInfo.InvariantCulture);
        text.Append(RenderRight(integerDigits, integerPlaceholders));
        if (point)
        {
            text.Append('.');
        }

        int lastNonZero = fractionDigits.TrimEnd('0').Length;
        for (int i = 0; i < f; i++)
        {
            if (fractionDigits[i] != '0' || i < lastNonZero || fractionPlaceholders[i] == '0')
            {
                text.Append(fractionDigits[i]);
            }
            else if (fractionPlaceholders[i] == '?')
            {
                text.Append(' ');
            }
        }

        text.Append(exponentLetterAndSign[0]);
        if (exponent < 0)
        {
            text.Append('-');
        }
        else if (exponentLetterAndSign[1] == '+')
        {
            text.Append('+');
        }

        text.Append(RenderRight(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture), exponentPlaceholders));
        return text.ToString();
    }

    /// <summary>Digits against placeholders from the right: extra digits in front, 0 pads zeros, ? pads spaces, # pads nothing.</summary>
    private static string RenderRight(string digits, string placeholders)
    {
        var text = new StringBuilder();
        int extra = Math.Max(0, digits.Length - placeholders.Length);
        text.Append(digits, 0, extra);
        for (int i = 0; i < placeholders.Length; i++)
        {
            int fromRight = placeholders.Length - 1 - i;
            if (fromRight < digits.Length)
            {
                text.Append(digits[digits.Length - 1 - fromRight]);
            }
            else if (placeholders[i] == '0')
            {
                text.Append('0');
            }
            else if (placeholders[i] == '?')
            {
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    private static string Sp(int count)
    {
        return new string(' ', count);
    }

    /// <summary>
    /// The text of section 6.13.6 for a value, transcribed from the rules on exact rationals: V = D / 10^(14 - e) from the 15 digits,
    /// the whole part and the remainder when the code has a whole part, the best fraction by trying every denominator.
    /// </summary>
    private static string ReferenceFraction(double value, string wholePlaceholders, string numeratorPlaceholders, string denominatorCode)
    {
        bool hasWhole = wholePlaceholders.Length > 0;
        bool fixedDenominator = denominatorCode[0] is >= '1' and <= '9';
        double magnitude = Math.Abs(value);
        BigInteger valueNumerator = 0;
        BigInteger valueDenominator = 1;
        if (magnitude != 0)
        {
            (BigInteger digits, int e) = Digits15(magnitude);
            valueNumerator = e > 14 ? digits * BigInteger.Pow(10, e - 14) : digits;
            valueDenominator = e > 14 ? 1 : BigInteger.Pow(10, 14 - e);
        }

        BigInteger whole = hasWhole ? BigInteger.Divide(valueNumerator, valueDenominator) : 0;
        BigInteger remainderNumerator = valueNumerator - (whole * valueDenominator);
        BigInteger limit = BigInteger.Pow(10, denominatorCode.Length) - 1;

        // Rules 2 and 3: with a whole part the fraction approximates the remainder, otherwise the whole value.
        BigInteger numerator;
        BigInteger denominator;
        if (fixedDenominator)
        {
            denominator = BigInteger.Parse(denominatorCode, CultureInfo.InvariantCulture);
            numerator = RoundHalfUp(remainderNumerator * denominator, valueDenominator);
        }
        else
        {
            (numerator, denominator) = BruteForceBest(hasWhole ? remainderNumerator : valueNumerator, valueDenominator, limit);
        }

        // Rule 4: when n equals the denominator, add 1 to the whole part and set n to 0.
        if (hasWhole && numerator == denominator)
        {
            whole += 1;
            numerator = 0;
        }

        int denominatorWidth = denominatorCode.Length;
        var text = new StringBuilder();
        if (value < 0)
        {
            text.Append('-');
        }

        string numeratorText = numerator.IsZero ? string.Empty : RenderRight(numerator.ToString(CultureInfo.InvariantCulture), numeratorPlaceholders);
        string denominatorText = RenderDenominator(denominator, denominatorCode, fixedDenominator);
        string fractionText = numerator.IsZero
            ? Sp(numeratorPlaceholders.Length + 1 + denominatorWidth)
            : numeratorText + "/" + denominatorText;
        if (!hasWhole)
        {
            // No whole part: a zero fraction is 0 followed by the blanks (rule 7).
            text.Append(numerator.IsZero ? "0" + fractionText : fractionText);
            return text.ToString();
        }

        string wholeDigits = whole.IsZero ? string.Empty : whole.ToString(CultureInfo.InvariantCulture);
        string wholeText = RenderRight(wholeDigits, wholePlaceholders.Replace(",", string.Empty, StringComparison.Ordinal));
        if (wholePlaceholders.Contains(',', StringComparison.Ordinal))
        {
            wholeText = Group(wholeText);
        }

        bool wholeIsShown = !whole.IsZero || wholePlaceholders.Any(c => c is '0' or '?');
        if (numerator.IsZero && !wholeIsShown)
        {
            wholeText = "0" + wholeText;
        }

        text.Append(wholeText).Append(' ').Append(fractionText);
        return text.ToString();
    }

    private static string RenderDenominator(BigInteger denominator, string code, bool fixedDenominator)
    {
        string digits = denominator.ToString(CultureInfo.InvariantCulture);
        if (fixedDenominator)
        {
            return digits;
        }

        // A 0 placeholder pads zeros in front of the digits, a ? placeholder pads spaces after them, a # placeholder nothing.
        int zeros = code.Count(c => c == '0');
        var text = new StringBuilder();
        int zeroPad = Math.Max(0, zeros - digits.Length);
        text.Append('0', zeroPad);
        text.Append(digits);
        for (int slot = digits.Length + zeroPad; slot < code.Length; slot++)
        {
            if (code[slot] == '?')
            {
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    private static string Group(string digits)
    {
        string trimmed = digits.TrimStart(' ');
        var text = new StringBuilder();
        for (int i = 0; i < trimmed.Length; i++)
        {
            if (i > 0 && (trimmed.Length - i) % 3 == 0)
            {
                text.Append(',');
            }

            text.Append(trimmed[i]);
        }

        return new string(' ', digits.Length - trimmed.Length) + text;
    }

    private readonly record struct Case(string Code, double Value, string Expected);
}
