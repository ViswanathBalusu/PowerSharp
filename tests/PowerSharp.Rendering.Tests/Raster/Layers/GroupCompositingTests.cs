// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Layers;

/// <summary>
/// Isolated, non-isolated and pass-through groups (T25.05.02, FR-RAS-201, FR-RAS-204, RR-RAS-003). The expected pixels come from a float64
/// model of W3C Compositing and Blending Level 1 written here: a non-isolated group starts with its backdrop, tracks its own alpha α_g, and
/// gives back C = C_n + (C_n − C_0)(α_0 ÷ α_g − α_0), the general formula combines a blend function with both alphas, and the 8-bit inputs of
/// the model (backdrop, element colours, opacities) are read from renders of each part alone or computed as round(opacity × 255). The model
/// rounds to 8 bits where the rasterizer stores a pixel (each composite onto a surface), because the surfaces are 8-bit by specification;
/// every operation between those points is float64.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-201")]
[Requirement("FR-RAS-204")]
[Requirement("RR-RAS-003")]
public sealed class GroupCompositingTests
{
    private const int PageSize = 64;

    private static readonly ColorF s_colorA = new(0.2f, 0.4f, 1f, 0.8f);
    private static readonly ColorF s_colorB = new(1f, 0.6f, 0.2f, 0.7f);
    private static readonly Rect s_rectA = new(8, 8, 48, 48);
    private static readonly Rect s_rectB = new(24, 24, 64, 64);

    private readonly record struct Rect(int Left, int Top, int Right, int Bottom)
    {
        internal bool Contains(int x, int y)
        {
            return x >= Left && x < Right && y >= Top && y < Bottom;
        }
    }

    // A premultiplied colour in double precision, components in [0, 1].
    private readonly record struct P(double R, double G, double B, double A)
    {
        internal static P From(ReadOnlySpan<byte> pixel)
        {
            return new(pixel[0] / 255.0, pixel[1] / 255.0, pixel[2] / 255.0, pixel[3] / 255.0);
        }

        internal P Times(double k)
        {
            return new(R * k, G * k, B * k, A * k);
        }
    }

    // The reference model: a fill of one rectangle, or a group of elements.
    private abstract record Node;

    private sealed record FillNode(Rect Rect, P Color) : Node;

    private sealed record GroupNode(bool Isolated, byte Opacity, BlendMode Mode, Node[] Children) : Node;

    private sealed class Harness : IDisposable
    {
        internal Harness(bool transparent)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(PageSize, PageSize);
            if (!transparent)
            {
                Target.Fill(0, 0, 0, 255);
            }

            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default);
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal void Render(DisplayListBuilder builder)
        {
            new CommandExecutor().RenderToSurface(builder.Build(), Context);
        }

        internal byte[] Pixel(int x, int y)
        {
            return Target.GetRow(y).Slice(4 * x, 4).ToArray();
        }

