// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ImageEffects;

/// <summary>
/// Tests of the 17 image-effect records of T10.03.04 (<see cref="ImageEffect"/> and its derived records) and of the
/// <see cref="Blip.WithEffects"/>, <see cref="Blip.WithEffect"/> and <see cref="Blip.WithoutEffect"/> helpers. The expected defaults
/// are the attribute defaults of ECMA-376 Part 1 section 20.1.8 written as plain numbers, not read back from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-150")]
[Requirement("FR-FMT-052")]
[Requirement("IR-FMT-001")]
public sealed class ImageEffectRecordTests
{
    private static readonly string[] s_expectedEffectNames =
    [
        "AlphaBiLevelEffect",
        "AlphaCeilingEffect",
        "AlphaFloorEffect",
        "AlphaInverseEffect",
        "AlphaModulateEffect",
        "AlphaModulateFixedEffect",
        "AlphaReplaceEffect",
        "BiLevelEffect",
        "BlurImageEffect",
        "ColorChangeEffect",
        "ColorReplaceEffect",
        "DuotoneEffect",
        "FillOverlayImageEffect",
        "GrayscaleEffect",
        "HslEffect",
        "LuminanceEffect",
        "TintEffect",
    ];

    private static ColorSpec Red()
    {
        return ColorSpec.FromSrgb(255, 0, 0);
    }

    private static ColorSpec Blue()
    {
        return ColorSpec.FromSrgb(0, 0, 255);
    }

    private static ImageReference Image()
    {
        return new ImageReference(BlobId.Compute("abc"u8));
    }

    // ---- hierarchy ----

    [TestMethod]
    public void Hierarchy_HasExactlySeventeenSealedRecordsDerivedFromImageEffect()
    {
        string[] names = typeof(ImageEffect).Assembly.GetExportedTypes()
            .Where(t => t.IsSubclassOf(typeof(ImageEffect)))
            .Select(t =>
            {
                Assert.IsTrue(t.IsSealed, t.Name + " must be sealed");
                Assert.AreSame(typeof(ImageEffect), t.BaseType, t.Name + " must derive directly from ImageEffect");
                return t.Name;
            })
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(s_expectedEffectNames, names);
    }

    // ---- schema defaults ----

    [TestMethod]
    public void AlphaModulateFixed_DefaultAmountIsOneHundredPercent()
    {
        // CT_AlphaModulateFixedEffect@amt default="100000".
        Assert.AreEqual(100_000, new AlphaModulateFixedEffect().Amount.Units);
        Assert.AreEqual(250_000, new AlphaModulateFixedEffect(new Ratio(250_000)).Amount.Units);
    }

    [TestMethod]
    public void Blur_DefaultsToRadiusZeroAndGrowTrue()
    {
        // CT_BlurEffect@rad default="0", @grow default="true".
        var blur = new BlurImageEffect();

        Assert.AreEqual(0L, blur.Radius.Emu);
        Assert.IsTrue(blur.Grow);
        Assert.IsFalse(new BlurImageEffect(new Length(12_700), false).Grow);
    }

    [TestMethod]
    public void ColorChange_UseAlphaDefaultsToTrue()
    {
        // CT_ColorChangeEffect@useA default="true".
        var change = new ColorChangeEffect(Red(), Blue());

        Assert.IsTrue(change.UseAlpha);
        Assert.IsFalse(new ColorChangeEffect(Red(), Blue(), false).UseAlpha);
    }

    [TestMethod]
    public void Hsl_AllAttributesDefaultToZero()
    {
        // CT_HSLEffect@hue, @sat, @lum default="0".
        var hsl = new HslEffect();

        Assert.AreEqual(0, hsl.Hue.Units);
        Assert.AreEqual(0, hsl.Saturation.Units);
        Assert.AreEqual(0, hsl.Luminance.Units);
    }

    [TestMethod]
    public void Luminance_BothAttributesDefaultToZero()
    {
        // CT_LuminanceEffect@bright, @contrast default="0".
        var lum = new LuminanceEffect();

        Assert.AreEqual(0, lum.Brightness.Units);
        Assert.AreEqual(0, lum.Contrast.Units);
    }

    [TestMethod]
    public void Tint_BothAttributesDefaultToZero()
    {
        // CT_TintEffect@hue, @amt default="0".
        var tint = new TintEffect();

        Assert.AreEqual(0, tint.Hue.Units);
        Assert.AreEqual(0, tint.Amount.Units);
    }

