// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-052")]
public sealed class ImageEffectTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 0.5f);

    private static readonly float[] s_unitValid = [0f, 0.25f, 1f];
    private static readonly float[] s_unitInvalid = [-0.001f, 1.001f, float.NaN, float.PositiveInfinity, float.NegativeInfinity];
    private static readonly float[] s_signedValid = [-1f, -0.5f, 0f, 1f];
    private static readonly float[] s_signedInvalid = [-1.001f, 1.001f, float.NaN, float.PositiveInfinity, float.NegativeInfinity];

    private static void AssertRange(Action<float> create, float[] valid, float[] invalid, string name)
    {
        foreach (float value in valid)
        {
            create(value);
        }

        foreach (float value in invalid)
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => create(value), name + " " + value.ToString(CultureInfo.InvariantCulture));
        }
    }

    // ------------------------------------------------------------------ the 17 descriptors hold their parameters

    [TestMethod]
    public void EveryDescriptor_HoldsItsParameters()
    {
        Assert.AreEqual(0.4f, new AlphaBiLevelEffect(0.4f).Threshold);
        Assert.IsNotNull(new AlphaCeilingEffect());
        Assert.IsNotNull(new AlphaFloorEffect());
        Assert.AreEqual(s_red, new AlphaInverseEffect(s_red).Color);
        Assert.IsNull(new AlphaInverseEffect().Color);
        Assert.AreEqual(1f, new AlphaModulateFixedEffect().Amount, "the DrawingML default of amt is 100,000");
        Assert.AreEqual(2.5f, new AlphaModulateFixedEffect(2.5f).Amount);
        Assert.AreEqual(0.1f, new AlphaReplaceEffect(0.1f).Alpha);
        Assert.AreEqual(0.6f, new BiLevelEffect(0.6f).Threshold);

        var blur = new BlurImageEffect(3.5f, grow: false);
        Assert.AreEqual(3.5f, blur.Radius);
        Assert.IsFalse(blur.Grow);
        Assert.IsTrue(new BlurImageEffect(0f).Grow, "the DrawingML default of grow is true");

        var change = new ColorChangeEffect(s_red, s_blue, useAlpha: false);
        Assert.AreEqual(s_red, change.From);
        Assert.AreEqual(s_blue, change.To);
        Assert.IsFalse(change.UseAlpha);
        Assert.IsTrue(new ColorChangeEffect(s_red, s_blue).UseAlpha, "the DrawingML default of useA is true");

        Assert.AreEqual(s_blue, new ColorReplaceEffect(s_blue).Color);

        var duotone = new DuotoneEffect(s_red, s_blue);
        Assert.AreEqual(s_red, duotone.Color1);
        Assert.AreEqual(s_blue, duotone.Color2);

        var overlay = new FillOverlayImageEffect(new PaintId(3), BlendMode.Multiply);
        Assert.AreEqual(new PaintId(3), overlay.Paint);
        Assert.AreEqual(BlendMode.Multiply, overlay.Blend);
        Assert.AreEqual(BlendMode.Normal, new FillOverlayImageEffect(default).Blend);

        Assert.IsNotNull(new GrayscaleEffect());

        var hsl = new HslEffect(Angle.FromDegrees(30), 0.2f, -0.1f);
        Assert.AreEqual(Angle.FromDegrees(30), hsl.Hue);
        Assert.AreEqual(0.2f, hsl.Saturation);
        Assert.AreEqual(-0.1f, hsl.Luminance);

        var luminance = new LuminanceEffect(0.3f, -0.4f);
        Assert.AreEqual(0.3f, luminance.Brightness);
        Assert.AreEqual(-0.4f, luminance.Contrast);

        var tint = new TintEffect(Angle.FromDegrees(210), -0.4f);
        Assert.AreEqual(Angle.FromDegrees(210), tint.Hue);
        Assert.AreEqual(-0.4f, tint.Amount);
    }

    [TestMethod]
    public void Defaults_FollowTheDrawingMlSchemaDefaults()
    {
        Assert.AreEqual(new HslEffect(Angle.Zero, 0f, 0f), new HslEffect());
        Assert.AreEqual(new LuminanceEffect(0f, 0f), new LuminanceEffect());
        Assert.AreEqual(new TintEffect(Angle.Zero, 0f), new TintEffect());
    }

    // ------------------------------------------------------------------ one validation row per parameter

    [TestMethod]
    public void AlphaBiLevel_Threshold_IsAFractionInTheUnitInterval()
    {
        AssertRange(static v => _ = new AlphaBiLevelEffect(v), s_unitValid, s_unitInvalid, "threshold");
    }

    [TestMethod]
    public void AlphaInverse_Color_HasFiniteComponentsAndAlphaInTheUnitInterval()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AlphaInverseEffect(new ColorF(float.NaN, 0f, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AlphaInverseEffect(new ColorF(0f, float.PositiveInfinity, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AlphaInverseEffect(new ColorF(0f, 0f, 0f, 1.5f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AlphaInverseEffect(new ColorF(0f, 0f, 0f, float.NaN)));
        Assert.AreEqual(new ColorF(1.2f, -0.1f, 0f, 1f), new AlphaInverseEffect(new ColorF(1.2f, -0.1f, 0f, 1f)).Color, "wide-gamut components are kept");
    }

    [TestMethod]
    public void AlphaModulateFixed_Amount_IsFiniteAndNotNegative()
    {
        AssertRange(static v => _ = new AlphaModulateFixedEffect(v), [0f, 0.5f, 1f, 4f], [-0.001f, float.NaN, float.PositiveInfinity, float.NegativeInfinity], "amount");
    }

    [TestMethod]
    public void AlphaReplace_Alpha_IsAFractionInTheUnitInterval()
    {
        AssertRange(static v => _ = new AlphaReplaceEffect(v), s_unitValid, s_unitInvalid, "alpha");
    }

    [TestMethod]
    public void BiLevel_Threshold_IsAFractionInTheUnitInterval()
    {
        AssertRange(static v => _ = new BiLevelEffect(v), s_unitValid, s_unitInvalid, "threshold");
    }

    [TestMethod]
    public void BlurImage_Radius_IsFiniteAndNotNegative()
    {
        AssertRange(static v => _ = new BlurImageEffect(v), [0f, 0.5f, 100f], [-0.001f, float.NaN, float.PositiveInfinity, float.NegativeInfinity], "radius");
    }

    [TestMethod]
    public void ColorChange_BothColors_AreValidated()
    {
        var bad = new ColorF(0f, 0f, 0f, -0.1f);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorChangeEffect(bad, s_red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorChangeEffect(s_red, bad));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorChangeEffect(new ColorF(float.NaN, 0f, 0f, 1f), s_red));
    }

    [TestMethod]
    public void ColorReplace_Color_IsValidated()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorReplaceEffect(new ColorF(0f, 0f, 0f, 2f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorReplaceEffect(new ColorF(0f, float.NegativeInfinity, 0f, 1f)));
    }

    [TestMethod]
    public void Duotone_BothColors_AreValidated()
    {
        var bad = new ColorF(0f, 0f, float.NaN, 1f);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DuotoneEffect(bad, s_red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DuotoneEffect(s_red, bad));
    }

    [TestMethod]
    public void FillOverlayImage_PaintAndBlend_AreValidated()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FillOverlayImageEffect(new PaintId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FillOverlayImageEffect(new PaintId(0), (BlendMode)16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FillOverlayImageEffect(new PaintId(0), (BlendMode)(-1)));
        Assert.AreEqual(BlendMode.Luminosity, new FillOverlayImageEffect(new PaintId(0), BlendMode.Luminosity).Blend);
    }

    [TestMethod]
    public void Hsl_Hue_IsAtLeastZeroAndBelowAFullTurn()
    {
        _ = new HslEffect(new Angle(0));
        _ = new HslEffect(new Angle(Angle.FullCircleUnits - 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HslEffect(new Angle(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HslEffect(new Angle(Angle.FullCircleUnits)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HslEffect(new Angle(int.MinValue)));
    }

    [TestMethod]
    public void Hsl_Saturation_IsAFractionInTheSignedUnitInterval()
    {
        AssertRange(static v => _ = new HslEffect(default, v, 0f), s_signedValid, s_signedInvalid, "saturation");
    }

    [TestMethod]
    public void Hsl_Luminance_IsAFractionInTheSignedUnitInterval()
    {
        AssertRange(static v => _ = new HslEffect(default, 0f, v), s_signedValid, s_signedInvalid, "luminance");
    }

    [TestMethod]
    public void Luminance_Brightness_IsAFractionInTheSignedUnitInterval()
    {
        AssertRange(static v => _ = new LuminanceEffect(v, 0f), s_signedValid, s_signedInvalid, "brightness");
    }

    [TestMethod]
    public void Luminance_Contrast_IsAFractionInTheSignedUnitInterval()
    {
        AssertRange(static v => _ = new LuminanceEffect(0f, v), s_signedValid, s_signedInvalid, "contrast");
    }

    [TestMethod]
    public void Tint_Hue_IsAtLeastZeroAndBelowAFullTurn()
    {
        _ = new TintEffect(new Angle(Angle.FullCircleUnits - 1), 0f);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TintEffect(new Angle(-1), 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TintEffect(new Angle(Angle.FullCircleUnits), 0f));
    }

    [TestMethod]
    public void Tint_Amount_IsAFractionInTheSignedUnitInterval()
    {
        AssertRange(static v => _ = new TintEffect(default, v), s_signedValid, s_signedInvalid, "amount");
    }

    // ------------------------------------------------------------------ nested alphaMod

    [TestMethod]
    public void AlphaModulate_HoldsTheNestedChain()
    {
        var inner = ImageEffectChain.Create(new AlphaModulateFixedEffect(0.5f), new GrayscaleEffect());
        var effect = new AlphaModulateEffect(inner);

        Assert.AreSame(inner, effect.Content);
        Assert.AreEqual(2, effect.Content.Count);
        Assert.IsNotNull(new AlphaModulateEffect(ImageEffectChain.Empty).Content, "an empty container is accepted");
    }

    [TestMethod]
    public void AlphaModulate_ChainMayNestAlphaModulate()
    {
        var innermost = new AlphaModulateEffect(ImageEffectChain.Create(new AlphaReplaceEffect(0.5f)));
        var middle = new AlphaModulateEffect(ImageEffectChain.Create(innermost, new BiLevelEffect(0.5f)));
        var outer = new AlphaModulateEffect(ImageEffectChain.Create(middle));

        Assert.AreEqual(0, ImageEffectChain.Create(new GrayscaleEffect()).NestingDepth);
        Assert.AreEqual(1, ImageEffectChain.Create(innermost).NestingDepth);
        Assert.AreEqual(2, ImageEffectChain.Create(middle).NestingDepth);
        Assert.AreEqual(3, ImageEffectChain.Create(outer).NestingDepth);
        Assert.AreSame(innermost, middle.Content[0]);
        Assert.AreEqual(
            outer,
            new AlphaModulateEffect(ImageEffectChain.Create(new AlphaModulateEffect(ImageEffectChain.Create(innermost, new BiLevelEffect(0.5f))))));
    }

    [TestMethod]
    public void AlphaModulate_RejectsNullAndTooDeepNesting()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new AlphaModulateEffect(null!));

        ImageEffectChain chain = ImageEffectChain.Empty;
        for (int level = 0; level < AlphaModulateEffect.MaxNestingDepth; level++)
        {
            chain = ImageEffectChain.Create(new AlphaModulateEffect(chain));
        }

        Assert.AreEqual(AlphaModulateEffect.MaxNestingDepth, chain.NestingDepth);
        Assert.ThrowsExactly<ArgumentException>(() => new AlphaModulateEffect(chain));
        Assert.AreEqual(chain.GetHashCode(), chain.GetHashCode());
        Assert.IsTrue(chain.ToString().StartsWith("ImageEffectChain [AlphaModulateEffect content ", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ equality, hashing and formatting

    [TestMethod]
    public void Effects_CompareByValue()
    {
        Assert.AreEqual(new BiLevelEffect(0.5f), new BiLevelEffect(0.5f));
        Assert.AreEqual(new BiLevelEffect(0.5f).GetHashCode(), new BiLevelEffect(0.5f).GetHashCode());
        Assert.AreNotEqual(new BiLevelEffect(0.5f), new BiLevelEffect(0.6f));
        Assert.AreNotEqual<ImageEffect>(new BiLevelEffect(0.5f), new AlphaBiLevelEffect(0.5f), "different kinds with equal parameters differ");
        Assert.AreEqual(new GrayscaleEffect(), new GrayscaleEffect());
        Assert.AreNotEqual<ImageEffect>(new AlphaCeilingEffect(), new AlphaFloorEffect());
        Assert.AreEqual(new ColorChangeEffect(s_red, s_blue), new ColorChangeEffect(s_red, s_blue, true));
        Assert.AreNotEqual(new ColorChangeEffect(s_red, s_blue), new ColorChangeEffect(s_red, s_blue, false));
        Assert.AreNotEqual(new ColorChangeEffect(s_red, s_blue), new ColorChangeEffect(s_blue, s_red));
        Assert.AreEqual(new AlphaInverseEffect(null), new AlphaInverseEffect());
        Assert.AreNotEqual(new AlphaInverseEffect(), new AlphaInverseEffect(s_red));
        Assert.AreEqual(new FillOverlayImageEffect(new PaintId(2), BlendMode.Screen), new FillOverlayImageEffect(new PaintId(2), BlendMode.Screen));
        Assert.AreNotEqual(new FillOverlayImageEffect(new PaintId(2), BlendMode.Screen), new FillOverlayImageEffect(new PaintId(3), BlendMode.Screen));
        Assert.AreEqual(new HslEffect(Angle.FromDegrees(10), 0.1f, 0.2f), new HslEffect(Angle.FromDegrees(10), 0.1f, 0.2f));
        Assert.AreNotEqual(new HslEffect(Angle.FromDegrees(10)), new HslEffect(Angle.FromDegrees(11)));
        Assert.AreEqual(
            new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect())),
            new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect())));
        Assert.AreNotEqual(
            new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect())),
            new AlphaModulateEffect(ImageEffectChain.Create(new AlphaCeilingEffect())));
    }

    [TestMethod]
    public void Chains_KeepDocumentOrderAndCompareByOrderAndValue()
    {
        ImageEffect[] effects = [new GrayscaleEffect(), new BiLevelEffect(0.5f), new BlurImageEffect(2f)];
        var chain = ImageEffectChain.Create(effects);

        Assert.AreEqual(3, chain.Count);
        CollectionAssert.AreEqual(effects, chain.ToArray());
        Assert.AreEqual(ImageEffectChain.Create(effects), chain);
        Assert.AreEqual(ImageEffectChain.Create(effects).GetHashCode(), chain.GetHashCode());
        Assert.AreEqual(chain, ImageEffectChain.Create(effects.AsEnumerable()));
        Assert.AreNotEqual(chain, ImageEffectChain.Create(effects[1], effects[0], effects[2]), "the order is part of the value");
        Assert.AreNotEqual(chain, ImageEffectChain.Create(effects[0], effects[1]));
        Assert.AreEqual(chain, ImageEffectChain.Create(effects[0], effects[1]).Add(effects[2]));
        Assert.AreEqual(2, ImageEffectChain.Create(effects[0], effects[1]).Count, "Add does not change the chain it is called on");
    }

    [TestMethod]
    public void Chains_OfDistinctValuesAreEqualButDistinctInstances()
    {
        var left = ImageEffectChain.Create(new BiLevelEffect(0.5f));
        var right = ImageEffectChain.Create(new BiLevelEffect(0.5f));

        Assert.AreNotSame(left, right);
        Assert.IsTrue(left == right);
        Assert.IsFalse(left != right);
    }

    [TestMethod]
    public void ImageResources_CompareTheirEffectChains()
    {
        var blob = BlobId.Compute("image"u8);
        var size = new PowerSharp.Graphics.Geometry.Size2I(10, 10);
        var plain = ImageResource.CreateRaster(blob, ImageFormat.Png, size);
        var gray = ImageResource.CreateRaster(blob, ImageFormat.Png, size, effects: ImageEffectChain.Create(new GrayscaleEffect()));
        var grayAgain = ImageResource.CreateRaster(blob, ImageFormat.Png, size, effects: ImageEffectChain.Create(new GrayscaleEffect()));

        Assert.AreNotEqual(plain, gray);
        Assert.AreEqual(gray, grayAgain);
        Assert.AreEqual(gray.GetHashCode(), grayAgain.GetHashCode());
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            // A culture with a decimal comma works without culture data (invariant globalization mode).
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = comma;

            Assert.AreEqual("AlphaBiLevelEffect threshold 0.5", new AlphaBiLevelEffect(0.5f).ToString());
            Assert.AreEqual("AlphaCeilingEffect", new AlphaCeilingEffect().ToString());
            Assert.AreEqual("AlphaFloorEffect", new AlphaFloorEffect().ToString());
            Assert.AreEqual("AlphaInverseEffect", new AlphaInverseEffect().ToString());
            Assert.AreEqual("AlphaInverseEffect color (1, 0, 0, 1)", new AlphaInverseEffect(s_red).ToString());
            Assert.AreEqual("AlphaModulateFixedEffect amount 0.5", new AlphaModulateFixedEffect(0.5f).ToString());
            Assert.AreEqual("AlphaReplaceEffect alpha 0.25", new AlphaReplaceEffect(0.25f).ToString());
            Assert.AreEqual("BiLevelEffect threshold 0.5", new BiLevelEffect(0.5f).ToString());
            Assert.AreEqual("BlurImageEffect radius 4.5, grow True", new BlurImageEffect(4.5f).ToString());
            Assert.AreEqual("ColorChangeEffect from (1, 0, 0, 1), to (0, 0, 1, 0.5), useAlpha True", new ColorChangeEffect(s_red, s_blue).ToString());
            Assert.AreEqual("ColorReplaceEffect color (0, 0, 1, 0.5)", new ColorReplaceEffect(s_blue).ToString());
            Assert.AreEqual("DuotoneEffect (1, 0, 0, 1) to (0, 0, 1, 0.5)", new DuotoneEffect(s_red, s_blue).ToString());
            Assert.AreEqual("FillOverlayImageEffect paint 3, Multiply", new FillOverlayImageEffect(new PaintId(3), BlendMode.Multiply).ToString());
            Assert.AreEqual("GrayscaleEffect", new GrayscaleEffect().ToString());
            Assert.AreEqual("HslEffect hue 30.5, saturation 0.2, luminance -0.1", new HslEffect(Angle.FromDegrees(30.5), 0.2f, -0.1f).ToString());
            Assert.AreEqual("LuminanceEffect brightness 0.2, contrast -0.3", new LuminanceEffect(0.2f, -0.3f).ToString());
            Assert.AreEqual("TintEffect hue 210, amount 0.4", new TintEffect(Angle.FromDegrees(210), 0.4f).ToString());
            Assert.AreEqual(
                "AlphaModulateEffect content ImageEffectChain [GrayscaleEffect; BiLevelEffect threshold 0.5]",
                new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect(), new BiLevelEffect(0.5f))).ToString());
            Assert.AreEqual(
                "ImageEffectChain [GrayscaleEffect; BiLevelEffect threshold 0.5]",
                ImageEffectChain.Create(new GrayscaleEffect(), new BiLevelEffect(0.5f)).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void TheSetOfEffects_IsTheSeventeenBlipEffects()
    {
        Type[] derived = [.. typeof(ImageEffect).Assembly.GetTypes().Where(static t => t.BaseType == typeof(ImageEffect))];

        string[] expected =
        [
            "AlphaBiLevelEffect", "AlphaCeilingEffect", "AlphaFloorEffect", "AlphaInverseEffect", "AlphaModulateEffect", "AlphaModulateFixedEffect",
            "AlphaReplaceEffect", "BiLevelEffect", "BlurImageEffect", "ColorChangeEffect", "ColorReplaceEffect", "DuotoneEffect", "FillOverlayImageEffect",
            "GrayscaleEffect", "HslEffect", "LuminanceEffect", "TintEffect",
        ];
        CollectionAssert.AreEquivalent(expected, derived.Select(static t => t.Name).ToArray());
        Assert.IsTrue(derived.All(static t => t.IsSealed && t.IsPublic));
    }
}
