// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Effects;

/// <summary>
/// The shadows, the reflection, the fill overlay and the composition order of the effects (T25.05.08, FR-RAS-230, FR-RAS-234 to
/// FR-RAS-237, RR-RAS-010). Expected values come from the geometry of the test shapes worked out here (offsets by cos and sin, shears by
/// tan), the ramp formula of spec 25 section 6.7, the W3C source-atop and Multiply formulas evaluated in float64, and the source-over
/// formula of spec 25 section 6.4 applied to renders of each effect alone.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-230")]
[Requirement("FR-RAS-234")]
[Requirement("FR-RAS-235")]
[Requirement("FR-RAS-236")]
[Requirement("FR-RAS-237")]
[Requirement("RR-RAS-010")]
public sealed class EffectPipelineTests
{
    // The SHA-256 of the 100 × 100 page of Composite_OutputLayers_StackReflectionShadowGlowAndContentAndMatchTheirGolden. It was computed
    // on x64 from this implementation; the pixel checks of that test pin the order independently.
    private const string OrderGoldenHash = "1255FBB5E60564C0406AA703727E30EC3AB69D3B18F60CFB663FA1FB26BBF806";

    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);

    private static readonly (int X, int Y)[] s_belowTheContent = [(40, 51), (40, 53), (32, 54), (47, 55)];

    private static readonly string[] s_clampedEffects = ["inner shadow", "outer shadow", "reflection"];

    private sealed class Harness : IDisposable
    {
        internal Harness(int width = 100, int height = 100, RasterLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(width, height);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal void Render(DisplayListBuilder builder)
        {
            new CommandExecutor().RenderToSurface(builder.Build(), Context);
        }

        internal byte[] Page()
        {
            var bytes = new List<byte>();
            for (int y = 0; y < Target.Height; y++)
            {
                bytes.AddRange(Target.GetRow(y).ToArray());
            }

            return [.. bytes];
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // ------------------------------------------------------------------ helpers

    private static Surface Square(SurfacePool pool, int size, int left, int top, int right, int bottom, byte red, byte green, byte blue, byte alpha)
    {
        Surface surface = pool.Rent(size, size);
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                Set(surface, x, y, red, green, blue, alpha);
            }
        }

        return surface;
    }

    private static void Set(Surface surface, int x, int y, byte red, byte green, byte blue, byte alpha)
    {
        Span<byte> row = surface.GetRow(y);
        row[4 * x] = red;
        row[(4 * x) + 1] = green;
        row[(4 * x) + 2] = blue;
        row[(4 * x) + 3] = alpha;
    }

    private static byte Channel(Surface surface, int x, int y, int channel)
    {
        return surface.GetRow(y)[(4 * x) + channel];
    }

    private static byte Pixel(byte[] page, int width, int x, int y, int channel)
    {
        return page[(4 * ((y * width) + x)) + channel];
    }

    private static EffectSource Source(Harness harness, Surface surface, LayerRect bounds, RectangleF? hint, out Surface16 content16)
    {
        Assert.IsTrue(EffectFrame.TryCreate(harness.Context, hint, new LayerContent(surface, bounds), out EffectFrame frame));
        content16 = harness.Pool.Rent16(bounds.Width, bounds.Height);
        content16.CopyFrom(surface);
        return new EffectSource(content16, bounds, frame);
    }

    private static void Composite(EffectLayer? layer, Surface16 target, LayerRect bounds)
    {
        using (layer)
        {
            for (int y = 0; y < target.Height; y++)
            {
                layer?.CompositeRow(bounds.Top + y, target.GetRow(y), bounds.Left);
            }
        }
    }

    private static (double X, double Y, double Mass) Centroid(Surface16 surface, LayerRect bounds)
    {
        double sx = 0.0;
        double sy = 0.0;
        double mass = 0.0;
        for (int y = 0; y < surface.Height; y++)
        {
            ReadOnlySpan<ushort> row = surface.GetRow(y);
            for (int x = 0; x < surface.Width; x++)
            {
                double a = row[(4 * x) + 3];
                sx += a * (bounds.Left + x + 0.5);
                sy += a * (bounds.Top + y + 0.5);
                mass += a;
            }
        }

        return (sx / mass, sy / mass, mass);
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, float left, float top, float right, float bottom, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(color)));
    }

    // Every order of the indices 0 to n − 1, by Heap's algorithm.
    private static List<int[]> Permutations(int n)
    {
        var result = new List<int[]>();
        int[] items = [.. Enumerable.Range(0, n)];
        int[] c = new int[n];
        result.Add([.. items]);
        int i = 0;
        while (i < n)
        {
            if (c[i] < i)
            {
                int j = (i % 2 == 0) ? 0 : c[i];
                (items[j], items[i]) = (items[i], items[j]);
                result.Add([.. items]);
                c[i]++;
                i = 0;
            }
            else
            {
                c[i] = 0;
                i++;
            }
        }

        return result;
    }

    // ------------------------------------------------------------------ outer shadow

    [TestMethod]
    public void OuterShadow_AtDistance10And45Degrees_MovesTheCentroidBy7Point07()
    {
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 60, 20, 20, 40, 40, 0, 0, 0, 255);
        EffectSource source = Source(harness, content, new LayerRect(0, 0, 60, 60), null, out Surface16 content16);
        using (content16)
        {
            var target = new LayerRect(-20, -20, 100, 100);
            using Surface16 accumulator = harness.Pool.Rent16(target.Width, target.Height);

            Composite(ShadowEffects.PrepareOuter(harness.Context, new OuterShadowEffect(s_black, 4f, 10f, MathF.PI / 4f), in source, target), accumulator, target);

            (double x, double y, double mass) = Centroid(accumulator, target);
            double shift = 10.0 * Math.Cos(Math.PI / 4.0);
            Assert.AreEqual(30.0 + shift, x, 0.1, "The content centroid is at 30; the shadow moves by 10 cos 45°.");
            Assert.AreEqual(30.0 + shift, y, 0.1);
            Assert.AreEqual(400.0, mass / 65_535.0, 4.0, "Blur and resampling keep the 400 pixels of alpha within 1%.");
        }
    }

    [TestMethod]
    [DataRow(EffectAlignment.Bottom, 40.0)]
    [DataRow(EffectAlignment.Top, 20.0)]
    [DataRow(EffectAlignment.Center, 30.0)]
    public void OuterShadow_Skewed_ShearsAboutTheAlignmentPoint(EffectAlignment alignment, double anchorY)
    {
        // A hard shadow of the square [20, 40)² skewed by atan(0.5): row y moves by tan(k) × (y + 0.5 − anchor) and keeps its 20 pixels.
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 60, 20, 20, 40, 40, 0, 0, 0, 255);
        EffectSource source = Source(harness, content, new LayerRect(0, 0, 60, 60), null, out Surface16 content16);
        using (content16)
        {
            var target = new LayerRect(-20, -20, 100, 100);
            using Surface16 accumulator = harness.Pool.Rent16(target.Width, target.Height);
            float skew = (float)Math.Atan(0.5);

            Composite(ShadowEffects.PrepareOuter(harness.Context, new OuterShadowEffect(s_black, 0f, 0f, 0f, skewX: skew, alignment: alignment), in source, target), accumulator, target);

            double tan = Math.Tan(skew);
            for (int y = target.Top; y < target.Bottom; y++)
            {
                ReadOnlySpan<ushort> row = accumulator.GetRow(y - target.Top);
                double mass = 0.0;
                double moment = 0.0;
                for (int x = 0; x < accumulator.Width; x++)
                {
                    mass += row[(4 * x) + 3];
                    moment += row[(4 * x) + 3] * (target.Left + x + 0.5);
                }

                if (y < 20 || y >= 40)
                {
                    Assert.AreEqual(0.0, mass, $"Row {y} is outside the shadow.");
                    continue;
                }

                Assert.AreEqual(20.0, mass / 65_535.0, 0.01, $"Row {y} keeps its width.");
                Assert.AreEqual(30.0 + (tan * (y + 0.5 - anchorY)), moment / mass, 0.05, $"Row {y} is sheared about y = {anchorY}.");
            }
        }
    }

    // ------------------------------------------------------------------ inner shadow

    [TestMethod]
    public void InnerShadow_WithoutBlur_ShadesTheBandThatTheShiftUncovers()
    {
        // Distance 3 along 0 rad: the inverted alpha moves 3 pixels right, so columns 20 to 22 of the square [20, 40)² take the shadow.
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 60, 20, 20, 40, 40, 255, 255, 255, 255);
        EffectSource source = Source(harness, content, new LayerRect(0, 0, 60, 60), null, out Surface16 content16);
        using (content16)
        {
            Assert.IsTrue(ShadowEffects.ApplyInner(harness.Context, new InnerShadowEffect(s_black, 0f, 3f, 0f), in source));

            content16.CopyTo(content);
            for (int y = 0; y < 60; y++)
            {
                for (int x = 0; x < 60; x++)
                {
                    bool inside = x >= 20 && x < 40 && y >= 20 && y < 40;
                    byte expected = !inside ? (byte)0 : x < 23 ? (byte)0 : (byte)255;
                    Assert.AreEqual(expected, Channel(content, x, y, 0), $"Red at ({x}, {y}).");
                    Assert.AreEqual(inside ? 255 : 0, Channel(content, x, y, 3), $"Alpha at ({x}, {y}).");
                }
            }
        }
    }

    [TestMethod]
    public void InnerShadow_StaysInsideTheContentAlpha()
    {
        // A white disc of radius 20 with a grey ring of alpha 128 around it; a blurred black shadow offset down and right.
        using var harness = new Harness();
        using Surface content = harness.Pool.Rent(60, 60);
        for (int y = 0; y < 60; y++)
        {
            for (int x = 0; x < 60; x++)
            {
                double d = Math.Sqrt(((x + 0.5 - 30) * (x + 0.5 - 30)) + ((y + 0.5 - 30) * (y + 0.5 - 30)));
                if (d <= 20.0)
                {
                    Set(content, x, y, 255, 255, 255, 255);
                }
                else if (d <= 22.0)
                {
                    Set(content, x, y, 64, 64, 64, 128);
                }
            }
        }

        byte[,] alphaBefore = new byte[60, 60];
        for (int y = 0; y < 60; y++)
        {
            for (int x = 0; x < 60; x++)
            {
                alphaBefore[y, x] = Channel(content, x, y, 3);
            }
        }

        EffectSource source = Source(harness, content, new LayerRect(0, 0, 60, 60), null, out Surface16 content16);
        using (content16)
        {
            ushort[] alpha16 = [.. Enumerable.Range(0, 60 * 60).Select(i => content16.GetRow(i / 60)[(4 * (i % 60)) + 3])];

            Assert.IsTrue(ShadowEffects.ApplyInner(harness.Context, new InnerShadowEffect(s_black, 6f, 4f, MathF.PI / 4f), in source));

            for (int y = 0; y < 60; y++)
            {
                ReadOnlySpan<ushort> row = content16.GetRow(y);
                for (int x = 0; x < 60; x++)
                {
                    Assert.AreEqual(alpha16[(y * 60) + x], row[(4 * x) + 3], $"The alpha at ({x}, {y}) does not change.");
                    for (int c = 0; c < 3; c++)
                    {
                        Assert.IsLessThanOrEqualTo(row[(4 * x) + 3], row[(4 * x) + c], "Premultiplied.");
                        if (alpha16[(y * 60) + x] == 0)
                        {
                            Assert.AreEqual(0, row[(4 * x) + c], $"Nothing outside the content at ({x}, {y}).");
                        }
                    }
                }
            }

            content16.CopyTo(content);
        }

        // The shadow falls on the top-left of the inside, not on the bottom-right; the middle, 20 pixels from every edge, is untouched.
        Assert.IsLessThan((byte)200, Channel(content, 16, 16, 0), "Top left, just inside the edge.");
        Assert.IsGreaterThan((byte)235, Channel(content, 43, 43, 0), "Bottom right, just inside the edge.");
        Assert.AreEqual(255, Channel(content, 30, 30, 0));
        Assert.AreEqual(alphaBefore[16, 16], Channel(content, 16, 16, 3));
    }

    // ------------------------------------------------------------------ reflection

    [TestMethod]
    [DataRow(0f, 1f)]
    [DataRow(0.25f, 0.75f)]
    [DataRow(0.75f, 0.25f)]
    public void Reflection_FollowsTheAlphaRampFromTheStartToTheEndPosition(float startPosition, float endPosition)
    {
        // Rows of red 12 j over the 20 × 20 content; the reflection mirrors them below the bottom edge (s_y = −1) and fades downward.
        const float StartOpacity = 0.8f;
        const float EndOpacity = 0.2f;
        using var harness = new Harness();
        using Surface content = harness.Pool.Rent(20, 20);
        for (int y = 0; y < 20; y++)
        {
            for (int x = 0; x < 20; x++)
            {
                Set(content, x, y, (byte)(12 * y), 0, 0, 255);
            }
        }

        var effect = new ReflectionEffect(0f, StartOpacity, EndOpacity, startPosition, endPosition, 0f, 0f, MathF.PI / 2f, scaleY: -1f);
        var layer = new LayerParams(1f, effects: EffectStack.Create(effect), bounds: new RectangleF(0, 0, 20, 20));
        LayerContent result = EffectPipeline.Apply(harness.Context, in layer, new LayerContent(content, new LayerRect(0, 0, 20, 20)), new LayerRect(-100, -100, 200, 200));
        try
        {
            Assert.AreEqual(new LayerRect(0, 0, 20, 40), result.Bounds, "The content and its reflection below it.");
            for (int k = 0; k < 20; k++)
            {
                double t = (k + 0.5) / 20.0;
                double s = (t - startPosition) / (endPosition - startPosition);
                double opacity = s <= 0.0 ? StartOpacity : s >= 1.0 ? EndOpacity : StartOpacity + ((EndOpacity - StartOpacity) * s);
                int alpha = Channel(result.Surface, 10, 20 + k, 3);
                int red = Channel(result.Surface, 10, 20 + k, 0);
                Assert.AreEqual(255.0 * opacity, alpha, 1.0, $"Alpha of reflection row {k}, t = {t}.");
                Assert.AreEqual(12.0 * (19 - k) * opacity, red, 1.0, $"Reflection row {k} mirrors content row {19 - k}.");
                Assert.AreEqual(12 * k, Channel(result.Surface, 10, k, 0), "The content is on top, unchanged.");
            }

            // At the start position itself the ramp gives the start opacity, at the end position the end opacity.
            Assert.AreEqual(StartOpacity, Reflection.RampOpacity(startPosition, StartOpacity, EndOpacity, startPosition, endPosition), 1e-6);
            Assert.AreEqual(EndOpacity, Reflection.RampOpacity(endPosition, StartOpacity, EndOpacity, startPosition, endPosition), 1e-6);
        }
        finally
        {
            result.Surface.Dispose();
        }
    }

    // ------------------------------------------------------------------ fill overlay

    [TestMethod]
    [DataRow(0f, 1f, 1f, 0f, 0f)]
    [DataRow(3f, 1f, -1f, 0f, 0f)]
    [DataRow(9f, 1f, -0.6f, 0.4f, 0f)]
    [DataRow(30f, 1.7f, 0.3f, 0f, -0.5f)]
    [DataRow(80f, 0.02f, 3f, 0.2f, 0.1f)]
    public void ShadowAndReflection_InAPartOfTheTarget_AreThePixelsOfTheWhole(float blur, float scaleX, float scaleY, float skewX, float skewY)
    {
        using var harness = new Harness();
        using Surface shape = Square(harness.Pool, 60, 10, 20, 44, 47, 200, 90, 30, 255);
        EffectSource source = Source(harness, shape, new LayerRect(40, 40, 100, 100), null, out Surface16 content);
        using Surface16 kept = content;
        var shadow = new OuterShadowEffect(new ColorF(0.2f, 0.4f, 1f, 0.8f), blur, 5.3f, 0.7f, scaleX, scaleY, skewX, skewY);
        var reflection = new ReflectionEffect(blur, 0.9f, 0.1f, 0f, 1f, 5.3f, 0.7f, 1.2f, scaleX, scaleY, skewX, skewY);
        var whole = new LayerRect(-30, -40, 190, 200);
        using Surface16 all = harness.Pool.Rent16(whole.Width, whole.Height);
        Composite(ShadowEffects.PrepareOuter(harness.Context, shadow, in source, whole), all, whole);
        Composite(Reflection.Prepare(harness.Context, reflection, in source, whole), all, whole);

        foreach (LayerRect part in new[] { new LayerRect(60, 50, 90, 71), new LayerRect(-30, -40, -20, 200), new LayerRect(101, 90, 102, 91), new LayerRect(70, 100, 190, 104) })
        {
            using Surface16 some = harness.Pool.Rent16(part.Width, part.Height);
            Composite(ShadowEffects.PrepareOuter(harness.Context, shadow, in source, part), some, part);
            Composite(Reflection.Prepare(harness.Context, reflection, in source, part), some, part);
            for (int y = 0; y < part.Height; y++)
            {
                ReadOnlySpan<ushort> expected = all.GetRow(part.Top - whole.Top + y).Slice((part.Left - whole.Left) * Surface16.SamplesPerPixel, part.Width * Surface16.SamplesPerPixel);
                Assert.IsTrue(expected.SequenceEqual(some.GetRow(y)[..expected.Length]), $"Row {y} of {part}.");
            }
        }
    }

    [TestMethod]
    [DataRow(3.0, 2, -4)]
    [DataRow(8.5, 0, 0)]
    [DataRow(12.0, -7, 11)]
    [DataRow(33.0, 40, 90)]
    public void ABlurOfAPartOfAConstantPlane_IsTheBlurOfThePlane(double sigma, int left, int top)
    {
        using var harness = new Harness();
        var random = new Random(97);
        int reach = BlurPlan.Create(sigma).Support;
        var output = new LayerRect(-10, -5, 30, 22);
        LayerRect whole = GaussianBlur.Grow(output, reach);
        var part = new LayerRect(left, top, left + 17, top + 9);
        using Surface16 plane = harness.Pool.Rent16(whole.Width, whole.Height);
        for (int y = 0; y < whole.Height; y++)
        {
            plane.GetRow(y)[..(whole.Width * Surface16.SamplesPerPixel)].Fill(ushort.MaxValue);
        }

        using Surface16 some = harness.Pool.Rent16(part.Width, part.Height);
        for (int y = 0; y < part.Height; y++)
        {
            for (int x = 0; x < part.Width * Surface16.SamplesPerPixel; x++)
            {
                some.GetRow(y)[x] = (ushort)random.Next(65_536);
            }

            if (part.Top + y >= whole.Top && part.Top + y < whole.Bottom)
            {
                some.GetRow(y)[..(part.Width * Surface16.SamplesPerPixel)].CopyTo(plane.GetRow(part.Top + y - whole.Top)[((part.Left - whole.Left) * Surface16.SamplesPerPixel)..]);
            }
        }

        using Surface16 expected = harness.Pool.Rent16(output.Width, output.Height);
        using Surface16 actual = harness.Pool.Rent16(output.Width, output.Height);

        GaussianBlur.Blur16(harness.Context, plane, whole, expected, output, sigma);
        GaussianBlur.Blur16(harness.Context, some, part, actual, output, sigma, ushort.MaxValue);

        for (int y = 0; y < output.Height; y++)
        {
            int samples = output.Width * Surface16.SamplesPerPixel;
            Assert.IsTrue(expected.GetRow(y)[..samples].SequenceEqual(actual.GetRow(y)[..samples]), $"Row {y}.");
        }
    }

    [TestMethod]
    [Requirement("FR-RAS-262")]
    public void ABlurFarLargerThanThePage_TakesTheMemoryOfThePage()
    {
        // The blurred content is 40,000 pixels wide, of which the page shows 100: in full it takes 12 GiB.
        using var harness = new Harness(limits: RasterLimits.Default with { MaxEffectRadiusPoints = 13_000f });
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var effects = EffectStack.Create(
            new InnerShadowEffect(s_black, 13_000f, 3f, 1f),
            new OuterShadowEffect(s_black, 13_000f, 3f, 1f, 0.9f, 0.9f),
            new ReflectionEffect(13_000f, 1f, 1f, 0f, 1f, 3f, 1f, 1f, scaleY: -1f));
        using (builder.Layer(new LayerParams(1f, effects: effects)))
        {
            Fill(builder, 20f, 20f, 60f, 60f, s_black);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        harness.Render(builder);

        Assert.IsLessThan(64L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(255, Channel(harness.Target, 40, 40, 3));
    }

    private static byte[] RenderOverlayScene(Harness harness, bool overlay, bool background)
    {
        var builder = new DisplayListBuilder(new SizeF(60, 60));
        if (background)
        {
            Fill(builder, 0, 0, 60, 60, new ColorF(0f, 0f, 1f, 1f));
        }

        EffectStack? effects = overlay
            ? EffectStack.Create(new FillOverlayEffect(builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))), BlendMode.Multiply))
            : null;
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: effects, bounds: new RectangleF(10, 10, 40, 40)));
        Fill(builder, 15, 15, 30, 45, new ColorF(0.5f, 0.5f, 0.5f, 1f));
        Fill(builder, 30, 15, 45, 45, new ColorF(0.5f, 0.5f, 0.5f, 0.5f));
        builder.PopLayer();
        harness.Target.Clear();
        harness.Render(builder);
        return harness.Page();
    }

    [TestMethod]
    public void FillOverlay_Multiply_ChangesOnlyThePixelsInsideTheContentAlpha()
    {
        using var harness = new Harness(60, 60);
        byte[] plain = RenderOverlayScene(harness, overlay: false, background: true);
        byte[] layerAlone = RenderOverlayScene(harness, overlay: false, background: false);
        byte[] overlaid = RenderOverlayScene(harness, overlay: true, background: true);

        for (int y = 0; y < 60; y++)
        {
            for (int x = 0; x < 60; x++)
            {
                bool inside = Pixel(layerAlone, 60, x, y, 3) != 0;
                for (int c = 0; c < 4; c++)
                {
                    if (!inside)
                    {
                        Assert.AreEqual(Pixel(plain, 60, x, y, c), Pixel(overlaid, 60, x, y, c), $"({x}, {y}) is outside the content.");
                    }
                }
            }
        }

        // Opaque grey g: Multiply with opaque red gives (g, 0, 0).
        byte grey = Pixel(plain, 60, 20, 20, 0);
        Assert.AreEqual(grey, Pixel(overlaid, 60, 20, 20, 0), 1.0);
        Assert.AreEqual(0, Pixel(overlaid, 60, 20, 20, 1));
        Assert.AreEqual(0, Pixel(overlaid, 60, 20, 20, 2));
        Assert.AreEqual(255, Pixel(overlaid, 60, 20, 20, 3));

        // Translucent grey: the W3C source-atop with Multiply in float64, then over the blue backdrop.
        double ab = Pixel(layerAlone, 60, 40, 20, 3) / 255.0;
        double cb = Pixel(layerAlone, 60, 40, 20, 0) / 255.0 / ab;
        double[] cs = [1.0, 0.0, 0.0];
        double[] backdrop = [0.0, 0.0, 1.0];
        for (int c = 0; c < 3; c++)
        {
            double blended = cs[c] * cb;
            double mixed = ((1.0 - ab) * cs[c]) + (ab * blended);
            double layerColor = ab * mixed;
            double expected = 255.0 * (layerColor + (backdrop[c] * (1.0 - ab)));
            Assert.AreEqual(expected, Pixel(overlaid, 60, 40, 20, c), 2.0, $"Channel {c} of the translucent part.");
        }

        Assert.AreEqual(255, Pixel(overlaid, 60, 40, 20, 3));
    }

    // ------------------------------------------------------------------ composition order

    private static readonly Func<DisplayListBuilder, Effect>[] s_five =
    [
        static _ => new InnerShadowEffect(new ColorF(0f, 0f, 0f, 0.6f), 3f, 2f, 1f),
        static b => new FillOverlayEffect(b.AddPaint(new SolidPaint(new ColorF(1f, 0.5f, 0f, 0.5f))), BlendMode.Screen),
        static _ => new ReflectionEffect(1f, 0.6f, 0f, 0f, 1f, 2f, MathF.PI / 2f, MathF.PI / 2f, scaleY: -1f),
        static _ => new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 4f, 5f, MathF.PI / 4f),
        static _ => new GlowEffect(new ColorF(0f, 0f, 1f, 0.5f), 4f),
    ];

    private static byte[] RenderStack(Harness harness, IReadOnlyList<Func<DisplayListBuilder, Effect>> factories, bool background = true)
    {
        var builder = new DisplayListBuilder(new SizeF(100, 100));
        if (background)
        {
            Fill(builder, 0, 0, 100, 100, new ColorF(0.9f, 0.9f, 0.9f, 1f));
        }

        Effect[] effects = [.. factories.Select(f => f(builder))];
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(effects), bounds: new RectangleF(30, 30, 20, 20)));
        Fill(builder, 30, 30, 50, 50, new ColorF(0f, 0.8f, 0.2f, 1f));
        Fill(builder, 34, 34, 46, 46, new ColorF(1f, 1f, 1f, 0.5f));
        builder.PopLayer();
        harness.Target.Clear();
        harness.Render(builder);
        return harness.Page();
    }

    [TestMethod]
    public void EveryInputOrderOfAFiveEffectStack_GivesTheSameOutput()
    {
        using var harness = new Harness();
        byte[]? first = null;
        List<int[]> orders = Permutations(s_five.Length);
        Assert.HasCount(120, orders);
        foreach (int[] order in orders)
        {
            byte[] page = RenderStack(harness, [.. order.Select(i => s_five[i])]);
            first ??= page;
            CollectionAssert.AreEqual(first, page, $"Order {string.Join(", ", order)}.");
        }

        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Every intermediate came back; only the page is out.");
        CollectionAssert.AreNotEqual(RenderStack(harness, []), first, "The effects are visible.");
    }

    [TestMethod]
    public void Composite_OutputLayers_StackReflectionShadowGlowAndContentAndMatchTheirGolden()
    {
        Func<DisplayListBuilder, Effect> reflection = static _ => new ReflectionEffect(0f, 1f, 1f, 0f, 1f, 0f, 0f, MathF.PI / 2f, scaleY: -1f);
        Func<DisplayListBuilder, Effect> shadow = static _ => new OuterShadowEffect(new ColorF(1f, 0f, 0f, 0.7f), 0f, 8f, MathF.PI / 2f);
        Func<DisplayListBuilder, Effect> glow = static _ => new GlowEffect(new ColorF(0f, 0f, 1f, 0.6f), 8f);
        using var harness = new Harness();

        byte[] all = RenderStack(harness, [glow, reflection, shadow], background: false);
        byte[] r = RenderStack(harness, [reflection], background: false);
        byte[] s = RenderStack(harness, [shadow], background: false);
        byte[] g = RenderStack(harness, [glow], background: false);

        // Below the content, where all three reach: glow over (shadow over reflection), by spec 25 section 6.4 on the renders of each alone.
        foreach ((int x, int y) in s_belowTheContent)
        {
            double[] under = new double[4];
            for (int c = 0; c < 4; c++)
            {
                under[c] = Pixel(s, 100, x, y, c) + (Pixel(r, 100, x, y, c) * (1.0 - (Pixel(s, 100, x, y, 3) / 255.0)));
            }

            double glowAlpha = Pixel(g, 100, x, y, 3) / 255.0;
            Assert.IsGreaterThan(0.0, glowAlpha, $"The glow reaches ({x}, {y}).");
            Assert.IsGreaterThan((byte)0, Pixel(s, 100, x, y, 3), $"The shadow reaches ({x}, {y}).");
            Assert.AreEqual(255, Pixel(r, 100, x, y, 3), $"The opaque reflection reaches ({x}, {y}).");
            for (int c = 0; c < 4; c++)
            {
                double expected = Pixel(g, 100, x, y, c) + (under[c] * (1.0 - glowAlpha));
                Assert.AreEqual(expected, Pixel(all, 100, x, y, c), 2.0, $"Channel {c} at ({x}, {y}).");
            }

            Assert.IsGreaterThan((byte)40, Pixel(all, 100, x, y, 0), "The shadow shows above the reflection, which the reverse order would hide.");
        }

        // The content is on top of everything.
        Assert.AreEqual(0, Pixel(all, 100, 32, 32, 0));
        Assert.AreEqual(Pixel(r, 100, 32, 32, 1), Pixel(all, 100, 32, 32, 1));
        Assert.AreEqual(OrderGoldenHash, Convert.ToHexString(SHA256.HashData(all)));
    }

    // ------------------------------------------------------------------ bounds, identity, limits and 16-bit blur

    [TestMethod]
    public void TheEffectSurface_ContainsTheDeviceImageOfEffectBounds()
    {
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 20, 0, 0, 20, 20, 0, 0, 0, 255);
        var hint = new RectangleF(0, 0, 20, 20);
        var stack = EffectStack.Create(
            new OuterShadowEffect(s_black, 3f, 12f, 0.3f, 1.2f, 0.8f, 0.2f, 0f, EffectAlignment.TopLeft),
            new ReflectionEffect(2f, 0.5f, 0f, 0f, 1f, 4f, MathF.PI / 2f, MathF.PI / 2f, scaleY: -1f),
            new GlowEffect(s_black, 6f));
        var layer = new LayerParams(1f, effects: stack, bounds: hint);

        LayerContent result = EffectPipeline.Apply(harness.Context, in layer, new LayerContent(content, new LayerRect(0, 0, 20, 20)), new LayerRect(-500, -500, 500, 500));
        try
        {
            RectangleF nominal = EffectBounds.Compute(hint, stack);
            Assert.IsLessThanOrEqualTo((int)Math.Floor(nominal.Left), result.Bounds.Left);
            Assert.IsLessThanOrEqualTo((int)Math.Floor(nominal.Top), result.Bounds.Top);
            Assert.IsGreaterThanOrEqualTo((int)Math.Ceiling(nominal.Right), result.Bounds.Right);
            Assert.IsGreaterThanOrEqualTo((int)Math.Ceiling(nominal.Bottom), result.Bounds.Bottom);

            // The glow reaches ⌈0.46 r⌉ − 1 + ⌈r / 2⌉ = 2 + 3 = 5 pixels, within the radius 6 of EffectBounds.
            Assert.IsLessThanOrEqualTo(-5, result.Bounds.Left);
        }
        finally
        {
            result.Surface.Dispose();
        }
    }

    [TestMethod]
    public void TheContent_IsReturnedAsItIs_WithoutOutputLayersOrForTransparentContent()
    {
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 20, 5, 5, 15, 15, 255, 255, 255, 255);
        var bounds = new LayerRect(0, 0, 20, 20);
        var visible = new LayerRect(-100, -100, 200, 200);

        // An inner shadow changes the content in place and keeps its bounds.
        var inner = new LayerParams(1f, effects: EffectStack.Create(new InnerShadowEffect(s_black, 0f, 2f, 0f)));
        LayerContent filtered = EffectPipeline.Apply(harness.Context, in inner, new LayerContent(content, bounds), visible);
        Assert.AreSame(content, filtered.Surface);
        Assert.AreEqual(bounds, filtered.Bounds);
        Assert.AreEqual(0, Channel(content, 5, 10, 0), "The shadow band.");
        Assert.AreEqual(255, Channel(content, 5, 10, 3));

        // Transparent content casts nothing.
        using Surface empty = harness.Pool.Rent(20, 20);
        var shadow = new LayerParams(1f, effects: EffectStack.Create(new OuterShadowEffect(s_black, 2f, 5f, 0f)));
        LayerContent same = EffectPipeline.Apply(harness.Context, in shadow, new LayerContent(empty, bounds), visible);
        Assert.AreSame(empty, same.Surface);
        Assert.AreEqual(bounds, same.Bounds);
    }

    [TestMethod]
    public void ShadowAndReflectionRadii_AboveTheLimit_AreClampedWithPS2502()
    {
        using var harness = new Harness(limits: RasterLimits.Default with { MaxEffectRadiusPoints = 2f });
        using Surface content = Square(harness.Pool, 20, 5, 5, 15, 15, 255, 255, 255, 255);
        var layer = new LayerParams(
            1f,
            effects: EffectStack.Create(
                new OuterShadowEffect(s_black, 3f, 2f, 0f),
                new InnerShadowEffect(s_black, 3f, 2f, 0f),
                new ReflectionEffect(3f, 0.5f, 0f, 0f, 1f, 0f, 0f, MathF.PI / 2f, scaleY: -1f)));

        LayerContent result = EffectPipeline.Apply(harness.Context, in layer, new LayerContent(content, new LayerRect(0, 0, 20, 20)), new LayerRect(-100, -100, 200, 200));
        result.Surface.Dispose();

        string[] effects = [.. harness.Sink.Diagnostics
            .Where(static d => d.Code.Value == "PS2502")
            .Select(static d => d.Arguments.Single(static p => p.Key == "effect").Value)
            .Distinct()
            .Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(s_clampedEffects, effects);
    }

    [TestMethod]
    [DataRow(2.0)]
    [DataRow(9.0)]
    [DataRow(20.0)]
    public void Blur16_OfAWidenedSurface_NarrowsToTheBytesOfThe8BitBlur(double sigma)
    {
        using var harness = new Harness();
        using Surface source = harness.Pool.Rent(30, 30);
        var random = new Random(25_05_08);
        for (int y = 0; y < 30; y++)
        {
            for (int x = 0; x < 30; x++)
            {
                byte a = (byte)random.Next(256);
                Set(source, x, y, (byte)random.Next(a + 1), (byte)random.Next(a + 1), (byte)random.Next(a + 1), a);
            }
        }

        var bounds = new LayerRect(0, 0, 30, 30);
        var grown = new LayerRect(-12, -5, 38, 41);
        using Surface expected = harness.Pool.Rent(grown.Width, grown.Height);
        GaussianBlur.Blur(harness.Context, source, bounds, expected, grown, sigma);

        using Surface16 wide = harness.Pool.Rent16(30, 30);
        wide.CopyFrom(source);
        using Surface16 blurred = harness.Pool.Rent16(grown.Width, grown.Height);
        GaussianBlur.Blur16(harness.Context, wide, bounds, blurred, grown, sigma);
        using Surface narrowed = harness.Pool.Rent(grown.Width, grown.Height);
        blurred.CopyTo(narrowed);

        for (int y = 0; y < grown.Height; y++)
        {
            CollectionAssert.AreEqual(expected.GetRow(y).ToArray(), narrowed.GetRow(y).ToArray(), $"Row {y}, sigma {sigma}.");
        }
    }

    [TestMethod]
    public void EveryEffectKind_RendersThroughPopLayer_AndReturnsItsSurfaces()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100, 100));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0.5f)));
        builder.PushLayer(new LayerParams(
            0.8f,
            isolated: true,
            effects: EffectStack.Create(
                new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 4f),
                new OuterShadowEffect(s_black, 4f, 6f, 1f),
                new ReflectionEffect(2f, 0.5f, 0f, 0f, 1f, 1f, MathF.PI / 2f, MathF.PI / 2f, scaleY: -1f),
                new FillOverlayEffect(paint, BlendMode.Overlay),
                new InnerShadowEffect(s_black, 3f, 2f, 2f),
                new BlurEffect(1f, growBounds: false),
                new SoftEdgeEffect(2f)),
            bounds: new RectangleF(30, 20, 30, 30)));
        Fill(builder, 32, 22, 58, 48, new ColorF(0.2f, 0.7f, 0.3f, 1f));
        builder.PopLayer();

        harness.Render(builder);

        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page is out.");
        Assert.IsGreaterThan((byte)0, Channel(harness.Target, 45, 60, 3), "The reflection or the shadow below the content.");
    }
}
