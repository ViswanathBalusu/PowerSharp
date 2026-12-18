// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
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
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Layers;

/// <summary>
/// Alpha and luminosity soft masks (T25.05.05, FR-RAS-205, FR-DLS-042). Expected values are worked out by hand: the luminance is
/// (54 R + 183 G + 19 B + 128) >> 8 on 8-bit values, a mask value v scales every premultiplied channel of the layer to div255(c × v), and
/// the layers sit on a transparent page so that the page pixel is the masked layer pixel itself.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-205")]
[Requirement("FR-DLS-042")]
public sealed class SoftMaskTests
{
    private const int PageSize = 100;

    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private sealed class Harness : IDisposable
    {
        internal Harness(RasterLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(PageSize, PageSize);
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

        internal byte[] Pixel(int x, int y)
        {
            return Target.GetRow(y).Slice(4 * x, 4).ToArray();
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

    private static void Fill(DisplayListBuilder builder, float left, float top, float right, float bottom, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(color)));
    }

    private static DisplayListBuilder NewPage()
    {
        return new(new SizeF(PageSize, PageSize));
    }

    // The 8-bit pixel that a fill of `color` leaves on a transparent page.
    private static byte[] Measure(ColorF color)
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        Fill(builder, 0f, 0f, PageSize, PageSize, color);
        harness.Render(builder);
        return harness.Pixel(5, 5);
    }

    private static byte Div255(int x)
    {
        return (byte)((x + 127) / 255);
    }

    private static void AssertAtRest(Harness harness)
    {
        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page is rented: the mask surface came back.");
        Assert.AreEqual(0L, harness.Context.Layers.LivePixels);
        Assert.IsTrue(harness.Context.State.IsAtBase);
        Assert.AreEqual(0, harness.Context.Clips.Depth);
    }

    // ------------------------------------------------------------------ alpha masks

    [TestMethod]
    public void AnAlphaGradientMask_FadesTheLayerLinearly()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        for (int x = 0; x < PageSize; x++)
        {
            Fill(mask, x, 0f, x + 1, PageSize, new ColorF(0f, 0f, 0f, x / (float)(PageSize - 1)));
        }

