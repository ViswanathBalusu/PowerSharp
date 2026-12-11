// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Colors.Transforms;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// The transform engine for tint, shade, comp, inv, gray, gamma, invGamma and the red, green and blue families (T04.03.07,
/// spec 04 section 6.8, FR-CORE-164 to FR-CORE-167, FR-CORE-171, FR-CORE-172, FR-CORE-176). The expected values come from
/// three independent sources: a <see cref="decimal"/> implementation of the section 6.5 and 6.8 formulas
/// (<see cref="DecimalSrgbReference"/>, 28 digits instead of the 15 of the engine), vectors worked out by hand from the
/// formulas, and a double-precision Python computation of the same formulas on the Office accent colors, quantized to 8 bits.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RgbTransformTests
{
    private const double Tolerance = 1e-12;

    // Base colors: primaries, secondaries, grays, black and white, the Office accents and a few arbitrary values.
    private static readonly (int R, int G, int B)[] s_bases =
    [
        (0, 0, 0),
        (255, 255, 255),
        (255, 0, 0),
        (0, 255, 0),
        (0, 0, 255),
        (255, 255, 0),
        (0, 255, 255),
        (255, 0, 255),
        (128, 128, 128),
        (0x44, 0x72, 0xC4),
        (0xED, 0x7D, 0x31),
        (0x70, 0xAD, 0x47),
        (0xFF, 0xC0, 0x00),
        (18, 52, 86),
        (254, 220, 186),
        (1, 2, 3),
    ];

    // Values in units of 1/100,000 for tint and shade, which the schema bounds to 0..100,000, and a few stored beyond it.
    private static readonly int[] s_ratioValues = [0, 25_000, 50_000, 75_000, 100_000, 12_345, 33_333, 87_654, -20_000, 150_000];

    // Values for the setting transforms (red, green, blue).
    private static readonly int[] s_setValues = [0, 25_000, 50_000, 75_000, 100_000, 12_345, 33_333, 87_654, -20_000, 150_000];

    // Values for the offsetting transforms (redOff, greenOff, blueOff).
    private static readonly int[] s_offsetValues = [-100_000, -50_000, -25_000, -1, 1, 10_000, 25_000, 50_000, 80_000, 200_000];

    // Values for the multiplying transforms (redMod, greenMod, blueMod).
    private static readonly int[] s_modValues = [0, 10_000, 20_000, 50_000, 75_000, 100_000, 120_000, 150_000, 250_000, 333_333];

    // ---- the decimal reference over the whole 16 x 10 grid of every kind, in both spaces --------------------------

    [TestMethod]
    [Requirement("FR-CORE-164")]
    public void Tint_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Tint, s_ratioValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-165")]
    public void Shade_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Shade, s_ratioValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-166")]
    public void Complement_MatchesTheDecimalReference()
    {
        AssertKind(ColorTransformKind.Complement, [0]);
    }

    [TestMethod]
    [Requirement("FR-CORE-166")]
    public void Inverse_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Inverse, [0]);
    }

    [TestMethod]
    [Requirement("FR-CORE-167")]
    public void Gray_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Gray, [0]);
    }

    [TestMethod]
    [Requirement("FR-CORE-171")]
    public void RedFamily_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Red, s_setValues);
        AssertKind(ColorTransformKind.RedOffset, s_offsetValues);
        AssertKind(ColorTransformKind.RedModulation, s_modValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-171")]
    public void GreenFamily_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Green, s_setValues);
        AssertKind(ColorTransformKind.GreenOffset, s_offsetValues);
        AssertKind(ColorTransformKind.GreenModulation, s_modValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-171")]
    public void BlueFamily_MatchesTheDecimalReference_InBothSpaces()
    {
        AssertKind(ColorTransformKind.Blue, s_setValues);
        AssertKind(ColorTransformKind.BlueOffset, s_offsetValues);
        AssertKind(ColorTransformKind.BlueModulation, s_modValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void GammaAndInverseGamma_MatchTheDecimalReference()
    {
        AssertKind(ColorTransformKind.Gamma, [0]);
        AssertKind(ColorTransformKind.InverseGamma, [0]);
    }

    // ---- hand-derived vectors --------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-164")]
    [Requirement("FR-CORE-165")]
    public void TintAndShade_HandVectors_InLinearLight()
    {
        // 50% of white, black and a primary in linear light is 0.5, which encodes to 0.7353569830524.
        const double HalfEncoded = 0.7353569830524;
        AssertColor(Run(Rgb(0, 0, 0), Tint(50)), HalfEncoded, HalfEncoded, HalfEncoded);
        AssertColor(Run(Rgb(255, 255, 255), Shade(50)), HalfEncoded, HalfEncoded, HalfEncoded);
        AssertColor(Run(Rgb(255, 0, 0), Tint(50)), 1.0, HalfEncoded, HalfEncoded);
        AssertColor(Run(Rgb(0, 0, 255), Shade(50)), 0.0, 0.0, HalfEncoded);

        // Both are mixes: tint 0% is white, shade 0% is black, and at 100% the color is unchanged.
        AssertColor(Run(Rgb(0x44, 0x72, 0xC4), Tint(0)), 1.0, 1.0, 1.0);
        AssertColor(Run(Rgb(0x44, 0x72, 0xC4), Shade(0)), 0.0, 0.0, 0.0);
        RunningColor accent = Rgb(0x44, 0x72, 0xC4);
        AssertSame(accent, Run(accent, Tint(100)), Tolerance);
        AssertSame(accent, Run(accent, Shade(100)), Tolerance);

        // Tint and shade are monotonic: a larger value keeps more of the color.
        RunningColor lighter = Run(accent, Tint(25));
        RunningColor light = Run(accent, Tint(75));
        Assert.IsTrue(lighter.R > light.R && lighter.G > light.G && lighter.B > light.B);
        RunningColor darker = Run(accent, Shade(25));
        RunningColor dark = Run(accent, Shade(75));
        Assert.IsTrue(darker.R < dark.R && darker.G < dark.G && darker.B < dark.B);
    }

    [TestMethod]
    [Requirement("FR-CORE-164")]
    [Requirement("FR-CORE-165")]
    [Requirement("FR-CORE-166")]
    [Requirement("FR-CORE-167")]
    public void AccentColors_AgreeWithAnIndependentDoublePrecisionComputation()
    {
        // Expected 8-bit values computed in double precision from the formulas of section 6.8 (outside this codebase) for the
        // Office accents and a mid gray: tint and shade at 50% and 25%, inv, gray and comp.
        (int Color, string Tint50, string Shade50, string Tint25, string Shade25, string Inverse, string Gray, string Complement)[] vectors =
        [
            (0x4472C4, "C0C9E4", "2F528F", "E3E6F2", "203A68", "F8EBB3", "737373", "C49644"),
            (0xED7D31, "F6CCBE", "AE5A21", "FBE7E2", "7F4015", "6DE6FC", "9B9B9B", "31A1ED"),
            (0x70AD47, "C9DBC1", "507E32", "E6EEE3", "395B22", "ECC9F8", "9D9D9D", "8447AD"),
            (0xFFC000, "FFE2BC", "BC8C00", "FFF1E1", "896600", "00B7FF", "CACACA", "003FFF"),
            (0x808080, "CDCDCD", "5C5C5C", "E8E8E8", "424242", "E5E5E5", "808080", "808080"),
        ];

        foreach ((int color, string tint50, string shade50, string tint25, string shade25, string inverse, string gray, string complement) in vectors)
        {
            RunningColor start = Hex(color);
            AssertHex(tint50, Run(start, Tint(50)), color, "tint 50%");
            AssertHex(shade50, Run(start, Shade(50)), color, "shade 50%");
            AssertHex(tint25, Run(start, Tint(25)), color, "tint 25%");
            AssertHex(shade25, Run(start, Shade(25)), color, "shade 25%");
            AssertHex(inverse, Run(start, ColorTransform.Inverse()), color, "inv");
            AssertHex(gray, Run(start, ColorTransform.Gray()), color, "gray");
            AssertHex(complement, Run(start, ColorTransform.Complement()), color, "comp");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-166")]
    public void Complement_OfRedIsCyan_AndIsAnInvolution()
    {
        AssertColor(Run(Rgb(255, 0, 0), ColorTransform.Complement()), 0.0, 1.0, 1.0);
        AssertColor(Run(Rgb(0, 255, 0), ColorTransform.Complement()), 1.0, 0.0, 1.0);
        AssertColor(Run(Rgb(0, 0, 255), ColorTransform.Complement()), 1.0, 1.0, 0.0);
        AssertColor(Run(Rgb(255, 255, 0), ColorTransform.Complement()), 0.0, 0.0, 1.0);

        // Black, white and every gray are their own complements: max + min - c = c.
        foreach (int level in new[] { 0, 1, 77, 128, 200, 255 })
        {
            RunningColor gray = Rgb(level, level, level);
            AssertSame(gray, Run(gray, ColorTransform.Complement()), 0.0);
        }

        // comp twice gives the color back, with the sums of the section 6.8 formula in double precision.
        foreach ((int r, int g, int b) in s_bases)
        {
            RunningColor color = Rgb(r, g, b);
            RunningColor twice = Run(color, ColorTransform.Complement(), ColorTransform.Complement());
            AssertSame(color, twice, 1e-15);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-166")]
    public void Inverse_BlackAndWhiteSwap_AndTheTransformIsAnInvolution()
    {
        AssertColor(Run(Rgb(0, 0, 0), ColorTransform.Inverse()), 1.0, 1.0, 1.0);
        AssertColor(Run(Rgb(255, 255, 255), ColorTransform.Inverse()), 0.0, 0.0, 0.0);
        AssertColor(Run(Rgb(255, 0, 255), ColorTransform.Inverse()), 0.0, 1.0, 0.0);

        // The encoded 0.7353569830524 is linear 0.5, the fixed point of 1 - c.
        RunningColor fixedPoint = new(0.7353569830524, 0.7353569830524, 0.7353569830524, 1.0);
        AssertSame(fixedPoint, Run(fixedPoint, ColorTransform.Inverse()), 1e-11);

        for (int level = 0; level < 256; level++)
        {
            RunningColor color = Rgb(level, 255 - level, (level * 7) % 256);
            RunningColor twice = Run(color, ColorTransform.Inverse(), ColorTransform.Inverse());
            AssertSame(color, twice, Tolerance);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-167")]
    public void Gray_OfThePrimaries_UsesTheLuminanceWeights()
    {
        // Linear luminance 0.2126, 0.7152 and 0.0722, encoded with the sRGB function (computed in double precision outside this codebase).
        RunningColor red = Run(Rgb(255, 0, 0), ColorTransform.Gray());
        RunningColor green = Run(Rgb(0, 255, 0), ColorTransform.Gray());
        RunningColor blue = Run(Rgb(0, 0, 255), ColorTransform.Gray());
        AssertColor(red, 0.4984399235922749, 0.4984399235922749, 0.4984399235922749);
        AssertColor(green, 0.862481368529148, 0.862481368529148, 0.862481368529148);
        AssertColor(blue, 0.29789293081713336, 0.29789293081713336, 0.29789293081713336);
        Assert.IsTrue(green.R > red.R && red.R > blue.R);

        // Black and white are fixed, every gray stays itself (the weights add up to 1).
        AssertColor(Run(Rgb(0, 0, 0), ColorTransform.Gray()), 0.0, 0.0, 0.0);
        AssertSame(Rgb(255, 255, 255), Run(Rgb(255, 255, 255), ColorTransform.Gray()), 1e-15);
        for (int level = 0; level < 256; level++)
        {
            RunningColor gray = Rgb(level, level, level);
            AssertSame(gray, Run(gray, ColorTransform.Gray()), Tolerance);
        }

        // The result has equal components and keeps the alpha.
        RunningColor result = TransformEngine.Apply(new RunningColor(0.2, 0.9, 0.4, 0.3), ColorTransform.Gray());
        Assert.AreEqual(result.R, result.G);
        Assert.AreEqual(result.G, result.B);
        Assert.AreEqual(0.3, result.A);
    }

    [TestMethod]
    [Requirement("FR-CORE-171")]
    public void RedGreenBlue_SetOffsetAndModulate_OneComponentInLinearLight()
    {
        // red 50% sets the linear red to 0.5; the other two components pass bit for bit.
        RunningColor start = Rgb(0x44, 0x72, 0xC4);
        RunningColor red = Run(start, new ColorTransform(ColorTransformKind.Red, 50_000));
        Assert.AreEqual(0.7353569830524, red.R, Tolerance);
        Assert.AreEqual(start.G, red.G);
        Assert.AreEqual(start.B, red.B);

        RunningColor green = Run(start, new ColorTransform(ColorTransformKind.Green, 50_000));
        Assert.AreEqual(start.R, green.R);
        Assert.AreEqual(0.7353569830524, green.G, Tolerance);
        Assert.AreEqual(start.B, green.B);

        RunningColor blue = Run(start, new ColorTransform(ColorTransformKind.Blue, 50_000));
        Assert.AreEqual(start.R, blue.R);
        Assert.AreEqual(start.G, blue.G);
        Assert.AreEqual(0.7353569830524, blue.B, Tolerance);

        // redOff adds to the linear component: black plus 50% is linear 0.5; redMod 50% of white is linear 0.5.
        Assert.AreEqual(0.7353569830524, Run(Rgb(0, 0, 0), new ColorTransform(ColorTransformKind.RedOffset, 50_000)).R, Tolerance);
        Assert.AreEqual(0.7353569830524, Run(Rgb(255, 255, 255), new ColorTransform(ColorTransformKind.GreenModulation, 50_000)).G, Tolerance);
        Assert.AreEqual(0.7353569830524, Run(Rgb(255, 255, 255), new ColorTransform(ColorTransformKind.BlueModulation, 50_000)).B, Tolerance);

        // Offsets of opposite sign cancel exactly in linear light as long as nothing is clamped.
        RunningColor there = Run(start, new ColorTransform(ColorTransformKind.RedOffset, 10_000), new ColorTransform(ColorTransformKind.RedOffset, -10_000));
        AssertSame(start, there, Tolerance);
        RunningColor modulated = Run(start, new ColorTransform(ColorTransformKind.BlueModulation, 100_000));
        AssertSame(start, modulated, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-CORE-171")]
    public void RedGreenBlue_ClampTheResultToZeroAndOne()
    {
        RunningColor start = Rgb(0x44, 0x72, 0xC4);
        Assert.AreEqual(1.0, Run(start, new ColorTransform(ColorTransformKind.Red, 150_000)).R);
        Assert.AreEqual(0.0, Run(start, new ColorTransform(ColorTransformKind.Red, -20_000)).R);
        Assert.AreEqual(1.0, Run(start, new ColorTransform(ColorTransformKind.GreenOffset, 200_000)).G);
        Assert.AreEqual(0.0, Run(start, new ColorTransform(ColorTransformKind.GreenOffset, -100_000)).G);
        Assert.AreEqual(1.0, Run(start, new ColorTransform(ColorTransformKind.BlueModulation, 1_000_000)).B);
        Assert.AreEqual(0.0, Run(start, new ColorTransform(ColorTransformKind.BlueModulation, 0)).B);

        // Stored out-of-range tint and shade values clamp the result too.
        Assert.AreEqual(1.0, Run(Rgb(255, 255, 255), Shade(250)).R);
        AssertColor(Run(Rgb(0, 0, 0), new ColorTransform(ColorTransformKind.Shade, -50_000)), 0.0, 0.0, 0.0);
        AssertColor(Run(Rgb(0, 0, 0), new ColorTransform(ColorTransformKind.Tint, 500_000)), 0.0, 0.0, 0.0);
        AssertColor(Run(Rgb(255, 255, 255), new ColorTransform(ColorTransformKind.Tint, 500_000)), 1.0, 1.0, 1.0);
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void Gamma_AppliesTheEncodingFunction_AndInverseGammaTheDecodingFunction()
    {
        // gamma treats the input as linear: 0.5 becomes 0.7353569830524; invGamma takes it back to the 0.2140411404822 of the decoding function.
        RunningColor halfLinear = new(0.5, 0.5, 0.5, 0.6);
        RunningColor gamma = TransformEngine.Apply(halfLinear, ColorTransform.Gamma());
        Assert.AreEqual(0.7353569830524, gamma.R, Tolerance);
        Assert.AreEqual(0.7353569830524, gamma.G, Tolerance);
        Assert.AreEqual(0.7353569830524, gamma.B, Tolerance);
        Assert.AreEqual(0.6, gamma.A);
        RunningColor inverse = TransformEngine.Apply(halfLinear, ColorTransform.InverseGamma());
        Assert.AreEqual(0.2140411404822, inverse.R, Tolerance);
        Assert.AreEqual(0.6, inverse.A);

        // The two ends are fixed points, and the linear segment is used below the thresholds.
        AssertColor(Run(Rgb(0, 0, 0), ColorTransform.Gamma()), 0.0, 0.0, 0.0);
        AssertColor(Run(Rgb(255, 255, 255), ColorTransform.Gamma()), 1.0, 1.0, 1.0);
        AssertColor(Run(Rgb(0, 0, 0), ColorTransform.InverseGamma()), 0.0, 0.0, 0.0);
        AssertColor(Run(Rgb(255, 255, 255), ColorTransform.InverseGamma()), 1.0, 1.0, 1.0);
        RunningColor small = TransformEngine.Apply(new RunningColor(0.001, 0.0, 0.0, 1.0), ColorTransform.Gamma());
        Assert.AreEqual(0.01292, small.R, 1e-15);
        RunningColor smallDecoded = TransformEngine.Apply(new RunningColor(0.04, 0.0, 0.0, 1.0), ColorTransform.InverseGamma());
        Assert.AreEqual(0.04 / 12.92, smallDecoded.R, 1e-15);
    }

    [TestMethod]
    [Requirement("FR-CORE-172")]
    public void GammaFollowedByInverseGamma_IsTheIdentityWithin1e12()
    {
        var gamma = ColorTransform.Gamma();
        var inverseGamma = ColorTransform.InverseGamma();
        for (int k = 0; k <= 255; k++)
        {
            RunningColor color = Rgb(k, 255 - k, (k * 37) % 256);
            AssertSame(color, Run(color, gamma, inverseGamma), Tolerance);
            AssertSame(color, Run(color, inverseGamma, gamma), Tolerance);
        }

        // A dense grid on one component, across both thresholds (decoded 0.04045 and encoded 0.0031308).
        for (int n = 0; n <= 2000; n++)
        {
            double c = n / 2000.0;
            RunningColor color = new(c, c, c, 1.0);
            AssertSame(color, Run(color, gamma, inverseGamma), Tolerance);
            AssertSame(color, Run(color, inverseGamma, gamma), Tolerance);
        }

        RunningColor near = new(0.0031308, 0.04046, 0.04044, 1.0);
        AssertSame(near, Run(near, gamma, inverseGamma), Tolerance);
        AssertSame(near, Run(near, inverseGamma, gamma), Tolerance);

        // The two branches of the IEC 61966-2-1 functions do not meet exactly: the decoded 0.04045 is a hair above the encoding
        // threshold 0.0031308, so invGamma followed by gamma moves exactly that one point by 3e-8 (the gap of the standard).
        RunningColor atGap = new(0.04045, 0.04045, 0.04045, 1.0);
        Assert.AreEqual(0.04045, Run(atGap, inverseGamma, gamma).R, 1e-7);
        Assert.AreEqual(0.04045, Run(atGap, gamma, inverseGamma).R, Tolerance);
    }

    // ---- alpha, order and the HSL hand-over ------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void RgbTransforms_LeaveTheAlphaAlone()
    {
        RunningColor color = new(0.2, 0.4, 0.6, 0.35);
        foreach (ColorTransform transform in AllRgbTransforms())
        {
            Assert.AreEqual(0.35, TransformEngine.Apply(color, transform).A, $"{transform.Kind}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void Transforms_ApplyInListOrder_AndTheHslHandOverIsLossless()
    {
        RunningColor start = Hex(0x4472C4);
        ColorTransform lumMod = new(ColorTransformKind.LuminanceModulation, 50_000);
        ColorTransform satOff = new(ColorTransformKind.SaturationOffset, 20_000);
        ColorTransform hueOff = new(ColorTransformKind.HueOffset, 7_200_000);
        ColorTransform tint = Tint(50);
        ColorTransform red = new(ColorTransformKind.Red, 25_000);

        // A list gives what the same transforms give one call at a time (so no state is lost or doubled at the RGB/HSL switch).
        ColorTransform[][] lists =
        [
            [lumMod, tint],
            [tint, lumMod],
            [satOff, hueOff, ColorTransform.Complement(), lumMod],
            [ColorTransform.Gray(), satOff, ColorTransform.Inverse()],
            [lumMod, red, hueOff, ColorTransform.Gamma(), satOff, ColorTransform.InverseGamma(), tint],
        ];

        foreach (ColorTransform[] list in lists)
        {
            RunningColor stepwise = start;
            foreach (ColorTransform transform in list)
            {
                // The one-at-a-time route returns to RGB after every step, so the result may differ only by the HSL round trip.
                stepwise = TransformEngine.Apply(stepwise, transform);
            }

            AssertSame(stepwise, TransformEngine.Apply(start, list), 1e-13);
        }

        // The order matters: red 100% before lumMod 50% is not lumMod 50% before red 100%.
        RunningColor redFirst = Run(start, new ColorTransform(ColorTransformKind.Red, 100_000), lumMod);
        RunningColor lumFirst = Run(start, lumMod, new ColorTransform(ColorTransformKind.Red, 100_000));
        Assert.AreNotEqual(redFirst, lumFirst);
        Assert.AreEqual(1.0, lumFirst.R);
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void RgbStep_AfterHslSteps_UsesTheColorOfTheHslSteps()
    {
        // lumMod 50% of the accent in HSL, then tint 100% (the identity): the result is the HSL result.
        RunningColor hslOnly = Run(Hex(0x4472C4), new ColorTransform(ColorTransformKind.LuminanceModulation, 50_000));
        RunningColor withIdentity = Run(Hex(0x4472C4), new ColorTransform(ColorTransformKind.LuminanceModulation, 50_000), Tint(100));
        AssertSame(hslOnly, withIdentity, Tolerance);
        Assert.AreEqual(0x20, hslOnly.ToRgba32().R);

        // An HSL step after an RGB step starts from the hue, saturation and lightness of the RGB result: gray makes the color
        // achromatic, so a hue change after it leaves it unchanged (FR-CORE-174).
        RunningColor gray = Run(Hex(0x4472C4), ColorTransform.Gray());
        RunningColor turned = Run(Hex(0x4472C4), ColorTransform.Gray(), new ColorTransform(ColorTransformKind.HueOffset, 7_200_000));
        AssertSame(gray, turned, 1e-15);
    }

    [TestMethod]
    [Requirement("FR-CORE-175")]
    public void Palette_LumModLumOffVectors_DoNotDependOnTheSpaceTable()
    {
        (int Base, ColorTransform[] Steps, int Expected)[] vectors =
        [
            (0x4472C4, [new(ColorTransformKind.LuminanceModulation, 20_000), new(ColorTransformKind.LuminanceOffset, 80_000)], 0xDAE3F3),
            (0x4472C4, [new(ColorTransformKind.LuminanceModulation, 75_000)], 0x2F5597),
            (0x000000, [new(ColorTransformKind.LuminanceModulation, 75_000), new(ColorTransformKind.LuminanceOffset, 25_000)], 0x404040),
            (0xFFFFFF, [new(ColorTransformKind.LuminanceModulation, 85_000)], 0xD9D9D9),
        ];

        foreach (TransformSpaceTable table in new[] { TransformSpaceTable.Default, TransformSpaceTable.Default.WithAll(TransformSpace.Encoded) })
        {
            foreach ((int baseColor, ColorTransform[] steps, int expected) in vectors)
            {
                AssertHex(expected.ToString("X6", System.Globalization.CultureInfo.InvariantCulture), TransformEngine.Apply(Hex(baseColor), steps, table), baseColor, "palette", 1);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void UnknownKind_LeavesTheColorUnchanged()
    {
        RunningColor color = new(0.1, 0.5, 0.9, 0.7);
        Assert.AreEqual(color, TransformEngine.Apply(color, new ColorTransform((ColorTransformKind)99, 50_000)));
    }

    // ---- the space table -------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-176")]
    public void SpaceTable_DefaultIsLinearForTheThirteenConfigurableKinds()
    {
        TransformSpaceTable table = TransformSpaceTable.Default;
        ColorTransformKind[] configurable =
        [
            ColorTransformKind.Tint,
            ColorTransformKind.Shade,
            ColorTransformKind.Inverse,
            ColorTransformKind.Gray,
            ColorTransformKind.Red,
            ColorTransformKind.RedOffset,
            ColorTransformKind.RedModulation,
            ColorTransformKind.Green,
            ColorTransformKind.GreenOffset,
            ColorTransformKind.GreenModulation,
            ColorTransformKind.Blue,
            ColorTransformKind.BlueOffset,
            ColorTransformKind.BlueModulation,
        ];

        foreach (ColorTransformKind kind in Enum.GetValues<ColorTransformKind>())
        {
            bool expected = configurable.Contains(kind);
            Assert.AreEqual(expected, TransformSpaceTable.IsConfigurable(kind), $"{kind}");
            Assert.AreEqual(expected ? TransformSpace.Linear : TransformSpace.Encoded, table.GetSpace(kind), $"{kind}");
        }

        Assert.AreEqual(TransformSpace.Encoded, table.GetSpace((ColorTransformKind)99));
    }

    [TestMethod]
    [Requirement("FR-CORE-176")]
    public void SpaceTable_With_ChangesOneKindOnlyAndLeavesTheOriginalAlone()
    {
        TransformSpaceTable encodedTint = TransformSpaceTable.Default.With(ColorTransformKind.Tint, TransformSpace.Encoded);
        Assert.AreEqual(TransformSpace.Encoded, encodedTint.GetSpace(ColorTransformKind.Tint));
        Assert.AreEqual(TransformSpace.Linear, encodedTint.GetSpace(ColorTransformKind.Shade));
        Assert.AreEqual(TransformSpace.Linear, TransformSpaceTable.Default.GetSpace(ColorTransformKind.Tint));

        TransformSpaceTable allEncoded = TransformSpaceTable.Default.WithAll(TransformSpace.Encoded);
        Assert.AreEqual(TransformSpace.Encoded, allEncoded.GetSpace(ColorTransformKind.Gray));
        Assert.AreEqual(TransformSpace.Encoded, allEncoded.GetSpace(ColorTransformKind.BlueOffset));
        Assert.AreEqual(TransformSpace.Linear, allEncoded.WithAll(TransformSpace.Linear).GetSpace(ColorTransformKind.Red));

        foreach (ColorTransformKind fixedKind in new[] { ColorTransformKind.Complement, ColorTransformKind.Gamma, ColorTransformKind.InverseGamma, ColorTransformKind.Alpha, ColorTransformKind.Hue, ColorTransformKind.LuminanceModulation })
        {
            Assert.ThrowsExactly<ArgumentException>(() => TransformSpaceTable.Default.With(fixedKind, TransformSpace.Linear));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-176")]
    public void SpaceTable_Switch_ChangesTheResultsAsExpected()
    {
        TransformSpaceTable encoded = TransformSpaceTable.Default.WithAll(TransformSpace.Encoded);

        // Encoded: tint is the mix with white on the encoded components, shade the mix with black.
        AssertColor(TransformEngine.Apply(Rgb(0, 0, 0), Tint(50), encoded), 0.5, 0.5, 0.5);
        AssertColor(TransformEngine.Apply(Rgb(255, 255, 255), Shade(50), encoded), 0.5, 0.5, 0.5);
        Assert.AreEqual(0.7353569830524, Run(Rgb(0, 0, 0), Tint(50)).R, Tolerance);

        // inv is 1 - c on the encoded component; gray weights the encoded components.
        AssertColor(TransformEngine.Apply(new RunningColor(0.25, 0.5, 1.0, 1.0), ColorTransform.Inverse(), encoded), 0.75, 0.5, 0.0);
        RunningColor gray = TransformEngine.Apply(new RunningColor(1.0, 0.0, 0.0, 1.0), ColorTransform.Gray(), encoded);
        AssertColor(gray, 0.2126, 0.2126, 0.2126);
        Assert.AreNotEqual(0.2126, Run(Rgb(255, 0, 0), ColorTransform.Gray()).R, 0.1);

        // The red family adds the value to the encoded component.
        RunningColor redOff = TransformEngine.Apply(Rgb(0, 0, 0), new ColorTransform(ColorTransformKind.RedOffset, 50_000), encoded);
        Assert.AreEqual(0.5, redOff.R);
        Assert.AreEqual(0.0, redOff.G);

        // A switch of one kind leaves the others in linear light.
        TransformSpaceTable onlyTint = TransformSpaceTable.Default.With(ColorTransformKind.Tint, TransformSpace.Encoded);
        Assert.AreEqual(0.5, TransformEngine.Apply(Rgb(0, 0, 0), Tint(50), onlyTint).R);
        Assert.AreEqual(0.7353569830524, TransformEngine.Apply(Rgb(255, 255, 255), Shade(50), onlyTint).R, Tolerance);

        // comp, gamma and invGamma ignore the table.
        foreach (ColorTransform transform in new[] { ColorTransform.Complement(), ColorTransform.Gamma(), ColorTransform.InverseGamma() })
        {
            RunningColor start = Hex(0x4472C4);
            Assert.AreEqual(TransformEngine.Apply(start, transform), TransformEngine.Apply(start, transform, encoded), $"{transform.Kind}");
        }

        // Both tables agree with the decimal reference of their own space.
        AssertKindWithTable(ColorTransformKind.Tint, s_ratioValues, encoded, TransformSpace.Encoded);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static ColorTransform Tint(int percent)
    {
        return new ColorTransform(ColorTransformKind.Tint, percent * 1000);
    }

    private static ColorTransform Shade(int percent)
    {
        return new ColorTransform(ColorTransformKind.Shade, percent * 1000);
    }

    private static IEnumerable<ColorTransform> AllRgbTransforms()
    {
        foreach (ColorTransformKind kind in Enum.GetValues<ColorTransformKind>().Where(RgbTransforms.IsRgbKind))
        {
            yield return new ColorTransform(kind, 40_000);
        }
    }

    private static RunningColor Rgb(int r, int g, int b)
    {
        return RunningColor.FromRgb24(new Rgb24((byte)r, (byte)g, (byte)b));
    }

    private static RunningColor Hex(int rgb)
    {
        return Rgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
    }

    private static RunningColor Run(RunningColor color, params ColorTransform[] transforms)
    {
        return TransformEngine.Apply(color, transforms);
    }

    private static void AssertColor(RunningColor actual, double r, double g, double b)
    {
        Assert.AreEqual(r, actual.R, Tolerance, "R");
        Assert.AreEqual(g, actual.G, Tolerance, "G");
        Assert.AreEqual(b, actual.B, Tolerance, "B");
        Assert.AreEqual(1.0, actual.A, "A");
    }

    private static void AssertSame(RunningColor expected, RunningColor actual, double tolerance)
    {
        Assert.AreEqual(expected.R, actual.R, tolerance, "R");
        Assert.AreEqual(expected.G, actual.G, tolerance, "G");
        Assert.AreEqual(expected.B, actual.B, tolerance, "B");
        Assert.AreEqual(expected.A, actual.A, "A");
    }

    private static void AssertHex(string expected, RunningColor actual, int baseColor, string what, int slack = 0)
    {
        int value = Convert.ToInt32(expected, 16);
        var quantized = actual.ToRgba32();
        string message = $"{what} of {baseColor:X6}: expected {expected}, got {quantized.R:X2}{quantized.G:X2}{quantized.B:X2}";
        Assert.IsTrue(Math.Abs(((value >> 16) & 0xFF) - quantized.R) <= slack, message);
        Assert.IsTrue(Math.Abs(((value >> 8) & 0xFF) - quantized.G) <= slack, message);
        Assert.IsTrue(Math.Abs((value & 0xFF) - quantized.B) <= slack, message);
    }

    private static void AssertKind(ColorTransformKind kind, int[] values)
    {
        AssertKindWithTable(kind, values, TransformSpaceTable.Default, TransformSpace.Linear);
        AssertKindWithTable(kind, values, TransformSpaceTable.Default.WithAll(TransformSpace.Encoded), TransformSpace.Encoded);
    }

    private static void AssertKindWithTable(ColorTransformKind kind, int[] values, TransformSpaceTable table, TransformSpace space)
    {
        Assert.IsTrue(values.Length >= 1);
        Assert.IsTrue(s_bases.Length >= 12);
        int count = 0;
        foreach ((int r, int g, int b) in s_bases)
        {
            foreach (int units in values)
            {
                RunningColor start = Rgb(r, g, b);
                RunningColor actual = TransformEngine.Apply(start, new ColorTransform(kind, units), table);
                (decimal R, decimal G, decimal B) expected = Reference(r, g, b, kind, units, space);
                string where = $"{kind} {units} in {space} on ({r}, {g}, {b})";
                Assert.AreEqual((double)expected.R, actual.R, Tolerance, "R, " + where);
                Assert.AreEqual((double)expected.G, actual.G, Tolerance, "G, " + where);
                Assert.AreEqual((double)expected.B, actual.B, Tolerance, "B, " + where);
                Assert.AreEqual(1.0, actual.A);
                count++;
            }
        }

        Assert.IsTrue(count >= 12 * values.Length);
    }

    // The independent reference: the formulas of spec 04 sections 6.5 and 6.8 in decimal arithmetic, starting from 8-bit integers.
    private static (decimal R, decimal G, decimal B) Reference(int r, int g, int b, ColorTransformKind kind, int units, TransformSpace space)
    {
        decimal v = units / 100_000m;
        decimal[] c = [r / 255m, g / 255m, b / 255m];
        switch (kind)
        {
            case ColorTransformKind.Complement:
                decimal max = Math.Max(c[0], Math.Max(c[1], c[2]));
                decimal min = Math.Min(c[0], Math.Min(c[1], c[2]));
                return (Clamp(max + min - c[0]), Clamp(max + min - c[1]), Clamp(max + min - c[2]));
            case ColorTransformKind.Gamma:
                return (DecimalSrgbReference.Encode(c[0]), DecimalSrgbReference.Encode(c[1]), DecimalSrgbReference.Encode(c[2]));
            case ColorTransformKind.InverseGamma:
                return (DecimalSrgbReference.Decode(c[0]), DecimalSrgbReference.Decode(c[1]), DecimalSrgbReference.Decode(c[2]));
            case ColorTransformKind.Gray:
                decimal[] w = space == TransformSpace.Linear ? new[] { Lin(c[0]), Lin(c[1]), Lin(c[2]) } : c;
                decimal y = Clamp((0.2126m * w[0]) + (0.7152m * w[1]) + (0.0722m * w[2]));
                decimal gray = Out(y, space);
                return (gray, gray, gray);
            default:
                break;
        }

        decimal[] working = space == TransformSpace.Linear ? new[] { Lin(c[0]), Lin(c[1]), Lin(c[2]) } : c;
        decimal[] result = [working[0], working[1], working[2]];
        switch (kind)
        {
            case ColorTransformKind.Tint:
                for (int i = 0; i < 3; i++)
                {
                    result[i] = 1m - ((1m - working[i]) * v);
                }

                break;
            case ColorTransformKind.Shade:
                for (int i = 0; i < 3; i++)
                {
                    result[i] = working[i] * v;
                }

                break;
            case ColorTransformKind.Inverse:
                for (int i = 0; i < 3; i++)
                {
                    result[i] = 1m - working[i];
                }

                break;
            case ColorTransformKind.Red:
                result[0] = v;
                break;
            case ColorTransformKind.RedOffset:
                result[0] = working[0] + v;
                break;
            case ColorTransformKind.RedModulation:
                result[0] = working[0] * v;
                break;
            case ColorTransformKind.Green:
                result[1] = v;
                break;
            case ColorTransformKind.GreenOffset:
                result[1] = working[1] + v;
                break;
            case ColorTransformKind.GreenModulation:
                result[1] = working[1] * v;
                break;
            case ColorTransformKind.Blue:
                result[2] = v;
                break;
            case ColorTransformKind.BlueOffset:
                result[2] = working[2] + v;
                break;
            case ColorTransformKind.BlueModulation:
                result[2] = working[2] * v;
                break;
            default:
                throw new InvalidOperationException("Not an RGB kind: " + kind);
        }

        // Components a step does not touch are passed on as they came in; the touched ones are clamped and leave the working space.
        bool touchesAll = kind is ColorTransformKind.Tint or ColorTransformKind.Shade or ColorTransformKind.Inverse;
        for (int i = 0; i < 3; i++)
        {
            bool touched = touchesAll || (i == 0 && kind is >= ColorTransformKind.Red and <= ColorTransformKind.RedModulation)
                || (i == 1 && kind is >= ColorTransformKind.Green and <= ColorTransformKind.GreenModulation)
                || (i == 2 && kind is >= ColorTransformKind.Blue and <= ColorTransformKind.BlueModulation);
            result[i] = touched ? Out(Clamp(result[i]), space) : c[i];
        }

        return (result[0], result[1], result[2]);
    }

    private static decimal Lin(decimal encoded)
    {
        return DecimalSrgbReference.Decode(encoded);
    }

    private static decimal Out(decimal value, TransformSpace space)
    {
        return space == TransformSpace.Linear ? DecimalSrgbReference.Encode(value) : value;
    }

    private static decimal Clamp(decimal value)
    {
        return Math.Clamp(value, 0m, 1m);
    }
}
