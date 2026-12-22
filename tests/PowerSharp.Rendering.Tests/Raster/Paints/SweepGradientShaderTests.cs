// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>The sweep gradient shader (T25.21.01) against the reference evaluator of S03.14 on 256 × 256 renders.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-141")]
[Requirement("FR-DLS-038")]
public sealed class SweepGradientShaderTests
{
    private const int Size = 256;
    private const float Degree = MathF.PI / 180f;

    private static readonly ExtendMode[] s_modes = [ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect];

    private static GradientStops Stops()
    {
        return GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 1f, 0f, 1f)),
            new GradientStop(0.3f, new ColorF(0.9f, 0.2f, 0.1f, 0.6f)),
            new GradientStop(1f, new ColorF(0.1f, 0f, 0.6f, 1f)),
        ]);
    }

    private static int[] Reference(SweepGradientPaint paint, double x, double y)
    {
        ColorF c = PaintEvaluator.Evaluate(paint, new PointF((float)x, (float)y));
        return [Round(c.R * (double)c.A), Round(c.G * (double)c.A), Round(c.B * (double)c.A), Round(c.A)];
    }

    private static int Round(double value)
    {
        return (int)Math.Floor((value * 255.0) + 0.5);
    }

    private static void AssertMatches(SweepGradientPaint paint)
    {
        byte[] scalar = GradientReference.Render(GradientReference.Create(paint, Matrix3x2.Identity, 0), Size, Size);
        byte[] vector = GradientReference.Render(GradientReference.Create(paint, Matrix3x2.Identity, 128), Size, Size);
        CollectionAssert.AreEqual(scalar, vector, "Scalar and Vector128 give the same bytes.");

        int skipped = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int[] expected = Reference(paint, x + 0.5, y + 0.5);
                bool edge = false;
                for (int corner = 0; corner < 4 && !edge; corner++)
                {
                    int[] near = Reference(paint, x + 0.5 + ((corner & 1) == 0 ? -0.01 : 0.01), y + 0.5 + (corner < 2 ? -0.01 : 0.01));
                    for (int c = 0; c < 4; c++)
                    {
                        edge |= Math.Abs(near[c] - expected[c]) > 2;
                    }
                }

                if (edge)
                {
                    skipped++;
                    continue;
                }

                for (int c = 0; c < 4; c++)
                {
                    int actual = scalar[(((y * Size) + x) * 4) + c];
                    Assert.IsLessThanOrEqualTo(1, Math.Abs(expected[c] - actual), $"{paint} at {x},{y} channel {c}: {expected[c]} and {actual}");
                }
            }
        }

        Assert.IsLessThan(Size * Size / 50, skipped);
    }

    [TestMethod]
    [Timeout(600_000)]
    [DataRow(0f, 360f)]
    [DataRow(45f, 135f)]
    [DataRow(270f, 90f)]
    public void TheShader_MatchesTheReferenceInEveryExtendMode(float start, float end)
    {
        foreach (ExtendMode mode in s_modes)
        {
            AssertMatches(new SweepGradientPaint(new PointF(120.25f, 131f), start * Degree, end * Degree, Stops(), mode));
        }
    }

    [TestMethod]
    [Timeout(600_000)]
    public void EqualAngles_FollowTheOpenTypeRule()
    {
        foreach (ExtendMode mode in s_modes)
        {
            AssertMatches(new SweepGradientPaint(new PointF(128f, 128f), 90f * Degree, 90f * Degree, Stops(), mode));
        }
    }

    [TestMethod]
    [Timeout(600_000)]
    public void ANonUniformPaintTransform_MatchesTheReference()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(1.7f, 0.6f) * Matrix3x2.CreateRotation(0.5f) * Matrix3x2.CreateTranslation(100f, 90f);

        AssertMatches(new SweepGradientPaint(new PointF(10f, 20f), 0f, 300f * Degree, Stops(), ExtendMode.Pad, transform: transform));
    }

    [TestMethod]
    public void TheCentrePixel_TakesTheAngleZero()
    {
        var paint = new SweepGradientPaint(new PointF(10.5f, 10.5f), 0f, MathF.PI, Stops());

        byte[] pixels = GradientReference.Render(GradientReference.Create(paint, Matrix3x2.Identity), 16, 16);

        CollectionAssert.AreEqual(new byte[] { 255, 255, 0, 255 }, pixels[(((10 * 16) + 10) * 4)..(((10 * 16) + 11) * 4)]);
    }
}
