// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Effects;

// The expectations are worked out by hand from spec 03 section 4.5 (sigma = radius / 2, kernels evaluated to 3 sigma, so a blur radius r
// grows a rectangle by 1.5 r) and from the corner arithmetic written out in the comments; the randomized test builds the expected
// shadow box from System.Numerics matrices and Affine.TransformBounds, a formulation different from the corner loop of the
// implementation.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-044")]
public sealed class EffectBoundsTests
{
    private const float Epsilon = 1e-3f;
    private const float HalfPi = MathF.PI / 2f;
    private const float QuarterPi = MathF.PI / 4f;

    private static readonly ColorF s_color = new(0f, 0f, 0f, 0.5f);

    private static readonly RectangleF s_content = new(0f, 0f, 100f, 50f);

    private static void AssertRect(float x, float y, float width, float height, RectangleF actual, string message = "")
    {
        Assert.AreEqual(x, actual.X, Epsilon, "X " + message + actual);
        Assert.AreEqual(y, actual.Y, Epsilon, "Y " + message + actual);
        Assert.AreEqual(width, actual.Width, Epsilon, "Width " + message + actual);
        Assert.AreEqual(height, actual.Height, Epsilon, "Height " + message + actual);
    }

    [TestMethod]
    public void Compute_WithoutStackOrWithEmptyStack_ReturnsTheContentBounds()
    {
        AssertRect(0f, 0f, 100f, 50f, EffectBounds.Compute(s_content, null));
        AssertRect(0f, 0f, 100f, 50f, EffectBounds.Compute(s_content, EffectStack.Empty));
    }

    [TestMethod]
    public void Compute_NegativeExtents_AreNormalized()
    {
        var content = new RectangleF(100f, 50f, -100f, -50f);

        AssertRect(0f, 0f, 100f, 50f, EffectBounds.Compute(content, null));
        AssertRect(-6.25f, -6.25f, 112.5f, 62.5f, EffectBounds.Compute(content, EffectStack.Create(new GlowEffect(s_color, 5f))));
    }

    [TestMethod]
    public void Compute_ContentThatIsNotFinite_IsReturnedUnchanged()
    {
        var content = new RectangleF(float.NaN, 0f, 10f, 10f);
        RectangleF result = EffectBounds.Compute(content, EffectStack.Create(new GlowEffect(s_color, 5f)));

        Assert.IsTrue(float.IsNaN(result.X));
        Assert.AreEqual(10f, result.Width);
        Assert.IsTrue(float.IsNaN(EffectBounds.OutputBounds(content, new GlowEffect(s_color, 5f)).X));
    }

