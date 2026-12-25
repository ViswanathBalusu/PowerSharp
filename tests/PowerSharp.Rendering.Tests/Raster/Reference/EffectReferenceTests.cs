// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Raster.Conformance;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// Each effect of the managed backend against <see cref="EffectReference"/> (T25.14.05, TR-RAS-005, RR-RAS-010): the structural similarity of the visual harness is at least 0.995 for the
/// luminance and for the alpha. The composition of five effects gives the committed picture byte for byte.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-005")]
[Requirement("RR-RAS-010")]
public sealed class EffectReferenceTests
{
    private const double Required = 0.995;
    private const int Side = 120;
    private const int WideMargin = 64;
    private const string UpdateVariable = SnapshotMode.UpdateEnvironmentVariable;

    private static readonly int[] s_resolutions = [72, 96];
    private static readonly RectangleF s_content = new(34f, 30f, 52f, 44f);
    private static readonly ColorF s_overlay = new(0.1f, 0.7f, 0.3f, 0.6f);

    private static readonly Dictionary<string, Func<DisplayListBuilder, Effect[]>> s_effects = new(StringComparer.Ordinal)
    {
        ["blur 3"] = static _ => [new BlurEffect(3f, growBounds: true)],
        ["blur 11"] = static _ => [new BlurEffect(11f, growBounds: true)],
        ["soft edge 4"] = static _ => [new SoftEdgeEffect(4f)],
        ["soft edge 10"] = static _ => [new SoftEdgeEffect(10f)],
        ["glow 6"] = static _ => [new GlowEffect(new ColorF(1f, 0.6f, 0f, 0.8f), 6f)],
        ["glow 24"] = static _ => [new GlowEffect(new ColorF(0f, 0.2f, 1f, 1f), 24f)],
        ["outer shadow"] = static _ => [new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 6f, 8f, 0.8f)],
        ["outer shadow, hard"] = static _ => [new OuterShadowEffect(new ColorF(0.4f, 0f, 0.2f, 1f), 0f, 7.3f, 2.1f)],
        ["outer shadow, perspective"] = static _ => [new OuterShadowEffect(new ColorF(0.1f, 0.1f, 0.4f, 0.6f), 4f, 3f, 0.5f, 0.9f, -0.5f, 0.4f, 0.1f, EffectAlignment.BottomLeft)],
        ["inner shadow"] = static _ => [new InnerShadowEffect(new ColorF(0f, 0f, 0f, 0.6f), 5f, 4f, 0.8f)],
        ["inner shadow, far"] = static _ => [new InnerShadowEffect(new ColorF(0.5f, 0f, 0f, 0.9f), 11f, 9f, 3.9f)],
        ["reflection"] = static _ => [new ReflectionEffect(0.5f, 0.6f, 0f, 0f, 0.9f, 2f, 1.5707964f, 1.5707964f, 1f, -1f)],
        ["reflection, blurred"] = static _ => [new ReflectionEffect(5f, 0.9f, 0.1f, 0.1f, 0.8f, 4f, 1.5707964f, 1.5707964f, 1f, -0.7f, 0.2f)],
        ["fill overlay, normal"] = static builder => [new FillOverlayEffect(builder.AddPaint(new SolidPaint(s_overlay)), BlendMode.Normal)],
        ["fill overlay, multiply"] = static builder => [new FillOverlayEffect(builder.AddPaint(new SolidPaint(s_overlay)), BlendMode.Multiply)],
        ["fill overlay, screen"] = static builder => [new FillOverlayEffect(builder.AddPaint(new SolidPaint(s_overlay)), BlendMode.Screen)],
        ["five effects"] = static _ => Five(),
    };

    // Blurs with σ above 8 pixels, where FR-RAS-231 allows three boxes.
    private static readonly Dictionary<string, Func<DisplayListBuilder, Effect[]>> s_wide = new(StringComparer.Ordinal)
    {
        ["blur 24"] = static _ => [new BlurEffect(24f, growBounds: true)],
        ["outer shadow 26"] = static _ => [new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.7f), 26f, 5f, 1.57f)],
        ["inner shadow 24"] = static _ => [new InnerShadowEffect(new ColorF(0.5f, 0f, 0f, 0.9f), 24f, 9f, 3.9f)],
        ["glow 54"] = static _ => [new GlowEffect(new ColorF(0f, 0.2f, 1f, 1f), 54f)],
        ["reflection 24"] = static _ => [new ReflectionEffect(24f, 0.9f, 0.1f, 0.1f, 0.8f, 4f, 1.5707964f, 1.5707964f, 1f, -0.7f, 0.2f)],
    };

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Each effect at the resolutions of the conformance scenes that a screen uses.</summary>
    public static IEnumerable<object[]> Cases => s_effects.Keys.SelectMany(static name => s_resolutions.Select(dpi => new object[] { name, dpi }));

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Effect_MatchesTheReference(string name, int dpi)
    {
        RgbaImage actual = Render(s_effects[name], dpi);
        RgbaImage expected = Reference(s_effects[name], dpi);

        (double luminance, double alpha) = Similarity(expected, actual);
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name} at {dpi} dpi: SSIM {luminance:F6} luminance, {alpha:F6} alpha; the largest difference is {Largest(expected, actual)}"));
        Assert.IsGreaterThanOrEqualTo(Required, luminance, "luminance");
        Assert.IsGreaterThanOrEqualTo(Required, alpha, "alpha");

        // The effect does something, so the content alone would not have passed.
        (double plainLuminance, double plainAlpha) = Similarity(expected, Render(static _ => [], dpi));
        Assert.IsLessThan(Required, Math.Min(plainLuminance, plainAlpha), "The content without the effect.");
    }

    // With σ above 8 pixels the backend uses the approximation of FR-RAS-231: it matches the double-precision boxes at the bound. Against the exact kernel the structural similarity of
    // the alpha of a blur, a glow or an outer shadow is 0.982 to 0.998 with σ from 8 to 30, partly below the bound of TR-RAS-005 (open question 8 of spec 25), and the largest difference stays
    // within the 16 steps of spec 03 section 7. The worst σ is 8.24, where the size of the boxes is rounded down the most.
    [TestMethod]
    [DataRow("blur 24", 72)]
    [DataRow("blur 24", 96)]
    [DataRow("outer shadow 26", 72)]
    [DataRow("outer shadow 26", 96)]
    [DataRow("inner shadow 24", 72)]
    [DataRow("inner shadow 24", 96)]
    [DataRow("glow 54", 72)]
    [DataRow("glow 54", 96)]
    [DataRow("reflection 24", 72)]
    [DataRow("reflection 24", 96)]
    public void WideBlur_MatchesTheBoxesOfTheFilterEffects(string name, int dpi)
    {
        RgbaImage actual = Render(s_wide[name], dpi);
        RgbaImage boxes = Reference(s_wide[name], dpi, WideMargin, usesBoxes: true);
        RgbaImage exact = Reference(s_wide[name], dpi, WideMargin);

        (double luminance, double alpha) = Similarity(boxes, actual);
        (double exactLuminance, double exactAlpha) = Similarity(exact, actual);
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name} at {dpi} dpi: boxes {luminance:F6} {alpha:F6}, exact kernel {exactLuminance:F6} {exactAlpha:F6}; the largest differences are {Largest(boxes, actual)} and {Largest(exact, actual)}"));
        Assert.IsGreaterThanOrEqualTo(Required, luminance, "luminance");
        Assert.IsGreaterThanOrEqualTo(Required, alpha, "alpha");
        Assert.IsLessThanOrEqualTo(1, Largest(boxes, actual));
        Assert.IsLessThanOrEqualTo(16, Largest(exact, actual));
    }

    // The bound tells the rules of section 6.7 from near ones: σ of a third of the radius instead of a half, and a glow without its dilation factor.
    [TestMethod]
    public void OtherConstants_AreBelowTheBound()
    {
        Assert.IsLessThan(Required, Lowest(static _ => [new BlurEffect(9f, growBounds: true)], static _ => [new BlurEffect(6f, growBounds: true)]));
        Assert.IsLessThan(Required, Lowest(static _ => [new GlowEffect(new ColorF(0f, 0.2f, 1f, 1f), 24f)], static _ => [new GlowEffect(new ColorF(0f, 0.2f, 1f, 1f), 20f)]));
        Assert.IsLessThan(Required, Lowest(static _ => [new SoftEdgeEffect(10f)], static _ => [new SoftEdgeEffect(8f)]));

        static double Lowest(Func<DisplayListBuilder, Effect[]> reference, Func<DisplayListBuilder, Effect[]> rendered)
        {
            (double luminance, double alpha) = Similarity(Reference(reference, 96), Render(rendered, 96));
            return Math.Min(luminance, alpha);
        }
    }

    [TestMethod]
    public void FiveEffects_GiveTheCommittedPicture_WhateverTheirOrderInTheStack()
    {
        RgbaImage actual = Render(static _ => Five(), 96);
        string golden = System.IO.Path.Combine(RepositoryRoot(), "tests", "PowerSharp.Rendering.Tests", "Raster", "Reference", "Snapshots", "EffectReferenceTests.FiveEffects.png");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            File.WriteAllBytes(golden, TestPng.Write(Straight(actual)));
        }

        RgbaImage expected = TestPng.Read(File.ReadAllBytes(golden));

        CollectionAssert.AreEqual(expected.Pixels, Straight(actual).Pixels, $"Set {UpdateVariable}=1 to write the picture again after a reviewed change of the rules.");
        CollectionAssert.AreEqual(actual.Pixels, Render(static _ => [.. Five().Reverse()], 96).Pixels, "The plan orders the effects.");
    }

    [TestMethod]
    public void Similarity_OfEqualAndShiftedPictures()
    {
        RgbaImage image = Render(static _ => Five(), 96);
        (double luminance, double alpha) = Similarity(image, image.Clone());
        Assert.AreEqual(1.0, luminance);
        Assert.AreEqual(1.0, alpha);

        var shifted = new RgbaImage(image.Width, image.Height);
        for (int y = 0; y < image.Height; y++)
        {
            int row = y * image.Width * 4;
            image.Pixels.AsSpan(row, (image.Width - 1) * 4).CopyTo(shifted.Pixels.AsSpan(row + 4));
        }

        (luminance, alpha) = Similarity(image, shifted);
        Assert.IsLessThan(1.0, luminance);
        Assert.IsLessThan(1.0, alpha);
    }

    private static Effect[] Five()
    {
        return
        [
            new SoftEdgeEffect(3f),
            new InnerShadowEffect(new ColorF(0f, 0f, 0f, 0.7f), 4f, 3f, 0.8f),
            new ReflectionEffect(1f, 0.7f, 0f, 0f, 0.8f, 3f, 1.5707964f, 1.5707964f, 1f, -1f),
            new OuterShadowEffect(new ColorF(0.3f, 0f, 0.3f, 0.8f), 5f, 9f, 0.8f),
            new GlowEffect(new ColorF(1f, 0.8f, 0f, 0.7f), 8f),
        ];
    }

    private static RgbaImage Render(Func<DisplayListBuilder, Effect[]> effects, int dpi)
    {
        var builder = new DisplayListBuilder(new SizeF(Side, Side));
        Effect[] stack = effects(builder);
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: stack.Length == 0 ? null : EffectStack.Create(stack), bounds: s_content));

        // An opaque gradient with a slanted edge, a translucent box over its corner and a hole, so that color, alpha and edges all vary.
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(0.9f, 0.2f, 0.1f, 1f)), new GradientStop(1f, new ColorF(0.1f, 0.4f, 0.9f, 1f))]);
        PathBuilder shape = new PathBuilder().MoveTo(new Vector2(34f, 30f)).LineTo(new Vector2(78f, 30f)).LineTo(new Vector2(70f, 74f)).LineTo(new Vector2(34f, 66f)).Close()
            .MoveTo(new Vector2(42f, 38f)).LineTo(new Vector2(42f, 50f)).LineTo(new Vector2(52f, 50f)).LineTo(new Vector2(52f, 38f)).Close();
        builder.FillPath(builder.AddPath(shape.ToPath()), builder.AddPaint(new LinearGradientPaint(new PointF(34f, 30f), new PointF(80f, 70f), stops)));
        builder.FillPath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(58f, 44.5f)).LineTo(new Vector2(86f, 44.5f)).LineTo(new Vector2(86f, 74f)).LineTo(new Vector2(58f, 74f)).Close().ToPath()),
            builder.AddPaint(new SolidPaint(new ColorF(0.2f, 0.8f, 0.2f, 0.5f))));
        builder.PopLayer();
        return SceneReference.Render(builder.Build(), dpi, null);
    }

    private static RgbaImage Reference(Func<DisplayListBuilder, Effect[]> effects, int dpi, int margin = 0, bool usesBoxes = false)
    {
        return new EffectReference(Render(static _ => [], dpi), s_content, dpi / 72.0, margin, usesBoxes).Apply(s_overlay, effects(new DisplayListBuilder(new SizeF(Side, Side))));
    }

    // Over white and over black, because a premultiplied color alone hides what is under it; the lower one counts.
    private static (double Luminance, double Alpha) Similarity(RgbaImage expected, RgbaImage actual)
    {
        RgbaImage expectedStraight = Straight(expected);
        RgbaImage actualStraight = Straight(actual);
        double luminance = Math.Min(Ssim.Compute(expectedStraight, actualStraight, 255), Ssim.Compute(expectedStraight, actualStraight, 0));
        return (luminance, Ssim.Compute(AlphaOf(expected), AlphaOf(actual), expected.Width, expected.Height));
    }

    private static RgbaImage Straight(RgbaImage premultiplied)
    {
        return RgbaImage.FromPremultiplied(premultiplied.Width, premultiplied.Height, premultiplied.Pixels);
    }

    private static double[] AlphaOf(RgbaImage image)
    {
        double[] alpha = new double[image.Width * image.Height];
        for (int i = 0; i < alpha.Length; i++)
        {
            alpha[i] = image.Pixels[(i * 4) + 3];
        }

        return alpha;
    }

    private static int Largest(RgbaImage expected, RgbaImage actual)
    {
        int largest = 0;
        for (int i = 0; i < expected.Pixels.Length; i++)
        {
            largest = Math.Max(largest, Math.Abs(expected.Pixels[i] - actual.Pixels[i]));
        }

        return largest;
    }

    private static string RepositoryRoot()
    {
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(PowerSharp.Graphics.Testing.ConformanceScenes.SceneDirectory, "..", ".."));
    }
}
