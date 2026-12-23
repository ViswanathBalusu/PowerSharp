// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Colors.Transforms;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// The transform engine for the alpha, hue, saturation and luminance families (T04.03.06, spec 04 section 6.8,
/// FR-CORE-163, FR-CORE-168 to FR-CORE-170, FR-CORE-174, FR-CORE-175). The expected values come from three independent
/// sources: a <see cref="decimal"/> implementation of the section 6.7 and 6.8 formulas on 8-bit integers (28 digits instead of
/// the 15 of the engine), vectors worked out by hand from the formulas, and the palette table of section 6.10.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HslTransformTests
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

    // Values in units of 1/100,000 for the setting transforms (sat, lum) and the stored out-of-schema values.
    private static readonly int[] s_setValues = [0, 25_000, 50_000, 75_000, 100_000, 12_345, 33_333, 87_654, -20_000, 150_000];

    // Values for the offsetting transforms (satOff, lumOff).
    private static readonly int[] s_offsetValues = [-100_000, -50_000, -25_000, -1, 1, 10_000, 25_000, 50_000, 80_000, 200_000];

    // Values for the multiplying transforms (satMod, lumMod, hueMod).
    private static readonly int[] s_modValues = [0, 10_000, 20_000, 50_000, 75_000, 100_000, 120_000, 150_000, 250_000, 333_333];

    // Hue values in units of 1/60,000 degree: 0, 90, 180, 270, 1, 359.99998, 45.5, 120, 217.123 and 300 degrees.
    private static readonly int[] s_hueValues = [0, 5_400_000, 10_800_000, 16_200_000, 60_000, 21_599_999, 2_730_000, 7_200_000, 13_027_380, 18_000_000];

    // Hue offsets: zero, +120, -90, a full turn, a turn and a bit, one unit, +50, +180, -600 and a huge value.
    private static readonly int[] s_hueOffsets = [0, 7_200_000, -5_400_000, 21_600_000, 22_600_000, -1, 3_000_000, 10_800_000, -36_000_000, 123_456_789];

    // ---- the palette vectors of spec 04 section 6.10 -------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-175")]
    public void Palette_AllFourteenVectors_AreWithinOnePerChannel()
    {
        (int Base, (ColorTransformKind Kind, int Units)[] Steps, int Expected)[] vectors =
        [
            (0x4472C4, [LumMod(20), LumOff(80)], 0xDAE3F3),
            (0x4472C4, [LumMod(40), LumOff(60)], 0xB4C7E7),
            (0x4472C4, [LumMod(60), LumOff(40)], 0x8FAADC),
            (0x4472C4, [LumMod(75)], 0x2F5597),
            (0x4472C4, [LumMod(50)], 0x203864),
            (0x000000, [LumMod(95), LumOff(5)], 0x0D0D0D),
            (0x000000, [LumMod(85), LumOff(15)], 0x262626),
            (0x000000, [LumMod(75), LumOff(25)], 0x404040),
            (0x000000, [LumMod(50), LumOff(50)], 0x7F7F7F),
            (0xFFFFFF, [LumMod(95)], 0xF2F2F2),
            (0xFFFFFF, [LumMod(85)], 0xD9D9D9),
            (0xFFFFFF, [LumMod(75)], 0xBFBFBF),
            (0xFFFFFF, [LumMod(65)], 0xA6A6A6),
            (0xFFFFFF, [LumMod(50)], 0x7F7F7F),
        ];

        Assert.AreEqual(14, vectors.Length);
        foreach ((int baseColor, (ColorTransformKind Kind, int Units)[] steps, int expected) in vectors)
        {
            var actual = Run(FromHex(baseColor), steps.Select(s => new ColorTransform(s.Kind, s.Units)).ToArray()).ToRgba32();
            Assert.AreEqual((byte)255, actual.A);
            AssertNear((byte)(expected >> 16), actual.R, baseColor, expected, "R");
            AssertNear((byte)(expected >> 8), actual.G, baseColor, expected, "G");
            AssertNear((byte)expected, actual.B, baseColor, expected, "B");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-175")]
    public void Palette_ExactHalves_FollowTheTieRuleAwayFromZero()
    {
        // 0.5 x 255 = 127.5 exactly: the quantizer rounds the tie up, so both gray vectors give 0x80 (inside the 7F or 80 of the table).
        Assert.AreEqual(new Rgba32(0x80, 0x80, 0x80, 255), Run(FromHex(0x000000), Make(LumMod(50), LumOff(50))).ToRgba32());
        Assert.AreEqual(new Rgba32(0x80, 0x80, 0x80, 255), Run(FromHex(0xFFFFFF), Make(LumMod(50))).ToRgba32());
    }

    [TestMethod]
    [Requirement("FR-CORE-175")]
    [Requirement("FR-CORE-163")]
    public void Palette_ApplicationOrderMatters()
    {
        // lumMod 20 then lumOff 80 is the palette entry; the reverse order clamps the lightness to 1 first and then scales it to 0.2.
        RunningColor palette = Run(FromHex(0x4472C4), Make(LumMod(20), LumOff(80)));
        RunningColor reversed = Run(FromHex(0x4472C4), Make(LumOff(80), LumMod(20)));
        Assert.AreNotEqual(palette, reversed);
        reversed.ToHsl(out _, out _, out double lightness);
        Assert.AreEqual(0.2, lightness, Tolerance);
        palette.ToHsl(out _, out _, out lightness);
        Assert.AreEqual((0.2 * (264.0 / 510.0)) + 0.8, lightness, Tolerance);
    }

    // ---- hand-derived vectors --------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-169")]
    [Requirement("FR-CORE-170")]
    public void HandDerived_ExactComponents()
    {
        double third = 1.0 / 255.0;

        // Red has H 0, S 1, L 0.5.
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.Saturation, 50_000))), 0.75, 0.25, 0.25);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.SaturationModulation, 50_000))), 0.75, 0.25, 0.25);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.SaturationOffset, -50_000))), 0.75, 0.25, 0.25);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.Luminance, 25_000))), 0.5, 0, 0);
        AssertColor(Run(FromHex(0xFF0000), Make(LumOff(25))), 1, 0.5, 0.5);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.HueOffset, 7_200_000))), 0, 1, 0);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.HueOffset, -5_400_000))), 0.5, 0, 1);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.Hue, 14_400_000))), 0, 0, 1);

        // Blue has H 240; yellow has H 60.
        AssertColor(Run(FromHex(0x0000FF), Make(new ColorTransform(ColorTransformKind.Hue, 3_600_000))), 1, 1, 0);
        AssertColor(Run(FromHex(0xFFFF00), Make(new ColorTransform(ColorTransformKind.HueModulation, 50_000))), 1, 0.5, 0);

        // Lightness of the extremes.
        AssertColor(Run(FromHex(0xFFFFFF), Make(LumMod(50))), 0.5, 0.5, 0.5);
        AssertColor(Run(FromHex(0x000000), Make(LumOff(50))), 0.5, 0.5, 0.5);
        AssertColor(Run(FromHex(0xFFFFFF), Make(LumOff(-50))), 0.5, 0.5, 0.5);
        AssertColor(Run(FromHex(0x000000), Make(LumMod(200))), 0, 0, 0);

        // Gray 128 has L = 128 / 255 and, being achromatic, H 0 and S 0: raising S gives a red whose p is 2L - 1 = 1 / 255, without blue.
        AssertColor(Run(FromHex(0x808080), Make(new ColorTransform(ColorTransformKind.SaturationOffset, 100_000))), 1, third, 0);
        AssertColor(Run(FromHex(0x808080), Make(new ColorTransform(ColorTransformKind.Saturation, 100_000))), 1, third, 0);
    }

    // ---- reference vectors per kind (decimal arithmetic) -----------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-169")]
    public void Hue_MatchesReference()
    {
        AssertKind(ColorTransformKind.Hue, s_hueValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-169")]
    public void HueOffset_MatchesReference()
    {
        AssertKind(ColorTransformKind.HueOffset, s_hueOffsets);
    }

    [TestMethod]
    [Requirement("FR-CORE-169")]
    public void HueModulation_MatchesReference()
    {
        AssertKind(ColorTransformKind.HueModulation, [0, 50_000, 100_000, 150_000, 200_000, 33_333, 250_000, 1_000_000, 10_000, 99_999]);
    }

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void Saturation_MatchesReference()
    {
        AssertKind(ColorTransformKind.Saturation, s_setValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void SaturationOffset_MatchesReference()
    {
        AssertKind(ColorTransformKind.SaturationOffset, s_offsetValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void SaturationModulation_MatchesReference()
    {
        AssertKind(ColorTransformKind.SaturationModulation, s_modValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void Luminance_MatchesReference()
    {
        AssertKind(ColorTransformKind.Luminance, s_setValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void LuminanceOffset_MatchesReference()
    {
        AssertKind(ColorTransformKind.LuminanceOffset, s_offsetValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void LuminanceModulation_MatchesReference()
    {
        AssertKind(ColorTransformKind.LuminanceModulation, s_modValues);
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    [Requirement("FR-CORE-173")]
    public void Chains_MatchReference()
    {
        (ColorTransformKind Kind, int Units)[][] chains =
        [
            [LumMod(20), LumOff(80)],
            [(ColorTransformKind.HueOffset, 3_000_000), (ColorTransformKind.SaturationModulation, 50_000), LumOff(10)],
            [(ColorTransformKind.Saturation, 40_000), (ColorTransformKind.Luminance, 60_000), (ColorTransformKind.Hue, 7_200_000)],
            [(ColorTransformKind.HueModulation, 200_000), (ColorTransformKind.HueOffset, -7_200_000), LumOff(-10), (ColorTransformKind.SaturationOffset, 15_000)],
            [LumOff(30), LumOff(30), LumOff(30), LumOff(30)],
            [LumMod(50), LumMod(50), LumMod(50)],
        ];

        foreach ((int r, int g, int b) in s_bases)
        {
            foreach ((ColorTransformKind Kind, int Units)[] chain in chains)
            {
                RunningColor actual = Run(RunningColor.FromRgb24(new Rgb24((byte)r, (byte)g, (byte)b)), chain.Select(s => new ColorTransform(s.Kind, s.Units)).ToArray());
                (decimal R, decimal G, decimal B) expected = Reference(r, g, b, chain);
                AssertComponents(expected, actual, $"base ({r}, {g}, {b}), chain of {chain.Length}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    [Requirement("FR-CORE-173")]
    public void ConsecutiveHslSteps_AreTheStepsOneByOne()
    {
        ColorTransform[] list =
        [
            new(ColorTransformKind.HueOffset, 3_000_000),
            new(ColorTransformKind.AlphaModulation, 50_000),
            new(ColorTransformKind.SaturationModulation, 80_000),
            new(ColorTransformKind.LuminanceModulation, 90_000),
            new(ColorTransformKind.LuminanceOffset, 5_000),
        ];

        foreach ((int r, int g, int b) in s_bases.Where(c => c.R != c.G || c.G != c.B))
        {
            var start = RunningColor.FromRgb24(new Rgb24((byte)r, (byte)g, (byte)b));
            RunningColor once = Run(start, list);
            RunningColor stepwise = start;
            foreach (ColorTransform transform in list)
            {
                stepwise = TransformEngine.Apply(stepwise, transform);
            }

            AssertComponents((once.R, once.G, once.B), stepwise, $"base ({r}, {g}, {b})", 1e-9);
            Assert.AreEqual(once.A, stepwise.A, Tolerance);
        }
    }

    // ---- achromatic colors (FR-CORE-174) ---------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-174")]
    public void Achromatic_HueTransforms_LeaveTheColorUnchanged()
    {
        foreach (int level in new[] { 0, 1, 64, 127, 128, 200, 254, 255 })
        {
            var gray = RunningColor.FromRgb24(new Rgb24((byte)level, (byte)level, (byte)level));
            foreach (int units in s_hueValues)
            {
                Assert.AreEqual(gray, Run(gray, Make(new ColorTransform(ColorTransformKind.Hue, units))), $"hue {units}, level {level}");
            }

            foreach (int units in s_hueOffsets)
            {
                Assert.AreEqual(gray, Run(gray, Make(new ColorTransform(ColorTransformKind.HueOffset, units))), $"hueOff {units}, level {level}");
            }

            foreach (int units in s_modValues)
            {
                Assert.AreEqual(gray, Run(gray, Make(new ColorTransform(ColorTransformKind.HueModulation, units))), $"hueMod {units}, level {level}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-174")]
    public void Achromatic_ConvertsToHueZeroAndSaturationZero()
    {
        RunningColor.FromRgb24(new Rgb24(0x80, 0x80, 0x80)).ToHsl(out double hue, out double saturation, out double lightness);
        Assert.AreEqual(0.0, hue);
        Assert.AreEqual(0.0, saturation);
        Assert.AreEqual(128.0 / 255.0, lightness, Tolerance);

        // Luminance transforms leave a gray gray. What a saturation does to it was measured in PowerPoint 16.0 build 20625: red as from hue 0, and no blue.
        Assert.AreEqual(new Rgba32(0x40, 0x40, 0x40, 255), Run(FromHex(0x808080), Make(LumMod(50))).ToRgba32());
        Assert.AreEqual(new Rgba32(239, 145, 0, 255), Run(FromHex(0xC0C0C0), Make(new ColorTransform(ColorTransformKind.Saturation, 75_000))).ToRgba32());
        Assert.AreEqual(new Rgba32(32, 96, 224, 255), Run(FromHex(0x404040), Make(new ColorTransform(ColorTransformKind.SaturationOffset, -50_000))).ToRgba32());
    }

    // Measured in PowerPoint 16.0 build 20625 on solid fills. Its value for the exact half of the last row is 127.
    [TestMethod]
    [Requirement("FR-CORE-163")]
    [Requirement("FR-CORE-170")]
    [DataRow(0xFFC000, new[] { 110 }, new int[0], 255, 198, 0, DisplayName = "satMod 110%")]
    [DataRow(0xFFC000, new[] { 200 }, new int[0], 255, 255, 0, DisplayName = "satMod 200%")]
    [DataRow(0x7F3010, new[] { 300 }, new int[0], 238, 1, 0, DisplayName = "satMod 300%")]
    [DataRow(0xFFC000, new[] { 200, 50 }, new int[0], 191, 191, 64, DisplayName = "satMod 200%, satMod 50%")]
    [DataRow(0xFFC000, new[] { 150 }, new[] { 75 }, 191, 168, 0, DisplayName = "satMod 150%, lumMod 75%")]
    [DataRow(0xFFFF00, new int[0], new[] { 200, 50 }, 128, 128, 128, DisplayName = "lumMod 200%, lumMod 50%")]
    public void Saturation_IsNotClamped_AndEachStepEndsInRgb(int color, int[] saturations, int[] luminances, int red, int green, int blue)
    {
        ColorTransform[] steps =
        [
            .. saturations.Select(static percent => new ColorTransform(ColorTransformKind.SaturationModulation, percent * 1000)),
            .. luminances.Select(static percent => new ColorTransform(ColorTransformKind.LuminanceModulation, percent * 1000)),
        ];

        var actual = Run(FromHex(color), steps).ToRgba32();

        Assert.AreEqual(red, actual.R, 1);
        Assert.AreEqual(green, actual.G, 1);
        Assert.AreEqual(blue, actual.B, 1);
    }

    [TestMethod]
    [Requirement("FR-CORE-174")]
    [Requirement("FR-CORE-163")]
    public void Achromatic_HueThenSaturation_DoesNotKeepTheHue()
    {
        // Each step ends in RGB, and a gray has no hue there: the saturation step starts from the gray as if there had been no hue step.
        double p = 1.0 / 255.0;
        RunningColor chained = Run(FromHex(0x808080), Make(new ColorTransform(ColorTransformKind.Hue, 7_200_000), new ColorTransform(ColorTransformKind.SaturationOffset, 100_000)));
        AssertColor(chained, 1, p, 0);

        // With an alpha step in between nothing changes.
        RunningColor withAlpha = Run(FromHex(0x808080), Make(new ColorTransform(ColorTransformKind.Hue, 7_200_000), new ColorTransform(ColorTransformKind.AlphaModulation, 50_000), new ColorTransform(ColorTransformKind.SaturationOffset, 100_000)));
        Assert.AreEqual(1.0, withAlpha.R, Tolerance);
        Assert.AreEqual(p, withAlpha.G, Tolerance);
        Assert.AreEqual(0.0, withAlpha.B, Tolerance);
        Assert.AreEqual(0.5, withAlpha.A, Tolerance);
    }

    // ---- clamping and normalization --------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-170")]
    public void Clamping_AtZeroAndOne()
    {
        // lumOff +100% and -100% reach white and black from any color; satMod 0 leaves the gray of the same lightness.
        Assert.AreEqual(new Rgba32(255, 255, 255, 255), Run(FromHex(0x4472C4), Make(LumOff(100))).ToRgba32());
        Assert.AreEqual(new Rgba32(255, 255, 255, 255), Run(FromHex(0x4472C4), Make(LumOff(200))).ToRgba32());
        Assert.AreEqual(new Rgba32(0, 0, 0, 255), Run(FromHex(0x4472C4), Make(LumOff(-100))).ToRgba32());
        Assert.AreEqual(new Rgba32(0, 0, 0, 255), Run(FromHex(0x4472C4), Make(new ColorTransform(ColorTransformKind.Luminance, -30_000))).ToRgba32());

        double lightness = 264.0 / 510.0;
        AssertColor(Run(FromHex(0x4472C4), Make(new ColorTransform(ColorTransformKind.SaturationModulation, 0))), lightness, lightness, lightness);

        // Clamping happens after every step: lumOff 80% saturates at 1 before lumMod 20% scales it.
        Run(FromHex(0x4472C4), Make(LumOff(80), LumMod(20))).ToHsl(out _, out _, out double afterwards);
        Assert.AreEqual(0.2, afterwards, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-CORE-169")]
    public void NormalizeHue_ProducesTheHalfOpenInterval()
    {
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(0.0));
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(360.0));
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(-360.0));
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(720.0));
        Assert.AreEqual(0.5, HslTransforms.NormalizeHue(720.5));
        Assert.AreEqual(270.0, HslTransforms.NormalizeHue(-90.0));
        Assert.AreEqual(90.0, HslTransforms.NormalizeHue(-270.0));
        Assert.AreEqual(359.0, HslTransforms.NormalizeHue(359.0));
        Assert.AreEqual(359.99, HslTransforms.NormalizeHue(359.99), Tolerance);
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(-1e-20), "-1e-20 + 360 rounds to 360, which is outside the interval");
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(double.NaN));
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(double.PositiveInfinity));
        Assert.AreEqual(0.0, HslTransforms.NormalizeHue(double.NegativeInfinity));
        for (double degrees = -1000.0; degrees <= 1000.0; degrees += 7.3)
        {
            double hue = HslTransforms.NormalizeHue(degrees);
            Assert.IsTrue(hue >= 0.0 && hue < 360.0, $"{degrees} -> {hue}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-169")]
    public void HueWraps_RedMovesAroundTheWheel()
    {
        // Seven times 60 degrees is one turn and 60 degrees; red + 420 is yellow, red - 420 is magenta.
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.HueOffset, 25_200_000))), 1, 1, 0);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.HueOffset, -25_200_000))), 1, 0, 1);
        AssertColor(Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.HueOffset, 21_600_000))), 1, 0, 0);

        // Hue 359.99998 degrees is a hair below red: no channel moves more than 1e-6.
        RunningColor nearRed = Run(FromHex(0xFF0000), Make(new ColorTransform(ColorTransformKind.Hue, 21_599_999)));
        Assert.AreEqual(1.0, nearRed.R, 1e-6);
        Assert.AreEqual(0.0, nearRed.G, 1e-6);
        Assert.AreEqual(0.0, nearRed.B, 1e-6);
    }

    [TestMethod]
    [Requirement("FR-CORE-169")]
    [Requirement("FR-CORE-170")]
    [Requirement("FR-CORE-168")]
    public void StoredOutOfSchemaValues_AreClampedWhenUsed()
    {
        // The record constructor stores any value (SR-CORE-026); the engine clamps when the step is applied.
        Assert.AreEqual(1.0, Run(Rgba(0.5), Make(new ColorTransform(ColorTransformKind.Alpha, 250_000))).A);
        Assert.AreEqual(0.0, Run(Rgba(0.5), Make(new ColorTransform(ColorTransformKind.Alpha, -250_000))).A);
        Assert.AreEqual(0.0, Run(Rgba(0.5), Make(new ColorTransform(ColorTransformKind.AlphaModulation, -50_000))).A);
        Assert.AreEqual(1.0, Run(Rgba(0.5), Make(new ColorTransform(ColorTransformKind.AlphaOffset, int.MaxValue))).A);

        // Hue 400 degrees is 40 degrees; hueMod of a negative value normalizes into the interval.
        RunningColor red = FromHex(0xFF0000);
        Assert.AreEqual(Run(red, Make(new ColorTransform(ColorTransformKind.Hue, 40 * 60_000))), Run(red, Make(new ColorTransform(ColorTransformKind.Hue, 400 * 60_000))));
        Assert.AreEqual(Run(FromHex(0xFFFF00), Make(new ColorTransform(ColorTransformKind.HueModulation, -50_000))), Run(FromHex(0xFFFF00), Make(new ColorTransform(ColorTransformKind.Hue, 330 * 60_000))));
    }

    // ---- alpha -----------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-168")]
    public void Alpha_SetOffsetAndModulate_MatchHandDerivedValues()
    {
        (double Start, ColorTransformKind Kind, int Units, double Expected)[] vectors =
        [
            (1.0, ColorTransformKind.Alpha, 0, 0.0),
            (1.0, ColorTransformKind.Alpha, 50_000, 0.5),
            (0.3, ColorTransformKind.Alpha, 100_000, 1.0),
            (0.3, ColorTransformKind.Alpha, 25_000, 0.25),
            (1.0, ColorTransformKind.AlphaOffset, -25_000, 0.75),
            (0.5, ColorTransformKind.AlphaOffset, 25_000, 0.75),
            (0.5, ColorTransformKind.AlphaOffset, 80_000, 1.0),
            (0.5, ColorTransformKind.AlphaOffset, -80_000, 0.0),
            (0.5, ColorTransformKind.AlphaOffset, 0, 0.5),
            (1.0, ColorTransformKind.AlphaModulation, 50_000, 0.5),
            (0.5, ColorTransformKind.AlphaModulation, 50_000, 0.25),
            (0.5, ColorTransformKind.AlphaModulation, 300_000, 1.0),
            (0.8, ColorTransformKind.AlphaModulation, 0, 0.0),
            (0.8, ColorTransformKind.AlphaModulation, 100_000, 0.8),
            (0.2, ColorTransformKind.AlphaModulation, 150_000, 0.3),
        ];

        foreach ((double start, ColorTransformKind kind, int units, double expected) in vectors)
        {
            Assert.AreEqual(expected, Run(Rgba(start), Make(new ColorTransform(kind, units))).A, Tolerance, $"{kind} {units} from {start}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-168")]
    [Requirement("FR-CORE-163")]
    public void Alpha_ClampsAfterEachStep_SoOrderMatters()
    {
        // alphaMod 50% then alphaOff 20%: 1 -> 0.5 -> 0.7. Reversed: 1 -> 1.2 clamped to 1 -> 0.5.
        Assert.AreEqual(0.7, Run(Rgba(1.0), Make(new ColorTransform(ColorTransformKind.AlphaModulation, 50_000), new ColorTransform(ColorTransformKind.AlphaOffset, 20_000))).A, Tolerance);
        Assert.AreEqual(0.5, Run(Rgba(1.0), Make(new ColorTransform(ColorTransformKind.AlphaOffset, 20_000), new ColorTransform(ColorTransformKind.AlphaModulation, 50_000))).A, Tolerance);

        // alpha sets, whatever came before.
        Assert.AreEqual(0.25, Run(Rgba(1.0), Make(new ColorTransform(ColorTransformKind.AlphaModulation, 50_000), new ColorTransform(ColorTransformKind.Alpha, 25_000))).A, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-CORE-168")]
    [Requirement("FR-CORE-163")]
    public void Alpha_AndColorTransforms_AreIndependent()
    {
        RunningColor start = FromHex(0xED7D31);
        ColorTransform[] colorSteps = [new(ColorTransformKind.HueOffset, 3_000_000), new(ColorTransformKind.LuminanceModulation, 80_000)];
        ColorTransform[] withAlpha =
        [
            new(ColorTransformKind.AlphaModulation, 50_000),
            colorSteps[0],
            new(ColorTransformKind.AlphaOffset, 10_000),
            colorSteps[1],
        ];

        RunningColor colorOnly = Run(start, colorSteps);
        RunningColor both = Run(start, withAlpha);
        Assert.AreEqual(1.0, colorOnly.A);
        Assert.AreEqual(0.6, both.A, Tolerance);
        Assert.AreEqual(colorOnly.R, both.R);
        Assert.AreEqual(colorOnly.G, both.G);
        Assert.AreEqual(colorOnly.B, both.B);
    }

    // ---- engine basics ---------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void EmptyList_ReturnsTheClampedBaseColor()
    {
        var color = new RunningColor(0.25, 0.5, 0.75, 0.125);
        Assert.AreEqual(color, TransformEngine.Apply(color, ReadOnlySpan<ColorTransform>.Empty));
        Assert.AreEqual(new RunningColor(0, 1, 0, 1), TransformEngine.Apply(new RunningColor(-0.25, 1.75, double.NaN, 2.0), ReadOnlySpan<ColorTransform>.Empty));
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void SingleTransformOverload_EqualsTheListOverload()
    {
        RunningColor start = FromHex(0x70AD47);
        var transform = new ColorTransform(ColorTransformKind.LuminanceOffset, 20_000);
        Assert.AreEqual(Run(start, Make(transform)), TransformEngine.Apply(start, transform));
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void UndefinedKind_LeavesTheColorUnchanged()
    {
        RunningColor start = FromHex(0x70AD47);
        Assert.AreEqual(start, Run(start, Make(new ColorTransform((ColorTransformKind)999, 12_345))));
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    public void Results_AreBitIdenticalBetweenRuns()
    {
        ColorTransform[] list =
        [
            new(ColorTransformKind.HueOffset, 1_234_567),
            new(ColorTransformKind.SaturationModulation, 87_654),
            new(ColorTransformKind.LuminanceOffset, 3_333),
            new(ColorTransformKind.AlphaModulation, 77_777),
        ];

        RunningColor first = Run(FromHex(0xFEDCBA), list);
        RunningColor second = Run(FromHex(0xFEDCBA), list);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.R), BitConverter.DoubleToInt64Bits(second.R));
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.G), BitConverter.DoubleToInt64Bits(second.G));
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.B), BitConverter.DoubleToInt64Bits(second.B));
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.A), BitConverter.DoubleToInt64Bits(second.A));
    }

    [TestMethod]
    [Requirement("FR-CORE-163")]
    [Requirement("FR-CORE-173")]
    public void NoQuantizationBetweenSteps()
    {
        // lumMod 50% twice is lumMod 25% to within rounding of the double operations, not within one 8-bit step.
        RunningColor twice = Run(FromHex(0x4472C4), Make(LumMod(50), LumMod(50)));
        RunningColor once = Run(FromHex(0x4472C4), Make(LumMod(25)));
        AssertComponents((once.R, once.G, once.B), twice, "lumMod 50 twice", 1e-12);

        // Ten times lumMod 90% against the closed form 0.9^10 x L.
        ColorTransform[] repeated = Enumerable.Repeat(new ColorTransform(ColorTransformKind.LuminanceModulation, 90_000), 10).ToArray();
        Run(FromHex(0x4472C4), repeated).ToHsl(out _, out _, out double lightness);
        Assert.AreEqual(Math.Pow(0.9, 10) * (264.0 / 510.0), lightness, 1e-12);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static (ColorTransformKind Kind, int Units) LumMod(int percent)
    {
        return (ColorTransformKind.LuminanceModulation, percent * 1000);
    }

    private static (ColorTransformKind Kind, int Units) LumOff(int percent)
    {
        return (ColorTransformKind.LuminanceOffset, percent * 1000);
    }

    private static ColorTransform[] Make(params ColorTransform[] transforms)

    {

        return transforms;

    }

    private static ColorTransform[] Make(params (ColorTransformKind Kind, int Units)[] steps)

    {

        return steps.Select(s => new ColorTransform(s.Kind, s.Units)).ToArray();

    }

    private static RunningColor FromHex(int rgb)

    {

        return RunningColor.FromRgb24(new Rgb24((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    }

    private static RunningColor Rgba(double alpha)

    {

        return new(0.25, 0.5, 0.75, alpha);

    }

    private static RunningColor Run(RunningColor color, ColorTransform[] transforms)

    {

        return TransformEngine.Apply(color, transforms);

    }

    private static void AssertNear(byte expected, byte actual, int baseColor, int expectedHex, string channel)
    {
        Assert.IsTrue(Math.Abs(expected - actual) <= 1, $"{channel} of base {baseColor:X6} expected {expectedHex:X6}: {expected:X2} vs {actual:X2}");
    }

    private static void AssertColor(RunningColor actual, double r, double g, double b)
    {
        Assert.AreEqual(r, actual.R, Tolerance, "R");
        Assert.AreEqual(g, actual.G, Tolerance, "G");
        Assert.AreEqual(b, actual.B, Tolerance, "B");
        Assert.AreEqual(1.0, actual.A, "A");
    }

    private static void AssertComponents((decimal R, decimal G, decimal B) expected, RunningColor actual, string message)
    {
        Assert.AreEqual((double)expected.R, actual.R, Tolerance, "R, " + message);
        Assert.AreEqual((double)expected.G, actual.G, Tolerance, "G, " + message);
        Assert.AreEqual((double)expected.B, actual.B, Tolerance, "B, " + message);
    }

    private static void AssertComponents((double R, double G, double B) expected, RunningColor actual, string message, double tolerance)
    {
        Assert.AreEqual(expected.R, actual.R, tolerance, "R, " + message);
        Assert.AreEqual(expected.G, actual.G, tolerance, "G, " + message);
        Assert.AreEqual(expected.B, actual.B, tolerance, "B, " + message);
    }

    private static void AssertKind(ColorTransformKind kind, int[] values)
    {
        Assert.IsTrue(values.Length >= 10);
        Assert.IsTrue(s_bases.Length >= 12);
        foreach ((int r, int g, int b) in s_bases)
        {
            foreach (int units in values)
            {
                RunningColor actual = TransformEngine.Apply(RunningColor.FromRgb24(new Rgb24((byte)r, (byte)g, (byte)b)), new ColorTransform(kind, units));
                (decimal R, decimal G, decimal B) expected = Reference(r, g, b, [(kind, units)]);
                AssertComponents(expected, actual, $"{kind} {units} on ({r}, {g}, {b})");
                Assert.AreEqual(1.0, actual.A);
            }
        }
    }

    // The independent reference: the formulas of spec 04 sections 6.7 and 6.8 in decimal arithmetic, starting from 8-bit integers.
    private static (decimal R, decimal G, decimal B) Reference(int r, int g, int b, (ColorTransformKind Kind, int Units)[] steps)
    {
        (decimal red, decimal green, decimal blue) = (r / 255m, g / 255m, b / 255m);
        foreach ((ColorTransformKind kind, int units) in steps)
        {
            (decimal h, decimal s, decimal l) = ColorReference.RgbToHsl(red, green, blue);
            bool isGray = s == 0m;
            decimal ratio = units / 100_000m;
            decimal degrees = units / 60_000m;
            switch (kind)
            {
                case ColorTransformKind.Hue:
                    h = degrees;
                    break;
                case ColorTransformKind.HueOffset:
                    h += degrees;
                    break;
                case ColorTransformKind.HueModulation:
                    h *= ratio;
                    break;
                case ColorTransformKind.Saturation:
                    s = ratio;
                    break;
                case ColorTransformKind.SaturationOffset:
                    s += ratio;
                    break;
                case ColorTransformKind.SaturationModulation:
                    s *= ratio;
                    break;
                case ColorTransformKind.Luminance:
                    l = ratio;
                    break;
                case ColorTransformKind.LuminanceOffset:
                    l += ratio;
                    break;
                case ColorTransformKind.LuminanceModulation:
                    l *= ratio;
                    break;
                default:
                    throw new InvalidOperationException("Not an HSL kind: " + kind);
            }

            h -= 360m * Math.Floor(h / 360m);
            l = Math.Clamp(l, 0m, 1m);
            (red, green, blue) = ColorReference.HslToRgb(h, s, l);
            if (isGray && h == 0m && s != 0m)
            {
                // The blue of a gray that receives a saturation, as measured (spec 04 section 6.8).
                blue = (3m * green) - (2m * red);
            }

            (red, green, blue) = (Math.Clamp(red, 0m, 1m), Math.Clamp(green, 0m, 1m), Math.Clamp(blue, 0m, 1m));
        }

        return (red, green, blue);
    }
}