    [TestMethod]
    public void AlphaInverse_ColorIsOptionalAndDefaultsToNull()
    {
        // CT_AlphaInverseEffect has an optional EG_ColorChoice.
        Assert.IsNull(new AlphaInverseEffect().Color);
        Assert.AreEqual(Red(), new AlphaInverseEffect(Red()).Color);
    }

    // ---- members ----

    [TestMethod]
    public void RequiredAttributeRecordsKeepTheirValues()
    {
        Assert.AreEqual(50_000, new AlphaBiLevelEffect(new Ratio(50_000)).Threshold.Units);
        Assert.AreEqual(40_000, new BiLevelEffect(new Ratio(40_000)).Threshold.Units);
        Assert.AreEqual(30_000, new AlphaReplaceEffect(new Ratio(30_000)).Alpha.Units);
    }

    [TestMethod]
    public void Records_DeconstructIntoTheirMembers()
    {
        (ColorSpec from, ColorSpec to, bool useAlpha) = new ColorChangeEffect(Red(), Blue(), false);
        Assert.AreEqual(Red(), from);
        Assert.AreEqual(Blue(), to);
        Assert.IsFalse(useAlpha);

        (ColorSpec color1, ColorSpec color2) = new DuotoneEffect(Red(), Blue());
        Assert.AreEqual(Red(), color1);
        Assert.AreEqual(Blue(), color2);

        (Angle hue, Ratio saturation, Ratio luminance) = new HslEffect(new Angle(5_400_000), new Ratio(-10_000), new Ratio(20_000));
        Assert.AreEqual(5_400_000, hue.Units);
        Assert.AreEqual(-10_000, saturation.Units);
        Assert.AreEqual(20_000, luminance.Units);

        (Ratio brightness, Ratio contrast) = new LuminanceEffect(new Ratio(70_000), new Ratio(-30_000));
        Assert.AreEqual(70_000, brightness.Units);
        Assert.AreEqual(-30_000, contrast.Units);

        (Angle tintHue, Ratio amount) = new TintEffect(new Angle(10_800_000), new Ratio(60_000));
        Assert.AreEqual(10_800_000, tintHue.Units);
        Assert.AreEqual(60_000, amount.Units);

        (Fill fill, BlendMode blend) = new FillOverlayImageEffect(Fill.Solid(Red()), BlendMode.Multiply);
        Assert.AreEqual(Fill.Solid(Red()), fill);
        Assert.AreEqual(BlendMode.Multiply, blend);
    }

    [TestMethod]
    public void AlphaModulate_HoldsItsContainer()
    {
        var container = new EffectContainer(EffectContainerType.Tree, "alpha");
        var effect = new AlphaModulateEffect(container);

        Assert.AreSame(container, effect.Container);
        Assert.AreEqual(EffectContainerType.Tree, effect.Container.Type);
        Assert.AreEqual("alpha", effect.Container.Name);
        Assert.AreEqual(0, effect.Container.Children.Count);
        Assert.AreEqual(effect, new AlphaModulateEffect(new EffectContainer(EffectContainerType.Tree, "alpha")));
    }

    [TestMethod]
    public void EffectContainer_DefaultsToSiblingWithNoNameAndNoChildren()
    {
        // ST_EffectContainerType default is "sib".
        var container = new EffectContainer();

        Assert.AreEqual(EffectContainerType.Sibling, container.Type);
        Assert.IsNull(container.Name);
        Assert.AreEqual(0, container.Children.Count);
        Assert.AreNotEqual(container, new EffectContainer(EffectContainerType.Tree));
    }

    // ---- null guards ----

