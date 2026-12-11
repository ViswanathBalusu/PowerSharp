// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Numerics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// The probes of the culture and globalization-mode matrix (T04.06.05, FR-CORE-306, TR-CORE-009): one fixed list of parser
/// and formatter calls of the public API of chapter 04 (values, units, colors, deterministic numerics), each rendered to
/// text. The text of every probe must not depend on <see cref="CultureInfo.CurrentCulture"/>, on
/// <see cref="CultureInfo.CurrentUICulture"/> or on the globalization mode, so one golden text (<see cref="CultureMatrixGolden"/>)
/// is compared under every culture of the matrix and in both test projects.
/// </summary>
/// <remarks>
/// The rendering helpers never use a culture themselves: numbers are written through <see cref="CultureInfo.InvariantCulture"/>
/// and doubles as their bits, so a difference between two cultures can only come from the code under test. Inputs use
/// <c>\u</c> escapes for every non-ASCII character: Arabic-Indic, extended Arabic-Indic, Devanagari and full-width digits,
/// the Arabic decimal separator, the Unicode minus sign, and the Turkish dotted and dotless i.
/// The compiler-generated <c>ToString()</c> of the <see cref="W3cDateTime"/> record is not a probe: it prints its
/// <see cref="DateTimeOffset"/> member with the current culture, and the codec is <c>TryFormat</c>.
/// </remarks>
internal static class CultureMatrixProbes
{
    private const string ArabicIndicOneTwoThree = "١٢٣";
    private const string ExtendedArabicIndicOneTwoThree = "۱۲۳";
    private const string DevanagariOneTwoThree = "१२३";
    private const string FullWidthOneTwoThree = "１２３";
    private const string ArabicOnePointFive = "١٫٥";
    private const string UnicodeMinusFive = "−5";

    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    private delegate bool CharFormatter(Span<char> destination, out int written);

    private delegate bool Utf8Formatter(Span<byte> destination, out int written);

    /// <summary>Creates the probes in their fixed order.</summary>
    /// <returns>The probes; every name is unique.</returns>
    public static IReadOnlyList<KeyValuePair<string, Func<string>>> Create()
    {
        var probes = new List<KeyValuePair<string, Func<string>>>();
        AddIntegerFormatting(probes);
        AddDecimalFormatting(probes);
        AddDoubleFormatting(probes);
        AddUnitFormatting(probes);
        AddSimpleTypeFormatting(probes);
        AddDateTimeFormatting(probes);
        AddNumberParsing(probes);
        AddUnitParsing(probes);
        AddSimpleTypeParsing(probes);
        AddDateTimeParsing(probes);
        AddTextParsing(probes);
        AddColorParsing(probes);
        AddNumerics(probes);
        return probes;
    }

    /// <summary>Runs the probes and joins them to the text that the golden text holds: one <c>name =&gt; result</c> line each.</summary>
    /// <returns>The lines, in probe order.</returns>
    public static string[] RunAll()
    {
        IReadOnlyList<KeyValuePair<string, Func<string>>> probes = Create();
        string[] lines = new string[probes.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            string result;
            try
            {
                result = probes[i].Value();
            }
            catch (Exception exception)
            {
                result = "THROWS " + exception.GetType().Name;
            }

            lines[i] = probes[i].Key + " => " + result;
        }

        return lines;
    }

    private static void AddIntegerFormatting(List<KeyValuePair<string, Func<string>>> probes)
    {
        int[] ints = [0, 7, -7, 1234567, -1234567, int.MaxValue, int.MinValue];
        foreach (int value in ints)
        {
            int captured = value;
            Add(probes, "format int " + I(captured), () => Both(
                (Span<char> d, out int n) => InvariantFormat.TryFormat(captured, d, out n),
                (Span<byte> d, out int n) => InvariantFormat.TryFormat(captured, d, out n)));
        }

        long[] longs = [0L, -1L, 9_007_199_254_740_993L, long.MaxValue, long.MinValue];
        foreach (long value in longs)
        {
            long captured = value;
            Add(probes, "format long " + I(captured), () => Both(
                (Span<char> d, out int n) => InvariantFormat.TryFormat(captured, d, out n),
                (Span<byte> d, out int n) => InvariantFormat.TryFormat(captured, d, out n)));
        }
    }

    private static void AddDecimalFormatting(List<KeyValuePair<string, Func<string>>> probes)
    {
        decimal[] decimals = [0m, -0.0m, 1m, 1.50m, -1234567.891m, 0.0000001m, 79228162514264337593543950335m, -79228162514264337593543950335m];
        foreach (decimal value in decimals)
        {
            decimal captured = value;
            Add(probes, "format decimal " + captured.ToString(s_invariant), () => Both(
                (Span<char> d, out int n) => InvariantFormat.TryFormat(captured, d, out n),
                (Span<byte> d, out int n) => InvariantFormat.TryFormat(captured, d, out n)));
        }
    }

