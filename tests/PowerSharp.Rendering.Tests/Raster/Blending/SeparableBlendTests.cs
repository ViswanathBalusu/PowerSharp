// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Blending;

/// <summary>
/// The separable blend modes (T25.05.03, FR-RAS-202, FR-RAS-204, RR-RAS-009). The expected values come from a float64 model written here
/// from W3C Compositing and Blending Level 1, section 10.1 (the separable blend functions) and section 5.1 (the general formula
/// c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s), α_o = α_s + α_b (1 − α_s)), with C = c ÷ α and C = 0 when α = 0. The model
/// takes the 8-bit premultiplied inputs the rasterizer sees and computes everything else in double precision; one 8-bit step is the
/// tolerance the task allows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-202")]
[Requirement("FR-RAS-204")]
[Requirement("RR-RAS-009")]
public sealed class SeparableBlendTests
{
    private const int PageSize = 64;

    private static readonly BlendMode[] s_separable =
    [
        BlendMode.Multiply,
        BlendMode.Screen,
        BlendMode.Overlay,
        BlendMode.Darken,
        BlendMode.Lighten,
        BlendMode.ColorDodge,
        BlendMode.ColorBurn,
        BlendMode.HardLight,
        BlendMode.SoftLight,
        BlendMode.Difference,
        BlendMode.Exclusion,
    ];

    // ------------------------------------------------------------------ the float64 reference

    // B(C_b, C_s) of W3C Compositing and Blending Level 1, section 10.1, in double precision.
    private static double ReferenceFunction(BlendMode mode, double cb, double cs)
    {
        switch (mode)
        {
            case BlendMode.Multiply:
                return cb * cs;
            case BlendMode.Screen:
                return cb + cs - (cb * cs);
            case BlendMode.Overlay:
                // overlay(C_b, C_s) = hard-light(C_s, C_b).
                return ReferenceHardLight(cs, cb);
            case BlendMode.Darken:
                return Math.Min(cb, cs);
            case BlendMode.Lighten:
                return Math.Max(cb, cs);
            case BlendMode.ColorDodge:
                if (cb == 0)
                {
                    return 0;
                }

                return cs == 1 ? 1 : Math.Min(1, cb / (1 - cs));
            case BlendMode.ColorBurn:
                if (cb == 1)
                {
                    return 1;
                }

                return cs == 0 ? 0 : 1 - Math.Min(1, (1 - cb) / cs);
            case BlendMode.HardLight:
                return ReferenceHardLight(cb, cs);
            case BlendMode.SoftLight:
                if (cs <= 0.5)
                {
                    return cb - ((1 - (2 * cs)) * cb * (1 - cb));
                }

                double d = cb <= 0.25 ? (((16 * cb) - 12) * cb + 4) * cb : Math.Sqrt(cb);
                return cb + (((2 * cs) - 1) * (d - cb));
            case BlendMode.Difference:
                return Math.Abs(cb - cs);
            case BlendMode.Exclusion:
                return cb + cs - (2 * cb * cs);
            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a separable mode.");
        }
    }

    private static double ReferenceHardLight(double cb, double cs)
    {
        return cs <= 0.5 ? cb * (2 * cs) : ReferenceFunction(BlendMode.Screen, cb, (2 * cs) - 1);
    }

    // One colour channel of the general formula, in 8-bit units (0 to 255), from premultiplied 8-bit inputs.
    private static double ReferenceChannel(BlendMode mode, int sc, int sa, int bc, int ba)
    {
        double alphaS = sa / 255.0;
        double alphaB = ba / 255.0;
        double cs = sa == 0 ? 0 : Math.Min(1, sc / (double)sa);
        double cb = ba == 0 ? 0 : Math.Min(1, bc / (double)ba);
        double result = ((sc / 255.0) * (1 - alphaB)) + ((bc / 255.0) * (1 - alphaS)) + (alphaS * alphaB * ReferenceFunction(mode, cb, cs));
        return result * 255;
    }

    private static double ReferenceAlpha(int sa, int ba)
    {
        return (sa + (ba * (1 - (sa / 255.0)))) / 255.0 * 255;
    }