        SubListId maskId = mask.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateAlpha(maskId)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_red);
        builder.PopLayer();

        harness.Render(builder);

        for (int x = 0; x < PageSize; x++)
        {
            double expected = 255.0 * x / (PageSize - 1);
            byte[] pixel = harness.Pixel(x, 50);
            Assert.AreEqual(expected, pixel[3], 1.0, $"Alpha at column {x}.");
            Assert.AreEqual(pixel[3], pixel[0], "Opaque red keeps red equal to alpha.");
            Assert.AreEqual(0, pixel[1]);
        }

        AssertAtRest(harness);
    }

    [TestMethod]
    public void AnEmptyMask_RemovesTheLayer()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        SubListId maskId = mask.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(maskId)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_red);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(maskId)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_red);
        builder.PopLayer();

        harness.Render(builder);

        Assert.IsTrue(harness.Target.Bytes.ToArray().All(static b => b == 0), "Nothing reaches the page: alpha 0 and the luminance of black are both 0.");
        Assert.AreEqual(2L, harness.Context.Layers.CompositedLayers, "A masked layer is never pass-through.");
        AssertAtRest(harness);
    }

    [TestMethod]
    public void ATransferTableThatInverts_SwapsTheMaskedAndTheUnmaskedArea()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        Fill(mask, 0f, 0f, 50f, PageSize, s_white);
        SubListId maskId = mask.EndSubList();
        byte[] invert = Enumerable.Range(0, 256).Select(static i => (byte)(255 - i)).ToArray();
        builder.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateAlpha(maskId, invert)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_red);
        builder.PopLayer();

        harness.Render(builder);

        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(25, 50), "Where the mask is opaque the table gives 0.");
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, harness.Pixel(75, 50), "Where the mask is empty the table gives 255.");
        AssertAtRest(harness);
    }

    // ------------------------------------------------------------------ luminosity masks

    [TestMethod]
    public void ALuminosityMask_TakesTheLuminanceOfWhiteBlackAndGrey()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        var grey = new ColorF(0.5f, 0.5f, 0.5f, 1f);
        Fill(mask, 0f, 0f, 30f, PageSize, s_white);
        Fill(mask, 30f, 0f, 60f, PageSize, new ColorF(0f, 0f, 0f, 1f));
        Fill(mask, 60f, 0f, 90f, PageSize, grey);
        SubListId maskId = mask.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateLuminosity(maskId)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_white);
        builder.PopLayer();

        harness.Render(builder);

        // White: (54 + 183 + 19) × 255 + 128 >> 8 = 255. Black: 0. Grey g: (256 g + 128) >> 8 = g. Beyond the fills the black backdrop gives 0.
        byte g = Measure(grey)[0];
        Assert.AreEqual(128, g, "Grey 0.5 is 128 on 8 bits.");
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255 }, harness.Pixel(10, 10));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(40, 10));
        CollectionAssert.AreEqual(new byte[] { g, g, g, g }, harness.Pixel(70, 10));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(95, 10));
        AssertAtRest(harness);
    }

    [TestMethod]
    [DataRow((byte)255, (byte)0, (byte)0, (byte)54)]
    [DataRow((byte)0, (byte)255, (byte)0, (byte)182)]
    [DataRow((byte)0, (byte)0, (byte)255, (byte)19)]
    [DataRow((byte)255, (byte)255, (byte)255, (byte)255)]
    [DataRow((byte)0, (byte)0, (byte)0, (byte)0)]
    [DataRow((byte)128, (byte)128, (byte)128, (byte)128)]
    public void Luminance_UsesTheBt709WeightsScaledTo256(byte red, byte green, byte blue, byte expected)
    {
        // (54 × 255 + 128) >> 8 = 54; (183 × 255 + 128) >> 8 = 182; (19 × 255 + 128) >> 8 = 19.
        Assert.AreEqual(expected, SoftMaskRenderer.Luminance(red, green, blue));
    }

    [TestMethod]
    public void ANonBlackBackdropColour_ShowsWhereTheSubListDrawsNothing()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        Fill(mask, 0f, 0f, 50f, PageSize, new ColorF(0f, 0f, 0f, 0.5f));
        SubListId maskId = mask.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateLuminosity(maskId, new ColorF(0.2f, 0.2f, 0.2f, 1f))));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_white);
        builder.PopLayer();

        harness.Render(builder);

        // The backdrop is 0.2 × 255 = 51 on every channel, whose luminance is 51. Half-transparent black over it: the fill is
        // (0, 0, 0, a) with a = 128 measured, and 0 + div255(51 × (255 − a)) is the grey whose luminance masks the left half.
        byte a = Measure(new ColorF(0f, 0f, 0f, 0.5f))[3];
        byte left = Div255(51 * (255 - a));
        CollectionAssert.AreEqual(new byte[] { 51, 51, 51, 51 }, harness.Pixel(75, 50));
        CollectionAssert.AreEqual(new byte[] { left, left, left, left }, harness.Pixel(25, 50));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void ATranslucentBackdropColour_MultipliesTheLuminanceByTheAlpha()
    {
        // A backdrop of white at alpha 0.4 premultiplies to (102, 102, 102, 102): luminance times alpha in one rounding is 102.
        (byte r, byte g, byte b, byte alpha) = SoftMaskRenderer.PremultipliedBackdrop(new ColorF(1f, 1f, 1f, 0.4f));
        Assert.AreEqual((byte)102, alpha);
        Assert.AreEqual((byte)102, SoftMaskRenderer.Luminance(r, g, b));
    }

    // ------------------------------------------------------------------ placement and order

    [TestMethod]
    public void TheMask_IsDrawnWithTheTransformOfTheLayer_AtTheOffsetOfItsSurface()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        Fill(mask, 10f, 10f, 20f, 20f, s_white);
        SubListId maskId = mask.EndSubList();
        builder.PushTransform(new Matrix3x2(2f, 0f, 0f, 2f, 5f, 5f));
        builder.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateAlpha(maskId), bounds: new RectangleF(5f, 5f, 30f, 30f)));
        Fill(builder, 0f, 0f, 100f, 100f, s_red);
        builder.PopLayer();
        builder.PopTransform();

        harness.Render(builder);

        // The mask rectangle maps to device (25, 25) to (45, 45); the layer surface starts at device (15, 15).
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, harness.Pixel(25, 25));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, harness.Pixel(44, 44));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(24, 30));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(45, 30));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(20, 20), "Inside the layer, outside the mask.");
        AssertAtRest(harness);
    }

    [TestMethod]
    public void TheMask_AppliesBeforeTheOpacity()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        Fill(mask, 0f, 0f, PageSize, PageSize, new ColorF(0f, 0f, 0f, 0.5f));
        SubListId maskId = mask.EndSubList();
        builder.PushLayer(new LayerParams(0.5f, isolated: true, mask: SoftMask.CreateAlpha(maskId)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_white);
        builder.PopLayer();

        harness.Render(builder);

        // Mask value m (measured alpha of the mask fill), then the opacity factor 128: div255(div255(255 × m) × 128).
        byte m = Measure(new ColorF(0f, 0f, 0f, 0.5f))[3];
        byte expected = Div255(Div255(255 * m) * 128);
        CollectionAssert.AreEqual(new byte[] { expected, expected, expected, expected }, harness.Pixel(50, 50));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void AMaskInsideAMask_AndALayerInsideTheMask_AreDrawnAndReturned()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();

        // The inner mask keeps the left half; the outer mask is a layer (with that inner mask) of opaque white over the whole page.
        DisplayListBuilder inner = builder.BeginSubList();
        Fill(inner, 0f, 0f, 50f, PageSize, s_white);
        SubListId innerId = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateAlpha(innerId)));
        Fill(outer, 0f, 0f, PageSize, PageSize, s_white);
        outer.PopLayer();
        SubListId outerId = outer.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(outerId)));
        Fill(builder, 0f, 0f, PageSize, PageSize, s_red);
        builder.PopLayer();

        harness.Render(builder);

        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, harness.Pixel(25, 50));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(75, 50));
        Assert.AreEqual(2L, harness.Context.Layers.CompositedLayers);
        AssertAtRest(harness);
    }

    [TestMethod]
    public void AMaskSubListBeyondTheDepthLimit_IsSkippedWithPs2502_AndLeavesTheMaskEmpty()
    {
        // The masked layer is drawn by a DrawList, so its mask would be the second sub-list deep, one more than the limit allows.
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 1 });
        DisplayListBuilder builder = NewPage();
        DisplayListBuilder mask = builder.BeginSubList();
        Fill(mask, 0f, 0f, PageSize, PageSize, s_white);
        SubListId maskId = mask.EndSubList();
        DisplayListBuilder content = builder.BeginSubList();
        content.PushLayer(new LayerParams(1f, isolated: true, mask: SoftMask.CreateAlpha(maskId)));
        Fill(content, 0f, 0f, PageSize, PageSize, s_red);
        content.PopLayer();
        SubListId contentId = content.EndSubList();
        builder.DrawList(contentId);

        harness.Render(builder);

        Assert.AreEqual(1, harness.Sink.Diagnostics.Count(static d => d.Code.Value == "PS2502"));
        Assert.AreEqual(1L, harness.Context.Layers.CompositedLayers, "The layer itself is within the limit.");
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, harness.Pixel(50, 50), "The skipped sub-list leaves the alpha mask empty.");
        AssertAtRest(harness);
    }
}