    private static void AddDoubleFormatting(List<KeyValuePair<string, Func<string>>> probes)
    {
        double[] doubles =
        [
            0.0, -0.0, 1.0, 0.1, -1234.5, 1234567.891, 100000000000000000000.0, 1e21, 1e-6, 1e-7, 1.0E-300,
            double.Epsilon, double.MaxValue, double.MinValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            3.14159274, 1.0 / 3.0,
        ];

        foreach (DoubleField field in new[] { DoubleField.XsdDouble, DoubleField.XsdFloat, DoubleField.XsdDecimal })
        {
            foreach (double value in doubles)
            {
                if (field == DoubleField.XsdDecimal && value != 0.0 && (Math.Abs(value) < 1e-10 || Math.Abs(value) > 1e30))
                {
                    continue; // the fixed notation of these runs to hundreds of digits
                }

                DoubleField capturedField = field;
                double captured = value;
                Add(probes, "format " + capturedField + " " + D(captured), () => Both(
                    (Span<char> d, out int n) => InvariantFormat.TryFormat(captured, capturedField, d, out n),
                    (Span<byte> d, out int n) => InvariantFormat.TryFormat(captured, capturedField, d, out n)));
            }
        }
    }

    private static void AddUnitFormatting(List<KeyValuePair<string, Func<string>>> probes)
    {
        long[] emus = [0L, 914400L, -914400L, 158750L, -1234567L, 9525L, 1L, 27_273_042_316_900L];
        string[] formats = ["G", "E", "pt", "in", "cm", "mm", "pc", "px", "pt2", "cm3", "in0"];
        foreach (long emu in emus)
        {
            foreach (string format in formats)
            {
                var length = new Length(emu);
                string capturedFormat = format;
                Add(probes, "Length.ToString(" + capturedFormat + ") " + I(emu), () => length.ToString(capturedFormat, CultureInfo.CurrentCulture));
            }

            long capturedEmu = emu;
            Add(probes, "Length.ToString() " + I(emu), () => new Length(capturedEmu).ToString());
            Add(probes, "Length interpolated pt2 " + I(emu), () => string.Create(CultureInfo.CurrentCulture, $"{new Length(capturedEmu):pt2}"));
            Add(probes, "Length.TryFormat utf8 cm " + I(emu), () => Both(
                (Span<char> d, out int n) => new Length(capturedEmu).TryFormat(d, out n, "cm", CultureInfo.CurrentCulture),
                (Span<byte> d, out int n) => new Length(capturedEmu).TryFormat(d, out n, "cm", CultureInfo.CurrentCulture)));
        }

        foreach (LengthUnit unit in new[] { LengthUnit.Inch, LengthUnit.Centimeter, LengthUnit.Millimeter, LengthUnit.Point, LengthUnit.Pixel })
        {
            foreach (int decimals in new[] { 0, 2, 6 })
            {
                LengthUnit capturedUnit = unit;
                int capturedDecimals = decimals;
                Add(probes, "InvariantFormat.TryFormatLength " + capturedUnit + " " + I(capturedDecimals), () => Both(
                    (Span<char> d, out int n) => InvariantFormat.TryFormatLength(new Length(-1234567), capturedUnit, capturedDecimals, d, out n),
                    (Span<byte> d, out int n) => InvariantFormat.TryFormatLength(new Length(-1234567), capturedUnit, capturedDecimals, d, out n)));
            }
        }

        foreach (int units in new[] { 0, 5_400_000, -2_730_000, 21_600_000, 1, 59_999 })
        {
            int capturedUnits = units;
            Add(probes, "Angle.ToString() " + I(units), () => new Angle(capturedUnits).ToString());
            Add(probes, "Angle.ToString(deg2) " + I(units), () => new Angle(capturedUnits).ToString("deg2", CultureInfo.CurrentCulture));
            Add(probes, "Angle interpolated " + I(units), () => string.Create(CultureInfo.CurrentCulture, $"{new Angle(capturedUnits)}"));
        }

        foreach (int units in new[] { 0, 100_000, -12_500, 50_000, 1, 333_333 })
        {
            int capturedUnits = units;
            Add(probes, "Ratio.ToString() " + I(units), () => new Ratio(capturedUnits).ToString());
            Add(probes, "Ratio interpolated " + I(units), () => string.Create(CultureInfo.CurrentCulture, $"{new Ratio(capturedUnits)}"));
        }
    }

