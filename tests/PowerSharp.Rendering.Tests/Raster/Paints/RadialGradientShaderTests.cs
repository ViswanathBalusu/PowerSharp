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
/// The two-circle radial gradient shader (T25.03.04, FR-RAS-132, RR-RAS-008, TR-RAS-003, spec 25 section 4.7): every pixel of 256 × 256
/// renders matches a double-precision solution of the two-circle equation of ISO 32000-2 section 8.7.4.5 (<see cref="GradientReference"/>)
/// within one 8-bit step, for concentric circles, a focal point inside, on and outside the end circle and a focal radius above the end
/// radius, in each extend mode; pixels outside the cone of an outside focal point stay transparent, and the samples of
/// <c>tests/fixtures/paints/radial-gradient.json</c> hold.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-132")]
[Requirement("RR-RAS-008")]
public sealed class RadialGradientShaderTests
{
    private const int Size = 256;

    private static readonly ExtendMode[] s_modes = [ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect];

    private static GradientStops Stops()
    {
        return GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 1f, 0f, 1f)),
            new GradientStop(0.3f, new ColorF(0.9f, 0.2f, 0.1f, 1f)),
            new GradientStop(1f, new ColorF(0.1f, 0f, 0.6f, 1f)),
        ]);
    }

    private static GradientStops TranslucentStops()
    {
        return GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(0f, 1f, 0.5f, 1f)),
            new GradientStop(1f, new ColorF(0.5f, 0f, 1f, 0.3f)),
        ]);
    }

    private static byte[] AssertRenderMatches(RadialGradientPaint paint, Matrix3x2 current, double maxSkipped = 0.02)
    {
        byte[] pixels = GradientReference.Render(GradientReference.Create(paint, current), Size, Size);
        GradientReference.AssertMatches(paint, current, pixels, Size, Size, maxSkipped);
        return pixels;
    }

    [TestMethod]
    public void ConcentricCircles_MatchTheReferenceInEveryExtendMode()
    {
        foreach (ExtendMode mode in s_modes)
        {
            AssertRenderMatches(new RadialGradientPaint(new PointF(128f, 128f), 0f, new PointF(128f, 128f), 60f, Stops(), mode), Matrix3x2.Identity);
            AssertRenderMatches(new RadialGradientPaint(new PointF(100f, 140f), 20f, new PointF(100f, 140f), 70f, TranslucentStops(), mode), Matrix3x2.Identity);
        }
    }

    [TestMethod]
    public void AFocalPointInsideTheEndCircle_MatchesTheReferenceInEveryExtendMode()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(1.3f, 0.7f) * Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateTranslation(30f, 10f);
        foreach (ExtendMode mode in s_modes)
        {
            AssertRenderMatches(new RadialGradientPaint(new PointF(100f, 110f), 0f, new PointF(128f, 128f), 50f, Stops(), mode), Matrix3x2.Identity);
            AssertRenderMatches(new RadialGradientPaint(new PointF(70f, 80f), 5f, new PointF(80f, 90f), 45f, TranslucentStops(), mode, transform: transform), Matrix3x2.CreateTranslation(-3.5f, 7.25f));
        }
    }

    [TestMethod]
    public void AFocalPointOnTheEndCircle_MatchesTheReferenceInEveryExtendMode()
    {
        // ‖c1 − c0‖ = r1 − r0 = 64: the leading coefficient is 0 and the equation is linear; the half plane behind the focal point is not painted.
        foreach (ExtendMode mode in s_modes)
        {
            byte[] pixels = AssertRenderMatches(new RadialGradientPaint(new PointF(64f, 128f), 0f, new PointF(128f, 128f), 64f, Stops(), mode), Matrix3x2.Identity);
            Assert.AreEqual(0, pixels[(((128 * Size) + 20) * 4) + 3], "A pixel behind the focal point stays transparent.");
        }
    }

    [TestMethod]
    public void AFocalPointOutsideTheEndCircle_MatchesTheReferenceAndLeavesTheOutsideOfTheConeTransparent()
    {
        foreach (ExtendMode mode in s_modes)
        {
            var paint = new RadialGradientPaint(new PointF(20f, 128f), 5f, new PointF(160f, 128f), 40f, Stops(), mode);
            byte[] pixels = AssertRenderMatches(paint, Matrix3x2.Identity);
            SpanSource source = GradientReference.Create(paint, Matrix3x2.Identity);
            Assert.IsFalse(source.Shader!.IsOpaque);

            // Every pixel that the reference leaves unpainted, also next to the cone, is transparent black; there are many of them.
            int outside = 0;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    GradientReference.Sample expected = GradientReference.At(paint, Matrix3x2.Identity, x + 0.5, y + 0.5);
                    GradientReference.Sample near = GradientReference.At(paint, Matrix3x2.Identity, x + 0.5, y + 0.51);
                    if (!expected.Painted && !near.Painted)
                    {
                        int i = ((y * Size) + x) * 4;
                        Assert.AreEqual(0u, (uint)(pixels[i] | pixels[i + 1] | pixels[i + 2] | pixels[i + 3]), $"Pixel ({x}, {y}) lies outside the cone.");
                        outside++;
                    }
                }
            }

            Assert.IsTrue(outside > Size * Size / 2, $"Only {outside} pixels lie outside the cone.");
        }
    }

    [TestMethod]
    public void AFocalRadiusAboveTheEndRadius_MatchesTheReferenceInEveryExtendMode()
    {
        foreach (ExtendMode mode in s_modes)
        {
            // The end circle inside the focal circle: every point is covered, by the smaller root where the larger has a negative radius.
            AssertRenderMatches(new RadialGradientPaint(new PointF(128f, 128f), 90f, new PointF(140f, 120f), 20f, Stops(), mode), Matrix3x2.Identity);

            // Disjoint circles with r0 > r1: a cone that narrows towards the end circle.
            AssertRenderMatches(new RadialGradientPaint(new PointF(60f, 100f), 40f, new PointF(200f, 160f), 10f, TranslucentStops(), mode), Matrix3x2.Identity);
        }
    }

    [TestMethod]
    public void ACoveringGradientWithAnOpaqueTable_IsOpaque()
    {
        Assert.IsTrue(GradientReference.Create(new RadialGradientPaint(new PointF(100f, 110f), 0f, new PointF(128f, 128f), 50f, Stops()), Matrix3x2.Identity).Shader!.IsOpaque);
        Assert.IsTrue(GradientReference.Create(new RadialGradientPaint(new PointF(128f, 128f), 90f, new PointF(140f, 120f), 20f, Stops()), Matrix3x2.Identity).Shader!.IsOpaque);
        Assert.IsFalse(GradientReference.Create(new RadialGradientPaint(new PointF(100f, 110f), 0f, new PointF(128f, 128f), 50f, TranslucentStops()), Matrix3x2.Identity).Shader!.IsOpaque);
        Assert.IsFalse(GradientReference.Create(new RadialGradientPaint(new PointF(64f, 128f), 0f, new PointF(128f, 128f), 64f, Stops()), Matrix3x2.Identity).Shader!.IsOpaque);
    }

    [TestMethod]
    public void TheCentreOfConcentricCirclesWithAFocalRadius_IsPainted()
    {
        // At the common centre D = (r0 δr)² − (−δr²)(−r0²) is 0 in exact arithmetic; rounding must not leave the pixel unpainted.
        var paint = new RadialGradientPaint(new PointF(10.5f, 10.5f), 3f, new PointF(10.5f, 10.5f), 7f, Stops());
        byte[] pixels = GradientReference.Render(GradientReference.Create(paint, Matrix3x2.Identity), 21, 21);
        for (int i = 3; i < pixels.Length; i += 4)
        {
            Assert.AreEqual(255, pixels[i]);
        }
    }

    [TestMethod]
    public void IdenticalCircles_PaintTheLastStopForRadiusZeroAndNothingOtherwise()
    {
        foreach (ExtendMode mode in s_modes)
        {
            SpanSource source = GradientReference.Create(new RadialGradientPaint(new PointF(5f, 5f), 0f, new PointF(5f, 5f), 0f, Stops(), mode), Matrix3x2.Identity);

            // The last stop (0.1, 0, 0.6): 25.5 and 153 round to 26 and 153.
            Assert.IsTrue(source.IsConstant);
            Assert.AreEqual(26, source.Red);
            Assert.AreEqual(0, source.Green);
            Assert.AreEqual(153, source.Blue);
            Assert.AreEqual(255, source.Alpha);

            Assert.IsFalse(ShaderFactory.TryCreate(new RadialGradientPaint(new PointF(5f, 5f), 4f, new PointF(5f, 5f), 4f, Stops(), mode), Matrix3x2.Identity, out _));
        }
    }

    [TestMethod]
    public void ShadingInSegments_GivesTheBytesOfTheWholeRow()
    {
        ISpanShader shader = GradientReference.Create(new RadialGradientPaint(new PointF(20f, 128f), 5f, new PointF(160f, 128f), 40f, Stops(), ExtendMode.Repeat), Matrix3x2.Identity).Shader!;
        byte[] whole = new byte[300 * 4];
        shader.Shade(-10, 120, whole);
        byte[] pieces = new byte[300 * 4];
        for (int done = 0, step = 1; done < 300; done += step, step = (step % 13) + 1)
        {
            int n = Math.Min(step, 300 - done);
            shader.Shade(-10 + done, 120, pieces.AsSpan(done * 4, n * 4));
        }

        CollectionAssert.AreEqual(whole, pieces);
    }

    [TestMethod]
    public void TheFixtureSamples_Hold()
    {
        Assert.IsTrue(GradientReference.AssertFixtures("radial-gradient.json") > 20);
    }
}
