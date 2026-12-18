// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The rect gradient shader (T25.03.05, FR-RAS-133, TR-RAS-003, spec 25 section 6.5): t is 0 inside the focus rectangle and 1 on the
/// bounds, the analytic max-norm values hold at midpoints, a side without room gives 1, a point focus works at each corner of the bounds,
/// every pixel of 256 × 256 renders matches the double-precision formula (<see cref="GradientReference"/>) within one 8-bit step, and the
/// samples of <c>tests/fixtures/paints/rect-gradient.json</c> hold. The analytic values are worked out by hand from the formula of
/// section 6.5.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-133")]
public sealed class RectGradientShaderTests
{
    private const int Size = 256;

    // Black at t = 0 to white at t = 1, so that entry k has the grey round(k × 255 ÷ 1023).
    private static GradientStops BlackToWhite()
    {
        return GradientStops.Create([new GradientStop(0f, new ColorF(0f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]);
    }

    private static RectGradientShader Shader(RectangleF focus, RectangleF bounds)
    {
        return (RectGradientShader)GradientReference.Create(new RectGradientPaint(focus, bounds, BlackToWhite()), Matrix3x2.Identity).Shader!;
    }

    // The grey of the pixel whose centre is (x + 0.5, y + 0.5).
    private static byte GreyAt(RectGradientShader shader, int x, int y)
    {
        byte[] pixel = new byte[4];
        shader.Shade(x, y, pixel);
        Assert.AreEqual(255, pixel[3]);
        Assert.AreEqual(pixel[0], pixel[1]);
        return pixel[0];
    }

    [TestMethod]
    public void InsideTheFocus_TIsZero()
    {
        RectGradientShader shader = Shader(new RectangleF(40f, 50f, 20f, 10f), new RectangleF(0f, 0f, 100f, 80f));

        Assert.AreEqual(0f, shader.Parameter(40f, 50f));
        Assert.AreEqual(0f, shader.Parameter(60f, 60f));
        Assert.AreEqual(0f, shader.Parameter(51.3f, 55.5f));
        for (int y = 50; y < 60; y++)
        {
            for (int x = 40; x < 60; x++)
            {
                Assert.AreEqual(0, GreyAt(shader, x, y));
            }
        }
    }

    [TestMethod]
    public void OnAndBeyondTheBounds_TIsOne()
    {
        RectGradientShader shader = Shader(new RectangleF(40f, 50f, 20f, 10f), new RectangleF(0f, 0f, 100f, 80f));

        Assert.AreEqual(1f, shader.Parameter(0f, 55f));
        Assert.AreEqual(1f, shader.Parameter(100f, 55f));
        Assert.AreEqual(1f, shader.Parameter(50f, 0f));
        Assert.AreEqual(1f, shader.Parameter(50f, 80f));
        Assert.AreEqual(1f, shader.Parameter(-30f, 200f));
        Assert.AreEqual(255, GreyAt(shader, -5, 55));
        Assert.AreEqual(255, GreyAt(shader, 120, 90));
    }

    [TestMethod]
    public void AtMidpoints_TIsTheAnalyticMaxNormValue()
    {
        // F = [40, 60] × [50, 60] in B = [0, 100] × [0, 80]: the rooms are 40 left, 40 right, 50 above and 20 below.
        RectGradientShader shader = Shader(new RectangleF(40f, 50f, 20f, 10f), new RectangleF(0f, 0f, 100f, 80f));

        Assert.AreEqual(0.5f, shader.Parameter(20f, 55f));   // (40 − 20) ÷ 40
        Assert.AreEqual(0.5f, shader.Parameter(80f, 55f));   // (80 − 60) ÷ 40
        Assert.AreEqual(0.5f, shader.Parameter(50f, 25f));   // (50 − 25) ÷ 50
        Assert.AreEqual(0.5f, shader.Parameter(50f, 70f));   // (70 − 60) ÷ 20
        Assert.AreEqual(0.75f, shader.Parameter(10f, 70f));  // max((40 − 10) ÷ 40, 0.5)
        Assert.AreEqual(0.25f, shader.Parameter(30f, 55f));  // (40 − 30) ÷ 40

        // Pixel (29, 54) has its centre at (29.5, 54.5): t = 10.5 ÷ 40 = 0.2625, entry round(268.5375) = 269, grey round(269 × 255 ÷ 1023) = 67.
        Assert.AreEqual(67, GreyAt(shader, 29, 54));
    }

    [TestMethod]
    public void AFocusTouchingTheLeftBound_GivesOneLeftOfIt()
    {
        // F.left = B.left = 0: the room on the left is 0, so every point left of the focus has t = 1 (spec 25 section 6.5).
        RectGradientShader shader = Shader(new RectangleF(0f, 30f, 40f, 20f), new RectangleF(0f, 0f, 100f, 80f));

        Assert.AreEqual(1f, shader.Parameter(-0.5f, 40f));
        Assert.AreEqual(1f, shader.Parameter(-1e-3f, 40f));
        Assert.AreEqual(0f, shader.Parameter(0f, 40f));
        Assert.AreEqual(0.5f, shader.Parameter(70f, 40f));  // (70 − 40) ÷ 60
        Assert.AreEqual(255, GreyAt(shader, -1, 40));
        Assert.AreEqual(0, GreyAt(shader, 0, 40));
    }

    [TestMethod]
    public void APointFocusAtEachCorner_GivesTheMaxNormFromThatCorner()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 80f);

        // Top left: t = max(x ÷ 100, y ÷ 80); beyond the left and top bounds there is no room.
        RectGradientShader topLeft = Shader(new RectangleF(0f, 0f, 0f, 0f), bounds);
        Assert.AreEqual(0.5f, topLeft.Parameter(50f, 40f));
        Assert.AreEqual(0.25f, topLeft.Parameter(25f, 10f));
        Assert.AreEqual(0f, topLeft.Parameter(0f, 0f));
        Assert.AreEqual(1f, topLeft.Parameter(-1f, 0f));

        // Top right: t = max((100 − x) ÷ 100, y ÷ 80).
        RectGradientShader topRight = Shader(new RectangleF(100f, 0f, 0f, 0f), bounds);
        Assert.AreEqual(0.75f, topRight.Parameter(25f, 20f));
        Assert.AreEqual(0.5f, topRight.Parameter(90f, 40f));
        Assert.AreEqual(1f, topRight.Parameter(101f, 40f));

        // Bottom left: t = max(x ÷ 100, (80 − y) ÷ 80).
        RectGradientShader bottomLeft = Shader(new RectangleF(0f, 80f, 0f, 0f), bounds);
        Assert.AreEqual(0.5f, bottomLeft.Parameter(10f, 40f));
        Assert.AreEqual(0.75f, bottomLeft.Parameter(75f, 70f));
        Assert.AreEqual(1f, bottomLeft.Parameter(10f, 81f));

        // Bottom right: t = max((100 − x) ÷ 100, (80 − y) ÷ 80).
        RectGradientShader bottomRight = Shader(new RectangleF(100f, 80f, 0f, 0f), bounds);
        Assert.AreEqual(0.5f, bottomRight.Parameter(50f, 60f));
        Assert.AreEqual(0.25f, bottomRight.Parameter(90f, 60f));
        Assert.AreEqual(0f, bottomRight.Parameter(100f, 80f));
    }