    [TestMethod]
    public void OutputBounds_NullEffect_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => EffectBounds.OutputBounds(s_content, null!));
    }

    [TestMethod]
    public void Compute_ZeroHeightContent_GetsItsEffectBounds()
    {
        var hairline = new RectangleF(0f, 0f, 100f, 0f);

        AssertRect(-6.25f, -6.25f, 112.5f, 12.5f, EffectBounds.Compute(hairline, EffectStack.Create(new GlowEffect(s_color, 5f))));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowOffsetAlongTheXAxis_MovesAndGrowsByThreeSigma()
    {
        // Blur 4: sigma 2, extent 6. Offset (10, 0). Shadow box x 10-6 .. 110+6, y 0-6 .. 50+6.
        var shadow = new OuterShadowEffect(s_color, 4f, 10f, 0f);

        AssertRect(4f, -6f, 112f, 62f, EffectBounds.OutputBounds(s_content, shadow));

        // Union with the content: left 0, top -6, right 116, bottom 56.
        AssertRect(0f, -6f, 116f, 62f, EffectBounds.Compute(s_content, EffectStack.Create(shadow)));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowOffsetAlongTheYAxis_FollowsTheDirectionClockwise()
    {
        // Direction pi/2 points down on the y-down page: offset (0, 10); no blur.
        var shadow = new OuterShadowEffect(s_color, 0f, 10f, HalfPi);

        AssertRect(0f, 10f, 100f, 50f, EffectBounds.OutputBounds(s_content, shadow));
        AssertRect(0f, 0f, 100f, 60f, EffectBounds.Compute(s_content, EffectStack.Create(shadow)));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowDiagonalDirection_UsesCosineAndSine()
    {
        // Direction 45 degrees, distance 10 sqrt 2: offset (10, 10).
        var shadow = new OuterShadowEffect(s_color, 0f, 10f * MathF.Sqrt(2f), QuarterPi);

        AssertRect(10f, 10f, 100f, 50f, EffectBounds.OutputBounds(s_content, shadow));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowWithoutScaleOffsetOrBlur_IsTheContentBounds()
    {
        var shadow = new OuterShadowEffect(s_color, 0f, 0f, 0f);

        AssertRect(0f, 0f, 100f, 50f, EffectBounds.OutputBounds(s_content, shadow));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowScaled_ScalesAboutTheAlignmentAnchor()
    {
        // Scale (0.5, 2) about the top-left corner (0, 0): x 0..50, y 0..100.
        var topLeft = new OuterShadowEffect(s_color, 0f, 0f, 0f, 0.5f, 2f, 0f, 0f, EffectAlignment.TopLeft);

        AssertRect(0f, 0f, 50f, 100f, EffectBounds.OutputBounds(s_content, topLeft));

        // About the center (50, 25): x 50 +- 25, y 25 +- 50.
        var center = new OuterShadowEffect(s_color, 0f, 0f, 0f, 0.5f, 2f, 0f, 0f, EffectAlignment.Center);

        AssertRect(25f, -25f, 50f, 100f, EffectBounds.OutputBounds(s_content, center));
        AssertRect(0f, -25f, 100f, 100f, EffectBounds.Compute(s_content, EffectStack.Create(center)));
    }

    [TestMethod]
    public void OutputBounds_EveryAlignment_ScalesAboutItsAnchor()
    {
        // Content x 10..110, y 20..80; scale 2 about each of the nine anchors.
        var content = new RectangleF(10f, 20f, 100f, 60f);
        float[] anchorX = [10f, 60f, 110f];
        float[] anchorY = [20f, 50f, 80f];
        EffectAlignment[] alignments =
        [
            EffectAlignment.TopLeft, EffectAlignment.Top, EffectAlignment.TopRight,
            EffectAlignment.Left, EffectAlignment.Center, EffectAlignment.Right,
            EffectAlignment.BottomLeft, EffectAlignment.Bottom, EffectAlignment.BottomRight,
        ];

        for (int i = 0; i < alignments.Length; i++)
        {
            float ax = anchorX[i % 3];
            float ay = anchorY[i / 3];
            var shadow = new OuterShadowEffect(s_color, 0f, 0f, 0f, 2f, 2f, 0f, 0f, alignments[i]);
            float left = ax + (2f * (10f - ax));
            float top = ay + (2f * (20f - ay));

            AssertRect(left, top, 200f, 120f, EffectBounds.OutputBounds(content, shadow), alignments[i] + " ");
        }
    }

    [TestMethod]
    public void OutputBounds_OuterShadowSkewedHorizontally_ShearsAboutTheAnchor()
    {
        // Skew x by 45 degrees (tan = 1) about the top-left corner: x' = x + y. Corners (0,0) (100,0) (150,50) (50,50).
        var shadow = new OuterShadowEffect(s_color, 0f, 0f, 0f, 1f, 1f, QuarterPi, 0f, EffectAlignment.TopLeft);

        AssertRect(0f, 0f, 150f, 50f, EffectBounds.OutputBounds(s_content, shadow));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowSkewedVertically_ShearsAboutTheCenter()
    {
        // Skew y by 45 degrees about the center (50, 25): y' = y + dx for dx = x - 50, so y spans 25 +- (25 + 50).
        var shadow = new OuterShadowEffect(s_color, 0f, 0f, 0f, 1f, 1f, 0f, QuarterPi, EffectAlignment.Center);

        AssertRect(0f, -50f, 100f, 150f, EffectBounds.OutputBounds(s_content, shadow));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowSkewedScaledOffsetAndBlurred_AppliesScaleThenSkewThenOffsetThenGrowth()
    {
        // Content (0,0)-(100,50), anchor bottom-left (0,50). Scale (1, 0.5): dy in {-25, 0}. Skew x by 45 degrees: x' = dx + dy,
        // so x spans 0 + (-25) .. 100; y' = 50 + dy spans 25..50. Offset (20, 0) from distance 20 direction 0. Blur 8: extent 12.
        // Box: x -25+20-12 .. 100+20+12 = -17..132, y 25-12 .. 50+12 = 13..62.
        var shadow = new OuterShadowEffect(s_color, 8f, 20f, 0f, 1f, 0.5f, QuarterPi, 0f, EffectAlignment.BottomLeft);

        AssertRect(-17f, 13f, 149f, 49f, EffectBounds.OutputBounds(s_content, shadow));
    }

    [TestMethod]
    public void OutputBounds_OuterShadowWithNegativeScale_MirrorsAboutTheAnchor()
    {
        // Scale x by -1 about the right edge (100): x spans 100 - (x - 100) = 200 - x, so 100..200.
        var shadow = new OuterShadowEffect(s_color, 0f, 0f, 0f, -1f, 1f, 0f, 0f, EffectAlignment.Right);

        AssertRect(100f, 0f, 100f, 50f, EffectBounds.OutputBounds(s_content, shadow));
    }

    [TestMethod]
    public void OutputBounds_ReflectionAlignedAtTheBottom_MirrorsThroughScaleYAboutTheBottomEdge()
    {
        // Content x 10..110, y 20..60, bottom edge at y 60, scale y -1: y' = 120 - y, so 60..100.
        var content = new RectangleF(10f, 20f, 100f, 40f);
        var reflection = new ReflectionEffect(0f, 0.5f, 0f, 0f, 1f, 0f, HalfPi, HalfPi, 1f, -1f);

        AssertRect(10f, 60f, 100f, 40f, EffectBounds.OutputBounds(content, reflection));
        AssertRect(10f, 20f, 100f, 80f, EffectBounds.Compute(content, EffectStack.Create(reflection)));
    }

    [TestMethod]
    public void OutputBounds_ReflectionWithDistanceBlurAndScale_OffsetsThenGrows()
    {
        // Scale y -0.5 about the bottom edge: y' = 60 - 0.5 (y - 60), so 60..80. Distance 5 down: 65..85. Blur 2: extent 3.
        // Box x 10-3 .. 110+3, y 62..88.
        var content = new RectangleF(10f, 20f, 100f, 40f);
        var reflection = new ReflectionEffect(2f, 0.5f, 0f, 0f, 1f, 5f, HalfPi, HalfPi, 1f, -0.5f);

        AssertRect(7f, 62f, 106f, 26f, EffectBounds.OutputBounds(content, reflection));
        AssertRect(7f, 20f, 106f, 68f, EffectBounds.Compute(content, EffectStack.Create(reflection)));
    }

    [TestMethod]
    public void OutputBounds_ReflectionAlignedAtTheTop_MirrorsAboutTheTopEdge()
    {
        // Mirror about y 20: y' = 20 - (y - 20) = 40 - y, so y -20..20 (above the content).
        var content = new RectangleF(10f, 20f, 100f, 40f);
        var reflection = new ReflectionEffect(0f, 0.5f, 0f, 0f, 1f, 0f, 0f, HalfPi, 1f, -1f, 0f, 0f, EffectAlignment.Top);

        AssertRect(10f, -20f, 100f, 40f, EffectBounds.OutputBounds(content, reflection));
        AssertRect(10f, -20f, 100f, 80f, EffectBounds.Compute(content, EffectStack.Create(reflection)));
    }

    [TestMethod]
    public void OutputBounds_Glow_GrowsByFiveQuartersOfTheRadiusOnEverySide()
    {
        var glow = new GlowEffect(s_color, 8f);

        AssertRect(-10f, -10f, 120f, 70f, EffectBounds.OutputBounds(s_content, glow));
        AssertRect(-10f, -10f, 120f, 70f, EffectBounds.Compute(s_content, EffectStack.Create(glow)));
        AssertRect(0f, 0f, 100f, 50f, EffectBounds.OutputBounds(s_content, new GlowEffect(s_color, 0f)));
    }

    [TestMethod]
    public void OutputBounds_BlurThatGrowsBounds_GrowsByThreeSigma()
    {
        // Radius 6: sigma 3, extent 9.
        var blur = new BlurEffect(6f, true);

        AssertRect(-9f, -9f, 118f, 68f, EffectBounds.OutputBounds(s_content, blur));
        AssertRect(-9f, -9f, 118f, 68f, EffectBounds.Compute(s_content, EffectStack.Create(blur)));
    }

    [TestMethod]
    public void OutputBounds_BlurThatKeepsBounds_IsTheContentBounds()
    {
        var blur = new BlurEffect(6f, false);

        AssertRect(0f, 0f, 100f, 50f, EffectBounds.OutputBounds(s_content, blur));
        AssertRect(0f, 0f, 100f, 50f, EffectBounds.Compute(s_content, EffectStack.Create(blur)));
    }

    [TestMethod]
    public void OutputBounds_SoftEdgeInnerShadowAndFillOverlay_AddNothing()
    {
        Effect[] effects =
        [
            new SoftEdgeEffect(12f),
            new InnerShadowEffect(s_color, 10f, 20f, 1f),
            new FillOverlayEffect(new PaintId(1), BlendMode.Multiply),
        ];

        foreach (Effect effect in effects)
        {
            AssertRect(0f, 0f, 100f, 50f, EffectBounds.OutputBounds(s_content, effect), effect.Kind + " ");
            AssertRect(0f, 0f, 100f, 50f, EffectBounds.Compute(s_content, EffectStack.Create(effect)), effect.Kind + " ");
        }
    }

    [TestMethod]
    public void Compute_FullStack_IsTheUnionOfTheContentAndEveryEffect()
    {
        // Content x 0..100, y 0..50.
        //   Glow 10 (extent 12.5): x -12.5..112.5, y -12.5..62.5.
        //   Blur 4 (grows):        extent 6, inside the glow.
        //   Outer shadow:          distance 20 along x, blur 10 (extent 15): x 5..135, y -15..65.
        //   Reflection at bottom:  scale y -1 about y 50 gives y 50..100, blur 2 (extent 3): x -3..103, y 47..103.
        //   Soft edge, inner shadow, fill overlay: nothing.
        // Union: x -12.5..135, y -15..103.
        Effect[] effects =
        [
            new SoftEdgeEffect(5f),
            new BlurEffect(4f, true),
            new InnerShadowEffect(s_color, 3f, 2f, 0.5f),
            new FillOverlayEffect(new PaintId(2)),
            new ReflectionEffect(2f, 0.5f, 0f, 0f, 1f, 0f, HalfPi, HalfPi, 1f, -1f),
            new OuterShadowEffect(s_color, 10f, 20f, 0f),
            new GlowEffect(s_color, 10f),
        ];

        AssertRect(-12.5f, -15f, 147.5f, 118f, EffectBounds.Compute(s_content, EffectStack.Create(effects)));
        AssertRect(-12.5f, -15f, 147.5f, 118f, EffectBounds.Compute(s_content, EffectStack.Create(effects[^1], effects[0], effects[4], effects[2], effects[5], effects[1], effects[3])));
    }

    [TestMethod]
    public void Compute_EffectsDoNotChainOnEachOther()
    {
        // The glow grows the content by 12.5; the shadow is computed from the content, not from the glow: x 30..130.
        var stack = EffectStack.Create(new GlowEffect(s_color, 10f), new OuterShadowEffect(s_color, 0f, 30f, 0f));

        AssertRect(-12.5f, -12.5f, 142.5f, 75f, EffectBounds.Compute(s_content, stack));
    }

    [TestMethod]
    public void OutputBounds_OuterShadow_MatchesAMatrixConstructionForRandomParameters()
    {
        var random = new Random(20261211);
        EffectAlignment[] alignments = Enum.GetValues<EffectAlignment>();
        for (int iteration = 0; iteration < 300; iteration++)
        {
            var content = new RectangleF(Next(random, -200f, 200f), Next(random, -200f, 200f), Next(random, 1f, 300f), Next(random, 1f, 300f));
            float blur = Next(random, 0f, 20f);
            float distance = Next(random, 0f, 80f);
            float direction = Next(random, -7f, 7f);
            float scaleX = Next(random, -2f, 2f);
            float scaleY = Next(random, -2f, 2f);
            float skewX = Next(random, -1.2f, 1.2f);
            float skewY = Next(random, -1.2f, 1.2f);
            EffectAlignment alignment = alignments[random.Next(alignments.Length)];
            var shadow = new OuterShadowEffect(s_color, blur, distance, direction, scaleX, scaleY, skewX, skewY, alignment);
            var reflection = new ReflectionEffect(blur, 1f, 0f, 0f, 1f, distance, direction, direction, scaleX, scaleY, skewX, skewY, alignment);

            Vector2 anchor = AnchorOf(content, alignment);
            Matrix3x2 matrix = Matrix3x2.CreateTranslation(-anchor)
                * Matrix3x2.CreateScale(scaleX, scaleY)
                * new Matrix3x2(1f, MathF.Tan(skewY), MathF.Tan(skewX), 1f, 0f, 0f)
                * Matrix3x2.CreateTranslation(anchor + new Vector2(distance * MathF.Cos(direction), distance * MathF.Sin(direction)));
            RectangleF expected = Affine.TransformBounds(content, matrix).Inflate(1.5f * blur, 1.5f * blur);

            string message = "iteration " + iteration + " ";
            AssertRectClose(expected, EffectBounds.OutputBounds(content, shadow), message);
            AssertRectClose(expected, EffectBounds.OutputBounds(content, reflection), message);
            AssertRectClose(RectangleF.Union(content, expected), EffectBounds.Compute(content, EffectStack.Create(shadow)), message);
        }
    }

    private static void AssertRectClose(RectangleF expected, RectangleF actual, string message)
    {
        // Single-precision matrix arithmetic of the reference against double arithmetic of the implementation.
        float tolerance = 2e-3f * MathF.Max(1f, MathF.Max(MathF.Abs(expected.Width), MathF.Abs(expected.Height)) / 100f);
        Assert.AreEqual(expected.X, actual.X, tolerance, "X " + message + actual);
        Assert.AreEqual(expected.Y, actual.Y, tolerance, "Y " + message + actual);
        Assert.AreEqual(expected.Width, actual.Width, tolerance, "Width " + message + actual);
        Assert.AreEqual(expected.Height, actual.Height, tolerance, "Height " + message + actual);
    }

    private static float Next(Random random, float min, float max)
    {
        return min + ((max - min) * (float)random.NextDouble());
    }

    private static Vector2 AnchorOf(RectangleF r, EffectAlignment alignment)
    {
        int column = alignment switch
        {
            EffectAlignment.TopLeft or EffectAlignment.Left or EffectAlignment.BottomLeft => 0,
            EffectAlignment.Top or EffectAlignment.Center or EffectAlignment.Bottom => 1,
            _ => 2,
        };
        int row = alignment switch
        {
            EffectAlignment.TopLeft or EffectAlignment.Top or EffectAlignment.TopRight => 0,
            EffectAlignment.Left or EffectAlignment.Center or EffectAlignment.Right => 1,
            _ => 2,
        };
        return new Vector2(r.X + (r.Width * column / 2f), r.Y + (r.Height * row / 2f));
    }
}