    private static void AddSimpleTypeFormatting(List<KeyValuePair<string, Func<string>>> probes)
    {
        foreach (CoordinateType type in new[] { CoordinateType.Coordinate, CoordinateType.PositiveCoordinate, CoordinateType.LineWidth, CoordinateType.Coordinate32 })
        {
            foreach (long emu in new[] { 0L, 914400L, -914400L, 5_000_000_000_000_000L })
            {
                CoordinateType capturedType = type;
                long capturedEmu = emu;
                Add(probes, "TryFormatCoordinate " + capturedType + " " + I(capturedEmu), () => ClampedBoth(
                    (Span<char> d, out int n, out bool c) => OoxmlValues.TryFormatCoordinate(new Length(capturedEmu), capturedType, d, out n, out c),
                    (Span<byte> d, out int n, out bool c) => OoxmlValues.TryFormatCoordinate(new Length(capturedEmu), capturedType, d, out n, out c)));
            }
        }

        foreach (AngleType type in new[] { AngleType.Angle, AngleType.PositiveFixedAngle, AngleType.FovAngle })
        {
            foreach (double degrees in new[] { 0.0, 45.5, -45.5, 359.99999, 400.0 })
            {
                AngleType capturedType = type;
                double capturedDegrees = degrees;
                Add(probes, "TryFormatAngle " + capturedType + " " + D(capturedDegrees), () => ClampedBoth(
                    (Span<char> d, out int n, out bool c) => OoxmlValues.TryFormatAngle(Angle.FromDegrees(capturedDegrees), capturedType, d, out n, out c),
                    (Span<byte> d, out int n, out bool c) => OoxmlValues.TryFormatAngle(Angle.FromDegrees(capturedDegrees), capturedType, d, out n, out c)));
            }
        }

        foreach (OoxmlValueSyntax syntax in new[] { OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict })
        {
            foreach (double percent in new[] { 0.0, 12.5, -12.5, 100.0, 333.333 })
            {
                OoxmlValueSyntax capturedSyntax = syntax;
                double capturedPercent = percent;
                Add(probes, "TryFormatPercentage " + capturedSyntax + " " + D(capturedPercent), () => ClampedBoth(
                    (Span<char> d, out int n, out bool c) => OoxmlValues.TryFormatPercentage(Ratio.FromPercent(capturedPercent), PercentageType.Percentage, capturedSyntax, d, out n, out c),
                    (Span<byte> d, out int n, out bool c) => OoxmlValues.TryFormatPercentage(Ratio.FromPercent(capturedPercent), PercentageType.Percentage, capturedSyntax, d, out n, out c)));
            }

            OoxmlValueSyntax syntaxCopy = syntax;
            Add(probes, "TryFormatRelativeRect " + syntaxCopy, () => FormatRelativeRect(syntaxCopy));
        }

        foreach (bool value in new[] { true, false })
        {
            bool captured = value;
            Add(probes, "TryFormatBoolean " + captured, () => Both(
                (Span<char> d, out int n) => OoxmlValues.TryFormatBoolean(captured, d, out n),
                (Span<byte> d, out int n) => OoxmlValues.TryFormatBoolean(captured, d, out n)));
            Add(probes, "TryFormatBooleanWords " + captured, () => Both(
                (Span<char> d, out int n) => OoxmlValues.TryFormatBooleanWords(captured, d, out n),
                (Span<byte> d, out int n) => OoxmlValues.TryFormatBooleanWords(captured, d, out n)));
        }

        Add(probes, "TryFormatGuid", () => Both(
            (Span<char> d, out int n) => OoxmlValues.TryFormatGuid(new Guid("0123abcd-89ab-cdef-0123-456789abcdef"), d, out n),
            (Span<byte> d, out int n) => OoxmlValues.TryFormatGuid(new Guid("0123abcd-89ab-cdef-0123-456789abcdef"), d, out n)));
        Add(probes, "TryFormatHexColorRgb", () => Both(
            (Span<char> d, out int n) => OoxmlValues.TryFormatHexColorRgb(new Rgb24(0x44, 0x72, 0xc4), d, out n),
            (Span<byte> d, out int n) => OoxmlValues.TryFormatHexColorRgb(new Rgb24(0x44, 0x72, 0xc4), d, out n)));
        Add(probes, "TryFormatPoint2D", () => FormatPoint());
        Add(probes, "TryFormatPositiveSize2D", () => FormatSize());
        Add(probes, "TryFormatRational", () => FormatRational(new Rational(-3, 4)));
        Add(probes, "EncodeXstring", () => Q(OoxmlValues.EncodeXstring("tab\there _x0041_ \u0001 Iİıi")));
    }

