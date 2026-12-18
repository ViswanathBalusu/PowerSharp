// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The linear gradient shader and the extend mapping (T25.03.03, FR-RAS-131, RR-RAS-008, TR-RAS-003, spec 25 section 4.7): every pixel
/// of 256 × 256 renders matches a double-precision evaluation of t = ((p − s) · (e − s)) ÷ ‖e − s‖² (<see cref="GradientReference"/>)
/// within one 8-bit step in each extend mode, a zero-length axis paints the last stop, the scalar and <see cref="Vector128"/> kernels write
/// the same bytes, and the samples of <c>tests/fixtures/paints/linear-gradient.json</c> hold.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-131")]
[Requirement("RR-RAS-008")]
public sealed class LinearGradientShaderTests
{
    private const int Size = 256;

    private static readonly ExtendMode[] s_modes = [ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect];

    // Red, a green at 0.4 and blue: three opaque stops with distinct slopes.
    private static GradientStops ThreeStops()
    {
        return GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)),
            new GradientStop(0.4f, new ColorF(0.2f, 0.8f, 0.1f, 1f)),
            new GradientStop(1f, new ColorF(0f, 0.1f, 1f, 1f)),
        ]);
    }

    // Two translucent stops, for the premultiplied table.
    private static GradientStops TranslucentStops()
    {
        return GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0.5f, 0f, 0.25f)),
            new GradientStop(1f, new ColorF(0f, 0.5f, 1f, 0.9f)),
        ]);
    }

    private static void AssertRenderMatches(LinearGradientPaint paint, Matrix3x2 current)
    {
        SpanSource source = GradientReference.Create(paint, current);
        byte[] pixels = GradientReference.Render(source, Size, Size);
        int compared = GradientReference.AssertMatches(paint, current, pixels, Size, Size);
        Assert.IsTrue(compared > Size * Size * 0.98);
    }

    [TestMethod]
    public void AHorizontalGradient_MatchesTheReferenceInEveryExtendMode()
    {
        // t runs from −1 at x = 0 to 3 at x = 256, so every mode extends on both sides; no pixel centre has an integer t.
        foreach (ExtendMode mode in s_modes)
        {
            AssertRenderMatches(new LinearGradientPaint(new PointF(64f, 0f), new PointF(128f, 0f), ThreeStops(), mode), Matrix3x2.Identity);
        }
    }

    [TestMethod]
    public void ADiagonalGradient_MatchesTheReferenceInEveryExtendMode()
    {
        foreach (ExtendMode mode in s_modes)
        {
            AssertRenderMatches(new LinearGradientPaint(new PointF(30.3f, 40.7f), new PointF(110.1f, 95.9f), ThreeStops(), mode), Matrix3x2.Identity);
            AssertRenderMatches(
                new LinearGradientPaint(new PointF(200f, 20f), new PointF(150f, 120f), TranslucentStops(), mode, alphaInterpolation: AlphaInterpolation.Straight),
                Matrix3x2.Identity);
        }
    }

    [TestMethod]
    public void ATransformedGradient_MatchesTheReferenceInEveryExtendMode()
    {
        Matrix3x2 paintTransform = Matrix3x2.CreateRotation(0.6f) * Matrix3x2.CreateScale(1.7f, 0.8f) * Matrix3x2.CreateTranslation(20f, -10f);
        var current = new Matrix3x2(1.2f, 0.3f, -0.2f, 0.9f, 15f, 30f);
        foreach (ExtendMode mode in s_modes)
        {
            AssertRenderMatches(new LinearGradientPaint(new PointF(10f, 10f), new PointF(60f, 35f), ThreeStops(), mode, transform: paintTransform), current);
            AssertRenderMatches(new LinearGradientPaint(new PointF(0f, 0f), new PointF(40f, 0f), TranslucentStops(), mode, transform: paintTransform), current);
        }
    }

    [TestMethod]
    public void AZeroLengthAxis_PaintsTheLastStopEverywhereInEveryMode()
    {
        // The last stop is opaque blue (0, 0.1, 1): 0.1 × 255 = 25.5 rounds up to 26.
        foreach (ExtendMode mode in s_modes)
        {
            var paint = new LinearGradientPaint(new PointF(50f, 50f), new PointF(50f, 50f), ThreeStops(), mode);
            SpanSource source = GradientReference.Create(paint, Matrix3x2.CreateRotation(0.3f));

            Assert.IsTrue(source.IsConstant);
            Assert.AreEqual(0, source.Red);
            Assert.AreEqual(26, source.Green);
            Assert.AreEqual(255, source.Blue);
            Assert.AreEqual(255, source.Alpha);
        }

        // A singular paint space still draws nothing, also for a degenerate axis.
        var degenerate = new LinearGradientPaint(new PointF(5f, 5f), new PointF(5f, 5f), ThreeStops());
        Assert.IsFalse(ShaderFactory.TryCreate(degenerate, new Matrix3x2(0f, 0f, 0f, 1f, 0f, 0f), out _));
    }

    [TestMethod]
    public void AnOpaqueTable_GivesAnOpaqueShaderAndATranslucentOneDoesNot()
    {
        Assert.IsTrue(GradientReference.Create(new LinearGradientPaint(new PointF(0f, 0f), new PointF(9f, 0f), ThreeStops()), Matrix3x2.Identity).Shader!.IsOpaque);
        Assert.IsFalse(GradientReference.Create(new LinearGradientPaint(new PointF(0f, 0f), new PointF(9f, 0f), TranslucentStops()), Matrix3x2.Identity).Shader!.IsOpaque);
    }

    [TestMethod]
    public void TheScalarAndVector128Kernels_WriteTheSameBytes()
    {
        Matrix3x2 rotated = Matrix3x2.CreateRotation(-1.1f) * Matrix3x2.CreateTranslation(100f, 50f);
        LinearGradientPaint[] paints =
        [
            new LinearGradientPaint(new PointF(64f, 0f), new PointF(128f, 0f), ThreeStops(), ExtendMode.Pad),
            new LinearGradientPaint(new PointF(30.3f, 40.7f), new PointF(33.1f, 41.9f), ThreeStops(), ExtendMode.Repeat),
            new LinearGradientPaint(new PointF(-7f, 3f), new PointF(19f, -12f), TranslucentStops(), ExtendMode.Reflect, transform: rotated),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(1e-3f, 0f), ThreeStops(), ExtendMode.Repeat, transform: Matrix3x2.CreateScale(3e4f)),
        ];
        foreach (LinearGradientPaint paint in paints)
        {
            ISpanShader scalar = GradientReference.Create(paint, Matrix3x2.Identity, simdWidth: 0).Shader!;
            ISpanShader vector = GradientReference.Create(paint, Matrix3x2.Identity, simdWidth: 128).Shader!;
            CollectionAssert.AreEqual(
                GradientReference.Render(SpanSource.FromShader(scalar), Size, Size),
                GradientReference.Render(SpanSource.FromShader(vector), Size, Size));

            // Segments of every length from 1 to 37 at odd positions, also left of the surface, give the bytes of the whole row.
            for (int y = -3; y < 300; y += 41)
            {
                byte[] whole = new byte[400 * 4];
                scalar.Shade(-20, y, whole);
                byte[] pieces = new byte[400 * 4];
                int done = 0;
                int step = 1;
                while (done < 400)
                {
                    int n = Math.Min(step, 400 - done);
                    vector.Shade(-20 + done, y, pieces.AsSpan(done * 4, n * 4));
                    done += n;
                    step = (step % 37) + 1;
                }

                CollectionAssert.AreEqual(whole, pieces);
            }
        }
    }

    [TestMethod]
    public void TheExtendMapping_FollowsPadRepeatAndReflect()
    {
        // Pad clamps; [0, 1] is unchanged in every mode, so t = 1 keeps the last stop.
        Assert.AreEqual(0f, ExtendMapping.Map(-0.5f, ExtendMode.Pad));
        Assert.AreEqual(1f, ExtendMapping.Map(1.5f, ExtendMode.Pad));
        Assert.AreEqual(0.25f, ExtendMapping.Map(0.25f, ExtendMode.Pad));
        Assert.AreEqual(1f, ExtendMapping.Map(1f, ExtendMode.Repeat));
        Assert.AreEqual(1f, ExtendMapping.Map(1f, ExtendMode.Reflect));

        // Repeat: t − ⌊t⌋.
        Assert.AreEqual(0.25f, ExtendMapping.Map(1.25f, ExtendMode.Repeat));
        Assert.AreEqual(0.75f, ExtendMapping.Map(-0.25f, ExtendMode.Repeat));
        Assert.AreEqual(0f, ExtendMapping.Map(2f, ExtendMode.Repeat));
        Assert.AreEqual(0.5f, ExtendMapping.Map(-3.5f, ExtendMode.Repeat));

        // Reflect: period 2, backwards on the odd periods.
        Assert.AreEqual(0.75f, ExtendMapping.Map(1.25f, ExtendMode.Reflect));
        Assert.AreEqual(0.25f, ExtendMapping.Map(-0.25f, ExtendMode.Reflect));
        Assert.AreEqual(0.5f, ExtendMapping.Map(2.5f, ExtendMode.Reflect));
        Assert.AreEqual(1f, ExtendMapping.Map(3f, ExtendMode.Reflect));
        Assert.AreEqual(0f, ExtendMapping.Map(4f, ExtendMode.Reflect));
        Assert.AreEqual(0.75f, ExtendMapping.Map(-1.25f, ExtendMode.Reflect));

        // Infinities clamp in every mode and NaN reads the first entry.
        foreach (ExtendMode mode in s_modes)
        {
            Assert.AreEqual(1f, ExtendMapping.Map(float.PositiveInfinity, mode));
            Assert.AreEqual(0f, ExtendMapping.Map(float.NegativeInfinity, mode));
            Assert.AreEqual(0f, ExtendMapping.Map(float.NaN, mode));
        }
    }

    [TestMethod]
    public void TheVectorExtendMapping_GivesTheScalarBitsInEveryLane()
    {
        var random = new Random(2503);
        float[] special = [0f, -0f, 1f, -1f, 2f, -2f, 1e-30f, -1e-30f, 0.99999994f, 1.0000001f, 8388608.5f, -8388609f, 3e38f, -3e38f, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.Epsilon];
        float[] values = new float[4000];
        special.CopyTo(values, 0);
        for (int i = special.Length; i < values.Length; i++)
        {
            values[i] = i % 2 == 0 ? (float)((random.NextDouble() * 20.0) - 10.0) : BitConverter.Int32BitsToSingle(random.Next());
        }

        foreach (ExtendMode mode in s_modes)
        {
            for (int i = 0; i + 4 <= values.Length; i += 4)
            {
                Vector128<float> mapped = ExtendMapping.Map(Vector128.Create(values[i], values[i + 1], values[i + 2], values[i + 3]), mode);
                for (int lane = 0; lane < 4; lane++)
                {
                    float expected = ExtendMapping.Map(values[i + lane], mode);
                    Assert.AreEqual(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(mapped.GetElement(lane)), $"{mode} of {values[i + lane]:R}");
                    Assert.IsTrue(expected >= 0f && expected <= 1f);
                }
            }
        }
    }

    [TestMethod]
    public void TheFixtureSamples_Hold()
    {
        Assert.IsTrue(GradientReference.AssertFixtures("linear-gradient.json") > 20);
    }

    [TestMethod]
    public void AFillWithALinearGradient_DrawsTheShaderThroughTheExecutorWithEveryKernelSet()
    {
        byte[]? first = null;
        foreach (int width in new[] { 0, 128 })
        {
            using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            using var pool = new SurfacePool(budget);
            Surface target = pool.Rent(64, 16);
            var context = new RenderContext(pool, target, budget, RasterLimits.Default, simd: RasterSimd.Select(width));

            var builder = new DisplayListBuilder(new SizeF(64f, 16f));
            var paint = new LinearGradientPaint(new PointF(8f, 0f), new PointF(56f, 0f), ThreeStops(), ExtendMode.Reflect);
            PaintId id = builder.AddPaint(paint);
            var rectangle = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(64f, 0f)).LineTo(new Vector2(64f, 16f)).LineTo(new Vector2(0f, 16f)).Close().ToPath();
            builder.FillPath(builder.AddPath(rectangle), id);
            new CommandExecutor().RenderToSurface(builder.Build(), context);

            // The fill covers every pixel fully, so the surface holds exactly what the shader writes.
            byte[] expected = GradientReference.Render(GradientReference.Create(paint, Matrix3x2.Identity), 64, 16);
            byte[] actual = new byte[64 * 16 * 4];
            for (int y = 0; y < 16; y++)
            {
                target.GetRow(y)[..(64 * 4)].CopyTo(actual.AsSpan(y * 64 * 4));
            }

            CollectionAssert.AreEqual(expected, actual);
            first ??= actual;
            CollectionAssert.AreEqual(first, actual);
        }
    }
}
