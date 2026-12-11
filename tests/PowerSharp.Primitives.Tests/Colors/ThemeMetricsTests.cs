// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// The theme-aware color metrics (T04.04.03, FR-CORE-215, FR-CORE-216). <see cref="ColorMetrics.NearestSchemeColor"/> is checked against a
/// brute-force argmin over the twelve slots with <see cref="ColorMetrics.DeltaE2000(ColorF, ColorF)"/> as the distance (that metric has its
/// own Sharma vectors in <see cref="DeltaE2000Tests"/>). <see cref="ColorMetrics.AdjustForContrast"/> is checked against a brute-force scan of
/// the HSL lightness range in <see cref="decimal"/> arithmetic, through <see cref="ColorReference"/> and <see cref="DecimalSrgbReference"/>;
/// nothing there shares code with the bisection under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ThemeMetricsTests
{
    private const int ScanSteps = 4000;

    // Grid step of the scan plus the slack of narrowing the result to float.
    private const double LightnessTolerance = (1.0 / ScanSteps) + 1e-6;

    private static readonly SchemeColor[] s_themeSlots =
    [
        SchemeColor.Background1,
        SchemeColor.Text1,
        SchemeColor.Background2,
        SchemeColor.Text2,
        SchemeColor.Accent1,
        SchemeColor.Accent2,
        SchemeColor.Accent3,
        SchemeColor.Accent4,
        SchemeColor.Accent5,
        SchemeColor.Accent6,
        SchemeColor.Hyperlink,
        SchemeColor.FollowedHyperlink,
    ];

    // The Office theme of 2013 and later, in the order of s_themeSlots.
    private static readonly string[] s_officePalette =
    [
        "FFFFFF",
        "000000",
        "E7E6E6",
        "44546A",
        "4472C4",
        "ED7D31",
        "A5A5A5",
        "FFC000",
        "5B9BD5",
        "70AD47",
        "0563C1",
        "954F72",
    ];

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static ColorF Opaque(string hex)
    {
        Assert.IsTrue(Rgb24.TryParseHex(hex, out Rgb24 value));
        return Quantization.ToColorF(value);
    }

    private static ColorF Opaque(int r, int g, int b)
    {
        return Quantization.ToColorF(new Rgba32((byte)r, (byte)g, (byte)b, 255));
    }

    private static ColorF WithAlpha(ColorF color, float alpha)
    {
        return color with { A = alpha };
    }

    private static ThemeContext OfficeTheme()
    {
        var context = new ThemeContext();
        for (int i = 0; i < s_themeSlots.Length; i++)
        {
            context.Set(s_themeSlots[i], ColorSpec.FromHex(s_officePalette[i]));
        }

        return context;
    }

    // ---- NearestSchemeColor (FR-CORE-215) ---------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_ExactThemeColor_IsThatSlotAtDistanceZero()
    {
        ThemeContext context = OfficeTheme();
        for (int i = 0; i < s_themeSlots.Length; i++)
        {
            (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(Opaque(s_officePalette[i]), context);
            Assert.AreEqual(s_themeSlots[i], slot, s_officePalette[i]);
            Assert.AreEqual(0.0, deltaE, s_officePalette[i]);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_NearbyColor_IsTheSlotWithAPositiveDistance()
    {
        // One step in blue away from accent1.
        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(Opaque(0x44, 0x72, 0xC5), OfficeTheme());
        Assert.AreEqual(SchemeColor.Accent1, slot);
        Assert.IsGreaterThan(0.0, deltaE);
        Assert.IsLessThan(1.0, deltaE);
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_RandomColors_MatchABruteForceSearchOverTheTwelveSlots()
    {
        ThemeContext context = OfficeTheme();
        var slotColors = new ColorF[s_themeSlots.Length];
        for (int i = 0; i < slotColors.Length; i++)
        {
            slotColors[i] = Opaque(s_officePalette[i]);
        }

        var random = new Random(215);
        for (int n = 0; n < 600; n++)
        {
            ColorF color = Opaque(random.Next(256), random.Next(256), random.Next(256));

            int bestIndex = 0;
            double best = double.PositiveInfinity;
            for (int i = 0; i < slotColors.Length; i++)
            {
                double distance = ColorMetrics.DeltaE2000(color, slotColors[i]);
                if (distance < best)
                {
                    best = distance;
                    bestIndex = i;
                }
            }

            (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(color, context);
            Assert.AreEqual(s_themeSlots[bestIndex], slot, $"{n}: {color}");
            Assert.AreEqual(best, deltaE, 1e-9, $"{n}: {color}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_EqualDistances_TheEarlierSlotWins()
    {
        // Text1 and Hyperlink hold the same color, and so do Accent2 and Accent3: the earlier slot of each pair is returned.
        ThemeContext context = OfficeTheme();
        context.Set(SchemeColor.Hyperlink, ColorSpec.FromHex("000000"));
        context.Set(SchemeColor.Accent3, ColorSpec.FromHex("ED7D31"));

        Assert.AreEqual((SchemeColor.Text1, 0.0), ColorMetrics.NearestSchemeColor(Opaque("000000"), context));
        Assert.AreEqual((SchemeColor.Accent2, 0.0), ColorMetrics.NearestSchemeColor(Opaque("ED7D31"), context));

        // Two slots with the same color that is not the query color are at the same distance too, and the earlier one wins.
        var shifted = new ThemeContext();
        shifted.Set(SchemeColor.Accent5, ColorSpec.FromHex("336699"));
        shifted.Set(SchemeColor.Accent2, ColorSpec.FromHex("336699"));
        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(Opaque("3366AA"), shifted);
        Assert.AreEqual(SchemeColor.Accent2, slot);
        Assert.IsGreaterThan(0.0, deltaE);
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_SlotWithTransforms_CountsAsTheColorItResolvesTo()
    {
        ThemeContext context = OfficeTheme();
        ColorSpec darker = ColorSpec.FromHex("4472C4").WithTransforms([new ColorTransform(ColorTransformKind.LuminanceModulation, 50_000)]);
        context.Set(SchemeColor.Accent4, darker);

        ColorF expected = ColorResolver.Resolve(darker, context);
        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(expected, context);
        Assert.AreEqual(SchemeColor.Accent4, slot);
        Assert.AreEqual(0.0, deltaE);
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_SlotThatReferencesAnotherSlot_FollowsTheReference()
    {
        ThemeContext context = OfficeTheme();
        context.Set(SchemeColor.Hyperlink, ColorSpec.FromScheme(SchemeColor.Accent2));

        // Accent2 comes first, so it wins for its own color; the hyperlink slot never shows up.
        Assert.AreEqual((SchemeColor.Accent2, 0.0), ColorMetrics.NearestSchemeColor(Opaque("ED7D31"), context));
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_MissingSlots_AreSkipped()
    {
        var context = new ThemeContext();
        context.Set(SchemeColor.Accent6, ColorSpec.FromHex("70AD47"));

        // Black is far from the only slot, and the missing slots are not treated as black.
        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(Opaque("000000"), context);
        Assert.AreEqual(SchemeColor.Accent6, slot);
        Assert.AreEqual(ColorMetrics.DeltaE2000(Opaque("000000"), Opaque("70AD47")), deltaE, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_SlotsThatFallBackToBlack_AreSkipped()
    {
        // Accent1 refers to itself (PS0401), Accent2 refers to a slot the context lacks (PS0404) and Accent3 has an unknown token
        // (PS0402); each would resolve to black, which is not a theme color.
        var context = new ThemeContext();
        context.Set(SchemeColor.Accent1, ColorSpec.FromScheme(SchemeColor.Accent1));
        context.Set(SchemeColor.Accent2, ColorSpec.FromScheme(SchemeColor.Accent5));
        context.Set(SchemeColor.Accent3, ColorSpec.FromUnknown("nonsense"));
        context.Set(SchemeColor.Accent4, ColorSpec.FromHex("FFC000"));

        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(Opaque("000000"), context);
        Assert.AreEqual(SchemeColor.Accent4, slot);
        Assert.IsGreaterThan(0.0, deltaE);
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_NoUsableSlot_IsUnknownAtInfiniteDistance()
    {
        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(Opaque("123456"), new ThemeContext());
        Assert.AreEqual(SchemeColor.Unknown, slot);
        Assert.IsTrue(double.IsPositiveInfinity(deltaE));
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_OnlySearchesTheTwelveThemeSlots()
    {
        // dk1, lt1, dk2, lt2 and phClr are not among the twelve slots.
        var context = new ThemeContext();
        context.Set(SchemeColor.Dark1, ColorSpec.FromHex("123456"));
        context.Set(SchemeColor.Light1, ColorSpec.FromHex("123456"));
        context.Set(SchemeColor.Dark2, ColorSpec.FromHex("123456"));
        context.Set(SchemeColor.Light2, ColorSpec.FromHex("123456"));
        context.Set(SchemeColor.PlaceholderColor, ColorSpec.FromHex("123456"));

        Assert.AreEqual(SchemeColor.Unknown, ColorMetrics.NearestSchemeColor(Opaque("123456"), context).Slot);
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_IgnoresTheAlphaOfTheColor()
    {
        ThemeContext context = OfficeTheme();
        ColorF color = Opaque("5B9BD6");
        Assert.AreEqual(ColorMetrics.NearestSchemeColor(color, context), ColorMetrics.NearestSchemeColor(WithAlpha(color, 0.25f), context));
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_NullContext_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ColorMetrics.NearestSchemeColor(Opaque("000000"), null!));
    }

    [TestMethod]
    [Requirement("FR-CORE-215")]
    public void NearestSchemeColor_SameInput_GivesBitIdenticalResults()
    {
        ThemeContext context = OfficeTheme();
        ColorF color = Opaque("8FAADC");
        (SchemeColor slot, double deltaE) = ColorMetrics.NearestSchemeColor(color, context);
        for (int i = 0; i < 3; i++)
        {
            (SchemeColor again, double distance) = ColorMetrics.NearestSchemeColor(color, context);
            Assert.AreEqual(slot, again);
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(deltaE), BitConverter.DoubleToInt64Bits(distance));
        }
    }

    // ---- AdjustForContrast (FR-CORE-216): references ----------------------------------------------------------------

    // The contrast ratio of an encoded foreground with straight alpha over an opaque encoded background, in decimal arithmetic.
    // A float as the decimal of its exact double value; the direct float conversion keeps only seven significant digits.
    private static decimal Exact(float value)
    {
        return (decimal)(double)value;
    }

    private static decimal ReferenceLuminance(decimal r, decimal g, decimal b)
    {
        return (0.2126m * DecimalSrgbReference.Decode(r)) + (0.7152m * DecimalSrgbReference.Decode(g)) + (0.0722m * DecimalSrgbReference.Decode(b));
    }

    private static double ReferenceRatio((decimal R, decimal G, decimal B) foreground, decimal alpha, RefBackground background)
    {
        decimal Over(decimal front, decimal back)
        {
            return (front * alpha) + (back * (1m - alpha));
        }

        decimal fl = ReferenceLuminance(Over(foreground.R, background.R), Over(foreground.G, background.G), Over(foreground.B, background.B));
        decimal lighter = Math.Max(fl, background.Luminance);
        decimal darker = Math.Min(fl, background.Luminance);
        return (double)((lighter + 0.05m) / (darker + 0.05m));
    }

    // An opaque background with its reference luminance computed once.
    private readonly record struct RefBackground(decimal R, decimal G, decimal B, decimal Luminance)
    {
        public static RefBackground From(ColorF color)
        {
            return new RefBackground(Exact(color.R), Exact(color.G), Exact(color.B), ReferenceLuminance(Exact(color.R), Exact(color.G), Exact(color.B)));
        }
    }

    // The brute-force answer: the lightness on the scan grid that meets the target and is nearest to the original, or null when none.
    private static (double Lightness, double Distance)? ScanNearest(decimal hue, decimal saturation, double original, decimal alpha, RefBackground background, double target)
    {
        (double Lightness, double Distance)? best = null;
        for (int k = 0; k <= ScanSteps; k++)
        {
            decimal t = (decimal)k / ScanSteps;
            if (ReferenceRatio(ColorReference.HslToRgb(hue, saturation, t), alpha, background) < target)
            {
                continue;
            }

            double distance = Math.Abs((double)t - original);
            if (best is null || distance < best.Value.Distance)
            {
                best = ((double)t, distance);
            }
        }

        return best;
    }

    private static double ScanMaxRatio(decimal hue, decimal saturation, decimal alpha, RefBackground background)
    {
        double max = 0.0;
        for (int k = 0; k <= ScanSteps; k++)
        {
            max = Math.Max(max, ReferenceRatio(ColorReference.HslToRgb(hue, saturation, (decimal)k / ScanSteps), alpha, background));
        }

        return max;
    }

    // HSL lightness of a float color, independent of the library: (max + min) / 2.
    private static double Lightness(ColorF color)
    {
        double max = Math.Max(color.R, Math.Max(color.G, color.B));
        double min = Math.Min(color.R, Math.Min(color.G, color.B));
        return (max + min) / 2.0;
    }

    private static (double Hue, double Saturation) HueAndSaturation(ColorF color)
    {
        double r = color.R;
        double g = color.G;
        double b = color.B;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;
        double d = max - min;
        if (d == 0.0)
        {
            return (0.0, 0.0);
        }

        double s = l <= 0.5 ? d / (max + min) : d / (2.0 - max - min);
        double h;
        if (max == r)
        {
            h = 60.0 * (((g - b) / d) + (g < b ? 6.0 : 0.0));
        }
        else if (max == g)
        {
            h = 60.0 * (((b - r) / d) + 2.0);
        }
        else
        {
            h = 60.0 * (((r - g) / d) + 4.0);
        }

        return (h, s);
    }

    private static decimal DecimalAlpha(ColorF color)
    {
        return Exact(color.A);
    }

    // Moves a color by a lightness delta at fixed hue and saturation, in decimal arithmetic, and measures its reference ratio.
    private static double RatioAtLightness(ColorF original, double lightness, ColorF background)
    {
        (decimal h, decimal s, _) = ReferenceHsl(original);
        return ReferenceRatio(ColorReference.HslToRgb(h, s, (decimal)lightness), DecimalAlpha(original), RefBackground.From(background));
    }

    // The reference hue, saturation and lightness of an 8-bit color given as a float color.
    private static (decimal H, decimal S, decimal L) ReferenceHsl(ColorF color)
    {
        var rgb = Quantization.ToRgba32(color);
        return ColorReference.RgbToHsl(rgb.R, rgb.G, rgb.B);
    }

    private static double ReferenceRatioOf(ColorF foreground, ColorF background)
    {
        return ReferenceRatio((Exact(foreground.R), Exact(foreground.G), Exact(foreground.B)), DecimalAlpha(foreground), RefBackground.From(background));
    }

    // ---- AdjustForContrast (FR-CORE-216) ----------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_GrayTextOnWhite_IsRaisedToFourPointFive()
    {
        ColorF white = Opaque("FFFFFF");
        ColorF gray = Opaque("999999");
        Assert.IsLessThan(4.5, ColorMetrics.ContrastRatio(gray, white));

        ColorF adjusted = ColorMetrics.AdjustForContrast(gray, white, 4.5);

        Assert.IsGreaterThanOrEqualTo(4.5, ColorMetrics.ContrastRatio(adjusted, white));
        Assert.IsGreaterThanOrEqualTo(4.5, ReferenceRatioOf(adjusted, white));

        // It is a gray that is darker than the original. #767676 has 4.54:1 and #777777 has 4.48:1, so the continuous optimum
        // lies between the two levels.
        Assert.AreEqual(adjusted.R, adjusted.G);
        Assert.AreEqual(adjusted.G, adjusted.B);
        Assert.IsLessThan(gray.R, adjusted.R);
        Assert.IsGreaterThan(0x76 / 255.0, adjusted.R);
        Assert.IsLessThan(0x77 / 255.0, adjusted.R);
        Assert.AreEqual(1f, adjusted.A);
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_ColorThatAlreadyMeetsTheTarget_IsReturnedUnchanged()
    {
        ColorF white = Opaque("FFFFFF");
        ColorF black = Opaque("000000");
        ColorF navy = new(0.0123f, 0.2345f, 0.4567f, 0.9f);
        Assert.AreEqual(black, ColorMetrics.AdjustForContrast(black, white, 4.5));
        Assert.AreEqual(black, ColorMetrics.AdjustForContrast(black, white, 21.0));
        Assert.AreEqual(Opaque("767676"), ColorMetrics.AdjustForContrast(Opaque("767676"), white, 4.5));

        // A target of 1 or less is always met, even by a color equal to the background.
        Assert.AreEqual(white, ColorMetrics.AdjustForContrast(white, white, 1.0));
        Assert.AreEqual(navy, ColorMetrics.AdjustForContrast(navy, navy, 0.0));
        Assert.AreEqual(navy, ColorMetrics.AdjustForContrast(navy, navy, -3.0));
    }

    public static IEnumerable<object[]> BruteForceCases =>
    [
        ["999999", "FFFFFF", 1.0f, 4.5],
        ["777777", "FFFFFF", 1.0f, 4.5],
        ["8DB4E2", "FFFFFF", 1.0f, 4.5],
        ["4472C4", "ED7D31", 1.0f, 3.0],
        ["FF8080", "000000", 1.0f, 7.0],
        ["333333", "000000", 1.0f, 4.5],
        ["808080", "808080", 1.0f, 3.0],
        ["70AD47", "FFC000", 1.0f, 4.5],
        ["0563C1", "44546A", 1.0f, 4.5],
        ["FFC000", "FFFFFF", 1.0f, 3.0],
        ["000000", "000000", 1.0f, 4.5],
        ["FFFFFF", "FFFFFF", 1.0f, 4.5],
        ["954F72", "E7E6E6", 1.0f, 7.0],
        ["4472C4", "FFFFFF", 0.6f, 4.5],
        ["A5A5A5", "FFFFFF", 0.8f, 3.0],
        ["ED7D31", "1F3864", 0.7f, 4.5],
    ];

    [TestMethod]
    [Requirement("FR-CORE-216")]
    [DynamicData(nameof(BruteForceCases))]
    public void AdjustForContrast_MatchesABruteForceScanOfTheLightnessRange(string foregroundHex, string backgroundHex, float alpha, double target)
    {
        ColorF foreground = WithAlpha(Opaque(foregroundHex), alpha);
        ColorF background = Opaque(backgroundHex);
        (decimal hue, decimal saturation, decimal lightness) = ReferenceHsl(foreground);
        decimal decimalAlpha = DecimalAlpha(foreground);

        ColorF adjusted = ColorMetrics.AdjustForContrast(foreground, background, target);

        if (ReferenceRatioOf(foreground, background) >= target)
        {
            Assert.AreEqual(foreground, adjusted);
            return;
        }

        var reference = RefBackground.From(background);
        (double Lightness, double Distance)? expected = ScanNearest(hue, saturation, (double)lightness, decimalAlpha, reference, target);
        Assert.AreEqual(alpha, adjusted.A);
        if (expected is null)
        {
            // Nothing on the grid reaches the target: the answer is black or white, whichever has the higher ratio.
            double max = ScanMaxRatio(hue, saturation, decimalAlpha, reference);
            Assert.IsTrue(adjusted.R == adjusted.G && adjusted.G == adjusted.B && (adjusted.R == 0f || adjusted.R == 1f), "black or white");
            Assert.AreEqual(max, ReferenceRatioOf(adjusted, background), 1e-4);
            return;
        }

        // It meets the target on the reference scale as well, and is the same distance away as the grid optimum within the grid step.
        Assert.IsGreaterThanOrEqualTo(target - 1e-9, ReferenceRatioOf(adjusted, background), "meets the target");
        double moved = Math.Abs(Lightness(adjusted) - (double)lightness);
        Assert.AreEqual(expected.Value.Distance, moved, LightnessTolerance, "distance moved");

        // It is the smallest change: a step of 1e-5 back toward the original no longer meets the target.
        double towardOriginal = Lightness(adjusted) + (Lightness(adjusted) > (double)lightness ? -1e-5 : 1e-5);
        Assert.IsLessThan(target, RatioAtLightness(foreground, towardOriginal, background), "a smaller change fails");

        // Hue and saturation are kept (away from the poles, where the float narrowing dominates).
        (double h, double s) = HueAndSaturation(adjusted);
        if (saturation > 0.2m && Lightness(adjusted) is > 0.05 and < 0.95)
        {
            Assert.AreEqual((double)hue, h, 0.05, "hue");
            Assert.AreEqual((double)saturation, s, 1e-4, "saturation");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_BothDirectionsPossible_TakesTheNearerOne()
    {
        // Mid-gray on mid-gray with a target of 3: both a darker gray and a lighter gray reach it; black-side needs less lightness.
        ColorF gray = Opaque("808080");
        ColorF adjusted = ColorMetrics.AdjustForContrast(gray, gray, 3.0);

        (decimal hue, decimal saturation, decimal lightness) = ReferenceHsl(gray);
        (double Lightness, double Distance)? expected = ScanNearest(hue, saturation, (double)lightness, 1m, RefBackground.From(gray), 3.0);
        Assert.IsNotNull(expected);
        Assert.AreEqual(expected.Value.Lightness, Lightness(adjusted), LightnessTolerance);
        Assert.IsGreaterThanOrEqualTo(3.0, ColorMetrics.ContrastRatio(adjusted, gray));
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_UnreachableTargetOnMidGray_IsTheBestOfBlackAndWhite()
    {
        // Neither black nor white reaches 7:1 on #777777 (white 4.49, black 4.68), so the best achievable color is returned: black, the better.
        ColorF background = Opaque("777777");
        ColorF adjusted = ColorMetrics.AdjustForContrast(Opaque("808080"), background, 7.0);
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), adjusted);
        Assert.IsLessThan(7.0, ColorMetrics.ContrastRatio(adjusted, background));

        // The same target on #595959, where white is the better of the two.
        ColorF darkGray = Opaque("595959");
        ColorF onDark = ColorMetrics.AdjustForContrast(Opaque("6F6F6F"), darkGray, 10.0);
        Assert.AreEqual(new ColorF(1f, 1f, 1f, 1f), onDark);
        Assert.IsGreaterThan(ColorMetrics.ContrastRatio(new ColorF(0f, 0f, 0f, 1f), darkGray), ColorMetrics.ContrastRatio(onDark, darkGray));

        // The result has the highest ratio of the scan: no lightness does better.
        Assert.AreEqual(ScanMaxRatio(0m, 0m, 1m, RefBackground.From(darkGray)), ReferenceRatioOf(onDark, darkGray), 1e-4);
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_UnreachableTarget_KeepsTheAlphaOfTheForeground()
    {
        ColorF background = Opaque("777777");
        ColorF foreground = WithAlpha(Opaque("336699"), 0.5f);
        ColorF adjusted = ColorMetrics.AdjustForContrast(foreground, background, 21.0);
        Assert.AreEqual(0.5f, adjusted.A);
        Assert.IsTrue(adjusted.R == adjusted.G && adjusted.G == adjusted.B && (adjusted.R == 0f || adjusted.R == 1f));
        Assert.IsGreaterThanOrEqualTo(ColorMetrics.ContrastRatio(foreground, background), ColorMetrics.ContrastRatio(adjusted, background));
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_NaNTarget_IsUnreachableAndGivesTheBestAchievable()
    {
        ColorF background = Opaque("777777");
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), ColorMetrics.AdjustForContrast(Opaque("808080"), background, double.NaN));
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_TargetAboveTwentyOne_GivesBlackOrWhite()
    {
        ColorF white = Opaque("FFFFFF");
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), ColorMetrics.AdjustForContrast(Opaque("999999"), white, 22.0));
        Assert.AreEqual(new ColorF(1f, 1f, 1f, 1f), ColorMetrics.AdjustForContrast(Opaque("666666"), Opaque("000000"), double.PositiveInfinity));
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_EveryGrayOnEveryBackgroundLevel_MeetsTheTargetOrIsTheBestEndpoint()
    {
        // 16 x 16 grid of grays: whenever the target is reachable the result meets it, and it is never farther from the original
        // than the nearest 8-bit gray that meets it (the 8-bit grid is coarser than the continuous optimum).
        const double Target = 4.5;
        decimal[] luminance = new decimal[256];
        for (int v = 0; v < luminance.Length; v++)
        {
            decimal level = v / 255m;
            luminance[v] = ReferenceLuminance(level, level, level);
        }

        for (int bg = 0; bg <= 255; bg += 17)
        {
            ColorF background = Opaque(bg, bg, bg);
            for (int fg = 0; fg <= 255; fg += 17)
            {
                ColorF foreground = Opaque(fg, fg, fg);
                ColorF adjusted = ColorMetrics.AdjustForContrast(foreground, background, Target);

                int nearest = -1;
                for (int v = 0; v <= 255; v++)
                {
                    double ratio = (double)((Math.Max(luminance[v], luminance[bg]) + 0.05m) / (Math.Min(luminance[v], luminance[bg]) + 0.05m));
                    if (ratio >= Target && (nearest < 0 || Math.Abs(v - fg) < Math.Abs(nearest - fg)))
                    {
                        nearest = v;
                    }
                }

                if (nearest < 0)
                {
                    Assert.IsTrue(adjusted.R == 0f || adjusted.R == 1f, $"{fg} on {bg}: endpoint");
                    continue;
                }

                Assert.IsGreaterThanOrEqualTo(Target - 1e-9, ReferenceRatioOf(adjusted, background), $"{fg} on {bg}");
                double moved = Math.Abs(adjusted.R - (fg / 255.0));
                Assert.IsLessThanOrEqualTo((Math.Abs(nearest - fg) / 255.0) + 1e-6, moved, $"{fg} on {bg}: nearest 8-bit gray {nearest}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_IgnoresTheAlphaOfTheBackground()
    {
        ColorF foreground = Opaque("999999");
        ColorF opaqueWhite = Opaque("FFFFFF");
        Assert.AreEqual(
            ColorMetrics.AdjustForContrast(foreground, opaqueWhite, 4.5),
            ColorMetrics.AdjustForContrast(foreground, WithAlpha(opaqueWhite, 0.1f), 4.5));
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_SameInput_GivesBitIdenticalResults()
    {
        ColorF foreground = Opaque("8DB4E2");
        ColorF background = Opaque("F2F2F2");
        ColorF first = ColorMetrics.AdjustForContrast(foreground, background, 4.5);
        for (int i = 0; i < 3; i++)
        {
            ColorF again = ColorMetrics.AdjustForContrast(foreground, background, 4.5);
            Assert.AreEqual(BitConverter.SingleToInt32Bits(first.R), BitConverter.SingleToInt32Bits(again.R));
            Assert.AreEqual(BitConverter.SingleToInt32Bits(first.G), BitConverter.SingleToInt32Bits(again.G));
            Assert.AreEqual(BitConverter.SingleToInt32Bits(first.B), BitConverter.SingleToInt32Bits(again.B));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-216")]
    public void AdjustForContrast_NaNAndOutOfRangeComponents_DoNotThrowOrEscapeTheRange()
    {
        ColorF background = Opaque("FFFFFF");
        ColorF adjusted = ColorMetrics.AdjustForContrast(new ColorF(float.NaN, 2f, -1f, 1f), background, 4.5);
        Assert.IsTrue(adjusted.R is >= 0f and <= 1f);
        Assert.IsTrue(adjusted.G is >= 0f and <= 1f);
        Assert.IsTrue(adjusted.B is >= 0f and <= 1f);
        Assert.IsGreaterThanOrEqualTo(4.5, ColorMetrics.ContrastRatio(adjusted, background));
    }

    // ---- fake context -----------------------------------------------------------------------------------------------

    private sealed class ThemeContext : IColorContext
    {
        private readonly Dictionary<SchemeColor, ColorSpec> _slots = [];

        public SystemColorPolicy SystemColors { get; } = new();

        public ThemeContext Set(SchemeColor slot, ColorSpec spec)
        {
            _slots[slot] = spec;
            return this;
        }

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return _slots.TryGetValue(slot, out ColorSpec? spec) ? spec : null;
        }
    }
}