    private static void AddDateTimeFormatting(List<KeyValuePair<string, Func<string>>> probes)
    {
        // DateTimeOffset constructors always read Gregorian components; a writer that formats through the current
        // culture's calendar (ar-SA: Um al-Qura, fa-IR: Persian in ICU) would write other numbers.
        var utc = new DateTimeOffset(2024, 3, 5, 10, 20, 30, 123, TimeSpan.Zero);
        var shifted = new DateTimeOffset(2024, 12, 31, 23, 59, 58, 500, new TimeSpan(5, 30, 0));
        DateTimeOffset[] values = [utc, shifted, new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 6, 15, 12, 0, 0, TimeSpan.FromHours(-8))];
        foreach (DateTimeOffset value in values)
        {
            DateTimeOffset captured = value;
            Add(probes, "TryFormatNewW3cDateTime " + I(captured.UtcTicks), () => Both(
                (Span<char> d, out int n) => OoxmlValues.TryFormatNewW3cDateTime(captured, d, out n),
                (Span<byte> d, out int n) => OoxmlValues.TryFormatNewW3cDateTime(captured, d, out n)));
            Add(probes, "W3cDateTime.FromUtc.TryFormat " + I(captured.UtcTicks), () => Both(
                (Span<char> d, out int n) => W3cDateTime.FromUtc(captured).TryFormat(d, out n),
                (Span<byte> d, out int n) => W3cDateTime.FromUtc(captured).TryFormat(d, out n)));
        }

