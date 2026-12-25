// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// The sRGB transfer functions, the RGB and HSL conversions and the running color (T04.03.05, spec 04 sections 6.5 and
/// 6.7, FR-CORE-172 to FR-CORE-174).
/// </summary>
// Its tests use every processor themselves; beside them, small tests of other classes got none for ten seconds.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class ColorSpaceTests
{
    private const double ReferenceTolerance = 1e-15;
    private const double RoundTripTolerance = 1e-12;
    private const double EncodedGapLow = 0.0404499;
    private const double EncodedGapHigh = 0.04045;
    private const double LinearGapLow = 0.0031308;
    private const double LinearGapHigh = 0.0031308049536;

    // ---- sRGB transfer functions ------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void Decode_All256EightBitValues_MatchTheExactRationalReference()
    {
        for (int k = 0; k <= 255; k++)
        {
            double expected = ColorReference.Decode(k, 255);
            Assert.AreEqual(expected, SrgbTransfer.Decode(k / 255.0), ReferenceTolerance, $"k = {k}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Decode_DenseGrid_MatchesTheExactRationalReference(int part)
    {
        // The four parts together check every seventh step of the grid.
        const int Steps = 100_000;
        for (int n = 0 + (7 * part); n <= Steps; n += 4 * 7)
        {
            double expected = ColorReference.Decode(n, Steps);
            Assert.AreEqual(expected, SrgbTransfer.Decode((double)n / Steps), ReferenceTolerance, $"n = {n}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Encode_DenseGrid_MatchesTheExactRationalReference(int part)
    {
        // The four parts together check every seventh step of the grid.
        const int Steps = 100_000;
        for (int n = 1 + (7 * part); n <= Steps; n += 4 * 7)
        {
            double expected = ColorReference.Encode(n, Steps);
            Assert.AreEqual(expected, SrgbTransfer.Encode((double)n / Steps), ReferenceTolerance, $"n = {n}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void Encode_LinearValuesOfTheEightBitColors_MatchTheExactRationalReference()
    {
        // Encode of the decoded k / 255 is k / 255 again; the reference of the linear value is a rational of 10^7.
        for (int k = 1; k <= 255; k++)
        {
            double linear = ColorReference.Decode(k, 255);
            double encoded = SrgbTransfer.Encode(linear);
            Assert.AreEqual(k / 255.0, encoded, RoundTripTolerance, $"k = {k}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_PublishedValues()
    {
        // Widely published values: sRGB 0.5 is 0.21404114 linear light, and 0.5 linear light is 0.73535698 sRGB.
        Assert.AreEqual(0.2140411404822, SrgbTransfer.Decode(0.5), 1e-12);
        Assert.AreEqual(0.7353569830524, SrgbTransfer.Encode(0.5), 1e-12);
        Assert.AreEqual(0.0031308049535603718, SrgbTransfer.Decode(0.04045), 1e-15);
        Assert.AreEqual(0.04045, SrgbTransfer.Decode(0.04045) * 12.92, 1e-15);
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_RoundTripWithinOneTrillionthOutsideTheThresholdGaps()
    {
        // The standard's two thresholds (0.04045 and 0.0031308) are not the exact crossing point of its two segments, so
        // the decoding and encoding functions are not exact inverses inside the two gaps tested below.
        const int Steps = 1_000_000;
        double worstEncoded = 0.0;
        double worstLinear = 0.0;
        for (int n = 0; n <= Steps; n++)
        {
            double x = (double)n / Steps;
            if (x is >= EncodedGapLow and <= EncodedGapHigh || x is >= LinearGapLow and <= LinearGapHigh)
            {
                continue;
            }

            worstEncoded = Math.Max(worstEncoded, Math.Abs(SrgbTransfer.Encode(SrgbTransfer.Decode(x)) - x));
            worstLinear = Math.Max(worstLinear, Math.Abs(SrgbTransfer.Decode(SrgbTransfer.Encode(x)) - x));
        }

        Assert.IsLessThanOrEqualTo(RoundTripTolerance, worstEncoded, "encode(decode(x))");
        Assert.IsLessThanOrEqualTo(RoundTripTolerance, worstLinear, "decode(encode(x))");
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_RoundTripInTheThresholdGaps_IsBoundedByTheDiscontinuityOfTheStandard()
    {
        // Encoded x in (12.92 x 0.0031308, 0.04045]: decode takes the linear segment, encode the power segment.
        double worstEncoded = 0.0;
        for (int i = 0; i <= 10_000; i++)
        {
            double x = EncodedGapLow + ((EncodedGapHigh - EncodedGapLow) * i / 10_000.0);
            worstEncoded = Math.Max(worstEncoded, Math.Abs(SrgbTransfer.Encode(SrgbTransfer.Decode(x)) - x));
        }

        // Linear x in (0.0031308, 0.04045 / 12.92]: encode takes the power segment, decode the linear segment.
        double worstLinear = 0.0;
        for (int i = 0; i <= 10_000; i++)
        {
            double x = LinearGapLow + ((LinearGapHigh - LinearGapLow) * i / 10_000.0);
            worstLinear = Math.Max(worstLinear, Math.Abs(SrgbTransfer.Decode(SrgbTransfer.Encode(x)) - x));
        }

        Assert.IsLessThanOrEqualTo(3.0e-8, worstEncoded, "encoded gap");
        Assert.IsLessThanOrEqualTo(3.0e-9, worstLinear, "linear gap");
        Assert.IsGreaterThan(1e-9, worstEncoded, "the gap is real: the standard's constants are discontinuous");
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_AreMonotonicAndStayInTheUnitInterval()
    {
        const int Steps = 200_000;
        double previousDecode = -1.0;
        double previousEncode = -1.0;
        for (int n = 0; n <= Steps; n++)
        {
            double x = (double)n / Steps;
            double decoded = SrgbTransfer.Decode(x);
            double encoded = SrgbTransfer.Encode(x);
            Assert.IsGreaterThanOrEqualTo(previousDecode, decoded, $"decode at {x:R}");
            Assert.IsGreaterThanOrEqualTo(previousEncode, encoded, $"encode at {x:R}");
            Assert.IsTrue(decoded is >= 0.0 and <= 1.0, $"decode range at {x:R}");
            Assert.IsTrue(encoded is >= 0.0 and <= 1.0, $"encode range at {x:R}");
            previousDecode = decoded;
            previousEncode = encoded;
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_FixEndpointsExactly()
    {
        Assert.AreEqual(0.0, SrgbTransfer.Decode(0.0));
        Assert.AreEqual(1.0, SrgbTransfer.Decode(1.0));
        Assert.AreEqual(0.0, SrgbTransfer.Encode(0.0));
        Assert.AreEqual(1.0, SrgbTransfer.Encode(1.0));
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_ClampBeforeAndTreatNanAsZero()
    {
        Assert.AreEqual(0.0, SrgbTransfer.Decode(-0.5));
        Assert.AreEqual(1.0, SrgbTransfer.Decode(7.0));
        Assert.AreEqual(1.0, SrgbTransfer.Decode(double.PositiveInfinity));
        Assert.AreEqual(0.0, SrgbTransfer.Decode(double.NegativeInfinity));
        Assert.AreEqual(0.0, SrgbTransfer.Decode(double.NaN));
        Assert.AreEqual(0.0, SrgbTransfer.Encode(-0.5));
        Assert.AreEqual(1.0, SrgbTransfer.Encode(7.0));
        Assert.AreEqual(1.0, SrgbTransfer.Encode(double.PositiveInfinity));
        Assert.AreEqual(0.0, SrgbTransfer.Encode(double.NegativeInfinity));
        Assert.AreEqual(0.0, SrgbTransfer.Encode(double.NaN));
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void TransferFunctions_SwitchBranchesAtTheStandardThresholds()
    {
        // Linear segment up to and including the threshold, power segment above it.
        Assert.AreEqual(0.04045 / 12.92, SrgbTransfer.Decode(0.04045));
        Assert.AreEqual(12.92 * 0.0031308, SrgbTransfer.Encode(0.0031308));

        // Just above the thresholds the values come from the power segments, checked against the exact reference.
        Assert.AreEqual(ColorReference.Decode(40_450_000_000_001, 1_000_000_000_000_000), SrgbTransfer.Decode(0.040450000000001), ReferenceTolerance);
        Assert.AreEqual(ColorReference.Encode(3_130_800_001, 1_000_000_000_000), SrgbTransfer.Encode(0.003130800001), ReferenceTolerance);
        Assert.IsGreaterThan(1e-9, SrgbTransfer.Decode(0.040450000000001) - SrgbTransfer.Decode(0.04045), "the decoding function jumps at its threshold");
    }

    // ---- HSL --------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RgbToHsl_Accent1_MatchesTheHandComputedValue()
    {
        // 4472C4: max = B = 196, min = R = 68; H = 60 (4 + (68 - 114) / 128) = 218.4375,
        // L = 264 / 510, S = 128 / (510 - 264) because L > 0.5 is false: 264 / 510 = 0.5176 so S = d / (2 - max - min).
        HslConversion.RgbToHsl(68 / 255.0, 114 / 255.0, 196 / 255.0, out double h, out double s, out double l);
        Assert.AreEqual(218.4375, h, 1e-12);
        Assert.AreEqual(128.0 / 246.0, s, 1e-12);
        Assert.AreEqual(264.0 / 510.0, l, 1e-12);
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RgbToHsl_PrimariesAndSecondaries_HaveTheirHues()
    {
        (double R, double G, double B, double Hue)[] cases =
        [
            (1, 0, 0, 0), (1, 1, 0, 60), (0, 1, 0, 120), (0, 1, 1, 180), (0, 0, 1, 240), (1, 0, 1, 300),
        ];
        foreach ((double r, double g, double b, double hue) in cases)
        {
            HslConversion.RgbToHsl(r, g, b, out double h, out double s, out double l);
            Assert.AreEqual(hue, h, 1e-12, $"({r}, {g}, {b})");
            Assert.AreEqual(1.0, s, 1e-12);
            Assert.AreEqual(0.5, l, 1e-12);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RgbToHsl_TiesForTheMaximumFollowTheOrderRedGreenBlue()
    {
        // R = G: red branch, 60 * ((G - B) / d) = 60 * 1; R = B: red branch with a negative term, + 360.
        HslConversion.RgbToHsl(1.0, 1.0, 0.0, out double h, out _, out _);
        Assert.AreEqual(60.0, h);
        HslConversion.RgbToHsl(1.0, 0.0, 1.0, out h, out _, out _);
        Assert.AreEqual(300.0, h);

        // G = B > R: green branch, 60 * ((B - R) / d + 2) = 180.
        HslConversion.RgbToHsl(0.25, 0.75, 0.75, out h, out _, out _);
        Assert.AreEqual(180.0, h);

        // R = G = B: achromatic.
        HslConversion.RgbToHsl(0.3, 0.3, 0.3, out h, out double s, out double l);
        Assert.AreEqual(0.0, h);
        Assert.AreEqual(0.0, s);
        Assert.AreEqual(0.3, l);
    }

    [TestMethod]
    [Requirement("FR-CORE-174")]
    public void RgbToHsl_AchromaticColors_HaveHueZeroAndSaturationZero()
    {
        for (int k = 0; k <= 255; k++)
        {
            double c = k / 255.0;
            HslConversion.RgbToHsl(c, c, c, out double h, out double s, out double l);
            Assert.AreEqual(0.0, h, $"k = {k}");
            Assert.AreEqual(0.0, s, $"k = {k}");
            Assert.AreEqual(c, l, $"k = {k}");
            Assert.IsFalse(double.IsNegative(h) || double.IsNegative(s), $"k = {k}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RgbToHsl_HueJustBelowZero_StaysInTheHalfOpenInterval()
    {
        // Adding 360 to -6e-299 rounds to exactly 360, which the half-open range maps to 0.
        HslConversion.RgbToHsl(1.0, 0.0, 1e-300, out double h, out _, out _);
        Assert.AreEqual(0.0, h);
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void HslToRgb_ZeroSaturation_GivesTheGrayOfTheLightness()
    {
        foreach (double hue in new[] { 0.0, 90.0, 217.3, 360.0, -45.0 })
        {
            HslConversion.HslToRgb(hue, 0.0, 0.37, out double r, out double g, out double b);
            Assert.AreEqual(0.37, r);
            Assert.AreEqual(0.37, g);
            Assert.AreEqual(0.37, b);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void HslToRgb_HueWrapsAroundFullTurns()
    {
        HslConversion.HslToRgb(300.0, 0.6, 0.4, out double r0, out double g0, out double b0);
        foreach (double hue in new[] { -60.0, 660.0, -420.0 })
        {
            HslConversion.HslToRgb(hue, 0.6, 0.4, out double r, out double g, out double b);
            Assert.AreEqual(r0, r, 1e-12, $"hue {hue}");
            Assert.AreEqual(g0, g, 1e-12, $"hue {hue}");
            Assert.AreEqual(b0, b, 1e-12, $"hue {hue}");
        }

        HslConversion.HslToRgb(360.0, 0.6, 0.4, out r0, out g0, out b0);
        HslConversion.HslToRgb(0.0, 0.6, 0.4, out double rz, out double gz, out double bz);
        Assert.AreEqual(rz, r0, 1e-12);
        Assert.AreEqual(gz, g0, 1e-12);
        Assert.AreEqual(bz, b0, 1e-12);
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void HslToRgb_BlackAndWhiteLightness_IgnoreHueAndSaturation()
    {
        HslConversion.HslToRgb(123.0, 0.9, 0.0, out double r, out double g, out double b);
        Assert.AreEqual(0.0, r);
        Assert.AreEqual(0.0, g);
        Assert.AreEqual(0.0, b);
        HslConversion.HslToRgb(123.0, 0.9, 1.0, out r, out g, out b);
        Assert.AreEqual(1.0, r, 1e-15);
        Assert.AreEqual(1.0, g, 1e-15);
        Assert.AreEqual(1.0, b, 1e-15);
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RgbToHsl_RandomEightBitColors_MatchTheDecimalReference()
    {
        var random = new Random(20261211);
        for (int i = 0; i < 100_000; i++)
        {
            int r = random.Next(256);
            int g = random.Next(256);
            int b = random.Next(256);
            if (i < 512)
            {
                // The first cases force ties and gray axes.
                g = (i & 1) == 0 ? r : g;
                b = (i & 2) == 0 ? g : b;
                r = (i & 4) == 0 ? b : r;
            }

            (decimal eh, decimal es, decimal el) = ColorReference.RgbToHsl(r, g, b);
            HslConversion.RgbToHsl(r / 255.0, g / 255.0, b / 255.0, out double h, out double s, out double l);
            Assert.AreEqual((double)eh, h, 1e-11, $"hue of ({r}, {g}, {b})");
            Assert.AreEqual((double)es, s, 1e-12, $"saturation of ({r}, {g}, {b})");
            Assert.AreEqual((double)el, l, 1e-12, $"lightness of ({r}, {g}, {b})");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void HslToRgb_GridOfValues_MatchesTheDecimalReference()
    {
        for (int hi = 0; hi < 3600; hi += 7)
        {
            for (int si = 0; si <= 1000; si += 125)
            {
                for (int li = 0; li <= 1000; li += 125)
                {
                    decimal hue = hi / 10m;
                    decimal sat = si / 1000m;
                    decimal lum = li / 1000m;
                    (decimal er, decimal eg, decimal eb) = ColorReference.HslToRgb(hue, sat, lum);
                    HslConversion.HslToRgb((double)hue, (double)sat, (double)lum, out double r, out double g, out double b);
                    string context = $"H {hue} S {sat} L {lum}";
                    Assert.AreEqual((double)er, r, 1e-12, context);
                    Assert.AreEqual((double)eg, g, 1e-12, context);
                    Assert.AreEqual((double)eb, b, 1e-12, context);
                }
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-CORE-173")]
    [Requirement("FR-CORE-198")]
    public void Hsl_RoundTripOfAll16777216SrgbColors_IsExactAfterQuantization()
    {
        long failures = 0;
        long firstFailure = -1;
        Parallel.For(0, 256, r =>
        {
            for (int g = 0; g < 256; g++)
            {
                for (int b = 0; b < 256; b++)
                {
                    HslConversion.RgbToHsl(r / 255.0, g / 255.0, b / 255.0, out double h, out double s, out double l);
                    HslConversion.HslToRgb(h, s, l, out double r2, out double g2, out double b2);
                    bool hueOk = h >= 0.0 && h < 360.0;
                    if (!hueOk || Quantization.ToByte(r2) != r || Quantization.ToByte(g2) != g || Quantization.ToByte(b2) != b)
                    {
                        if (Interlocked.Increment(ref failures) == 1)
                        {
                            Interlocked.Exchange(ref firstFailure, (r << 16) | (g << 8) | b);
                        }
                    }
                }
            }
        });

        Assert.AreEqual(0L, failures, $"{failures} colors differ, first {firstFailure:X6}");
    }

    // ---- RunningColor -----------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RunningColor_KeepsDoublePrecisionAndWidensExactly()
    {
        var color = new ColorF(0.1f, 0.25f, 0.75f, 0.5f);
        var running = RunningColor.FromColorF(color);
        Assert.AreEqual((double)0.1f, running.R);
        Assert.AreEqual(0.25, running.G);
        Assert.AreEqual(0.75, running.B);
        Assert.AreEqual(0.5, running.A);
        Assert.AreEqual(color, running.ToColorF());

        // A double component that no float holds survives until the final narrowing.
        var precise = new RunningColor(1.0 / 3.0, 0, 0, 1);
        Assert.AreEqual(1.0 / 3.0, precise.R);
        Assert.AreEqual((float)(1.0 / 3.0), precise.ToColorF().R);
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RunningColor_ClampsAndNarrowsOnlyAtTheEnd()
    {
        var color = new RunningColor(-0.25, 1.75, double.NaN, 2.0);
        Assert.AreEqual(new RunningColor(0, 1, 0, 1), color.Clamped());
        Assert.AreEqual(new ColorF(0f, 1f, 0f, 1f), color.ToColorF());
        Assert.AreEqual(new Rgba32(0, 255, 0, 255), color.ToRgba32());
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RunningColor_FromEightBitColors_RoundTripsThroughQuantization()
    {
        for (int k = 0; k <= 255; k++)
        {
            var color = new Rgba32((byte)k, (byte)(255 - k), (byte)(k ^ 0x5A), (byte)((k * 7) & 0xFF));
            Assert.AreEqual(color, RunningColor.FromRgba32(color).ToRgba32());
            Assert.AreEqual(new Rgba32(color.R, color.G, color.B, 255), RunningColor.FromRgb24(new Rgb24(color.R, color.G, color.B)).ToRgba32());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void RunningColor_LinearAndEncodedConversions_LeaveAlphaAlone()
    {
        var encoded = new RunningColor(0.5, 0.0, 1.0, 0.3);
        RunningColor linear = encoded.ToLinear();
        Assert.AreEqual(SrgbTransfer.Decode(0.5), linear.R);
        Assert.AreEqual(0.0, linear.G);
        Assert.AreEqual(1.0, linear.B);
        Assert.AreEqual(0.3, linear.A);
        RunningColor back = linear.ToEncoded();
        Assert.AreEqual(0.5, back.R, RoundTripTolerance);
        Assert.AreEqual(0.3, back.A);
    }

    [TestMethod]
    [Requirement("FR-CORE-173")]
    public void RunningColor_HslConversions_UseSection67()
    {
        var color = RunningColor.FromRgb24(new Rgb24(0x44, 0x72, 0xC4));
        color.ToHsl(out double h, out double s, out double l);
        Assert.AreEqual(218.4375, h, 1e-12);
        var back = RunningColor.FromHsl(h, s, l, 1.0);
        Assert.AreEqual(new Rgba32(0x44, 0x72, 0xC4, 255), back.ToRgba32());
    }
}
