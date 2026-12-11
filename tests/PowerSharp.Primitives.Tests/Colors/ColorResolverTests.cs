// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// The color resolver (T04.03.08, spec 04 section 6.9, FR-CORE-177, FR-CORE-190 to FR-CORE-197 and FR-CORE-199): base colors per kind,
/// recursive scheme resolution through a fake <see cref="IColorContext"/>, the recursion and transform limits, the system color
/// policy, <see cref="ColorResolver.Explain(ColorSpec, IColorContext)"/>, determinism and culture independence. The palette
/// vectors of section 6.10 run end to end through the resolver.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorResolverTests
{
    private const double FloatTolerance = 1e-6;

    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);

    private static readonly DiagnosticCode s_cycle = DiagnosticCode.Parse("PS0401", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_unknownToken = DiagnosticCode.Parse("PS0402", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_outOfRange = DiagnosticCode.Parse("PS0403", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_schemeUnavailable = DiagnosticCode.Parse("PS0404", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_placeholderWithoutContext = DiagnosticCode.Parse("PS0405", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_tooManyTransforms = DiagnosticCode.Parse("PS0407", CultureInfo.InvariantCulture);

    // The twelve distinct slots a chain test walks through, in order.
    private static readonly SchemeColor[] s_chainSlots =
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

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static ColorSpec Hex(string hex)
    {
        return ColorSpec.FromHex(hex);
    }

    private static ColorTransform LumMod(int percent)
    {
        return new ColorTransform(ColorTransformKind.LuminanceModulation, percent * 1000);
    }

    private static ColorTransform LumOff(int percent)
    {
        return new ColorTransform(ColorTransformKind.LuminanceOffset, percent * 1000);
    }

    private static ColorTransform Transform(ColorTransformKind kind, int units)
    {
        return new ColorTransform(kind, units);
    }

    private static ColorF Resolve(ColorSpec spec, FakeContext? context = null)
    {
        return ColorResolver.Resolve(spec, context ?? new FakeContext());
    }

    private static ColorResolution Explain(ColorSpec spec, FakeContext? context = null)
    {
        return ColorResolver.Explain(spec, context ?? new FakeContext());
    }

    private static void AssertColor(ColorF actual, double r, double g, double b, double a, double tolerance = FloatTolerance)
    {
        Assert.AreEqual(r, actual.R, tolerance, "R");
        Assert.AreEqual(g, actual.G, tolerance, "G");
        Assert.AreEqual(b, actual.B, tolerance, "B");
        Assert.AreEqual(a, actual.A, tolerance, "A");
    }

    private static void AssertHex(ColorF actual, int expected, int tolerance = 0)
    {
        var rgb = Quantization.ToRgb24(actual);
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(rgb.R - ((expected >> 16) & 0xFF)), "R of " + expected.ToString("X6", CultureInfo.InvariantCulture));
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(rgb.G - ((expected >> 8) & 0xFF)), "G of " + expected.ToString("X6", CultureInfo.InvariantCulture));
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(rgb.B - (expected & 0xFF)), "B of " + expected.ToString("X6", CultureInfo.InvariantCulture));
    }

    // A chain in which the root is a scheme color of the first slot, slot k returns a scheme color of slot k + 1, and the last slot
    // returns the leaf: the leaf is resolved at depth schemeSpecs.
    private static (ColorSpec Root, FakeContext Context) Chain(int schemeSpecs, ColorSpec leaf)
    {
        var context = new FakeContext();
        for (int k = 0; k < schemeSpecs; k++)
        {
            context.Set(s_chainSlots[k], k == schemeSpecs - 1 ? leaf : ColorSpec.FromScheme(s_chainSlots[k + 1]));
        }

        return (ColorSpec.FromScheme(s_chainSlots[0]), context);
    }

    private static ColorSpec ManyTransforms(int count, ColorTransform last)
    {
        var list = new List<ColorTransform>(count);
        for (int i = 0; i < count - 1; i++)
        {
            list.Add(Transform(ColorTransformKind.AlphaModulation, 100_000));
        }

        list.Add(last);
        return Hex("4472C4").WithTransforms(list);
    }

    // ---- base colors per kind (FR-CORE-190) ------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-190")]
    public void Resolve_Srgb_IsTheByteOver255WithAlphaOne()
    {
        ColorF color = Resolve(Hex("4472C4"));

        Assert.AreEqual(new ColorF((float)(0x44 / 255.0), (float)(0x72 / 255.0), (float)(0xC4 / 255.0), 1f), color);
        Assert.AreEqual(new Rgba32(0x44, 0x72, 0xC4, 255), Quantization.ToRgba32(color));
    }

    [TestMethod]
    [Requirement("FR-CORE-190")]
    public void Resolve_SrgbWithoutTransforms_RoundTripsEvery8BitValueThroughQuantization()
    {
        for (int v = 0; v < 256; v++)
        {
            ColorF color = Resolve(ColorSpec.FromSrgb((byte)v, (byte)(255 - v), (byte)(v ^ 0x5A)));
            Assert.AreEqual(new Rgba32((byte)v, (byte)(255 - v), (byte)(v ^ 0x5A), 255), Quantization.ToRgba32(color));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-190")]
    public void Resolve_ScRgb_EncodesTheLinearFractionsWithTheSrgbFunction()
    {
        // 50 percent linear light is 0.7353569830524495 encoded; 0 and 100 percent stay put.
        double half = ColorReference.Encode(1, 2);
        ColorF color = Resolve(ColorSpec.FromScRgb(new Ratio(50_000), new Ratio(0), new Ratio(100_000)));

        AssertColor(color, half, 0.0, 1.0, 1.0);
        Assert.AreEqual(0.7353569830524495, half, 1e-12);
    }

    [TestMethod]
    [Requirement("FR-CORE-199")]
    public void Resolve_ScRgbOutsideTheRange_IsClampedAndReportsPs0403ButTheSpecIsUnchanged()
    {
        var spec = ColorSpec.FromScRgb(new Ratio(150_000), new Ratio(-10_000), new Ratio(25_000));
        ColorResolution explained = Explain(spec);

        AssertColor(explained.Color, 1.0, 0.0, ColorReference.Encode(1, 4), 1.0);
        CollectionAssert.AreEqual(new[] { s_outOfRange }, explained.DiagnosticCodes.ToArray());
        Assert.AreEqual(new Ratio(150_000), spec.ScRgb.R);
        Assert.AreEqual(new Ratio(-10_000), spec.ScRgb.G);
    }

    [TestMethod]
    [Requirement("FR-CORE-190")]
    public void Resolve_ScRgbInsideTheRange_RaisesNothing()
    {
        ColorResolution explained = Explain(ColorSpec.FromScRgb(new Ratio(0), new Ratio(100_000), new Ratio(1)));

        Assert.IsFalse(explained.HasDiagnostics);
        Assert.IsEmpty(explained.DiagnosticCodes);
    }

    [TestMethod]
    [Requirement("FR-CORE-190")]
    public void Resolve_Hsl_FollowsTheHexconeConversion()
    {
        AssertColor(Resolve(ColorSpec.FromHsl(Angle.Zero, Ratio.One, new Ratio(50_000))), 1, 0, 0, 1);
        AssertColor(Resolve(ColorSpec.FromHsl(Angle.FromDegrees(120), Ratio.One, new Ratio(50_000))), 0, 1, 0, 1);
        AssertColor(Resolve(ColorSpec.FromHsl(Angle.FromDegrees(240), Ratio.One, new Ratio(50_000))), 0, 0, 1, 1);
        AssertColor(Resolve(ColorSpec.FromHsl(Angle.FromDegrees(77), Ratio.Zero, new Ratio(25_000))), 0.25, 0.25, 0.25, 1);
    }

    [TestMethod]
    [Requirement("FR-CORE-190")]
    public void Resolve_HslHueOutsideTheCircle_IsNormalizedWithoutADiagnostic()
    {
        ColorResolution wrapped = Explain(ColorSpec.FromHsl(Angle.FromDegrees(480), Ratio.One, new Ratio(50_000)));
        ColorResolution negative = Explain(ColorSpec.FromHsl(Angle.FromDegrees(-120), Ratio.One, new Ratio(50_000)));

        AssertColor(wrapped.Color, 0, 1, 0, 1);
        AssertColor(negative.Color, 0, 0, 1, 1);
        Assert.IsFalse(wrapped.HasDiagnostics);
        Assert.IsFalse(negative.HasDiagnostics);
    }

    [TestMethod]
    [Requirement("FR-CORE-199")]
    public void Resolve_HslSaturationAndLuminanceOutsideTheRange_AreClampedWithPs0403()
    {
        ColorResolution saturated = Explain(ColorSpec.FromHsl(Angle.Zero, new Ratio(150_000), new Ratio(50_000)));
        ColorResolution bright = Explain(ColorSpec.FromHsl(Angle.Zero, Ratio.One, new Ratio(250_000)));
        ColorResolution dark = Explain(ColorSpec.FromHsl(Angle.Zero, Ratio.One, new Ratio(-5_000)));

        AssertColor(saturated.Color, 1, 0, 0, 1);
        AssertColor(bright.Color, 1, 1, 1, 1);
        AssertColor(dark.Color, 0, 0, 0, 1);
        CollectionAssert.AreEqual(new[] { s_outOfRange }, saturated.DiagnosticCodes.ToArray());
        CollectionAssert.AreEqual(new[] { s_outOfRange }, bright.DiagnosticCodes.ToArray());
        CollectionAssert.AreEqual(new[] { s_outOfRange }, dark.DiagnosticCodes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-195")]
    public void Resolve_Preset_UsesTheEcmaTableAndAliasesAgree()
    {
        AssertHex(Resolve(ColorSpec.FromPreset(PresetColor.CornflowerBlue)), 0x6495ED);
        Assert.AreEqual(Resolve(ColorSpec.FromPreset(PresetColor.DarkBlue)), Resolve(ColorSpec.FromPreset(PresetColor.DkBlue)));
        Assert.AreEqual(Resolve(ColorSpec.FromPreset(PresetColor.Gray)), Resolve(ColorSpec.FromPreset(PresetColor.Grey)));
        AssertHex(Resolve(ColorSpec.FromPreset(PresetColor.Gray)), 0x808080);
    }

    [TestMethod]
    [Requirement("FR-CORE-195")]
    public void Resolve_EveryPresetToken_MatchesTheGeneratedTable()
    {
        foreach (PresetColor preset in Enum.GetValues<PresetColor>())
        {
            if (preset == PresetColor.Unknown)
            {
                continue;
            }

            Assert.AreEqual(Quantization.ToColorF(PresetColors.GetRgb(preset)), Resolve(ColorSpec.FromPreset(preset)), preset.ToString());
        }
    }

    // ---- unknown tokens (FR-CORE-195) ------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-195")]
    public void Resolve_UnknownTokensOfEveryKind_AreBlackWithPs0402AndTheTokenIsKept()
    {
        ColorSpec[] specs =
        [
            ColorSpec.FromUnknown("fooClr"),
            ColorSpec.FromUnknownToken(ColorKind.Scheme, "Accent1"),
            ColorSpec.FromUnknownToken(ColorKind.System, "windowText2"),
            ColorSpec.FromUnknownToken(ColorKind.Preset, "chartreuseish"),
        ];

        foreach (ColorSpec spec in specs)
        {
            ColorResolution explained = Explain(spec);

            Assert.AreEqual(s_black, explained.Color, spec.ToString());
            CollectionAssert.AreEqual(new[] { s_unknownToken }, explained.DiagnosticCodes.ToArray(), spec.ToString());
            Assert.IsNotNull(spec.UnknownToken);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-195")]
    public void Resolve_UnknownBase_StillAppliesTheTransformsToBlack()
    {
        ColorSpec spec = ColorSpec.FromUnknown("fooClr").AddTransform(LumOff(10)).AddTransform(Transform(ColorTransformKind.Alpha, 50_000));
        ColorResolution explained = Explain(spec);

        AssertColor(explained.Color, 0.1, 0.1, 0.1, 0.5);
        Assert.AreEqual(s_black, explained.BaseColor);
        CollectionAssert.AreEqual(new[] { s_unknownToken }, explained.DiagnosticCodes.ToArray());
    }

    // ---- scheme colors (FR-CORE-191) -------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-191")]
    public void Resolve_Scheme_TakesTheColorOfTheSlotAndAppliesItsOwnTransforms()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, Hex("4472C4"));

        ColorF color = Resolve(ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(LumMod(75)), context);

        AssertHex(color, 0x2F5597, tolerance: 1);
        Assert.AreEqual(1, context.Lookups);
    }

    [TestMethod]
    [Requirement("FR-CORE-191")]
    public void Resolve_SlotWithItsOwnTransforms_ResolvesThemFirstAndThenTheReferencingTransforms()
    {
        // accent1 in the theme is 4472C4 at 75 percent luminance; the shape asks for 50 percent of that.
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, Hex("4472C4").AddTransform(LumMod(75)));
        ColorSpec referencing = ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(LumMod(50));

        ColorF nested = Resolve(referencing, context);
        ColorF flat = Resolve(Hex("4472C4").AddTransform(LumMod(75)).AddTransform(LumMod(50)));

        AssertColor(nested, flat.R, flat.G, flat.B, flat.A, 1e-6);
        Assert.AreNotEqual(Resolve(Hex("4472C4").AddTransform(LumMod(50))), nested);
    }

    [TestMethod]
    [Requirement("FR-CORE-191")]
    public void Resolve_SlotWithAlpha_PassesTheAlphaOnToTheReferencingSpec()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.Accent2, Hex("ED7D31").AddTransform(Transform(ColorTransformKind.Alpha, 40_000)));
        ColorSpec referencing = ColorSpec.FromScheme(SchemeColor.Accent2).AddTransform(Transform(ColorTransformKind.AlphaModulation, 50_000));

        ColorF color = Resolve(referencing, context);

        Assert.AreEqual(0.2, color.A, FloatTolerance);
        AssertHex(color, 0xED7D31);
    }

    [TestMethod]
    [Requirement("FR-CORE-191")]
    public void Resolve_SlotSpecOfAnyKind_ResolvesThroughItsKind()
    {
        FakeContext context = new FakeContext()
            .Set(SchemeColor.Text1, ColorSpec.FromSystem(SystemColor.WindowText))
            .Set(SchemeColor.Background1, ColorSpec.FromPreset(PresetColor.White))
            .Set(SchemeColor.Accent3, ColorSpec.FromHsl(Angle.FromDegrees(120), Ratio.One, new Ratio(50_000)));

        AssertHex(Resolve(ColorSpec.FromScheme(SchemeColor.Text1), context), 0x000000);
        AssertHex(Resolve(ColorSpec.FromScheme(SchemeColor.Background1), context), 0xFFFFFF);
        AssertColor(Resolve(ColorSpec.FromScheme(SchemeColor.Accent3), context), 0, 1, 0, 1);
    }

    [TestMethod]
    [Requirement("FR-CORE-191")]
    public void Resolve_PlaceholderColorChain_FollowsTheStyleColorInScope()
    {
        // phClr is accent2 at 50 percent luminance, accent2 is a theme color; the fill says phClr with 20 percent more luminance.
        FakeContext context = new FakeContext()
            .Set(SchemeColor.PlaceholderColor, ColorSpec.FromScheme(SchemeColor.Accent2).AddTransform(LumMod(50)))
            .Set(SchemeColor.Accent2, Hex("ED7D31"));
        ColorSpec fill = ColorSpec.FromScheme(SchemeColor.PlaceholderColor).AddTransform(LumOff(20));

        ColorResolution explained = Explain(fill, context);
        ColorF expected = Resolve(Hex("ED7D31").AddTransform(LumMod(50)).AddTransform(LumOff(20)));

        AssertColor(explained.Color, expected.R, expected.G, expected.B, expected.A, 1e-6);
        Assert.IsFalse(explained.HasDiagnostics);
    }

    // ---- recursion limits (FR-CORE-192) ----------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-192")]
    public void Resolve_SelfReferencingSlot_StopsWithBlackAndPs0401()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, ColorSpec.FromScheme(SchemeColor.Accent1));

        ColorResolution explained = Explain(ColorSpec.FromScheme(SchemeColor.Accent1), context);

        Assert.AreEqual(s_black, explained.Color);
        CollectionAssert.AreEqual(new[] { s_cycle }, explained.DiagnosticCodes.ToArray());
        Assert.AreEqual(1, context.Lookups);
    }

    [TestMethod]
    [Requirement("FR-CORE-192")]
    public void Resolve_TwoSlotCycle_StopsAtTheRepeatedSpecAndTheParentsTransformsStillApply()
    {
        FakeContext context = new FakeContext()
            .Set(SchemeColor.Accent1, ColorSpec.FromScheme(SchemeColor.Accent2))
            .Set(SchemeColor.Accent2, ColorSpec.FromScheme(SchemeColor.Accent1));

        ColorResolution plain = Explain(ColorSpec.FromScheme(SchemeColor.Accent1), context);
        ColorResolution lighter = Explain(ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(LumOff(10)), context);

        Assert.AreEqual(s_black, plain.Color);
        CollectionAssert.AreEqual(new[] { s_cycle }, plain.DiagnosticCodes.ToArray());
        AssertColor(lighter.Color, 0.1, 0.1, 0.1, 1.0);
        CollectionAssert.AreEqual(new[] { s_cycle }, lighter.DiagnosticCodes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-192")]
    public void Resolve_CycleThroughATransformedSpec_IsDetectedByValueEquality()
    {
        // The slot returns an equal but separately built spec every time, so reference equality would not find the cycle at once.
        FakeContext context = new FakeContext().SetFactory(SchemeColor.Accent1, () => ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(LumMod(50)));

        ColorResolution explained = Explain(ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(LumMod(50)), context);

        Assert.AreEqual(s_black, explained.Color);
        CollectionAssert.AreEqual(new[] { s_cycle }, explained.DiagnosticCodes.ToArray());
        Assert.AreEqual(1, context.Lookups);
    }

    [TestMethod]
    [Requirement("FR-CORE-192")]
    public void Resolve_ChainWhoseLeafIsAtDepthEight_Resolves()
    {
        (ColorSpec root, FakeContext context) = Chain(schemeSpecs: 8, leaf: Hex("4472C4"));

        ColorResolution explained = Explain(root, context);

        AssertHex(explained.Color, 0x4472C4);
        Assert.IsFalse(explained.HasDiagnostics);
        Assert.AreEqual(8, context.Lookups);
    }

    [TestMethod]
    [Requirement("FR-CORE-192")]
    public void Resolve_ChainWhoseLeafIsAtDepthNine_IsBlackWithPs0401()
    {
        (ColorSpec root, FakeContext context) = Chain(schemeSpecs: 9, leaf: Hex("4472C4"));

        ColorResolution explained = Explain(root, context);

        Assert.AreEqual(s_black, explained.Color);
        CollectionAssert.AreEqual(new[] { s_cycle }, explained.DiagnosticCodes.ToArray());
        Assert.AreEqual(9, context.Lookups);
        Assert.AreEqual(s_black, Resolve(root, context));
    }

    [TestMethod]
    [Requirement("FR-CORE-192")]
    public void Resolve_DeepChainBeyondTheLimit_DoesNotLookUpEndlessly()
    {
        (ColorSpec root, FakeContext context) = Chain(schemeSpecs: 12, leaf: Hex("4472C4"));

        ColorResolution explained = Explain(root, context);

        Assert.AreEqual(s_black, explained.Color);
        Assert.AreEqual(9, context.Lookups);
        CollectionAssert.AreEqual(new[] { s_cycle }, explained.DiagnosticCodes.ToArray());
    }

    // ---- missing slots (FR-CORE-193) -------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-193")]
    public void Resolve_MissingSchemeSlot_IsBlackWithPs0404()
    {
        ColorResolution explained = Explain(ColorSpec.FromScheme(SchemeColor.Accent4).AddTransform(LumOff(30)));

        AssertColor(explained.Color, 0.3, 0.3, 0.3, 1.0);
        Assert.AreEqual(s_black, explained.BaseColor);
        CollectionAssert.AreEqual(new[] { s_schemeUnavailable }, explained.DiagnosticCodes.ToArray());
        Assert.AreEqual(s_black, Resolve(ColorSpec.FromScheme(SchemeColor.Accent4)));
    }

    [TestMethod]
    [Requirement("FR-CORE-193")]
    public void Resolve_PlaceholderColorOutsideAStyleReference_IsBlackWithPs0405()
    {
        ColorResolution explained = Explain(ColorSpec.FromScheme(SchemeColor.PlaceholderColor));

        Assert.AreEqual(s_black, explained.Color);
        CollectionAssert.AreEqual(new[] { s_placeholderWithoutContext }, explained.DiagnosticCodes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-193")]
    public void Resolve_PlaceholderColorWhoseStyleColorIsMissingAnotherSlot_ReportsTheMissingSlot()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.PlaceholderColor, ColorSpec.FromScheme(SchemeColor.Accent5));

        ColorResolution explained = Explain(ColorSpec.FromScheme(SchemeColor.PlaceholderColor), context);

        Assert.AreEqual(s_black, explained.Color);
        CollectionAssert.AreEqual(new[] { s_schemeUnavailable }, explained.DiagnosticCodes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-193")]
    public void Explain_SeveralProblems_ListsEachCodeOnceInTheOrderRaised()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, ColorSpec.FromScheme(SchemeColor.Accent2));
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(Transform(ColorTransformKind.Tint, 150_000));

        ColorResolution explained = Explain(spec, context);

        CollectionAssert.AreEqual(new[] { s_schemeUnavailable, s_outOfRange }, explained.DiagnosticCodes.ToArray());
    }

    // ---- system colors (FR-CORE-194) -------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-194")]
    public void Resolve_SystemColorWithLastColor_PrefersItByDefault()
    {
        var context = new FakeContext(new SystemColorPolicy(PreferLastColor: true, Overrides: Overrides((SystemColor.WindowText, 0x123456))));
        var spec = ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(0xAA, 0xBB, 0xCC));

        AssertHex(Resolve(spec, context), 0xAABBCC);
        AssertHex(Resolve(spec, new FakeContext()), 0xAABBCC);
    }

    [TestMethod]
    [Requirement("FR-CORE-194")]
    public void Resolve_SystemColorWithoutLastColor_UsesTheOverrideAndThenTheTable()
    {
        var overrides = new FakeContext(new SystemColorPolicy(Overrides: Overrides((SystemColor.Window, 0x102030))));

        AssertHex(Resolve(ColorSpec.FromSystem(SystemColor.Window), overrides), 0x102030);
        AssertHex(Resolve(ColorSpec.FromSystem(SystemColor.Window), new FakeContext()), 0xFFFFFF);
        AssertHex(Resolve(ColorSpec.FromSystem(SystemColor.Highlight), overrides), 0x0078D7);
    }

    [TestMethod]
    [Requirement("FR-CORE-194")]
    public void Resolve_SystemColorWhenLastColorIsNotPreferred_UsesTheOverrideThenTheTableAndIgnoresLastColor()
    {
        var withOverride = new FakeContext(new SystemColorPolicy(PreferLastColor: false, Overrides: Overrides((SystemColor.Window, 0x102030))));
        var withoutOverride = new FakeContext(new SystemColorPolicy(PreferLastColor: false));
        var window = ColorSpec.FromSystem(SystemColor.Window, new Rgb24(1, 2, 3));
        var menu = ColorSpec.FromSystem(SystemColor.Menu, new Rgb24(1, 2, 3));

        AssertHex(Resolve(window, withOverride), 0x102030);
        AssertHex(Resolve(window, withoutOverride), 0xFFFFFF);
        AssertHex(Resolve(menu, withOverride), 0xF0F0F0);
    }

    [TestMethod]
    [Requirement("FR-CORE-194")]
    public void Resolve_EverySystemColor_MatchesTheTableOfSection611()
    {
        (SystemColor Color, int Rgb)[] table =
        [
            (SystemColor.ScrollBar, 0xC8C8C8), (SystemColor.Background, 0x000000), (SystemColor.ActiveCaption, 0x99B4D1),
            (SystemColor.InactiveCaption, 0xBFCDDB), (SystemColor.Menu, 0xF0F0F0), (SystemColor.Window, 0xFFFFFF),
            (SystemColor.WindowFrame, 0x646464), (SystemColor.MenuText, 0x000000), (SystemColor.WindowText, 0x000000),
            (SystemColor.CaptionText, 0x000000), (SystemColor.ActiveBorder, 0xB4B4B4), (SystemColor.InactiveBorder, 0xF4F7FC),
            (SystemColor.AppWorkspace, 0xABABAB), (SystemColor.Highlight, 0x0078D7), (SystemColor.HighlightText, 0xFFFFFF),
            (SystemColor.ButtonFace, 0xF0F0F0), (SystemColor.ButtonShadow, 0xA0A0A0), (SystemColor.GrayText, 0x6D6D6D),
            (SystemColor.ButtonText, 0x000000), (SystemColor.InactiveCaptionText, 0x000000), (SystemColor.ButtonHighlight, 0xFFFFFF),
            (SystemColor.ThreeDDarkShadow, 0x696969), (SystemColor.ThreeDLight, 0xE3E3E3), (SystemColor.InfoText, 0x000000),
            (SystemColor.InfoBackground, 0xFFFFE1), (SystemColor.HotLight, 0x0066CC), (SystemColor.GradientActiveCaption, 0xB9D1EA),
            (SystemColor.GradientInactiveCaption, 0xD7E4F2), (SystemColor.MenuHighlight, 0x3399FF), (SystemColor.MenuBar, 0xF0F0F0),
        ];

        Assert.HasCount(30, table);
        var seen = new HashSet<SystemColor>();
        foreach ((SystemColor color, int rgb) in table)
        {
            Assert.IsTrue(seen.Add(color), color.ToString());
            ColorResolution explained = Explain(ColorSpec.FromSystem(color));
            AssertHex(explained.Color, rgb);
            Assert.IsFalse(explained.HasDiagnostics, color.ToString());
        }

        Assert.AreEqual(Enum.GetValues<SystemColor>().Length - 1, seen.Count);
    }

    [TestMethod]
    [Requirement("FR-CORE-194")]
    public void Resolve_SystemColorOverrideForAnotherColor_IsNotUsed()
    {
        var context = new FakeContext(new SystemColorPolicy(PreferLastColor: false, Overrides: Overrides((SystemColor.Menu, 0x010203))));

        AssertHex(Resolve(ColorSpec.FromSystem(SystemColor.MenuBar), context), 0xF0F0F0);
    }

    // ---- transform limit (FR-CORE-177) -----------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-177")]
    public void Resolve_Exactly256Transforms_AreAllAppliedWithoutADiagnostic()
    {
        ColorSpec spec = ManyTransforms(256, Transform(ColorTransformKind.AlphaModulation, 50_000));

        ColorResolution explained = Explain(spec);

        Assert.AreEqual(0.5, explained.Color.A, FloatTolerance);
        Assert.HasCount(257, explained.Steps);
        Assert.IsFalse(explained.HasDiagnostics);
    }

    [TestMethod]
    [Requirement("FR-CORE-177")]
    public void Resolve_MoreThan256Transforms_AppliesTheFirst256AndReportsPs0407Once()
    {
        // The 256th halves the alpha; the 257th and the 300th would halve it again, but they are skipped.
        var transforms = new List<ColorTransform>();
        for (int i = 0; i < 255; i++)
        {
            transforms.Add(Transform(ColorTransformKind.AlphaModulation, 100_000));
        }

        transforms.Add(Transform(ColorTransformKind.AlphaModulation, 50_000));
        for (int i = 256; i < 300; i++)
        {
            transforms.Add(Transform(ColorTransformKind.AlphaModulation, 50_000));
        }

        ColorSpec spec = Hex("4472C4").WithTransforms(transforms);
        ColorResolution explained = Explain(spec);

        Assert.AreEqual(0.5, explained.Color.A, FloatTolerance);
        Assert.AreEqual(0.5, Resolve(spec).A, FloatTolerance);
        Assert.HasCount(257, explained.Steps);
        CollectionAssert.AreEqual(new[] { s_tooManyTransforms }, explained.DiagnosticCodes.ToArray());
        Assert.HasCount(300, spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-177")]
    public void Resolve_MoreThan256Transforms_ReportsPs0407OnceToTheReporterEvenWhenSlotsAlsoExceed()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, ManyTransforms(300, Transform(ColorTransformKind.AlphaModulation, 50_000)));
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms(ManyTransforms(280, Transform(ColorTransformKind.AlphaModulation, 50_000)).Transforms);

        ColorF color = ColorResolver.Resolve(spec, context, reporter);

        Assert.AreEqual(ColorResolver.Resolve(spec, context), color);
        Assert.AreEqual(1, sink.Diagnostics.Count(d => d.Code == s_tooManyTransforms));
    }

    // ---- out-of-range transforms (PS0403) --------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-199")]
    public void Resolve_TransformOutsideItsSchemaRange_IsAppliedAsReadAndReportsPs0403Once()
    {
        // tint is ST_PositiveFixedPercentage (0 to 100 percent); a file can carry 150 percent and a writer clamps it later.
        ColorSpec spec = Hex("4472C4")
            .AddTransform(Transform(ColorTransformKind.Tint, 150_000))
            .AddTransform(Transform(ColorTransformKind.Alpha, 120_000))
            .AddTransform(Transform(ColorTransformKind.AlphaModulation, -1));

        ColorResolution explained = Explain(spec);

        CollectionAssert.AreEqual(new[] { s_outOfRange }, explained.DiagnosticCodes.ToArray());
        Assert.AreEqual(0.0, explained.Color.A, FloatTolerance);
        Assert.AreEqual(150_000, spec.Transforms[0].Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-199")]
    public void Resolve_TransformsInsideTheirRange_RaiseNothing()
    {
        ColorSpec spec = Hex("4472C4").AddTransform(LumMod(250)).AddTransform(Transform(ColorTransformKind.SaturationOffset, -500_000));

        Assert.IsFalse(Explain(spec).HasDiagnostics);
    }

    // ---- the palette vectors of section 6.10 end to end (FR-CORE-175) ----------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-175")]
    public void Resolve_PaletteVectors_AreWithinOnePerChannelForSrgbAndForSchemeBases()
    {
        (string Base, ColorTransform[] Steps, int Expected)[] vectors =
        [
            ("4472C4", [LumMod(20), LumOff(80)], 0xDAE3F3),
            ("4472C4", [LumMod(40), LumOff(60)], 0xB4C7E7),
            ("4472C4", [LumMod(60), LumOff(40)], 0x8FAADC),
            ("4472C4", [LumMod(75)], 0x2F5597),
            ("4472C4", [LumMod(50)], 0x203864),
            ("000000", [LumMod(95), LumOff(5)], 0x0D0D0D),
            ("000000", [LumMod(85), LumOff(15)], 0x262626),
            ("000000", [LumMod(75), LumOff(25)], 0x404040),
            ("000000", [LumMod(50), LumOff(50)], 0x7F7F7F),
            ("FFFFFF", [LumMod(95)], 0xF2F2F2),
            ("FFFFFF", [LumMod(85)], 0xD9D9D9),
            ("FFFFFF", [LumMod(75)], 0xBFBFBF),
            ("FFFFFF", [LumMod(65)], 0xA6A6A6),
            ("FFFFFF", [LumMod(50)], 0x7F7F7F),
        ];
        Assert.HasCount(14, vectors);

        FakeContext context = new FakeContext()
            .Set(SchemeColor.Accent1, Hex("4472C4"))
            .Set(SchemeColor.Text1, Hex("000000"))
            .Set(SchemeColor.Background1, Hex("FFFFFF"));
        foreach ((string baseHex, ColorTransform[] steps, int expected) in vectors)
        {
            AssertHex(Resolve(Hex(baseHex).WithTransforms(steps)), expected, tolerance: 1);

            SchemeColor slot = baseHex switch
            {
                "4472C4" => SchemeColor.Accent1,
                "000000" => SchemeColor.Text1,
                _ => SchemeColor.Background1,
            };
            ColorF viaScheme = Resolve(ColorSpec.FromScheme(slot).WithTransforms(steps), context);
            AssertHex(viaScheme, expected, tolerance: 1);
            Assert.AreEqual(1f, viaScheme.A);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-175")]
    public void Resolve_LighterAndDarkerHelpers_ProduceThePaletteVariants()
    {
        AssertHex(Resolve(Hex("4472C4").Lighter(Ratio.FromPercent(80))), 0xDAE3F3, tolerance: 1);
        AssertHex(Resolve(Hex("4472C4").Lighter(Ratio.FromPercent(40))), 0x8FAADC, tolerance: 1);
        AssertHex(Resolve(Hex("4472C4").Darker(Ratio.FromPercent(25))), 0x2F5597, tolerance: 1);
        AssertHex(Resolve(Hex("FFFFFF").Darker(Ratio.FromPercent(15))), 0xD9D9D9, tolerance: 1);
    }

    // ---- Explain (FR-CORE-196) -------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-196")]
    public void Explain_SrgbWithTransforms_ListsTheBaseAndEveryStepWithItsIntermediateColor()
    {
        ColorSpec spec = Hex("4472C4").AddTransform(LumMod(20)).AddTransform(LumOff(80));

        ColorResolution explained = Explain(spec);

        Assert.HasCount(3, explained.Steps);
        Assert.IsTrue(explained.Steps[0].IsBase);
        Assert.AreEqual(0, explained.Steps[0].Depth);
        Assert.AreEqual(Resolve(Hex("4472C4")), explained.Steps[0].Color);
        Assert.AreEqual(Resolve(Hex("4472C4")), explained.BaseColor);
        Assert.AreEqual(LumMod(20), explained.Steps[1].Transform);
        Assert.AreEqual(Resolve(Hex("4472C4").AddTransform(LumMod(20))), explained.Steps[1].Color);
        Assert.AreEqual(LumOff(80), explained.Steps[2].Transform);
        Assert.AreEqual(explained.Color, explained.Steps[2].Color);
        Assert.AreEqual(Resolve(spec), explained.Color);
        AssertHex(explained.Color, 0xDAE3F3, tolerance: 1);
        Assert.IsFalse(explained.Steps[1].IsBase);
    }

    [TestMethod]
    [Requirement("FR-CORE-196")]
    public void Explain_WithoutTransforms_HasOnlyTheBaseStep()
    {
        ColorResolution explained = Explain(ColorSpec.FromPreset(PresetColor.Tomato));

        Assert.HasCount(1, explained.Steps);
        Assert.IsTrue(explained.Steps[0].IsBase);
        Assert.AreEqual(explained.Color, explained.BaseColor);
        Assert.AreEqual(explained.Color, explained.Steps[0].Color);
        Assert.IsEmpty(explained.DiagnosticCodes);
    }

    [TestMethod]
    [Requirement("FR-CORE-196")]
    public void Explain_SchemeColorWithSlotTransforms_ListsTheSlotStepsFirstAndTheReferencingStepsLast()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, Hex("4472C4").AddTransform(LumMod(75)));
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(LumMod(50)).AddTransform(Transform(ColorTransformKind.Alpha, 80_000));

        ColorResolution explained = Explain(spec, context);

        Assert.HasCount(4, explained.Steps);
        (int Depth, bool IsBase)[] shape = [.. explained.Steps.Select(s => (s.Depth, s.IsBase))];
        CollectionAssert.AreEqual(new[] { (1, true), (1, false), (0, false), (0, false) }, shape);
        Assert.AreEqual(explained.Steps[1].Color, explained.BaseColor);
        Assert.AreEqual(explained.Steps[3].Color, explained.Color);
        Assert.AreEqual(0.8, explained.Color.A, FloatTolerance);
        Assert.AreEqual(Resolve(spec, context), explained.Color);
        Assert.AreEqual(1f, explained.Steps[0].Color.A);
    }

    [TestMethod]
    [Requirement("FR-CORE-196")]
    public void Explain_IntermediateColors_AreTheColorsOfTheTruncatedTransformLists()
    {
        ColorSpec spec = Hex("ED7D31")
            .AddTransform(Transform(ColorTransformKind.HueOffset, 3_600_000))
            .AddTransform(Transform(ColorTransformKind.SaturationModulation, 60_000))
            .AddTransform(LumMod(80))
            .AddTransform(Transform(ColorTransformKind.Tint, 40_000))
            .AddTransform(Transform(ColorTransformKind.Alpha, 70_000));

        ColorResolution explained = Explain(spec);

        for (int i = 0; i < 5; i++)
        {
            ColorSpec prefix = Hex("ED7D31").WithTransforms(spec.Transforms.Take(i + 1));
            Assert.AreEqual(Resolve(prefix), explained.Steps[i + 1].Color, "step " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-196")]
    public void Explain_ProblemColors_CarryTheirBaseStepAndCodes()
    {
        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, ColorSpec.FromScheme(SchemeColor.Accent1));

        ColorResolution cycle = Explain(ColorSpec.FromScheme(SchemeColor.Accent1), context);
        ColorResolution missing = Explain(ColorSpec.FromScheme(SchemeColor.Accent6), context);

        Assert.HasCount(1, cycle.Steps);
        Assert.AreEqual(1, cycle.Steps[0].Depth);
        Assert.IsTrue(cycle.Steps[0].IsBase);
        Assert.HasCount(1, missing.Steps);
        Assert.AreEqual(s_black, missing.Steps[0].Color);
        Assert.IsTrue(cycle.HasDiagnostics);
        Assert.Contains("1 steps", cycle.ToString());
    }

    // ---- reporter integration --------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-193")]
    public void Resolve_WithAReporter_DeliversTheDiagnosticsOnceAndReturnsTheSameColor()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent3).AddTransform(LumOff(10));

        ColorF color = ColorResolver.Resolve(spec, new FakeContext(), reporter);
        ColorResolution explained = ColorResolver.Explain(spec, new FakeContext(), reporter);

        Assert.AreEqual(Resolve(spec), color);
        Assert.AreEqual(color, explained.Color);
        Assert.AreEqual(1, sink.Diagnostics.Count(d => d.Code == s_schemeUnavailable));
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics.Single(d => d.Code == s_schemeUnavailable).Severity);
        CollectionAssert.AreEqual(new[] { s_schemeUnavailable }, explained.DiagnosticCodes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-193")]
    public void Resolve_WithAReporterThatWantsNothing_SkipsTheDiagnostics()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        ColorF color = ColorResolver.Resolve(ColorSpec.FromScheme(SchemeColor.Accent3), new FakeContext(), reporter);
        ColorResolution explained = ColorResolver.Explain(ColorSpec.FromScheme(SchemeColor.Accent3), new FakeContext(), reporter);

        Assert.AreEqual(s_black, color);
        CollectionAssert.AreEqual(new[] { s_schemeUnavailable }, explained.DiagnosticCodes.ToArray());
    }

    // ---- purity and determinism (FR-CORE-197) ----------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-197")]
    public void Resolve_RandomSpecs_AreRepeatableAndExplainAgreesBitForBit()
    {
        var random = new Random(20261211);
        FakeContext context = new FakeContext()
            .Set(SchemeColor.Accent1, Hex("4472C4").AddTransform(LumMod(75)))
            .Set(SchemeColor.Accent2, ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(Transform(ColorTransformKind.Tint, 60_000)))
            .Set(SchemeColor.PlaceholderColor, ColorSpec.FromScheme(SchemeColor.Accent2));

        for (int i = 0; i < 400; i++)
        {
            ColorSpec spec = RandomSpec(random);

            ColorF first = Resolve(spec, context);
            ColorF second = Resolve(spec, context);
            ColorResolution explained = Explain(spec, context);

            Assert.AreEqual(first, second, spec.ToString());
            Assert.AreEqual(first, explained.Color, spec.ToString());
            Assert.AreEqual(first, ColorResolver.Resolve(spec, context, null));
            Assert.IsTrue(first.R is >= 0f and <= 1f && first.G is >= 0f and <= 1f && first.B is >= 0f and <= 1f && first.A is >= 0f and <= 1f, spec.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-197")]
    public void Resolve_EqualSpecsBuiltSeparately_GiveEqualResults()
    {
        ColorSpec a = Hex("70AD47").AddTransform(LumMod(60)).AddTransform(LumOff(40));
        ColorSpec b = ColorSpec.FromSrgb(0x70, 0xAD, 0x47).Lighter(Ratio.FromPercent(40));

        Assert.AreEqual(a, b);
        Assert.AreEqual(Resolve(a), Resolve(b));
    }

    [TestMethod]
    [Requirement("FR-CORE-197")]
    public void Resolve_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ColorResolver.Resolve(null!, new FakeContext()));
        Assert.ThrowsExactly<ArgumentNullException>(() => ColorResolver.Resolve(Hex("000000"), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ColorResolver.Explain(null!, new FakeContext()));
        Assert.ThrowsExactly<ArgumentNullException>(() => ColorResolver.Explain(Hex("000000"), null!));
    }

    [TestMethod]
    [Requirement("FR-CORE-197")]
    public void Resolve_ContextWithNullPolicy_FallsBackToTheDefaultPolicy()
    {
        var context = new FakeContext(null) { ReturnNullPolicy = true };

        AssertHex(Resolve(ColorSpec.FromSystem(SystemColor.Highlight), context), 0x0078D7);
        AssertHex(Resolve(ColorSpec.FromSystem(SystemColor.Highlight, new Rgb24(9, 9, 9)), context), 0x090909);
    }

    [TestMethod]
    [Requirement("FR-CORE-197")]
    [DoNotParallelize]
    public void Resolve_UnderOtherCultures_GivesTheSameBitsAndTheSameCodes()
    {
        TestGlobalization.RequireCultureData();
        var random = new Random(77);
        var specs = new List<ColorSpec>();
        for (int i = 0; i < 120; i++)
        {
            specs.Add(RandomSpec(random));
        }

        FakeContext context = new FakeContext().Set(SchemeColor.Accent1, Hex("4472C4"));
        ColorF[] expected = [.. specs.Select(s => Resolve(s, context))];
        DiagnosticCode[][] expectedCodes = [.. specs.Select(s => Explain(s, context).DiagnosticCodes.ToArray())];

        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "tr-TR", "de-DE", "ar-SA" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                for (int i = 0; i < specs.Count; i++)
                {
                    Assert.AreEqual(expected[i], Resolve(specs[i], context), name);
                    CollectionAssert.AreEqual(expectedCodes[i], Explain(specs[i], context).DiagnosticCodes.ToArray(), name);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ---- quantization goes through Quantization only (FR-CORE-198) -------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-198")]
    public void Resolve_ExactHalf_QuantizesAwayFromZeroThroughTheQuantizer()
    {
        // black at 50 percent luminance is 127.5 / 255 exactly: the tie goes up, in the one place the rule lives.
        ColorF half = Resolve(Hex("000000").AddTransform(LumOff(50)));

        Assert.AreEqual(new Rgba32(128, 128, 128, 255), Quantization.ToRgba32(half));
        Assert.AreEqual(new Rgba32(128, 128, 128, 128), Quantization.ToRgba32(Resolve(Hex("808080").AddTransform(Transform(ColorTransformKind.Alpha, 50_000)))));
    }

    // ---- random spec generator and fakes ---------------------------------------------------------------------------

    private static ColorSpec RandomSpec(Random random)
    {
        ColorSpec spec;
        switch (random.Next(8))
        {
            case 0:
                spec = ColorSpec.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
                break;
            case 1:
                spec = ColorSpec.FromScRgb(new Ratio(random.Next(-20_000, 130_000)), new Ratio(random.Next(0, 100_001)), new Ratio(random.Next(0, 100_001)));
                break;
            case 2:
                spec = ColorSpec.FromHsl(new Angle(random.Next(-30_000_000, 30_000_000)), new Ratio(random.Next(0, 110_001)), new Ratio(random.Next(0, 100_001)));
                break;
            case 3:
                spec = ColorSpec.FromScheme((SchemeColor)random.Next((int)SchemeColor.Unknown));
                break;
            case 4:
                spec = ColorSpec.FromSystem((SystemColor)random.Next((int)SystemColor.Unknown));
                break;
            case 5:
                spec = ColorSpec.FromPreset(PresetColor.CornflowerBlue);
                break;
            case 6:
                spec = ColorSpec.FromUnknown("x" + random.Next(100).ToString(CultureInfo.InvariantCulture));
                break;
            default:
                spec = ColorSpec.FromScheme(SchemeColor.Accent2);
                break;
        }

        int count = random.Next(0, 7);
        for (int i = 0; i < count; i++)
        {
            var kind = (ColorTransformKind)random.Next((int)ColorTransformKind.InverseGamma + 1);
            var transform = new ColorTransform(kind, ValueFor(kind, random));
            spec = spec.AddTransform(transform);
        }

        return spec;
    }

    private static int ValueFor(ColorTransformKind kind, Random random)
    {
        return kind switch
        {
            ColorTransformKind.Complement or ColorTransformKind.Inverse or ColorTransformKind.Gray or ColorTransformKind.Gamma or ColorTransformKind.InverseGamma => 0,
            ColorTransformKind.Hue or ColorTransformKind.HueOffset => random.Next(-5_000_000, 22_000_000),
            _ => random.Next(-20_000, 200_001),
        };
    }

    private static Dictionary<SystemColor, Rgb24> Overrides(params (SystemColor Color, int Rgb)[] entries)
    {
        var map = new Dictionary<SystemColor, Rgb24>();
        foreach ((SystemColor color, int rgb) in entries)
        {
            map[color] = new Rgb24((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        return map;
    }

    private sealed class FakeContext : IColorContext
    {
        private readonly Dictionary<SchemeColor, Func<ColorSpec>> _slots = [];
        private readonly SystemColorPolicy? _policy;

        public FakeContext(SystemColorPolicy? policy = null)
        {
            _policy = policy ?? new SystemColorPolicy();
        }

        public int Lookups { get; private set; }

        public bool ReturnNullPolicy { get; init; }

        public SystemColorPolicy SystemColors => ReturnNullPolicy ? null! : _policy!;

        public FakeContext Set(SchemeColor slot, ColorSpec spec)
        {
            _slots[slot] = () => spec;
            return this;
        }

        public FakeContext SetFactory(SchemeColor slot, Func<ColorSpec> factory)
        {
            _slots[slot] = factory;
            return this;
        }

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            Lookups++;
            return _slots.TryGetValue(slot, out Func<ColorSpec>? factory) ? factory() : null;
        }
    }
}