    // The premultiplied 8-bit value of an unpremultiplied 8-bit value v at alpha a: round(v × a ÷ 255).
    private static int Premultiply(int v, int a)
    {
        return ((v * a) + 127) / 255;
    }

    // ------------------------------------------------------------------ the blend functions

    [TestMethod]
    public void IsSeparable_IsTrueForTheElevenSeparableModesOnly()
    {
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            bool expected = Array.IndexOf(s_separable, mode) >= 0;
            Assert.AreEqual(expected, SeparableBlend.IsSeparable(mode), mode.ToString());
        }
    }

    [TestMethod]
    public void Evaluate_RejectsANonSeparableMode()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SeparableBlend.Evaluate(BlendMode.Normal, 0.5f, 0.5f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SeparableBlend.Evaluate(BlendMode.Hue, 0.5f, 0.5f));
    }

    [TestMethod]
    public void Evaluate_MatchesTheReferenceFunctionOnAGrid()
    {
        foreach (BlendMode mode in s_separable)
        {
            for (int b = 0; b <= 255; b++)
            {
                for (int s = 0; s <= 255; s++)
                {
                    float cb = b / 255f;
                    float cs = s / 255f;
                    double expected = ReferenceFunction(mode, cb, cs);
                    float actual = SeparableBlend.Evaluate(mode, cb, cs);
                    Assert.AreEqual(expected, actual, 2e-5, $"{mode} C_b {b}/255 C_s {s}/255");
                    Assert.IsTrue(actual >= 0f && actual <= 1f, $"{mode} C_b {b}/255 C_s {s}/255 gives {actual}");
                }
            }
        }
    }

    [TestMethod]
    public void ColorDodge_KeepsItsSpecialCases()
    {
        Assert.AreEqual(0f, SeparableBlend.ColorDodge(0f, 1f), "C_b = 0 wins over C_s = 1.");
        Assert.AreEqual(0f, SeparableBlend.ColorDodge(0f, 0.5f));
        Assert.AreEqual(1f, SeparableBlend.ColorDodge(1f / 255f, 1f), "C_s = 1 gives 1 without a division by zero.");
        Assert.AreEqual(1f, SeparableBlend.ColorDodge(0.6f, 0.5f), "The quotient 1.2 is limited to 1.");
        Assert.AreEqual(0.5f, SeparableBlend.ColorDodge(0.25f, 0.5f));
    }

    [TestMethod]
    public void ColorBurn_KeepsItsSpecialCases()
    {
        Assert.AreEqual(1f, SeparableBlend.ColorBurn(1f, 0f), "C_b = 1 wins over C_s = 0.");
        Assert.AreEqual(1f, SeparableBlend.ColorBurn(1f, 0.5f));
        Assert.AreEqual(0f, SeparableBlend.ColorBurn(254f / 255f, 0f), "C_s = 0 gives 0 without a division by zero.");
        Assert.AreEqual(0f, SeparableBlend.ColorBurn(0.25f, 0.5f), "The quotient 1.5 is limited to 1.");
        Assert.AreEqual(0.5f, SeparableBlend.ColorBurn(0.75f, 0.5f));
    }

    [TestMethod]
    [DataRow(0, 255, 0)]
    [DataRow(0, 0, 0)]
    [DataRow(1, 255, 255)]
    [DataRow(255, 0, 255)]
    [DataRow(255, 255, 255)]
    [DataRow(128, 128, 255)]
    public void ColorDodge_OpaqueEdgeBytes(int backdrop, int source, int expected)
    {
        Assert.AreEqual((byte)expected, BlendOpaque(BlendMode.ColorDodge, backdrop, source));
    }

    [TestMethod]
    [DataRow(255, 0, 255)]
    [DataRow(255, 255, 255)]
    [DataRow(254, 0, 0)]
    [DataRow(0, 0, 0)]
    [DataRow(0, 255, 0)]
    [DataRow(128, 255, 128)]
    public void ColorBurn_OpaqueEdgeBytes(int backdrop, int source, int expected)
    {
        Assert.AreEqual((byte)expected, BlendOpaque(BlendMode.ColorBurn, backdrop, source));
    }

    [TestMethod]
    public void SoftLight_DTakesThePolynomialBranchUpToAQuarter()
    {
        // At C_s = 1, SoftLight is D(C_b): the polynomial ((16 x − 12) x + 4) x up to 0.25 and √x above.
        foreach (float cb in new[] { 0.05f, 0.2f, 0.25f, 0.2500001f, 0.3f, 0.9f })
        {
            double x = cb;
            double expected = x <= 0.25 ? (((16 * x) - 12) * x + 4) * x : Math.Sqrt(x);
            Assert.AreEqual(expected, SeparableBlend.SoftLight(cb, 1f), 1e-6, $"C_b {cb}");
        }

        // The two branches differ away from the boundary, so the branch taken is visible: 0.448 against √0.2 = 0.4472, and
        // 0.552 against √0.3 = 0.5477.
        Assert.AreEqual(0.448, SeparableBlend.SoftLight(0.2f, 1f), 1e-6);
        Assert.AreEqual(Math.Sqrt(0.3), SeparableBlend.SoftLight(0.3f, 1f), 1e-6);

        // Both branches give 0.5 at exactly 0.25.
        Assert.AreEqual(0.5f, SeparableBlend.SoftLight(0.25f, 1f));
    }

    [TestMethod]
    public void SoftLight_BranchBoundary_MatchesTheReferenceInBytes()
    {
        // C_b = 0.25 exactly (c = 1, α = 4) and its 8-bit neighbours 63 and 64 at α = 255, under C_s just below, at and above 0.5
        // (127/255, 1/2 at α = 2 and 254, 128/255) and at 1.
        Span<byte> pixel = stackalloc byte[4];
        foreach ((int bc, int ba) in new[] { (1, 4), (63, 255), (64, 255), (0, 255), (255, 255) })
        {
            foreach ((int sc, int sa) in new[] { (127, 255), (1, 2), (127, 254), (128, 255), (255, 255), (2, 4) })
            {
                pixel[0] = (byte)bc;
                pixel[1] = (byte)bc;
                pixel[2] = (byte)bc;
                pixel[3] = (byte)ba;
                BlendCompositor.BlendPixel(BlendMode.SoftLight, pixel, (byte)ba, (byte)sc, (byte)sc, (byte)sc, (byte)sa);
                double expected = ReferenceChannel(BlendMode.SoftLight, sc, sa, bc, ba);
                Assert.AreEqual(Math.Floor(expected + 0.5), pixel[0], $"backdrop {bc}/{ba} source {sc}/{sa}: {expected}");
                Assert.AreEqual(Math.Floor(ReferenceAlpha(sa, ba) + 0.5), pixel[3]);
            }
        }
    }

    // ------------------------------------------------------------------ the general formula on a grid

    [TestMethod]
    [DataRow(BlendMode.Multiply)]
    [DataRow(BlendMode.Screen)]
    [DataRow(BlendMode.Overlay)]
    [DataRow(BlendMode.Darken)]
    [DataRow(BlendMode.Lighten)]
    [DataRow(BlendMode.ColorDodge)]
    [DataRow(BlendMode.ColorBurn)]
    [DataRow(BlendMode.HardLight)]
    [DataRow(BlendMode.SoftLight)]
    [DataRow(BlendMode.Difference)]
    [DataRow(BlendMode.Exclusion)]
    public void BlendPixel_MatchesTheFloat64ReferenceOnTheFullGrid(BlendMode mode)
    {
        // 256 source values × 256 backdrop values, at three alpha levels of the source and of the backdrop. The red channel pairs v_s with
        // v_b, the green channel their complements and the blue channel v_s ^ 0xA5 with v_b, so every pairing occurs in each alpha case.
        int[] alphas = [255, 128, 37];
        Span<byte> pixel = stackalloc byte[4];
        int beyondHalf = 0;
        int checkedValues = 0;
        foreach (int sa in alphas)
        {
            foreach (int ba in alphas)
            {
                for (int vs = 0; vs < 256; vs++)
                {
                    int sr = Premultiply(vs, sa);
                    int sg = Premultiply(255 - vs, sa);
                    int sb = Premultiply(vs ^ 0xA5, sa);
                    for (int vb = 0; vb < 256; vb++)
                    {
                        int br = Premultiply(vb, ba);
                        int bg = Premultiply(255 - vb, ba);
                        int bb = br;
                        pixel[0] = (byte)br;
                        pixel[1] = (byte)bg;
                        pixel[2] = (byte)bb;
                        pixel[3] = (byte)ba;
                        BlendCompositor.BlendPixel(mode, pixel, (byte)ba, (byte)sr, (byte)sg, (byte)sb, (byte)sa);

                        double expectedR = ReferenceChannel(mode, sr, sa, br, ba);
                        double expectedG = ReferenceChannel(mode, sg, sa, bg, ba);
                        double expectedB = ReferenceChannel(mode, sb, sa, bb, ba);
                        double expectedA = ReferenceAlpha(sa, ba);
                        Check(expectedR, pixel[0], mode, sa, ba, vs, vb, "R", ref beyondHalf);
                        Check(expectedG, pixel[1], mode, sa, ba, vs, vb, "G", ref beyondHalf);
                        Check(expectedB, pixel[2], mode, sa, ba, vs, vb, "B", ref beyondHalf);
                        Assert.AreEqual(Math.Floor(expectedA + 0.5), pixel[3], $"{mode} alpha {sa} over {ba}");
                        Assert.IsTrue(pixel[0] <= pixel[3] && pixel[1] <= pixel[3] && pixel[2] <= pixel[3], "The result stays premultiplied.");
                        checkedValues += 3;
                    }
                }
            }
        }

        // Float32 rounds differently from float64 only next to a half step: almost every value is the correctly rounded reference.
        Assert.IsTrue(beyondHalf * 1000 < checkedValues, $"{mode}: {beyondHalf} of {checkedValues} values are not the rounded reference.");
    }

    private static void Check(double expected, byte actual, BlendMode mode, int sa, int ba, int vs, int vb, string channel, ref int beyondHalf)
    {
        double error = Math.Abs(actual - expected);
        Assert.IsTrue(error <= 1.0, $"{mode} {channel}: source {vs} at alpha {sa}, backdrop {vb} at alpha {ba}: {actual} against {expected:R}");
        if (error > 0.5 + 1e-9)
        {
            beyondHalf++;
        }
    }

    [TestMethod]
    public void BlendPixel_OverATransparentBackdrop_GivesTheSource()
    {
        // C_b = 0 when α_b = 0, and the formula leaves c_s (1 − 0) + 0 + 0 = c_s.
        Span<byte> pixel = stackalloc byte[4];
        foreach (BlendMode mode in s_separable)
        {
            pixel.Clear();
            BlendCompositor.BlendPixel(mode, pixel, 0, 30, 90, 200, 200);
            CollectionAssert.AreEqual(new byte[] { 30, 90, 200, 200 }, pixel.ToArray(), mode.ToString());
        }
    }

    [TestMethod]
    public void BlendPixel_WithATransparentSource_ChangesNothing()
    {
        Span<byte> pixel = stackalloc byte[4];
        foreach (BlendMode mode in s_separable)
        {
            byte[] before = [10, 20, 30, 40];
            before.CopyTo(pixel);
            BlendCompositor.BlendPixel(mode, pixel, 40, 0, 0, 0, 0);
            CollectionAssert.AreEqual(before, pixel.ToArray(), mode.ToString());
        }
    }

    [TestMethod]
    public void BlendPixel_RejectsAModeWithoutAFunction()
    {
        byte[] pixel = [0, 0, 0, 255];
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BlendCompositor.BlendPixel(BlendMode.Normal, pixel, 255, 1, 1, 1, 255));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BlendCompositor.BlendPixel((BlendMode)16, pixel, 255, 1, 1, 1, 255));
    }

    private static byte BlendOpaque(BlendMode mode, int backdrop, int source)
    {
        byte[] pixel = [(byte)backdrop, (byte)backdrop, (byte)backdrop, 255];
        BlendCompositor.BlendPixel(mode, pixel, 255, (byte)source, (byte)source, (byte)source, 255);
        Assert.AreEqual(255, pixel[3]);
        return pixel[0];
    }

    // ------------------------------------------------------------------ layers through the rasterizer

    private sealed class Harness : IDisposable
    {
        internal Harness(int? forcedWidth)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(PageSize, PageSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, simd: RasterSimd.Select(forcedWidth));
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal byte[] Render(DisplayListBuilder builder)
        {
            new CommandExecutor().RenderToSurface(builder.Build(), Context);
            return Target.Bytes.ToArray();
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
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

    private static void Fill(DisplayListBuilder builder, int left, int top, int right, int bottom, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(color)));
    }

    // The backdrop varies by row (translucent in the upper half, opaque in the lower half), the source by column, so the page holds
    // 64 × 64 pairs of backdrop and source colours.
    private static void DrawBackdrop(DisplayListBuilder builder)
    {
        for (int y = 0; y < PageSize; y++)
        {
            float t = y / (float)(PageSize - 1);
            Fill(builder, 0, y, PageSize, y + 1, new ColorF(t, 0.5f, 1f - t, y < PageSize / 2 ? 0.3f + t : 1f));
        }
    }

    private static void DrawSource(DisplayListBuilder builder)
    {
        for (int x = 0; x < PageSize; x++)
        {
            float t = x / (float)(PageSize - 1);
            Fill(builder, x, 0, x + 1, PageSize, new ColorF(1f - t, t, (t * 3f) % 1f, x % 2 == 0 ? 0.75f : 1f));
        }
    }

    private static byte[] RenderPage(int? forcedWidth, bool backdrop, BlendMode? layerMode, bool isolated)
    {
        using var harness = new Harness(forcedWidth);
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        if (backdrop)
        {
            DrawBackdrop(builder);
        }

        if (layerMode is { } mode)
        {
            builder.PushLayer(new LayerParams(1f, mode, isolated));
            DrawSource(builder);
            builder.PopLayer();
        }
        else
        {
            DrawSource(builder);
        }

        return harness.Render(builder);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Layer_OfEverySeparableMode_MatchesTheReferenceAndIsTheSameForEverySimdWidth(bool isolated)
    {
        byte[] backdrop = RenderBackdropOnly();
        byte[] source = RenderPage(0, backdrop: false, layerMode: null, isolated);
        foreach (BlendMode mode in s_separable)
        {
            byte[]? first = null;
            foreach (int? width in new int?[] { 0, 128, null })
            {
                byte[] pixels = RenderPage(width, backdrop: true, mode, isolated);
                first ??= pixels;
                CollectionAssert.AreEqual(first, pixels, $"{mode}, forced SIMD width {width}.");
            }

            int differsFromNormal = 0;
            for (int i = 0; i < first!.Length; i += 4)
            {
                int sa = source[i + 3];
                int ba = backdrop[i + 3];
                for (int c = 0; c < 3; c++)
                {
                    double expected = ReferenceChannel(mode, source[i + c], sa, backdrop[i + c], ba);
                    Assert.IsTrue(
                        Math.Abs(first[i + c] - expected) <= 1.0,
                        $"{mode} pixel {i / 4 % PageSize},{i / 4 / PageSize} channel {c}: {first[i + c]} against {expected:R}");
                    double normal = source[i + c] + (backdrop[i + c] * (1 - (sa / 255.0)));
                    if (Math.Abs(first[i + c] - normal) > 1.5)
                    {
                        differsFromNormal++;
                    }
                }

                Assert.AreEqual(Math.Floor(ReferenceAlpha(sa, ba) + 0.5), first[i + 3], $"{mode} alpha at {i / 4}");
            }

            Assert.IsTrue(differsFromNormal > 0, $"{mode} composites with its blend function, not as Normal.");
        }
    }

    private static byte[] RenderBackdropOnly()
    {
        using var harness = new Harness(0);
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        DrawBackdrop(builder);
        return harness.Render(builder);
    }
}
