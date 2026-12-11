// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

// The contract types of T03.08.04: the request that names what to rasterize, the island that comes back and the renderer interface
// (FR-DLS-074).
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-074")]
public sealed class RasterIslandTests
{
    private static ResourceBudget CreateBudget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    private static MaterializedImage Image(ResourceBudget budget, int width, int height)
    {
        int stride = 4 * width;
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(stride * height);
        buffer.Span.Clear();
        return new MaterializedImage(buffer, new Size2I(width, height), stride);
    }

    // A page with a layer (PushLayer, FillPath, PopLayer) at commands 1 to 3 after a first fill, and one sub-list of two fills.
    private static (DisplayList Page, SubListId SubList) PageWithLayerAndSubList()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 2, "Slide 3"), new PowerSharp.Primitives.Colors.ColorF(1f, 1f, 1f, 1f));
        PathId path = builder.AddPath(BuilderFixtures.Square);
        PaintId paint = builder.AddPaint(BuilderFixtures.Red);
        builder.FillPath(path, paint);
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(path, paint);
        builder.PopLayer();

        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(path, paint);
        sub.FillPath(path, paint);
        SubListId id = sub.EndSubList();
        return (builder.Build(), id);
    }

    // ------------------------------------------------------------------ IslandRequest

    [TestMethod]
    public void ForCommandRange_NamesTheSliceOfThePageCommands()
    {
        (DisplayList page, _) = PageWithLayerAndSubList();
        var bounds = new RectangleF(0f, 0f, 8f, 8f);

        var request = IslandRequest.ForCommandRange(page, 1, 3, bounds, 300f, IslandBackground.Backdrop);

        Assert.AreSame(page, request.Page);
        Assert.IsNull(request.SubListId);
        Assert.AreEqual(1, request.FirstCommand);
        Assert.AreEqual(3, request.CommandCount);
        Assert.AreEqual(bounds, request.Bounds);
        Assert.AreEqual(300f, request.Dpi);
        Assert.AreEqual(IslandBackground.Backdrop, request.Background);
        Assert.AreEqual(3, request.Commands.Length);
        Assert.AreEqual(Opcode.PushLayer, request.Commands[0].Opcode);
        Assert.AreEqual(Opcode.PopLayer, request.Commands[2].Opcode);
        Assert.IsTrue(request.Commands.SequenceEqual(page.Commands.Slice(1, 3)));
        Assert.AreSame(page.Payloads, request.Payloads);
    }

    [TestMethod]
    public void ForCommandRange_DefaultsToATransparentBackground()
    {
        (DisplayList page, _) = PageWithLayerAndSubList();

        var request = IslandRequest.ForCommandRange(page, 0, 1, new RectangleF(0f, 0f, 8f, 8f), 72f);

        Assert.AreEqual(IslandBackground.Transparent, request.Background);
    }

    [TestMethod]
    public void ForCommandRange_AcceptsAnEmptyRangeAndTheWholePage()
    {
        (DisplayList page, _) = PageWithLayerAndSubList();
        var bounds = new RectangleF(0f, 0f, 8f, 8f);

        Assert.AreEqual(0, IslandRequest.ForCommandRange(page, page.CommandCount, 0, bounds, 72f).Commands.Length);
        Assert.AreEqual(page.CommandCount, IslandRequest.ForCommandRange(page, 0, page.CommandCount, bounds, 72f).Commands.Length);
    }

    [TestMethod]
    [DataRow(-1, 1)]
    [DataRow(0, -1)]
    [DataRow(0, 5)]
    [DataRow(4, 1)]
    [DataRow(5, 0)]
    [DataRow(int.MaxValue, 2)]
    public void ForCommandRange_RejectsARangeOutsideTheCommands(int first, int count)
    {
        (DisplayList page, _) = PageWithLayerAndSubList();
        Assert.AreEqual(4, page.CommandCount);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, first, count, new RectangleF(0f, 0f, 8f, 8f), 72f));
    }

    [TestMethod]
    public void ForSubList_NamesAllCommandsOfTheSubListAndItsPayloads()
    {
        (DisplayList page, SubListId id) = PageWithLayerAndSubList();

        var request = IslandRequest.ForSubList(page, id, new RectangleF(0f, 0f, 8f, 8f), 150f);

        SubList sub = page.Resources[id];
        Assert.AreSame(page, request.Page);
        Assert.AreEqual(id, request.SubListId);
        Assert.AreEqual(0, request.FirstCommand);
        Assert.AreEqual(2, request.CommandCount);
        Assert.IsTrue(request.Commands.SequenceEqual(sub.Commands));
        Assert.AreSame(sub.Payloads, request.Payloads);
    }

    [TestMethod]
    public void ForSubList_RejectsAnIdThatIsNotInThePage()
    {
        (DisplayList page, _) = PageWithLayerAndSubList();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForSubList(page, new SubListId(5), new RectangleF(0f, 0f, 8f, 8f), 72f));
    }

    [TestMethod]
    public void ForPage_NamesEveryCommandWithThePageBackground()
    {
        (DisplayList page, _) = PageWithLayerAndSubList();

        var request = IslandRequest.ForPage(page, new RectangleF(0f, 0f, 960f, 540f), 96f);

        Assert.AreEqual(0, request.FirstCommand);
        Assert.AreEqual(page.CommandCount, request.CommandCount);
        Assert.AreEqual(IslandBackground.PageBackground, request.Background);
        Assert.IsNull(request.SubListId);
    }

    [TestMethod]
    public void Request_RejectsBoundsThatAreEmptyOrNotFiniteAndAnInvalidResolutionOrBackground()
    {
        (DisplayList page, _) = PageWithLayerAndSubList();
        var good = new RectangleF(0f, 0f, 8f, 8f);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, new RectangleF(0f, 0f, 0f, 8f), 72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, new RectangleF(0f, float.NaN, 8f, 8f), 72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, good, 0f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, good, float.NaN));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, good, 72f, (IslandBackground)9));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => IslandRequest.ForCommandRange(null!, 0, 1, good, 72f));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => IslandRequest.ForSubList(null!, new SubListId(0), good, 72f));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => IslandRequest.ForPage(null!, good, 72f));
    }

    [TestMethod]
    public void Request_ToStringUsesTheInvariantCulture()
    {
        (DisplayList page, SubListId id) = PageWithLayerAndSubList();

        string range = IslandRequest.ForCommandRange(page, 1, 3, new RectangleF(10.5f, 20f, 100f, 50f), 300f, IslandBackground.Backdrop).ToString();
        string sub = IslandRequest.ForSubList(page, id, new RectangleF(0f, 0f, 8f, 8f), 72f).ToString();

        Assert.AreEqual("IslandRequest commands 1..4 of Slide 2 \"Slide 3\", bounds (10.5, 20, 100, 50) pt at 300 dpi, Backdrop", range);
        StringAssert.StartsWith(sub, "IslandRequest sub-list 0 0..2 of ");
    }

    // ------------------------------------------------------------------ RasterIsland

    [TestMethod]
    public void RasterIsland_HoldsTheImageThePlacementAndTheResolution()
    {
        using ResourceBudget budget = CreateBudget();
        MaterializedImage image = Image(budget, 300, 150);
        var placement = new RectangleF(72f, 36f, 72f, 36f);

        using var island = new RasterIsland(image, placement, 300f);

        Assert.AreSame(image, island.Image);
        Assert.AreEqual(placement, island.Placement);
        Assert.AreEqual(300f, island.Dpi);
        Assert.AreEqual(new Size2I(300, 150), island.PixelSize);
        Assert.IsFalse(island.IsDisposed);
        Assert.AreEqual("RasterIsland 300 x 150 px at 300 dpi, placement (72, 36, 72, 36) pt", island.ToString());
    }

    [TestMethod]
    public void RasterIsland_AcceptsAGridPlacementThatFloatArithmeticMakesInexact()
    {
        // 0.24 pt is one pixel at 300 DPI and is not a float; four pixels from pixel 125 are (30, 30, 0.96, 0.96) up to rounding.
        using ResourceBudget budget = CreateBudget();
        MaterializedImage image = Image(budget, 4, 4);

        using var island = new RasterIsland(image, new RectangleF(125f * 72f / 300f, 125f * 72f / 300f, 4f * 72f / 300f, 4f * 72f / 300f), 300f);

        Assert.AreEqual(new Size2I(4, 4), island.PixelSize);
    }

    [TestMethod]
    public void RasterIsland_DisposeReturnsThePixelsAndIsIdempotent()
    {
        using ResourceBudget budget = CreateBudget();
        MaterializedImage image = Image(budget, 8, 8);
        var island = new RasterIsland(image, new RectangleF(0f, 0f, 8f, 8f), 72f);

        island.Dispose();
        island.Dispose();

        Assert.IsTrue(island.IsDisposed);
        Assert.IsTrue(image.IsDisposed);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => island.Image.Pixels.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void RasterIsland_RejectsAPlacementThatIsNotOnTheGridOrNotAsLargeAsTheImage()
    {
        using ResourceBudget budget = CreateBudget();
        using MaterializedImage image = Image(budget, 300, 150);

        // A quarter pixel off the grid at 300 DPI (one pixel is 0.24 pt).
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(0.06f, 0f, 72f, 36f), 300f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(0f, 0.06f, 72f, 36f), 300f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(0f, 0f, 73f, 36f), 300f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(0f, 0f, 72f, 37f), 300f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(0f, 0f, 72f, 36f), 150f));
    }

    [TestMethod]
    public void RasterIsland_RejectsInvalidArguments()
    {
        using ResourceBudget budget = CreateBudget();
        using MaterializedImage image = Image(budget, 4, 4);
        var placement = new RectangleF(0f, 0f, 4f, 4f);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new RasterIsland(null!, placement, 72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, placement, 0f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, placement, float.NaN));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(0f, 0f, 0f, 4f), 72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIsland(image, new RectangleF(float.NaN, 0f, 4f, 4f), 72f));
    }

    [TestMethod]
    public void RasterIsland_RejectsADisposedImage()
    {
        using ResourceBudget budget = CreateBudget();
        MaterializedImage image = Image(budget, 4, 4);
        image.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => new RasterIsland(image, new RectangleF(0f, 0f, 4f, 4f), 72f));
    }

    [TestMethod]
    public void RasterIsland_PlacementOfAnIslandOfResolutionChooseMatchesItsPixelSize()
    {
        // The pieces fit together: the pixel size that IslandResolution chooses for grid-snapped bounds is the size of the island the
        // renderer returns for the snapped placement.
        using ResourceBudget budget = CreateBudget();
        var bounds = new RectangleF(10.1f, 20.3f, 50f, 50f);
        var resolution = IslandResolution.Choose(bounds, 300f, 67_108_864);
        double pixel = 72.0 / 300.0;
        double left = Math.Floor(bounds.Left * 300.0 / 72.0) * pixel;
        double top = Math.Floor(bounds.Top * 300.0 / 72.0) * pixel;
        var placement = new RectangleF((float)left, (float)top, (float)(resolution.PixelSize.Width * pixel), (float)(resolution.PixelSize.Height * pixel));

        using var island = new RasterIsland(Image(budget, resolution.PixelSize.Width, resolution.PixelSize.Height), placement, resolution.Dpi);

        Assert.IsTrue(island.Placement.Contains(bounds));
    }

    // ------------------------------------------------------------------ IRasterIslandRenderer

    [TestMethod]
    public void Renderer_ReceivesTheRequestAndTheTokenAndReturnsTheIsland()
    {
        using ResourceBudget budget = CreateBudget();
        (DisplayList page, _) = PageWithLayerAndSubList();
        var request = IslandRequest.ForCommandRange(page, 1, 3, new RectangleF(0f, 0f, 8f, 8f), 72f);
        using var source = new CancellationTokenSource();
        var renderer = new FixedRenderer(budget);

        using RasterIsland island = ((IRasterIslandRenderer)renderer).Render(request, source.Token);

        Assert.AreSame(request, renderer.Request);
        Assert.AreEqual(source.Token, renderer.Token);
        Assert.AreEqual(new Size2I(8, 8), island.PixelSize);
    }

    private sealed class FixedRenderer(ResourceBudget budget) : IRasterIslandRenderer
    {
        public IslandRequest? Request { get; private set; }

        public CancellationToken Token { get; private set; }

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            Request = request;
            Token = ct;
            return new RasterIsland(Image(budget, 8, 8), new RectangleF(0f, 0f, 8f, 8f), 72f);
        }
    }
}