    [TestMethod]
    public void AFocusBeyondTheBounds_GivesOneOnThatSide()
    {
        // F.right = 120 lies beyond B.right = 100: the room on the right is negative, so a point right of the focus has t = 1, as the
        // reference evaluator of S03.04 has it; a point inside the focus extent on x is unaffected.
        RectGradientShader shader = Shader(new RectangleF(90f, 30f, 30f, 20f), new RectangleF(0f, 0f, 100f, 80f));

        Assert.AreEqual(1f, shader.Parameter(121f, 40f));
        Assert.AreEqual(0f, shader.Parameter(110f, 40f));
        Assert.AreEqual(0.5f, shader.Parameter(45f, 40f));  // (90 − 45) ÷ 90
    }

    [TestMethod]
    public void EveryPixel_MatchesTheReference()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0.9f, 0.2f, 1f)),
            new GradientStop(0.6f, new ColorF(0.2f, 0.5f, 0.9f, 0.7f)),
            new GradientStop(1f, new ColorF(0.1f, 0.1f, 0.3f, 1f)),
        ]);
        Matrix3x2 transform = Matrix3x2.CreateRotation(0.35f) * Matrix3x2.CreateTranslation(40f, -20f);
        RectGradientPaint[] paints =
        [
            new RectGradientPaint(new RectangleF(90f, 100f, 40f, 30f), new RectangleF(20f, 30f, 200f, 180f), stops),
            new RectGradientPaint(new RectangleF(60f, 60f, 0f, 0f), new RectangleF(10f, 10f, 220f, 200f), stops, transform: transform),
            new RectGradientPaint(new RectangleF(10f, 50f, 60f, 40f), new RectangleF(10f, 0f, 150f, 160f), stops, alphaInterpolation: AlphaInterpolation.Straight),
        ];
        foreach (RectGradientPaint paint in paints)
        {
            var current = Matrix3x2.CreateScale(1.1f, 0.9f);
            byte[] pixels = GradientReference.Render(GradientReference.Create(paint, current), Size, Size);
            GradientReference.AssertMatches(paint, current, pixels, Size, Size);
        }
    }

    [TestMethod]
    public void AnOpaqueTable_GivesAnOpaqueShader()
    {
        Assert.IsTrue(Shader(new RectangleF(40f, 50f, 20f, 10f), new RectangleF(0f, 0f, 100f, 80f)).IsOpaque);
    }

    [TestMethod]
    public void TheFixtureSamples_Hold()
    {
        Assert.IsTrue(GradientReference.AssertFixtures("rect-gradient.json") > 5);
    }
}