        internal byte[] Snapshot()
        {
            return Target.Bytes.ToArray();
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // ------------------------------------------------------------------ helpers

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

    private static Path Circle(float cx, float cy, float r)
    {
        const float Kappa = 0.5522847498f;
        float c = Kappa * r;
        return new PathBuilder()
            .MoveTo(new Vector2(cx + r, cy))
            .CubicTo(new Vector2(cx + r, cy + c), new Vector2(cx + c, cy + r), new Vector2(cx, cy + r))
            .CubicTo(new Vector2(cx - c, cy + r), new Vector2(cx - r, cy + c), new Vector2(cx - r, cy))
            .CubicTo(new Vector2(cx - r, cy - c), new Vector2(cx - c, cy - r), new Vector2(cx, cy - r))
            .CubicTo(new Vector2(cx + c, cy - r), new Vector2(cx + r, cy - c), new Vector2(cx + r, cy))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, Rect rect, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(rect.Left, rect.Top, rect.Right, rect.Bottom)), builder.AddPaint(new SolidPaint(color)));
    }

    private static DisplayListBuilder NewPage()
    {
        return new(new SizeF(PageSize, PageSize));
    }

    // A gradient backdrop on a transparent page: red rises and green falls from left to right, and the upper half is translucent
    // (alpha from 0.4 to 1), so the model sees backdrop alphas below 1 as well as opaque ones.
    private static void DrawBackdrop(DisplayListBuilder builder)
    {
        for (int x = 0; x < PageSize; x++)
        {
            float t = x / (float)(PageSize - 1);
            Fill(builder, new Rect(x, 0, x + 1, PageSize / 2), new ColorF(t, 1f - t, 0.5f, 0.4f + (0.6f * t)));
            Fill(builder, new Rect(x, PageSize / 2, x + 1, PageSize), new ColorF(t, 1f - t, 0.5f, 1f));
        }
    }

    // The 8-bit premultiplied colour that a fill of `color` leaves on a transparent page: the input of the model.
    private static P Measure(ColorF color)
    {
        using var harness = new Harness(transparent: true);
        DisplayListBuilder builder = NewPage();
        Fill(builder, new Rect(0, 0, PageSize, PageSize), color);
        harness.Render(builder);
        return P.From(harness.Pixel(10, 10));
    }

    private static byte Factor(double opacity)
    {
        return (byte)Math.Floor((opacity * 255.0) + 0.5);
    }

    private static double BlendFunction(BlendMode mode, double cb, double cs)
    {
        return mode switch
        {
            BlendMode.Normal => cs,
            BlendMode.Multiply => cb * cs,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The model knows Normal and Multiply only."),
        };
    }

    // W3C general formula: c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s), α_o = α_s + α_b (1 − α_s).
    private static P Composite(P s, P b, BlendMode mode)
    {
        if (mode == BlendMode.Normal)
        {
            return new P(s.R + (b.R * (1 - s.A)), s.G + (b.G * (1 - s.A)), s.B + (b.B * (1 - s.A)), s.A + (b.A * (1 - s.A)));
        }

        double Channel(double sc, double bc)
        {
            double cs = s.A > 0 ? Math.Min(1, sc / s.A) : 0;
            double cb = b.A > 0 ? Math.Min(1, bc / b.A) : 0;
            return (sc * (1 - b.A)) + (bc * (1 - s.A)) + (s.A * b.A * BlendFunction(mode, cb, cs));
        }

        return new P(Channel(s.R, b.R), Channel(s.G, b.G), Channel(s.B, b.B), s.A + (b.A * (1 - s.A)));
    }

    // Rounds a value to the 8-bit step that a surface stores, half up: the model computes in float64 but keeps its pixels where the
    // rasterizer keeps them, on 8-bit surfaces (spec 25 section 6.4).
    private static double Q(double value)
    {
        return Math.Floor((Math.Clamp(value, 0, 1) * 255) + 0.5) / 255;
    }

    private static P Q(P p)
    {
        return new P(Q(p.R), Q(p.G), Q(p.B), Q(p.A));
    }

    // Evaluates a group at one pixel over a backdrop: its colour C (premultiplied by α_g) and its alpha α_g.
    private static P Evaluate(GroupNode group, P backdrop, int x, int y)
    {
        P n = group.Isolated ? default : backdrop;
        double groupAlpha = 0;
        foreach (Node child in group.Children)
        {
            P s;
            BlendMode mode;
            if (child is FillNode fill)
            {
                s = fill.Rect.Contains(x, y) ? fill.Color : default;
                mode = BlendMode.Normal;
            }
            else
            {
                var inner = (GroupNode)child;
                s = Q(Evaluate(inner, n, x, y).Times(inner.Opacity / 255.0));
                mode = inner.Mode;
            }

            n = Q(Composite(s, n, mode));
            groupAlpha = Q(s.A + (groupAlpha * (1 - s.A)));
        }

        if (group.Isolated)
        {
            return n with { A = groupAlpha };
        }

        // C = C_n + (C_n − C_0)(α_0 ÷ α_g − α_0), which for premultiplied colours is c = n − b (1 − α_g), at most α_g.
        double keep = 1 - groupAlpha;
        return new P(
            Math.Min(groupAlpha, Q(n.R - (backdrop.R * keep))),
            Math.Min(groupAlpha, Q(n.G - (backdrop.G * keep))),
            Math.Min(groupAlpha, Q(n.B - (backdrop.B * keep))),
            groupAlpha);
    }

    private static P Page(GroupNode top, P backdrop, int x, int y)
    {
        return Q(Composite(Q(Evaluate(top, backdrop, x, y).Times(top.Opacity / 255.0)), backdrop, top.Mode));
    }

    private static void Draw(DisplayListBuilder builder, GroupNode group, Dictionary<FillNode, ColorF> colors)
    {
        builder.PushLayer(new LayerParams(group.Opacity / 255f, group.Mode, group.Isolated));
        foreach (Node child in group.Children)
        {
            if (child is FillNode fill)
            {
                Fill(builder, fill.Rect, colors[fill]);
            }
            else
            {
                Draw(builder, (GroupNode)child, colors);
            }
        }

        builder.PopLayer();
    }

    // Renders the backdrop and then the group, and compares every pixel with the model; returns the rendered page.
    private static byte[] RenderAndCompare(Func<FillNode, FillNode, GroupNode> shape, string name)
    {
        var a = new FillNode(s_rectA, Measure(s_colorA));
        var b = new FillNode(s_rectB, Measure(s_colorB));
        var colors = new Dictionary<FillNode, ColorF> { [a] = s_colorA, [b] = s_colorB };
        GroupNode top = shape(a, b);

        using var backdropOnly = new Harness(transparent: true);
        DisplayListBuilder backdropBuilder = NewPage();
        DrawBackdrop(backdropBuilder);
        backdropOnly.Render(backdropBuilder);

        using var harness = new Harness(transparent: true);
        DisplayListBuilder builder = NewPage();
        DrawBackdrop(builder);
        Draw(builder, top, colors);
        harness.Render(builder);

        double worst = 0;
        string where = string.Empty;
        for (int y = 0; y < PageSize; y++)
        {
            for (int x = 0; x < PageSize; x++)
            {
                P expected = Page(top, P.From(backdropOnly.Pixel(x, y)), x, y);
                byte[] actual = harness.Pixel(x, y);
                double[] want = [expected.R * 255, expected.G * 255, expected.B * 255, expected.A * 255];
                for (int c = 0; c < 4; c++)
                {
                    double error = Math.Abs(actual[c] - want[c]);
                    if (error > worst)
                    {
                        worst = error;
                        where = string.Create(CultureInfo.InvariantCulture, $"({x}, {y}) channel {c}: {actual[c]} vs {want[c]:F3}");
                    }
                }
            }
        }

        Assert.IsTrue(worst <= 1.0, $"{name}: every channel is within one 8-bit step of the float64 model; the worst is {where}.");
        Assert.AreEqual(0L, harness.Context.Layers.LivePixels);
        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page is rented after the render.");
        return harness.Snapshot();
    }

    private static int Offset(int x, int y)
    {
        return (y * PageSize * 4) + (x * 4);
    }

    // ------------------------------------------------------------------ non-isolated and isolated groups

    [TestMethod]
    public void ANonIsolatedGroup_LetsAMultiplyElementSeeTheBackdrop_AndTheIsolatedVariantDoesNot()
    {
        // A group of opacity 0.6 holding a fill and a Multiply layer: non-isolated, the Multiply layer darkens the gradient backdrop
        // where it lies outside the fill; isolated, it has nothing under it there and composites as its own colour.
        byte[] nonIsolated = RenderAndCompare(
            (a, b) => new GroupNode(false, Factor(0.6), BlendMode.Normal, [a, new GroupNode(true, 255, BlendMode.Multiply, [b])]),
            "non-isolated");
        byte[] isolated = RenderAndCompare(
            (a, b) => new GroupNode(true, Factor(0.6), BlendMode.Normal, [a, new GroupNode(true, 255, BlendMode.Multiply, [b])]),
            "isolated");

        // Outside A and inside B, at (56, 56) where the backdrop is opaque: the model gives different colours, and so does the render.
        int at = Offset(56, 56);
        Assert.IsTrue(
            Math.Abs(nonIsolated[at + 1] - isolated[at + 1]) > 10,
            $"Green differs: non-isolated {nonIsolated[at + 1]}, isolated {isolated[at + 1]}.");

        // Outside both fills the group adds nothing in either variant: the backdrop that the non-isolated group copied is removed again
        // exactly, so the page keeps its backdrop byte for byte.
        int outside = Offset(2, 2);
        CollectionAssert.AreEqual(isolated[outside..(outside + 4)], nonIsolated[outside..(outside + 4)]);
    }

    [TestMethod]
    public void ANonIsolatedMultiplyGroup_MatchesTheModel_AndEqualsItsIsolatedVariant()
    {
        // A Multiply group of Normal content: isolation has no effect on Normal content (W3C), so both variants match the same model.
        byte[] nonIsolated = RenderAndCompare((a, b) => new GroupNode(false, 255, BlendMode.Multiply, [a, b]), "non-isolated Multiply group");
        byte[] isolated = RenderAndCompare((a, b) => new GroupNode(true, 255, BlendMode.Multiply, [a, b]), "isolated Multiply group");
        for (int i = 0; i < nonIsolated.Length; i++)
        {
            Assert.IsTrue(Math.Abs(nonIsolated[i] - isolated[i]) <= 1, $"Byte {i}: {nonIsolated[i]} vs {isolated[i]}.");
        }
    }

    [TestMethod]
    public void NestedNonIsolatedGroups_GiveAMultiplyElementTheWholeBackdrop()
    {
        // The Multiply layer composites onto a non-isolated group inside a non-isolated group: it sees the page through both, and the
        // alpha it sees is the union of the two group alphas and the page's.
        RenderAndCompare(
            (a, b) => new GroupNode(false, Factor(0.8), BlendMode.Normal, [
                a,
                new GroupNode(false, Factor(0.9), BlendMode.Normal, [new GroupNode(true, 255, BlendMode.Multiply, [b])]),
            ]),
            "nested non-isolated");
    }

    [TestMethod]
    public void ANonIsolatedNormalGroup_EqualsTheIsolatedGroupWithinTheRounding()
    {
        RenderAndCompare((a, b) => new GroupNode(false, Factor(0.5), BlendMode.Normal, [a, b]), "non-isolated Normal");
        RenderAndCompare((a, b) => new GroupNode(true, Factor(0.5), BlendMode.Normal, [a, b]), "isolated Normal");
    }

    [TestMethod]
    public void RemoveBackdrop_GivesBackTheSourceOfOneElementExactly()
    {
        // n = s + div255(b × (255 − α_s)) and α_g = α_s, then c = n − div255(b × (255 − α_g)) = s, for every backdrop and source.
        using var harness = new Harness(transparent: true);
        Surface layer = harness.Pool.Rent(256, 1);
        Surface parent = harness.Pool.Rent(256, 1);
        for (int alpha = 0; alpha < 256; alpha += 5)
        {
            for (int s = 0; s <= alpha; s += 3)
            {
                Span<byte> layerRow = layer.GetRow(0);
                Span<byte> parentRow = parent.GetRow(0);
                for (int bk = 0; bk < 256; bk++)
                {
                    parentRow[4 * bk] = (byte)bk;
                    parentRow[(4 * bk) + 1] = (byte)(255 - bk);
                    parentRow[(4 * bk) + 2] = 0;
                    parentRow[(4 * bk) + 3] = 255;
                    for (int c = 0; c < 3; c++)
                    {
                        int b = parentRow[(4 * bk) + c];
                        // round(x ÷ 255) = floor((x + 127) ÷ 255), because x ÷ 255 is never a half-integer.
                        layerRow[(4 * bk) + c] = (byte)(s + (((b * (255 - alpha)) + 127) / 255));
                    }

                    layerRow[(4 * bk) + 3] = (byte)alpha;
                }

                GroupCompositor.RemoveBackdrop(harness.Context, layer, parent, new LayerRect(0, 0, 256, 1));
                for (int i = 0; i < 256 * 4; i += 4)
                {
                    Assert.AreEqual((byte)s, layerRow[i], $"alpha {alpha}, s {s}, pixel {i / 4}");
                    Assert.AreEqual((byte)s, layerRow[i + 1]);
                    Assert.AreEqual((byte)s, layerRow[i + 2]);
                    Assert.AreEqual((byte)alpha, layerRow[i + 3]);
                }
            }
        }

        layer.Dispose();
        parent.Dispose();
    }

    [TestMethod]
    public void BlendPixel_Multiply_MatchesTheGeneralFormulaInFloat64()
    {
        Span<byte> pixel = stackalloc byte[4];
        for (int sa = 0; sa < 256; sa += 15)
        {
            for (int sc = 0; sc <= sa; sc += 17)
            {
                for (int da = 0; da < 256; da += 15)
                {
                    for (int dc = 0; dc <= da; dc += 17)
                    {
                        pixel[0] = (byte)dc;
                        pixel[1] = (byte)(da - dc);
                        pixel[2] = (byte)(dc / 2);
                        pixel[3] = (byte)da;
                        byte[] before = pixel.ToArray();
                        BlendCompositor.BlendPixel(BlendMode.Multiply, pixel, (byte)da, (byte)sc, (byte)sc, (byte)(sa - sc), (byte)sa);

                        var s = new P(sc / 255.0, sc / 255.0, (sa - sc) / 255.0, sa / 255.0);
                        P expected = sa == 0 ? P.From(before) : Composite(s, P.From(before), BlendMode.Multiply);
                        Assert.AreEqual(expected.R * 255, pixel[0], 0.5 + 1e-6, $"sa {sa} sc {sc} da {da} dc {dc}");
                        Assert.AreEqual(expected.G * 255, pixel[1], 0.5 + 1e-6);
                        Assert.AreEqual(expected.B * 255, pixel[2], 0.5 + 1e-6);
                        Assert.AreEqual(expected.A * 255, pixel[3], 0.5 + 1e-6);
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ gamma-encoded compositing

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FiftyPercentWhiteOverBlack_Is128_NotTheLinearLight188(bool isolated)
    {
        using var harness = new Harness(transparent: false);
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(0.5f, isolated: isolated));
        Fill(builder, new Rect(0, 0, PageSize, PageSize), new ColorF(1f, 1f, 1f, 1f));
        builder.PopLayer();

        harness.Render(builder);

        // The factor 128 scales white to 128; over opaque black, 128 + div255(0 × 127) = 128. Linear light would give 188.
        CollectionAssert.AreEqual(new byte[] { 128, 128, 128, 255 }, harness.Pixel(20, 20));
    }

    // ------------------------------------------------------------------ pass-through

    private static void Content(DisplayListBuilder builder)
    {
        Fill(builder, new Rect(5, 5, 40, 40), new ColorF(0.9f, 0.1f, 0.3f, 0.6f));
        builder.FillPath(builder.AddPath(Circle(35.3f, 33.7f, 20.2f)), builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.5f, 0.8f, 0.35f))));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APassThroughLayer_RentsNoSurface_AndEqualsDirectDrawingByteForByte(bool withClip)
    {
        using var direct = new Harness(transparent: false);
        DisplayListBuilder plain = NewPage();
        DrawBackdrop(plain);
        PathId? clip = withClip ? plain.AddPath(Circle(30.4f, 28.6f, 17.3f)) : null;
        if (clip is { } id)
        {
            plain.PushClip(id);
        }

        Content(plain);
        if (withClip)
        {
            plain.PopClip();
        }

        direct.Render(plain);

        using var layered = new Harness(transparent: false);
        DisplayListBuilder group = NewPage();
        DrawBackdrop(group);
        PathId? layerClip = withClip ? group.AddPath(Circle(30.4f, 28.6f, 17.3f)) : null;
        group.PushLayer(new LayerParams(1f, clipPathId: layerClip));
        Content(group);
        group.PopLayer();
        layered.Render(group);

        CollectionAssert.AreEqual(direct.Snapshot(), layered.Snapshot(), "The pass-through layer draws what direct drawing draws.");
        Assert.AreEqual(1L, layered.Context.Layers.PassThroughLayers);
        Assert.AreEqual(0L, layered.Context.Layers.CompositedLayers, "No layer surface was composited.");
        Assert.AreEqual(direct.Pool.RentedCount, layered.Pool.RentedCount, "The layer rented nothing that direct drawing did not.");
    }

    [TestMethod]
    public void IsPassThrough_NeedsANonIsolatedNormalLayerOfOpacityOneWithoutMaskOrEffects()
    {
        Assert.IsTrue(GroupCompositor.IsPassThrough(new LayerParams(1f)));
        Assert.IsTrue(GroupCompositor.IsPassThrough(new LayerParams(1f, clipPathId: new PathId(0), bounds: new RectangleF(0f, 0f, 5f, 5f))));
        Assert.IsFalse(GroupCompositor.IsPassThrough(new LayerParams(1f, isolated: true)));
        Assert.IsFalse(GroupCompositor.IsPassThrough(new LayerParams(0.99f)));
        Assert.IsFalse(GroupCompositor.IsPassThrough(new LayerParams(1f, BlendMode.Multiply)));
        Assert.IsFalse(GroupCompositor.IsPassThrough(new LayerParams(1f, mask: SoftMask.CreateAlpha(new SubListId(0)))));
        Assert.IsFalse(GroupCompositor.IsPassThrough(new LayerParams(1f, composite: CompositeOperator.Xor)));
    }

    [TestMethod]
    public void AnIsolatedLayerOfOpacityOne_StillRentsASurface()
    {
        using var harness = new Harness(transparent: false);
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f, isolated: true));
        Content(builder);
        builder.PopLayer();

        harness.Render(builder);

        Assert.AreEqual(0L, harness.Context.Layers.PassThroughLayers);
        Assert.AreEqual(1L, harness.Context.Layers.CompositedLayers);
    }
}
