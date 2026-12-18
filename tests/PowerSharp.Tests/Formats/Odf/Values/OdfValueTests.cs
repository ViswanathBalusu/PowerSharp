// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Values;

/// <summary>
/// Tests of the ODF value parsers and writers (T23.02.04, SR-ODP-001 to SR-ODP-008): every length unit and the rounding of a half EMU, the
/// six-decimal centimeter writer, percentages, the three angle units with the unitless modes of FR-ODP-171, colors, ISO 8601 durations, SMIL clock
/// values, dates with and without a zone, numbers, booleans and names, each with the invalid forms that report PS2308. The expected numbers are worked
/// out by hand from the unit definitions (for example 1 grad is 0.9 degree is 54,000 units of 1/60,000 degree), never by the code under test, and the
/// parsers are run under a German current culture to show that nothing depends on it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-ODP-001")]
public sealed class OdfValueTests
{
    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // Runs the action with a current culture whose separators and signs are German. de-DE itself is used when the runtime has it; the fallback is the
    // invariant culture with the German separators, which is all the parsers could trip over.
    private static void UnderGerman(Action action)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo german;
        try
        {
            german = new CultureInfo("de-DE");
        }
        catch (CultureNotFoundException)
        {
            german = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        }

        german = (CultureInfo)german.Clone();
        german.NumberFormat.NumberDecimalSeparator = ",";
        german.NumberFormat.NumberGroupSeparator = ".";
        german.NumberFormat.NegativeSign = "\u2212";
        german.DateTimeFormat.DateSeparator = ".";
        german.DateTimeFormat.TimeSeparator = ".";
        try
        {
            CultureInfo.CurrentCulture = german;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static Length ParseLength(string text)
    {
        Assert.IsTrue(OdfLength.TryParse(text, out Length value), "'" + text + "' should be a length.");
        return value;
    }

    private static Angle ParseAngle(string text, bool tenths = false)
    {
        Assert.IsTrue(OdfAngle.TryParse(text, tenths, out Angle value, out _), "'" + text + "' should be an angle.");
        return value;
    }

    private static TimeSpan ParseClock(string text, bool allowSign = false)
    {
        Assert.IsTrue(OdfClockValue.TryParse(text, allowSign, out TimeSpan value), "'" + text + "' should be a clock value.");
        return value;
    }

    // ------------------------------------------------------------------ lengths (SR-ODP-001)

    [TestMethod]
    [Requirement("SR-ODP-001")]
    [DataRow("1in", 914_400L)]
    [DataRow("1cm", 360_000L)]
    [DataRow("1mm", 36_000L)]
    [DataRow("1pt", 12_700L)]
    [DataRow("1pc", 152_400L)]
    [DataRow("1px", 9_525L)]
    [DataRow("0cm", 0L)]
    [DataRow("-0.5in", -457_200L)]
    [DataRow("2.54cm", 914_400L)]
    [DataRow("25.4mm", 914_400L)]
    [DataRow("72pt", 914_400L)]
    [DataRow("6pc", 914_400L)]
    [DataRow("96px", 914_400L)]
    [DataRow(".5cm", 180_000L)]
    [DataRow("5.cm", 1_800_000L)]
    [DataRow("-.25mm", -9_000L)]
    [DataRow("0012.50pt", 158_750L)]
    [DataRow(" \t7mm\r\n", 252_000L)]
    public void Length_EveryUnit_UsesTheExactFactor(string text, long emu)
    {
        Assert.AreEqual(emu, ParseLength(text).Emu);
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    [DataRow("0.5px", 4_763L)]
    [DataRow("-0.5px", -4_763L)]
    [DataRow("0.4px", 3_810L)]
    [DataRow("1.5px", 14_288L)]
    [DataRow("0.0000013cm", 0L)]
    [DataRow("0.0000014cm", 1L)]
    [DataRow("-0.0000014cm", -1L)]
    public void Length_RoundsHalfAwayFromZero(string text, long emu)
    {
        // 0.5 px is 4762.5 EMU and 1.5 px is 14287.5 EMU, ties that go away from zero; 0.4 px is exactly 3810.
        Assert.AreEqual(emu, ParseLength(text).Emu);
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    [DataRow("5")]
    [DataRow("5 cm")]
    [DataRow("5CM")]
    [DataRow("5Cm")]
    [DataRow("5em")]
    [DataRow("5ex")]
    [DataRow("5%")]
    [DataRow("5emu")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("cm")]
    [DataRow("-cm")]
    [DataRow(".cm")]
    [DataRow("--5cm")]
    [DataRow("+5cm")]
    [DataRow("1e3cm")]
    [DataRow("1,5cm")]
    [DataRow("1_000cm")]
    [DataRow("5cmx")]
    [DataRow("5\u0663cm")]
    [DataRow("\u0663cm")]
    [DataRow("99999999999999999999cm")]
    [DataRow("1234567890123456789012345cm")]
    [DataRow("0.12345678901234567890123456cm")]
    public void Length_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfLength.TryParse(text, out Length value), text);
        Assert.AreEqual(0L, value.Emu);
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    public void Length_TheLargestAndSmallestEmu_AreRead()
    {
        // 9223372036854775807 / 360000 = 25620477880152.155... cm, so 25620477880152.155019 cm rounds back to the same EMU.
        Assert.AreEqual(long.MaxValue, ParseLength("25620477880152.155019cm").Emu);
        Assert.AreEqual(long.MinValue + 1, ParseLength("-25620477880152.155019cm").Emu);
        Assert.IsFalse(OdfLength.TryParse("25620477880152.2cm", out _));
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    [DataRow(914_400L, "2.54cm")]
    [DataRow(0L, "0cm")]
    [DataRow(360_000L, "1cm")]
    [DataRow(540_000L, "1.5cm")]
    [DataRow(-914_400L, "-2.54cm")]
    [DataRow(12_700L, "0.035278cm")]
    [DataRow(1L, "0.000003cm")]
    [DataRow(-1L, "-0.000003cm")]
    [DataRow(4L, "0.000011cm")]
    [DataRow(100L, "0.000278cm")]
    [DataRow(9_525L, "0.026458cm")]
    [DataRow(3_600_000L, "10cm")]
    public void Length_Writer_UsesCentimetersWithUpToSixDecimals(long emu, string expected)
    {
        // Worked out as emu / 360000 rounded to six decimals: 12700 / 360000 = 0.0352777..., 9525 / 360000 = 0.02645833..., 1 / 360000 = 0.0000027777...
        Assert.AreEqual(expected, OdfLength.Format(new Length(emu)));
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    public void Length_Writer_ReadsBackAsTheSameEmu()
    {
        for (long emu = -3_000; emu <= 3_000; emu++)
        {
            Assert.AreEqual(emu, ParseLength(OdfLength.Format(new Length(emu))).Emu, "EMU " + emu);
        }

        long[] samples = [12_345_678_901, -98_765_432_109_876, 27_273_042_316_900, long.MaxValue, long.MinValue + 1, long.MinValue];
        foreach (long emu in samples)
        {
            Assert.AreEqual(emu, ParseLength(OdfLength.Format(new Length(emu))).Emu, "EMU " + emu);
        }
    }

    // ------------------------------------------------------------------ percentages (SR-ODP-002)

    [TestMethod]
    [Requirement("SR-ODP-002")]
    [DataRow("50%", 50_000)]
    [DataRow("12.5%", 12_500)]
    [DataRow("100%", 100_000)]
    [DataRow("200%", 200_000)]
    [DataRow("0%", 0)]
    [DataRow("-25%", -25_000)]
    [DataRow(".5%", 500)]
    [DataRow("0.001%", 1)]
    [DataRow("0.0005%", 1)]
    [DataRow("-0.0005%", -1)]
    [DataRow("0.0004%", 0)]
    [DataRow("2147483.647%", 2_147_483_647)]
    [DataRow("-2147483.648%", int.MinValue)]
    [DataRow(" 33.333% ", 33_333)]
    public void Percent_IsOneThousandUnitsPerPercent(string text, int units)
    {
        Assert.IsTrue(OdfPercent.TryParse(text, out Ratio ratio), text);
        Assert.AreEqual(units, ratio.Units);
    }

    [TestMethod]
    [Requirement("SR-ODP-002")]
    [DataRow("50")]
    [DataRow("50 %")]
    [DataRow("%")]
    [DataRow("")]
    [DataRow("50pt")]
    [DataRow("5e1%")]
    [DataRow("5,5%")]
    [DataRow("+5%")]
    [DataRow("2147483.648%")]
    [DataRow("-2147483.649%")]
    [DataRow("50%%")]
    public void Percent_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfPercent.TryParse(text, out _), text);
    }

    [TestMethod]
    [Requirement("SR-ODP-002")]
    [DataRow(12_500, "12.5%")]
    [DataRow(0, "0%")]
    [DataRow(1, "0.001%")]
    [DataRow(-25_000, "-25%")]
    [DataRow(100_000, "100%")]
    [DataRow(33_333, "33.333%")]
    [DataRow(int.MinValue, "-2147483.648%")]
    public void Percent_Writer_HasUpToThreeDecimals(int units, string expected)
    {
        Assert.AreEqual(expected, OdfPercent.Format(new Ratio(units)));
    }

    [TestMethod]
    [Requirement("SR-ODP-002")]
    public void Percent_ResolvesAgainstTheParentSize()
    {
        // 150 percent of 12 pt (152,400 EMU) is 18 pt (228,600 EMU); 50 percent of 1 EMU is a half EMU, which goes away from zero.
        Assert.IsTrue(OdfPercent.TryResolve(new Ratio(150_000), new Length(152_400), out Length bigger));
        Assert.AreEqual(228_600L, bigger.Emu);
        Assert.IsTrue(OdfPercent.TryResolve(new Ratio(50_000), new Length(1), out Length half));
        Assert.AreEqual(1L, half.Emu);
        Assert.IsTrue(OdfPercent.TryResolve(new Ratio(50_000), new Length(-1), out Length negative));
        Assert.AreEqual(-1L, negative.Emu);
        Assert.IsFalse(OdfPercent.TryResolve(new Ratio(int.MaxValue), new Length(long.MaxValue), out _));
    }

    [TestMethod]
    [Requirement("SR-ODP-002")]
    public void RelativeLength_ReadsALengthOrAPercentageOfTheParent()
    {
        using var run = new Run();
        var parent = new Length(127_000); // 10 pt
        Assert.IsTrue(OdfLength.TryReadRelative("120%", parent, run.Scope, "fo:font-size", null, out Length percent));
        Assert.AreEqual(152_400L, percent.Emu);
        Assert.IsTrue(OdfLength.TryReadRelative("14pt", parent, run.Scope, "fo:font-size", null, out Length absolute));
        Assert.AreEqual(177_800L, absolute.Emu);
        Assert.IsEmpty(run.Codes);

        Assert.IsFalse(OdfLength.TryReadRelative("big", parent, run.Scope, "fo:font-size", null, out _));
        Assert.AreEqual("PS2308", run.Codes.Single());
    }

    // ------------------------------------------------------------------ angles (SR-ODP-003)

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [DataRow("45deg", 2_700_000)]
    [DataRow("-90deg", -5_400_000)]
    [DataRow("360deg", 21_600_000)]
    [DataRow("720deg", 43_200_000)]
    [DataRow("1.5deg", 90_000)]
    [DataRow("100grad", 5_400_000)]
    [DataRow("400grad", 21_600_000)]
    [DataRow("1grad", 54_000)]
    [DataRow("-0.5grad", -27_000)]
    [DataRow("0.00001deg", 1)]
    [DataRow("0.000008deg", 0)]
    [DataRow("0.0000075deg", 0)]
    [DataRow("0.000009deg", 1)]
    [DataRow("35791.39411deg", int.MaxValue)]
    [DataRow("-35791.39413deg", int.MinValue)]
    [DataRow(" 30deg ", 1_800_000)]
    public void Angle_DegreesAndGrads_AreExact(string text, int units)
    {
        // 1 degree is 60,000 units, 1 grad (a 400th of a circle) is 0.9 degree, 54,000 units.
        Assert.AreEqual(units, ParseAngle(text).Units);
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [DataRow("1rad", 3_437_747)]
    [DataRow("-1rad", -3_437_747)]
    [DataRow("0rad", 0)]
    [DataRow("1.5707963267948966rad", 5_400_000)]
    [DataRow("3.141592653589793rad", 10_800_000)]
    [DataRow("6.283185307179586rad", 21_600_000)]
    [DataRow(".5rad", 1_718_873)]
    [DataRow("2.rad", 6_875_494)]
    public void Angle_Radians_AreRoundedFromTheDouble(string text, int units)
    {
        // 1 rad is 10,800,000 / pi = 3,437,746.77 units; 0.5 rad is 1,718,873.385; 2 rad is 6,875,493.54.
        Assert.AreEqual(units, ParseAngle(text).Units);
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [DataRow("450", false, 27_000_000)]
    [DataRow("450", true, 2_700_000)]
    [DataRow("45", false, 2_700_000)]
    [DataRow("45", true, 270_000)]
    [DataRow("0.5", true, 3_000)]
    [DataRow("-900", true, -5_400_000)]
    [DataRow("0", true, 0)]
    public void Angle_WithoutAUnit_FollowsTheMode(string text, bool tenths, int units)
    {
        // A tenth of a degree is 6,000 units.
        Assert.AreEqual(units, ParseAngle(text, tenths).Units);
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    public void Angle_AUnitIsHonouredWhateverTheMode()
    {
        Assert.IsTrue(OdfAngle.TryParse("45deg", unitlessIsTenthsOfDegree: true, out Angle value, out bool hadUnit));
        Assert.AreEqual(2_700_000, value.Units);
        Assert.IsTrue(hadUnit);
        Assert.IsTrue(OdfAngle.TryParse("45", unitlessIsTenthsOfDegree: true, out _, out hadUnit));
        Assert.IsFalse(hadUnit);
        Assert.IsTrue(OdfAngle.TryParse("1rad", unitlessIsTenthsOfDegree: true, out _, out hadUnit));
        Assert.IsTrue(hadUnit);
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [DataRow("")]
    [DataRow("deg")]
    [DataRow("rad")]
    [DataRow("45DEG")]
    [DataRow("45 deg")]
    [DataRow("45turn")]
    [DataRow("45\u00B0")]
    [DataRow("1e5deg")]
    [DataRow("4,5deg")]
    [DataRow("+45deg")]
    [DataRow("35791.4deg")]
    [DataRow("-35791.4deg")]
    [DataRow("1000000rad")]
    [DataRow("-1000000rad")]
    [DataRow("45degrees")]
    public void Angle_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfAngle.TryParse(text, false, out _, out bool hadUnit), text);
        Assert.IsFalse(hadUnit);
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [DataRow(2_700_000, "45deg")]
    [DataRow(0, "0deg")]
    [DataRow(-5_400_000, "-90deg")]
    [DataRow(21_600_000, "360deg")]
    [DataRow(30_000, "0.5deg")]
    [DataRow(1, "0.000017deg")]
    [DataRow(-1, "-0.000017deg")]
    [DataRow(3, "0.00005deg")]
    [DataRow(59_999, "0.999983deg")]
    public void Angle_Writer_UsesDegreesWithUpToSixDecimals(int units, string expected)
    {
        // 1 unit is 1/60000 degree = 0.0000166667; 3 units is 0.00005; 59999 units is 0.99998333.
        Assert.AreEqual(expected, OdfAngle.FormatDegrees(new Angle(units)));
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    public void Angle_DegreeWriter_ReadsBackAsTheSameUnits()
    {
        for (int units = -2_000; units <= 2_000; units++)
        {
            Assert.AreEqual(units, ParseAngle(OdfAngle.FormatDegrees(new Angle(units))).Units, "units " + units);
        }

        int[] samples = [123_456_789, -987_654_321, int.MaxValue, int.MinValue, 21_599_999, 5_400_001];
        foreach (int units in samples)
        {
            Assert.AreEqual(units, ParseAngle(OdfAngle.FormatDegrees(new Angle(units))).Units, "units " + units);
        }
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [DataRow(5_400_000, "1.570796327")]
    [DataRow(10_800_000, "3.141592654")]
    [DataRow(21_600_000, "6.283185307")]
    [DataRow(-5_400_000, "-1.570796327")]
    [DataRow(0, "0")]
    [DataRow(2_700_000, "0.785398163")]
    public void Angle_RotationWriter_IsRadiansWithoutAUnit(int units, string expected)
    {
        // pi/2 = 1.5707963267..., pi = 3.14159265358..., 2 pi = 6.28318530717..., pi/4 = 0.78539816339...
        Assert.AreEqual(expected, OdfAngle.FormatRadians(new Angle(units)));
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    public void Angle_RotationWriter_ReadsBackAsTheSameUnits()
    {
        int[] samples = [1, -1, 7, 2_700_000, 5_400_001, -123_456_789, int.MaxValue, int.MinValue, 21_599_999];
        foreach (int units in samples)
        {
            Assert.AreEqual(units, ParseAngle(OdfAngle.FormatRadians(new Angle(units)) + "rad").Units, "units " + units);
        }
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    [Requirement("FR-ODP-171")]
    public void Angle_ByGenerator_ReportsTheProducerRuleForUnitlessValuesOnly()
    {
        using var run = new Run();

        Assert.IsTrue(OdfAngle.TryRead("450", UnitlessAngleMode.ByGenerator, true, run.Scope, "draw:angle", null, out Angle tenths));
        Assert.AreEqual(2_700_000, tenths.Units);
        Assert.IsTrue(OdfAngle.TryRead("45", UnitlessAngleMode.ByGenerator, false, run.Scope, "draw:rotation", null, out Angle degrees));
        Assert.AreEqual(2_700_000, degrees.Units);
        Assert.AreEqual(2, run.Codes.Count(static c => c == "PS2337"));

        Assert.IsTrue(OdfAngle.TryRead("45deg", UnitlessAngleMode.ByGenerator, true, run.Scope, "draw:style-angle", null, out _));
        Assert.IsTrue(OdfAngle.TryRead("450", UnitlessAngleMode.TenthsOfDegree, false, run.Scope, "draw:a", null, out Angle forced));
        Assert.AreEqual(2_700_000, forced.Units);
        Assert.IsTrue(OdfAngle.TryRead("450", UnitlessAngleMode.Degrees, true, run.Scope, "draw:b", null, out Angle degreesForced));
        Assert.AreEqual(27_000_000, degreesForced.Units);
        Assert.AreEqual(2, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("SR-ODP-003")]
    public void Angle_Read_ReportsAnInvalidValueAndIgnoresAnAbsentOne()
    {
        using var run = new Run();

        Assert.IsFalse(OdfAngle.TryRead(null, UnitlessAngleMode.ByGenerator, false, run.Scope, "draw:angle", null, out _));
        Assert.IsEmpty(run.Codes);
        Assert.IsFalse(OdfAngle.TryRead("steep", UnitlessAngleMode.ByGenerator, false, run.Scope, "draw:angle", null, out _));
        Assert.AreEqual("PS2308", run.Codes.Single());
    }

    // ------------------------------------------------------------------ colors (SR-ODP-004)

    [TestMethod]
    [Requirement("SR-ODP-004")]
    [DataRow("#ff8000", 255, 128, 0)]
    [DataRow("#FF8000", 255, 128, 0)]
    [DataRow("#4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("#000000", 0, 0, 0)]
    [DataRow("#aBcDeF", 0xAB, 0xCD, 0xEF)]
    [DataRow("  #010203\n", 1, 2, 3)]
    public void Color_HexValue_IsRead(string text, int red, int green, int blue)
    {
        Assert.IsTrue(OdfColor.TryParse(text, out Rgb24 color), text);
        Assert.AreEqual(new Rgb24((byte)red, (byte)green, (byte)blue), color);
    }

    [TestMethod]
    [Requirement("SR-ODP-004")]
    [DataRow("ff8000")]
    [DataRow("#ff800")]
    [DataRow("#ff80000")]
    [DataRow("#gg0000")]
    [DataRow("#ff 800")]
    [DataRow("# ff800")]
    [DataRow("red")]
    [DataRow("")]
    [DataRow("#")]
    [DataRow("rgb(1,2,3)")]
    [DataRow("##ff8000")]
    [DataRow("#\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16")]
    public void Color_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfColor.TryParse(text, out _), text);
    }

    [TestMethod]
    [Requirement("SR-ODP-004")]
    [DataRow(0x44, 0x72, 0xC4, "#4472c4")]
    [DataRow(0, 0, 0, "#000000")]
    [DataRow(255, 255, 255, "#ffffff")]
    [DataRow(0xAB, 0xCD, 0xEF, "#abcdef")]
    [DataRow(1, 2, 3, "#010203")]
    public void Color_Writer_IsLowercaseHexadecimal(int red, int green, int blue, string expected)
    {
        Assert.AreEqual(expected, OdfColor.Format(new Rgb24((byte)red, (byte)green, (byte)blue)));
    }

    [TestMethod]
    [Requirement("SR-ODP-004")]
    public void Color_OpacityAndTransparency_MapToAlpha()
    {
        Assert.AreEqual(60_000, OdfColor.OpacityToAlpha(new Ratio(60_000)).Units);
        Assert.AreEqual(100_000, OdfColor.OpacityToAlpha(new Ratio(150_000)).Units);
        Assert.AreEqual(0, OdfColor.OpacityToAlpha(new Ratio(-5_000)).Units);
        Assert.AreEqual(75_000, OdfColor.TransparencyToAlpha(new Ratio(25_000)).Units);
        Assert.AreEqual(0, OdfColor.TransparencyToAlpha(new Ratio(200_000)).Units);
        Assert.AreEqual(100_000, OdfColor.TransparencyToAlpha(new Ratio(-1)).Units);
        Assert.AreEqual(60_000, OdfColor.AlphaToOpacity(new Ratio(60_000)).Units);
        Assert.AreEqual(25_000, OdfColor.AlphaToTransparency(new Ratio(75_000)).Units);
    }

    [TestMethod]
    [Requirement("SR-ODP-004")]
    [DataRow(100_000, 255)]
    [DataRow(0, 0)]
    [DataRow(50_000, 128)]
    [DataRow(20_000, 51)]
    [DataRow(200_000, 255)]
    [DataRow(-1, 0)]
    [DataRow(1_000, 3)]
    [DataRow(196, 0)]
    [DataRow(197, 1)]
    public void Color_AlphaToByte_RoundsHalfAwayFromZero(int units, int expected)
    {
        // 50 percent of 255 is 127.5, which rounds to 128; 20 percent is 51; 1 percent is 2.55; 196 units is 0.4998 and 197 units is 0.5024.
        Assert.AreEqual((byte)expected, OdfColor.AlphaToByte(new Ratio(units)));
    }

    [TestMethod]
    [Requirement("SR-ODP-004")]
    public void Color_Intensity_MapsToShadeBelowAWholeAndTintAbove()
    {
        Assert.AreEqual(ColorTransform.Shade(new Ratio(50_000)), OdfColor.IntensityToTransform(new Ratio(50_000)));
        Assert.AreEqual(ColorTransform.Shade(new Ratio(100_000)), OdfColor.IntensityToTransform(new Ratio(100_000)));
        Assert.AreEqual(ColorTransform.Shade(Ratio.Zero), OdfColor.IntensityToTransform(new Ratio(-10_000)));
        Assert.AreEqual(ColorTransform.Tint(new Ratio(50_000)), OdfColor.IntensityToTransform(new Ratio(150_000)));
        Assert.AreEqual(ColorTransform.Tint(Ratio.Zero), OdfColor.IntensityToTransform(new Ratio(250_000)));
        Assert.AreEqual(ColorTransform.Tint(Ratio.Zero), OdfColor.IntensityToTransform(new Ratio(int.MaxValue)));
    }

    [TestMethod]
    [Requirement("SR-ODP-004")]
    public void Color_Intensity_ScalesTheChannels()
    {
        Assert.AreEqual(new Rgb24(100, 50, 25), OdfColor.ApplyIntensity(new Rgb24(200, 100, 50), new Ratio(50_000)));
        Assert.AreEqual(new Rgb24(128, 128, 128), OdfColor.ApplyIntensity(new Rgb24(255, 255, 255), new Ratio(50_000)));
        Assert.AreEqual(new Rgb24(51, 0, 1), OdfColor.ApplyIntensity(new Rgb24(101, 0, 1), new Ratio(50_000)));
        Assert.AreEqual(new Rgb24(255, 150, 75), OdfColor.ApplyIntensity(new Rgb24(200, 100, 50), new Ratio(150_000)));
        Assert.AreEqual(new Rgb24(0, 0, 0), OdfColor.ApplyIntensity(new Rgb24(200, 100, 50), new Ratio(-5)));
        Assert.AreEqual(new Rgb24(200, 100, 50), OdfColor.ApplyIntensity(new Rgb24(200, 100, 50), Ratio.One));
    }

    // ------------------------------------------------------------------ durations and SMIL clock values (SR-ODP-005)

    [TestMethod]
    [Requirement("SR-ODP-005")]
    [DataRow("PT10S", 100_000_000L)]
    [DataRow("PT00H00M05S", 50_000_000L)]
    [DataRow("PT01H02M03S", 37_230_000_000L)]
    [DataRow("P1DT2H", 936_000_000_000L)]
    [DataRow("P2D", 1_728_000_000_000L)]
    [DataRow("PT1.5S", 15_000_000L)]
    [DataRow("PT0.1234567S", 1_234_567L)]
    [DataRow("PT0.12345674S", 1_234_567L)]
    [DataRow("PT0.12345675S", 1_234_568L)]
    [DataRow("-PT5S", -50_000_000L)]
    [DataRow("P0Y0M0DT00H00M05S", 50_000_000L)]
    [DataRow("PT90M", 54_000_000_000L)]
    [DataRow("PT36H", 1_296_000_000_000L)]
    [DataRow("PT0S", 0L)]
    [DataRow("  PT1M \n", 600_000_000L)]
    [DataRow("P0DT0H0M0.0000001S", 1L)]
    public void Duration_Iso8601_IsRead(string text, long ticks)
    {
        // A tick is 100 ns: a second is 10,000,000, a minute 600,000,000, an hour 36,000,000,000, a day 864,000,000,000.
        Assert.IsTrue(OdfDuration.TryParse(text, out TimeSpan value), text);
        Assert.AreEqual(ticks, value.Ticks);
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    [DataRow("")]
    [DataRow("P")]
    [DataRow("PT")]
    [DataRow("P1DT")]
    [DataRow("P1Y")]
    [DataRow("P1M")]
    [DataRow("P1Y2M")]
    [DataRow("PT1H1H")]
    [DataRow("PT5M1H")]
    [DataRow("P1.5D")]
    [DataRow("PT1.5M")]
    [DataRow("PT1.5H")]
    [DataRow("5S")]
    [DataRow("PT5")]
    [DataRow("pt5s")]
    [DataRow("PT-5S")]
    [DataRow("PT.5S")]
    [DataRow("PT5.S")]
    [DataRow("PT5,5S")]
    [DataRow("--PT5S")]
    [DataRow("+PT5S")]
    [DataRow("PT5SX")]
    [DataRow("PT1D")]
    [DataRow("P1H")]
    [DataRow("PT99999999999999999999H")]
    [DataRow("P99999999999999999999D")]
    public void Duration_InvalidText_IsRejected(string text)
    {

        Assert.IsFalse(OdfDuration.TryParse(text, out TimeSpan value), text);
        Assert.AreEqual(TimeSpan.Zero, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    [DataRow(100_000_000L, "PT10S")]
    [DataRow(900_000_000L, "PT90S")]
    [DataRow(15_000_000L, "PT1.5S")]
    [DataRow(0L, "PT0S")]
    [DataRow(1_234_567L, "PT0.123S")]
    [DataRow(10_000L, "PT0.001S")]
    [DataRow(5_000L, "PT0.001S")]
    [DataRow(4_999L, "PT0S")]
    [DataRow(-5_000L, "-PT0.001S")]
    [DataRow(-15_000_000L, "-PT1.5S")]
    [DataRow(36_000_000_000L, "PT3600S")]
    [DataRow(1_234_000_000_000L, "PT123400S")]
    public void Duration_Writer_UsesSecondsWithUpToThreeDecimals(long ticks, string expected)
    {
        Assert.AreEqual(expected, OdfDuration.Format(new TimeSpan(ticks)));
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    [DataRow("5s", 50_000_000L)]
    [DataRow("5", 50_000_000L)]
    [DataRow("2.5s", 25_000_000L)]
    [DataRow("1.5min", 900_000_000L)]
    [DataRow("2h", 72_000_000_000L)]
    [DataRow("0.5h", 18_000_000_000L)]
    [DataRow("100ms", 1_000_000L)]
    [DataRow("1.5ms", 15_000L)]
    [DataRow("00:30", 300_000_000L)]
    [DataRow("01:02:03.5", 37_235_000_000L)]
    [DataRow("1:02:03", 37_230_000_000L)]
    [DataRow("99:00:00", 3_564_000_000_000L)]
    [DataRow("59:59.999", 35_999_990_000L)]
    [DataRow("0.0000005s", 5L)]
    [DataRow("0.00000005s", 1L)]
    [DataRow("0.00000004s", 0L)]
    [DataRow("1.00000005s", 10_000_001L)]
    [DataRow(" 3s ", 30_000_000L)]
    public void Clock_AllThreeForms_AreRead(string text, long ticks)
    {
        Assert.AreEqual(ticks, ParseClock(text).Ticks);
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    [DataRow("")]
    [DataRow("s")]
    [DataRow("00:60")]
    [DataRow("00:5")]
    [DataRow("0:05")]
    [DataRow("1:2:3")]
    [DataRow("1:02:3")]
    [DataRow("60:00")]
    [DataRow("1:02:60")]
    [DataRow("1:02:03:04")]
    [DataRow(":30")]
    [DataRow("1::30")]
    [DataRow("00:30.")]
    [DataRow("5 s")]
    [DataRow("5.s")]
    [DataRow(".5s")]
    [DataRow("5S")]
    [DataRow("5m")]
    [DataRow("5mins")]
    [DataRow("5d")]
    [DataRow("1e3s")]
    [DataRow("5,5s")]
    [DataRow("-5s")]
    [DataRow("+5s")]
    [DataRow("0:00:00:00")]
    [DataRow("1000000000000:00:00")]
    [DataRow("99999999999999999999h")]
    public void Clock_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfClockValue.TryParse(text, allowSign: false, out TimeSpan value), text);
        Assert.AreEqual(TimeSpan.Zero, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    public void Clock_BeginOffsets_MayHaveASign()
    {
        Assert.AreEqual(-50_000_000L, ParseClock("-5s", allowSign: true).Ticks);
        Assert.AreEqual(50_000_000L, ParseClock("+5s", allowSign: true).Ticks);
        Assert.AreEqual(50_000_000L, ParseClock("5s", allowSign: true).Ticks);
        Assert.AreEqual(-600_000_000L, ParseClock("-00:01:00", allowSign: true).Ticks);
        Assert.IsFalse(OdfClockValue.TryParse("--5s", allowSign: true, out _));
        Assert.IsFalse(OdfClockValue.TryParse("-", allowSign: true, out _));
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    public void Clock_DurationAndBeginAttributes_AcceptTheirKeywords()
    {
        Assert.IsTrue(OdfClockValue.TryParseDuration("indefinite", out OdfSmilTime indefinite));
        Assert.AreEqual(OdfSmilTimeKind.Indefinite, indefinite.Kind);
        Assert.IsTrue(OdfClockValue.TryParseDuration(" media ", out OdfSmilTime media));
        Assert.AreEqual(OdfSmilTimeKind.Media, media.Kind);
        Assert.IsTrue(OdfClockValue.TryParseDuration("2s", out OdfSmilTime offset));
        Assert.AreEqual(OdfSmilTimeKind.Offset, offset.Kind);
        Assert.AreEqual(20_000_000L, offset.Offset.Ticks);
        Assert.IsFalse(OdfClockValue.TryParseDuration("-2s", out _));
        Assert.IsFalse(OdfClockValue.TryParseDuration("Indefinite", out _));

        Assert.IsTrue(OdfClockValue.TryParseBegin("indefinite", out OdfSmilTime begin));
        Assert.AreEqual(OdfSmilTimeKind.Indefinite, begin.Kind);
        Assert.IsTrue(OdfClockValue.TryParseBegin("-1.5s", out OdfSmilTime early));
        Assert.AreEqual(-15_000_000L, early.Offset.Ticks);
        Assert.IsFalse(OdfClockValue.TryParseBegin("media", out _));
        Assert.IsFalse(OdfClockValue.TryParseBegin("id1.end+1s", out _));
        Assert.IsFalse(OdfClockValue.TryParseBegin("0s;5s", out _));
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    [DataRow(50_000_000L, "5s")]
    [DataRow(2_500_000L, "0.25s")]
    [DataRow(15_000_000L, "1.5s")]
    [DataRow(0L, "0s")]
    [DataRow(-5_000_000L, "-0.5s")]
    [DataRow(1_234_567L, "0.123s")]
    [DataRow(72_000_000_000L, "7200s")]
    [DataRow(50_000L, "0.005s")]
    [DataRow(5_000L, "0.001s")]
    [DataRow(4_999L, "0s")]
    public void Clock_Writer_UsesSecondsWithUpToThreeDecimals(long ticks, string expected)
    {
        Assert.AreEqual(expected, OdfClockValue.Format(new TimeSpan(ticks)));
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    public void Clock_Writer_WritesTheKeywords()
    {
        Assert.AreEqual("indefinite", OdfClockValue.Format(new OdfSmilTime(OdfSmilTimeKind.Indefinite, TimeSpan.Zero)));
        Assert.AreEqual("media", OdfClockValue.Format(new OdfSmilTime(OdfSmilTimeKind.Media, TimeSpan.Zero)));
        Assert.AreEqual("2s", OdfClockValue.Format(new OdfSmilTime(OdfSmilTimeKind.Offset, TimeSpan.FromSeconds(2))));
    }

    [TestMethod]
    [Requirement("SR-ODP-005")]
    public void TimeWriters_ReadBackAtMillisecondResolution()
    {
        for (long milliseconds = -2_500; milliseconds <= 2_500; milliseconds += 7)
        {
            var value = TimeSpan.FromTicks(milliseconds * 10_000);
            Assert.IsTrue(OdfDuration.TryParse(OdfDuration.Format(value), out TimeSpan duration));
            Assert.AreEqual(value, duration);
            Assert.AreEqual(value, ParseClock(OdfClockValue.Format(value), allowSign: true));
        }
    }

    // ------------------------------------------------------------------ dates (SR-ODP-006)

    [TestMethod]
    [Requirement("SR-ODP-006")]
    [DataRow("2024-05-17T10:20:30")]
    [DataRow("2024-05-17T10:20:30Z")]
    [DataRow("2024-05-17T10:20:30+02:00")]
    [DataRow("2024-05-17T10:20:30-05:30")]
    [DataRow("2024-05-17T10:20:30+14:00")]
    [DataRow("2024-05-17T10:20:30-14:00")]
    [DataRow("2024-05-17T10:20:30+00:00")]
    [DataRow("2024-05-17T10:20:30.5")]
    [DataRow("2024-05-17T10:20:30.50")]
    [DataRow("2024-05-17T10:20:30.123Z")]
    [DataRow("2024-05-17T10:20:30.1234567+01:00")]
    [DataRow("2024-05-17")]
    [DataRow("2024-05-17Z")]
    [DataRow("2024-05-17+05:30")]
    [DataRow("2024-02-29T23:59:59")]
    [DataRow("0001-01-01T00:00:00")]
    [DataRow("9999-12-31T23:59:59.9999999Z")]
    public void DateTime_IsWrittenInTheFormItWasRead(string text)
    {
        Assert.IsTrue(OdfDateTime.TryParse(text, out OdfDateTime value), text);
        Assert.AreEqual(text, value.Format());
    }

    [TestMethod]
    [Requirement("SR-ODP-006")]
    public void DateTime_WithoutAZone_IsALocalTimeKeptAsWritten()
    {
        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30", out OdfDateTime value));
        Assert.AreEqual(OdfDateTimeZone.None, value.Zone);
        Assert.AreEqual(new DateTime(2024, 5, 17, 10, 20, 30), value.Value);
        Assert.AreEqual(DateTimeKind.Unspecified, value.Value.Kind);
        Assert.IsTrue(value.HasTime);
        Assert.IsNull(value.ToDateTimeOffset());
    }

    [TestMethod]
    [Requirement("SR-ODP-006")]
    public void DateTime_WithAnOffset_KeepsTheLocalFieldsAndKnowsTheInstant()
    {
        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30+02:00", out OdfDateTime offset));
        Assert.AreEqual(OdfDateTimeZone.Offset, offset.Zone);
        Assert.AreEqual(new DateTime(2024, 5, 17, 10, 20, 30), offset.Value);
        Assert.AreEqual(TimeSpan.FromHours(2), offset.Offset);
        Assert.AreEqual(new DateTime(2024, 5, 17, 8, 20, 30, DateTimeKind.Utc), offset.ToDateTimeOffset()!.Value.UtcDateTime);

        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30-05:30", out OdfDateTime west));
        Assert.AreEqual(-(new TimeSpan(5, 30, 0)), west.Offset);
        Assert.AreEqual(new DateTime(2024, 5, 17, 15, 50, 30, DateTimeKind.Utc), west.ToDateTimeOffset()!.Value.UtcDateTime);

        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30Z", out OdfDateTime utc));
        Assert.AreEqual(OdfDateTimeZone.Utc, utc.Zone);
        Assert.AreEqual(new DateTime(2024, 5, 17, 10, 20, 30, DateTimeKind.Utc), utc.ToDateTimeOffset()!.Value.UtcDateTime);

        Assert.IsTrue(OdfDateTime.TryParse("0001-01-01T00:00:00+05:00", out OdfDateTime beforeTheEpoch));
        Assert.IsNull(beforeTheEpoch.ToDateTimeOffset());
    }

    [TestMethod]
    [Requirement("SR-ODP-006")]
    public void DateTime_FractionOfASecond_KeepsTheDigitsUpToSeven()
    {
        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30.123456789", out OdfDateTime value));
        Assert.AreEqual(7, value.FractionDigits);
        Assert.AreEqual(1_234_567L, value.Value.Ticks % 10_000_000);
        Assert.AreEqual("2024-05-17T10:20:30.1234567", value.Format());

        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30.05", out OdfDateTime padded));
        Assert.AreEqual(2, padded.FractionDigits);
        Assert.AreEqual(500_000L, padded.Value.Ticks % 10_000_000);

        Assert.IsTrue(OdfDateTime.TryParse("2024-05-17", out OdfDateTime dateOnly));
        Assert.IsFalse(dateOnly.HasTime);
        Assert.AreEqual(new DateTime(2024, 5, 17), dateOnly.Value);
    }

    [TestMethod]
    [Requirement("SR-ODP-006")]
    [DataRow("2024-02-30")]
    [DataRow("2023-02-29")]
    [DataRow("2024-04-31")]
    [DataRow("2024-13-01")]
    [DataRow("2024-00-10")]
    [DataRow("2024-05-00")]
    [DataRow("0000-01-01")]
    [DataRow("24-05-17")]
    [DataRow("2024-5-17")]
    [DataRow("20240517")]
    [DataRow("12024-05-17")]
    [DataRow("-2024-05-17")]
    [DataRow("2024-05-17T25:00:00")]
    [DataRow("2024-05-17T24:00:00")]
    [DataRow("2024-05-17T10:60:00")]
    [DataRow("2024-05-17T10:20:60")]
    [DataRow("2024-05-17T10:20")]
    [DataRow("2024-05-17T1:20:30")]
    [DataRow("2024-05-17 10:20:30")]
    [DataRow("2024-05-17t10:20:30")]
    [DataRow("2024-05-17T10:20:30.")]
    [DataRow("2024-05-17T10:20:30,5")]
    [DataRow("2024-05-17T10:20:30z")]
    [DataRow("2024-05-17T10:20:30Zjunk")]
    [DataRow("2024-05-17T10:20:30+0200")]
    [DataRow("2024-05-17T10:20:30+02")]
    [DataRow("2024-05-17T10:20:30+14:01")]
    [DataRow("2024-05-17T10:20:30+15:00")]
    [DataRow("2024-05-17T10:20:30+02:60")]
    [DataRow("2024-05-17T10:20:30 +02:00")]
    [DataRow("2024-05-17T")]
    [DataRow("")]
    [DataRow("today")]
    public void DateTime_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfDateTime.TryParse(text, out OdfDateTime value), text);
        Assert.AreEqual(default(OdfDateTime), value);
    }

    [TestMethod]
    [Requirement("SR-ODP-006")]
    public void DateTime_NewValues_AreWrittenInUtcWithZ()
    {
        var offsetInstant = new DateTimeOffset(2024, 5, 17, 12, 0, 0, TimeSpan.FromHours(2));
        Assert.AreEqual("2024-05-17T10:00:00Z", OdfDateTime.FromUtc(offsetInstant).Format());
        Assert.AreEqual("2024-05-17T10:00:00.25Z", OdfDateTime.FromUtc(offsetInstant.AddMilliseconds(250)).Format());
        Assert.AreEqual("2024-05-17T10:00:00.0000001Z", OdfDateTime.FromUtc(offsetInstant.AddTicks(1)).Format());
        Assert.AreEqual("2024-05-17T10:00:00.123Z", OdfDateTime.FromUtc(offsetInstant.AddMilliseconds(123)).Format());
        Assert.AreEqual("2023-12-31T23:30:00Z", OdfDateTime.FromUtc(new DateTimeOffset(2024, 1, 1, 0, 30, 0, TimeSpan.FromHours(1))).Format());
        Assert.AreEqual(OdfDateTimeZone.Utc, OdfDateTime.FromUtc(offsetInstant).Zone);
    }

    // ------------------------------------------------------------------ numbers and booleans (SR-ODP-007)

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [DataRow("1.5", 1.5)]
    [DataRow("-2", -2.0)]
    [DataRow("+3", 3.0)]
    [DataRow("0", 0.0)]
    [DataRow(".25", 0.25)]
    [DataRow("5.", 5.0)]
    [DataRow("1e3", 1000.0)]
    [DataRow("1.5E+2", 150.0)]
    [DataRow("-.5e-2", -0.005)]
    [DataRow("1234567.25", 1234567.25)]
    [DataRow(" 7.5\n", 7.5)]
    public void Number_Double_IsReadWithTheInvariantCulture(string text, double expected)
    {
        Assert.IsTrue(OdfNumber.TryParseDouble(text, out double value), text);
        Assert.AreEqual(expected, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("-")]
    [DataRow("1,5")]
    [DataRow("1.000,5")]
    [DataRow("1 000")]
    [DataRow("1_000")]
    [DataRow("NaN")]
    [DataRow("INF")]
    [DataRow("-INF")]
    [DataRow("Infinity")]
    [DataRow("1e999")]
    [DataRow("1e")]
    [DataRow("1e+")]
    [DataRow("0x10")]
    [DataRow("1.5.5")]
    [DataRow("--1")]
    [DataRow("1f")]
    [DataRow("\u0661\u0662")]
    public void Number_Double_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfNumber.TryParseDouble(text, out double value), text);
        Assert.AreEqual(0.0, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [DataRow("42", 42)]
    [DataRow("-42", -42)]
    [DataRow("+42", 42)]
    [DataRow("0", 0)]
    [DataRow("007", 7)]
    [DataRow("2147483647", int.MaxValue)]
    [DataRow("-2147483648", int.MinValue)]
    [DataRow(" 5 ", 5)]
    public void Number_Int32_IsRead(string text, int expected)
    {
        Assert.IsTrue(OdfNumber.TryParseInt32(text, out int value), text);
        Assert.AreEqual(expected, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [DataRow("")]
    [DataRow("+")]
    [DataRow("4.0")]
    [DataRow("4,0")]
    [DataRow("1e2")]
    [DataRow("2147483648")]
    [DataRow("-2147483649")]
    [DataRow("1 000")]
    [DataRow("\u0664\u0662")]
    [DataRow("0x2A")]
    public void Number_Int32_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfNumber.TryParseInt32(text, out int value), text);
        Assert.AreEqual(0, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    public void Number_Int64_ReadsTheFullRange()
    {
        Assert.IsTrue(OdfNumber.TryParseInt64("9223372036854775807", out long high));
        Assert.AreEqual(long.MaxValue, high);
        Assert.IsTrue(OdfNumber.TryParseInt64("-9223372036854775808", out long low));
        Assert.AreEqual(long.MinValue, low);
        Assert.IsFalse(OdfNumber.TryParseInt64("9223372036854775808", out _));
        Assert.IsFalse(OdfNumber.TryParseInt64("1.0", out _));
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    public void Number_Writer_IsInvariant()
    {
        Assert.AreEqual("1.5", OdfNumber.Format(1.5));
        Assert.AreEqual("0.1", OdfNumber.Format(0.1));
        Assert.AreEqual("-2.25", OdfNumber.Format(-2.25));
        Assert.AreEqual("1234567.25", OdfNumber.Format(1234567.25));
        Assert.AreEqual("0", OdfNumber.Format(0.0));
        Assert.AreEqual("0", OdfNumber.Format(-0.0));
        Assert.AreEqual("-42", OdfNumber.Format(-42L));
        Assert.AreEqual("9223372036854775807", OdfNumber.Format(long.MaxValue));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => OdfNumber.Format(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => OdfNumber.Format(double.PositiveInfinity));
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    [DataRow(" true\n", true)]
    public void Boolean_IsRead(string text, bool expected)
    {
        Assert.IsTrue(OdfBoolean.TryParse(text, out bool value), text);
        Assert.AreEqual(expected, value);
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [DataRow("True")]
    [DataRow("TRUE")]
    [DataRow("False")]
    [DataRow("yes")]
    [DataRow("")]
    [DataRow("2")]
    [DataRow("-1")]
    [DataRow("tru")]
    [DataRow("true false")]
    public void Boolean_InvalidText_IsRejected(string text)
    {
        Assert.IsFalse(OdfBoolean.TryParse(text, out bool value), text);
        Assert.IsFalse(value);
    }

    [TestMethod]
    [Requirement("SR-ODP-007")]
    public void Boolean_Writer_WritesTrueAndFalse()
    {
        Assert.AreEqual("true", OdfBoolean.Format(true));
        Assert.AreEqual("false", OdfBoolean.Format(false));
    }

    // ------------------------------------------------------------------ names (SR-ODP-008)

    [TestMethod]
    [Requirement("SR-ODP-008")]
    public void Name_Comparison_IsCaseSensitiveAndOrdinal()
    {
        Assert.IsTrue(OdfName.AreEqual("Heading", "Heading"));
        Assert.IsFalse(OdfName.AreEqual("Heading", "heading"));
        Assert.IsFalse(OdfName.AreEqual("Heading", "Heading "));
        Assert.IsFalse(OdfName.AreEqual("\u00E9", "e\u0301"));
        Assert.IsFalse(OdfName.AreEqual("i", "\u0130"));
        Assert.IsFalse(OdfName.AreEqual(null, string.Empty));
        Assert.IsTrue(OdfName.AreEqual(null, null));
        Assert.IsFalse(OdfName.Comparer.Equals("STYLE", "style"));
    }

    [TestMethod]
    [Requirement("SR-ODP-008")]
    [DataRow("Title", "Title", false)]
    [DataRow("a.b-c_d", "a.b-c_d", false)]
    [DataRow("_x", "_x", false)]
    [DataRow("\u00DCn\u00EF", "\u00DCn\u00EF", false)]
    [DataRow("Heading 1", "Heading_20_1", true)]
    [DataRow("1st", "_31_st", true)]
    [DataRow("a:b", "a_3A_b", true)]
    [DataRow("100%", "_31_00_25_", true)]
    [DataRow("-dash", "_2D_dash", true)]
    [DataRow(".dot", "_2E_dot", true)]
    [DataRow("a\u00D7b", "a_D7_b", true)]
    [DataRow("a_20_b", "a_5F_20_b", true)]
    [DataRow("_41 ", "_5F_41_20_", true)]
    [DataRow("x 41_", "x_20_41_", true)]
    [DataRow("a\U0010FFFF", "a_10FFFF_", true)]
    [DataRow("Tab\there", "Tab_09_here", true)]
    public void Name_Encoding_IsAnNCNameAndKeepsTheUserVisibleTextWhenItDiffers(string userVisible, string expectedName, bool hasDisplayName)
    {
        string name = OdfName.Encode(userVisible, out string? displayName);

        Assert.AreEqual(expectedName, name);
        Assert.IsTrue(OdfName.IsNCName(name), name);
        Assert.AreEqual(hasDisplayName ? userVisible : null, displayName);
        Assert.AreEqual(userVisible, OdfName.Decode(name));
    }

    [TestMethod]
    [Requirement("SR-ODP-008")]
    public void Name_Encoding_NeverGivesTwoTextsTheSameNameAndAlwaysDecodes()
    {
        string[] pieces = ["_", "4", "1", "F", "a", "A", " ", "x", ":", "-", ".", "\u00D7", "\U0001F600", "\uD800", "5", "0", "%"];
        var random = new Random(20241217);
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int sample = 0; sample < 20_000; sample++)
        {
            int length = random.Next(1, 9);
            string text = string.Concat(Enumerable.Range(0, length).Select(_ => pieces[random.Next(pieces.Length)]));
            string name = OdfName.Encode(text, out string? displayName);

            Assert.IsTrue(OdfName.IsNCName(name), "'" + name + "' for '" + text + "'");
            Assert.AreEqual(text, OdfName.Decode(name), "'" + name + "'");
            Assert.AreEqual(string.Equals(name, text, StringComparison.Ordinal) ? null : text, displayName);
            if (seen.TryGetValue(name, out string? other))
            {
                Assert.AreEqual(other, text, "'" + name + "' is the name of two texts");
            }
            else
            {
                seen[name] = text;
            }
        }
    }

    [TestMethod]
    [Requirement("SR-ODP-008")]
    [DataRow("a", true)]
    [DataRow("_x", true)]
    [DataRow("a-b.c9", true)]
    [DataRow("\u00DCn\u00EF", true)]
    [DataRow("", false)]
    [DataRow("1a", false)]
    [DataRow("-a", false)]
    [DataRow("a b", false)]
    [DataRow("a:b", false)]
    public void Name_IsNCName_FollowsTheXmlNameRules(string text, bool expected)
    {
        Assert.AreEqual(expected, OdfName.IsNCName(text));
    }

    [TestMethod]
    [Requirement("SR-ODP-008")]
    public void Name_Encoding_EscapesALoneSurrogateAsItsCodeUnit()
    {
        // Built at run time: an attribute argument cannot carry a lone surrogate.
        string text = "a" + char.ConvertFromUtf32(0x1F600)[0];
        string name = OdfName.Encode(text, out string? displayName);

        Assert.AreEqual("a_D83D_", name);
        Assert.AreEqual(text, displayName);
        Assert.IsTrue(OdfName.IsNCName(name));
        Assert.IsFalse(OdfName.IsNCName(text));
        Assert.AreEqual(text, OdfName.Decode(name));
    }

    [TestMethod]
    [Requirement("SR-ODP-008")]
    public void Name_Encoding_RejectsAnEmptyText()
    {
        Assert.ThrowsExactly<ArgumentException>(static () => OdfName.Encode(string.Empty, out _));
        Assert.ThrowsExactly<ArgumentNullException>(static () => OdfName.Encode(null!, out _));
    }

    [TestMethod]
    [Requirement("SR-ODP-008")]
    public void Name_Read_KeepsTheTextAsGivenAndReportsAnEmptyName()
    {
        using var run = new Run();

        Assert.IsTrue(OdfName.TryRead(" Heading 1 ", run.Scope, "style:name", null, out string name));
        Assert.AreEqual(" Heading 1 ", name);
        Assert.IsFalse(OdfName.TryRead(null, run.Scope, "style:name", null, out _));
        Assert.IsEmpty(run.Codes);

        Assert.IsFalse(OdfName.TryRead(string.Empty, run.Scope, "style:name", null, out _));
        Assert.AreEqual("PS2308", run.Codes.Single());
    }

    // ------------------------------------------------------------------ PS2308 (every reader)

    [TestMethod]
    [Requirement("SR-ODP-001")]
    [Requirement("SR-ODP-002")]
    [Requirement("SR-ODP-004")]
    [Requirement("SR-ODP-005")]
    [Requirement("SR-ODP-006")]
    [Requirement("SR-ODP-007")]
    public void Readers_AnInvalidValueReportsPS2308AndAnAbsentOneReportsNothing()
    {
        using var run = new Run();

        Assert.IsFalse(OdfLength.TryRead("wide", run.Scope, "svg:width", null, out _));
        Assert.IsFalse(OdfPercent.TryRead("most", run.Scope, "draw:opacity", null, out _));
        Assert.IsFalse(OdfColor.TryRead("red", run.Scope, "fo:color", null, out _));
        Assert.IsFalse(OdfDuration.TryRead("soon", run.Scope, "presentation:duration", null, out _));
        Assert.IsFalse(OdfClockValue.TryReadDuration("later", run.Scope, "smil:dur", null, out _));
        Assert.IsFalse(OdfClockValue.TryReadBegin("-", run.Scope, "smil:begin", null, out _));
        Assert.IsFalse(OdfDateTime.TryRead("yesterday", run.Scope, "dc:date", null, out _));
        Assert.IsFalse(OdfNumber.TryReadDouble("many", run.Scope, "draw:scale", null, out _));
        Assert.IsFalse(OdfNumber.TryReadInt32("1.5", run.Scope, "draw:count", null, out _));
        Assert.IsFalse(OdfBoolean.TryRead("maybe", run.Scope, "draw:visible", null, out _));

        Assert.AreEqual(10, run.Codes.Length);
        Assert.IsTrue(run.Codes.All(static c => c == "PS2308"));

        Assert.IsFalse(OdfLength.TryRead(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfPercent.TryRead(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfColor.TryRead(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfDuration.TryRead(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfClockValue.TryReadDuration(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfClockValue.TryReadBegin(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfDateTime.TryRead(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfNumber.TryReadDouble(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfNumber.TryReadInt32(null, run.Scope, "svg:height", null, out _));
        Assert.IsFalse(OdfBoolean.TryRead(null, run.Scope, "svg:height", null, out _));
        Assert.AreEqual(10, run.Codes.Length);

        Assert.IsTrue(OdfLength.TryRead("1cm", run.Scope, "svg:x", null, out Length length));
        Assert.AreEqual(360_000L, length.Emu);
        Assert.IsTrue(OdfPercent.TryRead("1%", run.Scope, "svg:x", null, out Ratio ratio));
        Assert.AreEqual(1_000, ratio.Units);
        Assert.IsTrue(OdfColor.TryRead("#010203", run.Scope, "svg:x", null, out Rgb24 color));
        Assert.AreEqual(new Rgb24(1, 2, 3), color);
        Assert.IsTrue(OdfDuration.TryRead("PT1S", run.Scope, "svg:x", null, out TimeSpan duration));
        Assert.AreEqual(TimeSpan.FromSeconds(1), duration);
        Assert.IsTrue(OdfClockValue.TryReadDuration("2s", run.Scope, "svg:x", null, out OdfSmilTime dur));
        Assert.AreEqual(TimeSpan.FromSeconds(2), dur.Offset);
        Assert.IsTrue(OdfClockValue.TryReadBegin("-3s", run.Scope, "svg:x", null, out OdfSmilTime begin));
        Assert.AreEqual(TimeSpan.FromSeconds(-3), begin.Offset);
        Assert.IsTrue(OdfDateTime.TryRead("2024-05-17", run.Scope, "svg:x", null, out OdfDateTime date));
        Assert.AreEqual(new DateTime(2024, 5, 17), date.Value);
        Assert.IsTrue(OdfNumber.TryReadDouble("2.5", run.Scope, "svg:x", null, out double number));
        Assert.AreEqual(2.5, number);
        Assert.IsTrue(OdfNumber.TryReadInt32("7", run.Scope, "svg:x", null, out int integer));
        Assert.AreEqual(7, integer);
        Assert.IsTrue(OdfBoolean.TryRead("true", run.Scope, "svg:x", null, out bool flag));
        Assert.IsTrue(flag);
        Assert.AreEqual(10, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    public void Readers_ReportPS2308OncePerAttributeName()
    {
        using var run = new Run();

        Assert.IsFalse(OdfLength.TryRead("a", run.Scope, "svg:width", null, out _));
        Assert.IsFalse(OdfLength.TryRead("b", run.Scope, "svg:width", null, out _));
        Assert.IsFalse(OdfLength.TryRead("c", run.Scope, "svg:width", null, out _));
        Assert.AreEqual(1, run.Codes.Length);

        Assert.IsFalse(OdfLength.TryRead("a", run.Scope, "svg:height", null, out _));
        Assert.AreEqual(2, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("SR-ODP-001")]
    public void Readers_PS2308_CarriesTheLocationOfTheAttribute()
    {
        using var run = new Run();
        var location = new DiagnosticLocation(PartName: "content.xml", Line: 12, Column: 34);

        Assert.IsFalse(OdfLength.TryRead("wide", run.Scope, "svg:width", location, out _));

        Diagnostic reported = run.Sink.Diagnostics.Single();
        Assert.AreEqual("PS2308", reported.Code.Value);
        Assert.AreEqual("content.xml", reported.Location?.PartName);
        Assert.AreEqual(12, reported.Location?.Line);
        Assert.AreEqual(34, reported.Location?.Column);
    }

    // ------------------------------------------------------------------ invariant culture (SR-ODP-007)

    [TestMethod]
    [Requirement("SR-ODP-007")]
    [Requirement("SR-ODP-001")]
    public void GermanCurrentCulture_ChangesNothingForReadingOrWriting()
    {
        UnderGerman(static () =>
        {
            // The culture really is German in the ways that matter, so a parser that used it would fail below.
            Assert.AreEqual(",", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);

            Assert.AreEqual(914_400L, ParseLength("2.54cm").Emu);
            Assert.AreEqual(-457_200L, ParseLength("-0.5in").Emu);
            Assert.IsFalse(OdfLength.TryParse("2,54cm", out _));
            Assert.AreEqual("2.54cm", OdfLength.Format(new Length(914_400)));
            Assert.AreEqual("-0.035278cm", OdfLength.Format(new Length(-12_700)));

            Assert.IsTrue(OdfPercent.TryParse("12.5%", out Ratio ratio));
            Assert.AreEqual(12_500, ratio.Units);
            Assert.IsFalse(OdfPercent.TryParse("12,5%", out _));
            Assert.AreEqual("12.5%", OdfPercent.Format(new Ratio(12_500)));

            Assert.AreEqual(5_400_000, ParseAngle("90deg").Units);
            Assert.AreEqual(3_437_747, ParseAngle("1rad").Units);
            Assert.AreEqual(1_718_873, ParseAngle(".5rad").Units);
            Assert.AreEqual(-5_400_000, ParseAngle("-90deg").Units);
            Assert.AreEqual("-0.000017deg", OdfAngle.FormatDegrees(new Angle(-1)));
            Assert.AreEqual("1.570796327", OdfAngle.FormatRadians(Angle.Quarter));

            Assert.AreEqual(15_000_000L, ParseClock("1.5s").Ticks);
            Assert.AreEqual(37_235_000_000L, ParseClock("01:02:03.5").Ticks);
            Assert.IsTrue(OdfDuration.TryParse("PT1.5S", out TimeSpan duration));
            Assert.AreEqual(15_000_000L, duration.Ticks);
            Assert.AreEqual("PT1.5S", OdfDuration.Format(duration));
            Assert.AreEqual("1.5s", OdfClockValue.Format(duration));

            Assert.IsTrue(OdfDateTime.TryParse("2024-05-17T10:20:30.5+02:00", out OdfDateTime date));
            Assert.AreEqual("2024-05-17T10:20:30.5+02:00", date.Format());
            Assert.AreEqual("2024-05-17T10:00:00.25Z", OdfDateTime.FromUtc(new DateTimeOffset(2024, 5, 17, 10, 0, 0, 250, TimeSpan.Zero)).Format());

            Assert.IsTrue(OdfNumber.TryParseDouble("1234.5", out double number));
            Assert.AreEqual(1234.5, number);
            Assert.IsFalse(OdfNumber.TryParseDouble("1234,5", out _));
            Assert.IsFalse(OdfNumber.TryParseDouble("1.234,5", out _));
            Assert.AreEqual("1234.5", OdfNumber.Format(1234.5));
            Assert.AreEqual("-1234", OdfNumber.Format(-1234L));
            Assert.IsTrue(OdfNumber.TryParseInt32("-12", out int integer));
            Assert.AreEqual(-12, integer);
            Assert.IsFalse(OdfNumber.TryParseInt32("\u221212", out _));

            Assert.AreEqual("#4472c4", OdfColor.Format(new Rgb24(0x44, 0x72, 0xC4)));
            Assert.AreEqual("true", OdfBoolean.Format(true));
        });
    }
}