        foreach (W3cPrecision precision in new[] { W3cPrecision.Year, W3cPrecision.YearMonth, W3cPrecision.Date, W3cPrecision.Minutes, W3cPrecision.Seconds, W3cPrecision.FractionalSeconds })
        {
            W3cPrecision capturedPrecision = precision;
            Add(probes, "W3cDateTime.TryFormat " + capturedPrecision + " offset", () => Both(
                (Span<char> d, out int n) => new W3cDateTime(shifted, capturedPrecision, true) { FractionDigits = 3 }.TryFormat(d, out n),
                (Span<byte> d, out int n) => new W3cDateTime(shifted, capturedPrecision, true) { FractionDigits = 3 }.TryFormat(d, out n)));
            Add(probes, "W3cDateTime.TryFormat " + capturedPrecision + " local", () => Both(
                (Span<char> d, out int n) => new W3cDateTime(utc, capturedPrecision, false) { FractionDigits = 2 }.TryFormat(d, out n),
                (Span<byte> d, out int n) => new W3cDateTime(utc, capturedPrecision, false) { FractionDigits = 2 }.TryFormat(d, out n)));
        }
    }

    private static void AddNumberParsing(List<KeyValuePair<string, Func<string>>> probes)
    {
        string[] numbers =
        [
            "0", "1.5", "-1.5", "+1.5", ".5", "5.", "-0", "1e3", "1E-7", "1.7976931348623157E308", "INF", "-INF", "+INF", "NaN",
            "inf", "nan", "Infinity", "İNF", "ınf", "1,5", "1,000.5", "1 000", "1_000", "0x10", " 7 ", "",
            ArabicIndicOneTwoThree, ExtendedArabicIndicOneTwoThree, DevanagariOneTwoThree, FullWidthOneTwoThree, ArabicOnePointFive,
            UnicodeMinusFive, "1٬000", "1 000",
        ];

        foreach (string text in numbers)
        {
            string captured = text;
            Add(probes, "ParseDouble " + Q(captured), () => Render(OoxmlValues.ParseDouble(captured), D));
            Add(probes, "ParseDecimal " + Q(captured), () => Render(OoxmlValues.ParseDecimal(captured), v => v.ToString(s_invariant)));
        }

        string[] integers = ["0", "42", "-42", "+42", "007", "42.0", "4 2", "1,000", "2147483648", "9223372036854775808", UnicodeMinusFive, ArabicIndicOneTwoThree, ExtendedArabicIndicOneTwoThree, DevanagariOneTwoThree, FullWidthOneTwoThree, ""];
        foreach (string text in integers)
        {
            foreach (ParseStrictness strictness in new[] { ParseStrictness.Lenient, ParseStrictness.Strict })
            {
                string captured = text;
                ParseStrictness capturedStrictness = strictness;
                Add(probes, "ParseInteger " + capturedStrictness + " " + Q(captured), () => Render(OoxmlValues.ParseInteger(captured, -1000, 1000, capturedStrictness), I));
            }
        }
    }

    private static void AddUnitParsing(List<KeyValuePair<string, Func<string>>> probes)
    {
        string[] lengths =
        [
            "914400", "914400 EMU", "72pt", "72PT", "72Pt", "2.54 cm", "2,54cm", "1.5in", "1.5IN", "1.5İN", "1.5ın", "-0.5mm", ".5px", "5.mm", "+3pc",
            "1e2pt", "50%", "1em", "٧٢pt", "۷۲pt", "७२pt", "７２pt", "7٢pt", "1٫5pt", UnicodeMinusFive + "pt", "",
        ];

        foreach (string text in lengths)
        {
            string captured = text;
            Add(probes, "Length.TryParse " + Q(captured), () => Length.TryParse(captured, CultureInfo.CurrentCulture, out Length v) ? "ok " + I(v.Emu) : "fail");
            Add(probes, "OdfLength.Parse " + Q(captured), () => Render(OdfLength.Parse(captured), v => I(v.Emu)));
            Add(probes, "ParseUniversalMeasure " + Q(captured), () => Render(OoxmlValues.ParseUniversalMeasure(captured, false), v => I(v.Emu)));
        }

        string[] angles = ["0", "45deg", "45.5deg", "45,5deg", "45DEG", "45.5İeg", "-0.00002deg", "5400000", "-1", "٥٤٠٠٠٠٠", "2160000000", ""];
        foreach (string text in angles)
        {
            string captured = text;
            Add(probes, "Angle.TryParse " + Q(captured), () => Angle.TryParse(captured, CultureInfo.CurrentCulture, out Angle v) ? "ok " + I(v.Units) : "fail");
            Add(probes, "ParseAngle " + Q(captured), () => Render(OoxmlValues.ParseAngle(captured, AngleType.Angle), v => I(v.Units)));
        }

        string[] ratios = ["0", "50%", "50,5%", "50.5%", "50 %", "12.5", "100000", "٥٠%", "50٪", "50％", "-0.001%", ""];
        foreach (string text in ratios)
        {
            string captured = text;
            Add(probes, "Ratio.TryParse " + Q(captured), () => Ratio.TryParse(captured, CultureInfo.CurrentCulture, out Ratio v) ? "ok " + I(v.Units) : "fail");
            foreach (OoxmlValueSyntax syntax in new[] { OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict })
            {
                OoxmlValueSyntax capturedSyntax = syntax;
                Add(probes, "ParsePercentage " + capturedSyntax + " " + Q(captured), () => Render(OoxmlValues.ParsePercentage(captured, PercentageType.Percentage, capturedSyntax), v => I(v.Units)));
            }
        }

        string[] coordinates = ["0", "914400", "-914400", "914400.5", "1.5in", "1.5IN", "1,5in", "٩١٤٤٠٠", "1٬000", UnicodeMinusFive, ""];
        foreach (string text in coordinates)
        {
            foreach (ParseStrictness strictness in new[] { ParseStrictness.Lenient, ParseStrictness.Strict })
            {
                string captured = text;
                ParseStrictness capturedStrictness = strictness;
                Add(probes, "ParseCoordinate " + capturedStrictness + " " + Q(captured), () => Render(OoxmlValues.ParseCoordinate(captured, CoordinateType.Coordinate, capturedStrictness), v => I(v.Emu)));
            }
        }
    }

    private static void AddSimpleTypeParsing(List<KeyValuePair<string, Func<string>>> probes)
    {
        string[] booleans = ["true", "false", "TRUE", "True", "tRUE", "FALSE", "1", "0", "t", "١", "İ", "on", "ON", "oN", "off", "OFF", "OFf", "ı", "yes", "", "٠"];
        foreach (string text in booleans)
        {
            string captured = text;
            Add(probes, "ParseBoolean " + Q(captured), () => Render(OoxmlValues.ParseBoolean(captured), b => b ? "true" : "false"));
            foreach (OoxmlValueSyntax syntax in new[] { OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict })
            {
                OoxmlValueSyntax capturedSyntax = syntax;
                Add(probes, "ParseOnOff " + capturedSyntax + " " + Q(captured), () => Render(OoxmlValues.ParseOnOff(captured, capturedSyntax), b => b ? "true" : "false"));
            }

            Add(probes, "ParseVmlTrueFalse " + Q(captured), () => Render(OoxmlValues.ParseVmlTrueFalse(captured, true), b => b is null ? "null" : b.Value ? "true" : "false"));
        }

        string[] guids =
        [
            "{0123ABCD-89AB-CDEF-0123-456789ABCDEF}", "{0123abcd-89ab-cdef-0123-456789abcdef}", "0123ABCD-89AB-CDEF-0123-456789ABCDEF",
            "{۰123ABCD-89AB-CDEF-0123-456789ABCDEF}", "{０123ABCD-89AB-CDEF-0123-456789ABCDEF}", "{0123ABCD-89AB-CDEF-0123-456789ABCDEF", "",
        ];

        foreach (string text in guids)
        {
            string captured = text;
            Add(probes, "ParseGuid " + Q(captured), () => Render(OoxmlValues.ParseGuid(captured), g => g.ToString("D", s_invariant)));
        }

        string[] colors = ["4472C4", "4472c4", "#4472C4", "4472C", "4472C45", "４４７２C4", "٤٤٧٢C4", "4472İı", "GGGGGG", ""];
        foreach (string text in colors)
        {
            string captured = text;
            Add(probes, "ParseHexColorRgb " + Q(captured), () => Render(OoxmlValues.ParseHexColorRgb(captured), c => I(c.R) + "," + I(c.G) + "," + I(c.B)));
            Add(probes, "Rgb24.TryParseHex " + Q(captured), () => Rgb24.TryParseHex(captured, out Rgb24 c) ? "ok " + I(c.R) + "," + I(c.G) + "," + I(c.B) : "fail");
        }

        Add(probes, "ParsePoint2D", () => Render(OoxmlValues.ParsePoint2D("914400", "-12700", ParseStrictness.Strict), PointText));
        Add(probes, "ParsePoint2D arabic digits", () => Render(OoxmlValues.ParsePoint2D(ArabicIndicOneTwoThree, "5", ParseStrictness.Lenient), PointText));
        Add(probes, "ParsePositiveSize2D negative", () => Render(OoxmlValues.ParsePositiveSize2D("-5", "914400", ParseStrictness.Lenient), v => I(v.Width.Emu) + "," + I(v.Height.Emu)));
        Add(probes, "ParseRational", () => Render(OoxmlValues.ParseRational("3", "-4", ParseStrictness.Strict), v => I(v.Numerator) + "/" + I(v.Denominator)));
        Add(probes, "ParseRational devanagari", () => Render(OoxmlValues.ParseRational(DevanagariOneTwoThree, "4", ParseStrictness.Lenient), v => I(v.Numerator) + "/" + I(v.Denominator)));
        Add(probes, "ParseRelativeRect transitional", () => Render(OoxmlValues.ParseRelativeRect("10000", "-5000", "100000", "", OoxmlValueSyntax.Transitional), RelativeRectText));
        Add(probes, "ParseRelativeRect strict", () => Render(OoxmlValues.ParseRelativeRect("10%", "-5%", "100%", "", OoxmlValueSyntax.Strict), RelativeRectText));
    }

    private static void AddDateTimeParsing(List<KeyValuePair<string, Func<string>>> probes)
    {
        string[] dates =
        [
            "2024-03-05T10:20:30Z", "2024-03-05T10:20:30.123+05:30", "2024-03-05T10:20:30.5-08:00", "2024-03-05T10:20:30", "2024-03-05T10:20Z",
            "2024-03-05", "2024-03", "2024", "2024-03-05t10:20:30z", "2024-13-05", "2024-02-30", "2024-03-05T24:00:00Z", "0001-01-01T00:00:00Z", "9999-12-31T23:59:59Z",
            "٢٠٢٤-03-05T10:20:30Z", "۲۰۲۴-03-05", "२०२४-03-05T10:20:30Z", "２０２４-03-05",
            "2024-03-05T10:20:30,5Z", "2024-03-05 10:20:30Z", "05/03/2024", "5 March 2024", "2024-03-05T10:20:30+0530", "",
        ];

        foreach (string text in dates)
        {
            string captured = text;
            Add(probes, "ParseW3cDateTime " + Q(captured), () => Render(OoxmlValues.ParseW3cDateTime(captured), W3cText));
        }
    }

    private static void AddTextParsing(List<KeyValuePair<string, Func<string>>> probes)
    {
        string[] tags = ["tr-TR", "TR-tr", "ar-SA", "fa-IR", "hi-IN", "de-DE", "i-klingon", "x-private", "en-US", "en_US", "ı-TR", "tr-İ", "zh-Hans-CN", "", "-", "a"];
        foreach (string text in tags)
        {
            string captured = text;
            Add(probes, "LanguageTag.IsWellFormed " + Q(captured), () => LanguageTag.IsWellFormed(captured) ? "true" : "false");
            Add(probes, "ParseLanguage " + Q(captured), () => Render(OoxmlValues.ParseLanguage(captured), s => Q(s)));
        }

        string[] escapes = ["_x0041_", "_X0041_", "_x005F_", "_x005f_", "a_x0000_b", "_x00410_", "_x0130_", "_xD83D__xDE00_", "_x0041", "plain"];
        foreach (string text in escapes)
        {
            string captured = text;
            Add(probes, "DecodeXstring " + Q(captured), () => Render(OoxmlValues.DecodeXstring(captured), s => Q(s)));
        }

        string[] hex = ["0aFF", "0AFF", "0aff", "０aFF", "0aF", "0aFG", "٠aFF", ""];
        foreach (string text in hex)
        {
            string captured = text;
            Add(probes, "HexBinaryText.Decode " + Q(captured), () => DecodeBytes(captured, HexBinaryText.GetMaxDecodedLength(captured.Length), HexBinaryText.Decode));
        }

        string[] base64 = ["SGVsbG8=", "SGVsbG8", "SGVs bG8=", "SGVsbG8＝", "٠GVsbG8=", "SİVsbG8=", ""];
        foreach (string text in base64)
        {
            string captured = text;
            Add(probes, "Base64Text.Decode " + Q(captured), () => DecodeBytes(captured, Base64Text.GetMaxDecodedLength(captured.Length), Base64Text.Decode));
        }
    }

    private static void AddColorParsing(List<KeyValuePair<string, Func<string>>> probes)
    {
        // Token tables compare ordinally and case-sensitively: the Turkish letters must neither match nor change the lookup.
        string[] presets = ["indigo", "Indigo", "INDIGO", "İndigo", "ındigo", "ivory", "ıvory", "IVORY", "lime", "linen", "lightGray", "lightgray", "LIGHTGRAY", "windowText", ""];
        foreach (string text in presets)
        {
            string captured = text;
            Add(probes, "PresetColors.FromToken " + Q(captured), () => PresetColors.FromToken(captured).ToString());
        }

        string[] schemes = ["accent1", "ACCENT1", "tx1", "TX1", "bg1", "BG1", "İx1", "hlink", "folHlink", "FOLHLINK", ""];
        foreach (string text in schemes)
        {
            string captured = text;
            Add(probes, "ColorTokens.GetSchemeColor " + Q(captured), () => ColorTokens.GetSchemeColor(captured).ToString());
        }

        string[] systems = ["windowText", "WINDOWTEXT", "window", "WINDOW", "btnFace", "İnfoText", "infoText", "INFOTEXT", ""];
        foreach (string text in systems)
        {
            string captured = text;
            Add(probes, "ColorTokens.GetSystemColor " + Q(captured), () => ColorTokens.GetSystemColor(captured).ToString());
        }

        Add(probes, "PresetColors tokens", () => string.Join(",", Enumerable.Range(0, PresetColors.Count).Select(i => PresetColors.GetToken((PresetColor)i)).Take(8)));
    }

    private static void AddNumerics(List<KeyValuePair<string, Func<string>>> probes)
    {
        double[] radians = [0.0, 1.0, -1.0, 0.5, 3.141592653589793, 100.25];
        foreach (double value in radians)
        {
            double captured = value;
            Add(probes, "DeterministicMath.SinCos " + D(captured), () => D(DeterministicMath.Sin(captured)) + " " + D(DeterministicMath.Cos(captured)) + " " + D(DeterministicMath.Tan(captured)));
            Add(probes, "DeterministicMath.Atan " + D(captured), () => D(DeterministicMath.Atan(captured)) + " " + D(DeterministicMath.Atan2(captured, 2.0)));
            Add(probes, "DeterministicMath.Exp " + D(captured), () => D(DeterministicMath.Exp(captured)) + " " + D(DeterministicMath.Log(Math.Abs(captured) + 1.0)) + " " + D(DeterministicMath.Pow(Math.Abs(captured) + 1.0, 0.5)));
        }

        // Angle.FromDegrees and Ratio.FromPercent round through the internal rounding helper.
        foreach (double value in new[] { 0.5, 1.5, 2.5, -0.5, -2.5, 2.4999999999999996, 12345.678912345 })
        {
            double captured = value;
            Add(probes, "Angle.FromDegrees " + D(captured), () => I(Angle.FromDegrees(captured).Units));
            Add(probes, "Ratio.FromPercent " + D(captured), () => I(Ratio.FromPercent(captured).Units));
        }
    }

    private static string FormatPoint()
    {
        Span<char> x = stackalloc char[64];
        Span<char> y = stackalloc char[64];
        Span<byte> xb = stackalloc byte[64];
        Span<byte> yb = stackalloc byte[64];
        var point = new Point2D(new Length(914400), new Length(-12700));
        bool ok = OoxmlValues.TryFormatPoint2D(point, x, out int xn, y, out int yn, out bool clamped);
        bool okBytes = OoxmlValues.TryFormatPoint2D(point, xb, out int xbn, yb, out int ybn, out _);
        string text = x[..xn].ToString() + "," + y[..yn].ToString() + " " + ok + " " + clamped;
        return okBytes && Encoding.ASCII.GetString(xb[..xbn]) + "," + Encoding.ASCII.GetString(yb[..ybn]) + " " + ok + " " + clamped == text ? text : "MISMATCH " + text;
    }

    private static string FormatSize()
    {
        Span<char> x = stackalloc char[64];
        Span<char> y = stackalloc char[64];
        bool ok = OoxmlValues.TryFormatPositiveSize2D(new Size2D(new Length(-5), new Length(914400)), x, out int xn, y, out int yn, out bool clamped);
        return x[..xn].ToString() + "," + y[..yn].ToString() + " " + ok + " " + clamped;
    }

    private static string FormatRational(Rational value)
    {
        Span<char> n = stackalloc char[64];
        Span<char> d = stackalloc char[64];
        Span<byte> nb = stackalloc byte[64];
        Span<byte> db = stackalloc byte[64];
        bool ok = OoxmlValues.TryFormatRational(value, n, out int nn, d, out int dn);
        bool okBytes = OoxmlValues.TryFormatRational(value, nb, out int nbn, db, out int dbn);
        string text = n[..nn].ToString() + "/" + d[..dn].ToString() + " " + ok;
        return okBytes && Encoding.ASCII.GetString(nb[..nbn]) + "/" + Encoding.ASCII.GetString(db[..dbn]) + " " + ok == text ? text : "MISMATCH " + text;
    }

    private static string FormatRelativeRect(OoxmlValueSyntax syntax)
    {
        Span<char> l = stackalloc char[64];
        Span<char> t = stackalloc char[64];
        Span<char> r = stackalloc char[64];
        Span<char> b = stackalloc char[64];
        var rect = new RelativeRect(Ratio.FromPercent(10), Ratio.FromPercent(-5), Ratio.FromPercent(100), Ratio.Zero);
        bool ok = OoxmlValues.TryFormatRelativeRect(rect, syntax, l, out int ln, t, out int tn, r, out int rn, b, out int bn);
        return l[..ln].ToString() + "," + t[..tn].ToString() + "," + r[..rn].ToString() + "," + b[..bn].ToString() + " " + ok;
    }

    private static string DecodeBytes(string text, int capacity, DecodeChars decode)
    {
        byte[] buffer = new byte[Math.Max(capacity, 1)];
        System.Buffers.OperationStatus status = decode(text, buffer, out int written);
        return written == 0 ? status.ToString() : status + " " + Convert.ToHexString(buffer, 0, written);
    }

    private delegate System.Buffers.OperationStatus DecodeChars(ReadOnlySpan<char> source, Span<byte> destination, out int written);

    private static string PointText(Point2D value)
    {
        return I(value.X.Emu) + "," + I(value.Y.Emu);
    }

    private static string RelativeRectText(RelativeRect value)
    {
        return I(value.Left.Units) + "," + I(value.Top.Units) + "," + I(value.Right.Units) + "," + I(value.Bottom.Units);
    }

    private static string W3cText(W3cDateTime value)
    {
        return I(value.Value.Ticks) + " " + I(value.Value.Offset.Ticks) + " " + value.Precision + " " + value.HasOffset + " " + I(value.FractionDigits) + " " + value.IsZulu;
    }

    private static string Render<T>(ValueParseResult<T> result, Func<T, string> render)
    {
        string value = result.HasValue ? render(result.Value) : "-";
        return result.Status + " " + (result.DiagnosticCode ?? "-") + " " + value;
    }

    private static string Both(CharFormatter utf16, Utf8Formatter utf8)
    {
        Span<char> chars = stackalloc char[512];
        Span<byte> bytes = stackalloc byte[512];
        bool okChars = utf16(chars, out int charCount);
        bool okBytes = utf8(bytes, out int byteCount);
        string text = chars[..charCount].ToString();
        string utf8Text = Encoding.ASCII.GetString(bytes[..byteCount]);
        if (okChars != okBytes || text != utf8Text)
        {
            return "MISMATCH " + okChars + " " + Q(text) + " " + okBytes + " " + Q(utf8Text);
        }

        return okChars ? Q(text) : "too small";
    }

    private static string ClampedBoth(ClampedCharFormatter utf16, ClampedUtf8Formatter utf8)
    {
        Span<char> chars = stackalloc char[512];
        Span<byte> bytes = stackalloc byte[512];
        bool okChars = utf16(chars, out int charCount, out bool clampedChars);
        bool okBytes = utf8(bytes, out int byteCount, out bool clampedBytes);
        string text = chars[..charCount].ToString();
        string utf8Text = Encoding.ASCII.GetString(bytes[..byteCount]);
        if (okChars != okBytes || clampedChars != clampedBytes || text != utf8Text)
        {
            return "MISMATCH " + okChars + " " + Q(text) + " " + okBytes + " " + Q(utf8Text);
        }

        return (okChars ? Q(text) : "too small") + (clampedChars ? " clamped" : string.Empty);
    }

    private delegate bool ClampedCharFormatter(Span<char> destination, out int written, out bool clamped);

    private delegate bool ClampedUtf8Formatter(Span<byte> destination, out int written, out bool clamped);

    private static void Add(List<KeyValuePair<string, Func<string>>> probes, string name, Func<string> run)
    {
        probes.Add(new KeyValuePair<string, Func<string>>(name, run));
    }

    /// <summary>Writes an integer with the invariant culture, so that the rendering never depends on the culture under test.</summary>
    private static string I(long value)
    {
        return value.ToString(s_invariant);
    }

    /// <summary>Writes a double as its shortest round-trip text and its bits.</summary>
    private static string D(double value)
    {
        return value.ToString("R", s_invariant) + "/0x" + BitConverter.DoubleToInt64Bits(value).ToString("X16", s_invariant);
    }

    /// <summary>Quotes a text and escapes every character outside printable ASCII as <c>\uXXXX</c>, so that the golden text is plain ASCII.</summary>
    private static string Q(string text)
    {
        var builder = new StringBuilder(text.Length + 2);
        builder.Append('"');
        foreach (char c in text)
        {
            if (c is >= ' ' and <= '~' and not '\\' and not '"')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append("\\u").Append(((int)c).ToString("X4", s_invariant));
            }
        }

        return builder.Append('"').ToString();
    }
}