    [TestMethod]
    public void NullColorFillAndContainerArgumentsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new AlphaModulateEffect(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorChangeEffect(null!, Blue()));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorChangeEffect(Red(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorReplaceEffect(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DuotoneEffect(null!, Blue()));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DuotoneEffect(Red(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new FillOverlayImageEffect(null!, BlendMode.Over));
    }

    [TestMethod]
    public void NullAssignedByWithExpressionIsRejected()
    {
        var change = new ColorChangeEffect(Red(), Blue());

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = change with { From = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = change with { To = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorReplaceEffect(Red()) with { Color = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DuotoneEffect(Red(), Blue()) with { Color1 = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DuotoneEffect(Red(), Blue()) with { Color2 = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new FillOverlayImageEffect(Fill.None, BlendMode.Over) with { Fill = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new AlphaModulateEffect(new EffectContainer()) with { Container = null! });
    }

    // ---- value equality ----

    [TestMethod]
    public void EqualEffectsAreEqualAndHashAlike()
    {
        AssertEqualPair(new AlphaBiLevelEffect(new Ratio(1)), new AlphaBiLevelEffect(new Ratio(1)));
        AssertEqualPair(new AlphaCeilingEffect(), new AlphaCeilingEffect());
        AssertEqualPair(new AlphaFloorEffect(), new AlphaFloorEffect());
        AssertEqualPair(new AlphaInverseEffect(Red()), new AlphaInverseEffect(ColorSpec.FromSrgb(255, 0, 0)));
        AssertEqualPair(new AlphaModulateFixedEffect(), new AlphaModulateFixedEffect(Ratio.One));
        AssertEqualPair(new AlphaReplaceEffect(new Ratio(2)), new AlphaReplaceEffect(new Ratio(2)));
        AssertEqualPair(new BiLevelEffect(new Ratio(3)), new BiLevelEffect(new Ratio(3)));
        AssertEqualPair(new BlurImageEffect(), new BlurImageEffect(Length.Zero, true));
        AssertEqualPair(new ColorChangeEffect(Red(), Blue()), new ColorChangeEffect(Red(), Blue(), true));
        AssertEqualPair(new ColorReplaceEffect(Red()), new ColorReplaceEffect(Red()));
        AssertEqualPair(new DuotoneEffect(Red(), Blue()), new DuotoneEffect(Red(), Blue()));
        AssertEqualPair(new FillOverlayImageEffect(Fill.Solid(Red()), BlendMode.Screen), new FillOverlayImageEffect(Fill.Solid(Red()), BlendMode.Screen));
        AssertEqualPair(new GrayscaleEffect(), new GrayscaleEffect());
        AssertEqualPair(new HslEffect(), new HslEffect(Angle.Zero, Ratio.Zero, Ratio.Zero));
        AssertEqualPair(new LuminanceEffect(), new LuminanceEffect(Ratio.Zero, Ratio.Zero));
        AssertEqualPair(new TintEffect(), new TintEffect(Angle.Zero, Ratio.Zero));
    }

    [TestMethod]
    public void DifferentMembersOrDifferentKindsAreNotEqual()
    {
        Assert.AreNotEqual<ImageEffect>(new AlphaBiLevelEffect(new Ratio(1)), new AlphaBiLevelEffect(new Ratio(2)));
        Assert.AreNotEqual<ImageEffect>(new AlphaBiLevelEffect(new Ratio(1)), new BiLevelEffect(new Ratio(1)));
        Assert.AreNotEqual<ImageEffect>(new AlphaCeilingEffect(), new AlphaFloorEffect());
        Assert.AreNotEqual<ImageEffect>(new ColorChangeEffect(Red(), Blue()), new ColorChangeEffect(Red(), Blue(), false));
        Assert.AreNotEqual<ImageEffect>(new ColorChangeEffect(Red(), Blue()), new ColorChangeEffect(Blue(), Red()));
        Assert.AreNotEqual<ImageEffect>(new DuotoneEffect(Red(), Blue()), new DuotoneEffect(Blue(), Red()));
        Assert.AreNotEqual<ImageEffect>(new BlurImageEffect(new Length(1), true), new BlurImageEffect(new Length(1), false));
        Assert.AreNotEqual<ImageEffect>(new AlphaInverseEffect(), new AlphaInverseEffect(Red()));
        Assert.AreNotEqual<ImageEffect>(new FillOverlayImageEffect(Fill.None, BlendMode.Over), new FillOverlayImageEffect(Fill.None, BlendMode.Darken));
        Assert.AreNotEqual<ImageEffect>(new HslEffect(new Angle(1), Ratio.Zero, Ratio.Zero), new HslEffect());
        Assert.AreNotEqual<ImageEffect>(new LuminanceEffect(new Ratio(1), Ratio.Zero), new LuminanceEffect(Ratio.Zero, new Ratio(1)));
        Assert.AreNotEqual<ImageEffect>(new TintEffect(Angle.Zero, new Ratio(1)), new TintEffect());
        Assert.AreNotEqual<ImageEffect>(
            new AlphaModulateEffect(new EffectContainer(EffectContainerType.Sibling)),
            new AlphaModulateEffect(new EffectContainer(EffectContainerType.Tree)));
    }

    private static void AssertEqualPair(ImageEffect left, ImageEffect right)
    {
        Assert.AreEqual(left, right);
        Assert.IsTrue(left == right);
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
    }

    // ---- Blip helpers ----

    [TestMethod]
    public void WithEffects_ReplacesTheChainAndKeepsEveryOtherMember()
    {
        var link = new Uri("https://example.test/a.png");
        var blip = new Blip(Image(), link, BlipCompression.Screen, null, null, null, true);
        ImageEffect[] chain = [new GrayscaleEffect(), new BiLevelEffect(new Ratio(50_000))];

        Blip result = blip.WithEffects(chain);

        Assert.IsTrue(result.Effects.SequenceEqual(chain));
        Assert.AreEqual(Image(), result.Image);
        Assert.AreEqual(link, result.Link);
        Assert.AreEqual(BlipCompression.Screen, result.Compression);
        Assert.AreEqual(true, result.UseLocalDpi);
        Assert.AreEqual(0, blip.Effects.Count, "the original blip is unchanged");
    }

    [TestMethod]
    public void WithEffects_CopiesTheListAndAcceptsNullAsEmpty()
    {
        var list = new List<ImageEffect> { new GrayscaleEffect() };
        Blip result = new Blip().WithEffects(list);
        list.Add(new AlphaFloorEffect());

        Assert.AreEqual(1, result.Effects.Count);
        Assert.AreEqual(0, result.WithEffects(null).Effects.Count);
        Assert.AreEqual(0, result.WithEffects([]).Effects.Count);
    }

    [TestMethod]
    public void WithEffects_RejectsNullElements()
    {
        Assert.ThrowsExactly<ArgumentException>(() => _ = new Blip().WithEffects(new ImageEffect[] { new GrayscaleEffect(), null! }));
    }

    [TestMethod]
    public void WithEffect_AppendsAtTheEndOfTheChain()
    {
        Blip blip = new Blip().WithEffect(new GrayscaleEffect()).WithEffect(new TintEffect(new Angle(60_000), new Ratio(10_000)));
        Blip more = blip.WithEffect(new AlphaFloorEffect());

        Assert.AreEqual(2, blip.Effects.Count);
        Assert.AreEqual(3, more.Effects.Count);
        Assert.IsInstanceOfType<GrayscaleEffect>(more.Effects[0]);
        Assert.IsInstanceOfType<TintEffect>(more.Effects[1]);
        Assert.IsInstanceOfType<AlphaFloorEffect>(more.Effects[2]);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new Blip().WithEffect(null!));
    }

    [TestMethod]
    public void WithoutEffect_RemovesTheFirstEqualEffectOnly()
    {
        var gray = new GrayscaleEffect();
        var tint = new TintEffect(new Angle(60_000), new Ratio(10_000));
        Blip blip = new Blip().WithEffects([gray, tint, new GrayscaleEffect()]);

        Blip result = blip.WithoutEffect(new GrayscaleEffect());

        Assert.AreEqual(3, blip.Effects.Count, "the original blip is unchanged");
        Assert.AreEqual(2, result.Effects.Count);
        Assert.AreEqual(tint, result.Effects[0]);
        Assert.AreEqual(gray, result.Effects[1]);
    }

    [TestMethod]
    public void WithoutEffect_ReturnsTheSameBlipWhenNothingMatches()
    {
        Blip blip = new Blip().WithEffect(new GrayscaleEffect());

        Assert.AreSame(blip, blip.WithoutEffect(new AlphaFloorEffect()));
        Assert.AreSame(blip, blip.WithoutEffect(new BlurImageEffect(Length.Zero, false)));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = blip.WithoutEffect(null!));
    }

    [TestMethod]
    public void WithoutEffect_MatchesByValue()
    {
        Blip blip = new Blip().WithEffect(new ColorReplaceEffect(Red()));

        Assert.AreEqual(0, blip.WithoutEffect(new ColorReplaceEffect(ColorSpec.FromSrgb(255, 0, 0))).Effects.Count);
        Assert.AreEqual(1, blip.WithoutEffect(new ColorReplaceEffect(Blue())).Effects.Count);
    }

    [TestMethod]
    public void BlipsWithEqualChainsAreEqual()
    {
        Blip a = new Blip(Image()).WithEffect(new GrayscaleEffect()).WithEffect(new BiLevelEffect(new Ratio(1)));
        Blip b = new Blip(Image()).WithEffects([new GrayscaleEffect(), new BiLevelEffect(new Ratio(1))]);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, new Blip(Image()).WithEffects([new BiLevelEffect(new Ratio(1)), new GrayscaleEffect()]));
    }
}
