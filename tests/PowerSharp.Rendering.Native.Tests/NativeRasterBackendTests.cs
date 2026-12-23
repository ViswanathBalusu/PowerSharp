// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Gate;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Native.Tests.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests;

/// <summary>The managed side of the render calls (T26.04.05), against scripted stubs and against the library.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-NAT-094")]
public sealed class NativeRasterBackendTests
{
    // An image tile that is not a picture file.
    private static readonly byte[] s_notAPicture = [1, 2, 3, 4];

    [TestMethod]
    [DataRow(-1, "PS2604", DiagnosticSeverity.Warning)]
    [DataRow(-3, "PS2604", DiagnosticSeverity.Warning)]
    [DataRow(-6, "PS2604", DiagnosticSeverity.Warning)]
    [DataRow(-9, "PS2604", DiagnosticSeverity.Info)]
    [DataRow(-10, "PS2604", DiagnosticSeverity.Warning)]
    [DataRow(-2, "PS2602", DiagnosticSeverity.Warning)]
    public void Draw_FallbackStatusAfterPixelsWereWritten_GivesTheManagedPageAndReports(int status, string code, DiagnosticSeverity severity)
    {
        using var fake = new FakeNativeApi { RenderStatus = (PsStatus)status, LastError = "why", Paints = true };
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = Page();

        byte[] native = Draw(page, fake.Api, sink);

        CollectionAssert.AreEqual(DrawManaged(page), native);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(DiagnosticCode.Parse(code), diagnostic.Code);
        Assert.AreEqual(severity, diagnostic.Severity);
        StringAssert.Contains(diagnostic.Message, "why");
        Assert.AreEqual(status == -2, fake.Api.IsDisabled);
        Assert.AreEqual(1, fake.Destroys);
    }

    [TestMethod]
    [DataRow(-3, false, "PS2604")]
    [DataRow(-4, true, "PS2602")]
    public void Draw_ListIsNotLoaded_GivesTheManagedPage(int status, bool disables, string code)
    {
        using var fake = new FakeNativeApi { LoadStatus = (PsStatus)status };
        var sink = new CollectingDiagnosticsSink();

        CollectionAssert.AreEqual(DrawManaged(Page()), Draw(Page(), fake.Api, sink));

        Assert.AreEqual(0, fake.Renders);
        Assert.AreEqual(disables, fake.Api.IsDisabled);
        Assert.AreEqual(DiagnosticCode.Parse(code), sink.Diagnostics.Single().Code);
    }

    [TestMethod]
    [Requirement("FR-NAT-093")]
    public void Draw_ContextIsNotCreated_ReportsOnceAndDrawsTheThreadManaged()
    {
        using var fake = new FakeNativeApi { CreateStatus = PsStatus.OutOfMemory };
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = Page();
        using ResourceBudget budget = Budget(sink);
        using NativeRasterBackend backend = Backend(fake.Api);

        byte[] first = Draw(page, backend, budget);
        byte[] second = Draw(page, backend, budget);

        CollectionAssert.AreEqual(DrawManaged(page), first);
        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual(1, fake.Creates);
        Assert.AreEqual(DiagnosticCode.Parse("PS2603"), sink.Diagnostics.Single().Code);
    }

    [TestMethod]
    public void Draw_Ok_KeepsThePixelsOfTheCoreAndPassesTheParameters()
    {
        using var fake = new FakeNativeApi { Paints = true };
        var sink = new CollectingDiagnosticsSink();
        using ResourceBudget budget = Budget(sink);
        using NativeRasterBackend backend = Backend(fake.Api);
        using IRasterSurface surface = backend.RentSurface(20, 10, budget);

        backend.Draw(
            Page(),
            surface,
            new RasterDrawParameters
            {
                Budget = budget,
                DeviceTransform = new Matrix3x2(1f, 2f, 3f, 4f, 5f, 6f),
                Antialias = false,
                InterpolationOverride = ImageInterpolation.HighQuality,
                SkipBackgroundArtifacts = true,
            },
            CancellationToken.None);

        Assert.AreEqual(-1, surface.GetRow(9).IndexOfAnyExcept((byte)0x77));
        Assert.IsEmpty(sink.Diagnostics);
        PsRenderParams parameters = fake.PageParameters;
        Assert.AreEqual(2u, parameters.Flags);
        Assert.AreEqual(4u, parameters.InterpolationOverride);
        CollectionAssert.AreEqual(new float[] { 1, 2, 3, 4, 5, 6 }, parameters.ReadDeviceTransform());
    }

    [TestMethod]
    [Requirement("FR-NAT-072")]
    public void Draw_Limit_ThrowsWithTheLimitThatTheCoreNames()
    {
        using var fake = new FakeNativeApi { RenderStatus = PsStatus.Limit, LastError = "max_layer_pixels: requested 9, allowed 4 (layer)" };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Draw(Page(), fake.Api, new CollectingDiagnosticsSink()));

        StringAssert.Contains(exception.Message, "MaxRasterLayerPixels");
        Assert.AreEqual(1, fake.Destroys);
    }

    [TestMethod]
    public void Draw_CancelledDuringTheCall_SetsTheFlagAndThrowsTheTokenOfTheCaller()
    {
        using var source = new CancellationTokenSource();
        using var fake = new FakeNativeApi { RenderStatus = PsStatus.Cancelled, DuringRender = source.Cancel };
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink());
        using NativeRasterBackend backend = Backend(fake.Api);
        using IRasterSurface surface = backend.RentSurface(20, 10, budget);

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(
            () => backend.Draw(Page(), surface, new RasterDrawParameters { Budget = budget }, source.Token));

        Assert.IsTrue(fake.SawCancelFlag);
        Assert.AreEqual(source.Token, exception.CancellationToken);
    }

    [TestMethod]
    public void Draw_PictureCannotBeDecoded_GivesThePlaceholderOfTheManagedRasterizer()
    {
        using var blobs = new BlobStore();
        BlobId blob = blobs.Add(s_notAPicture);
        DisplayList page = PageWithImage(blob);
        RasterBackendOptions options = new() { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, PlaceholderForUndecodable = false }) };
        using var fake = new FakeNativeApi { AsksForImage = true };
        var sink = new CollectingDiagnosticsSink();
        using ResourceBudget budget = Budget(sink);
        using var backend = new NativeRasterBackend(new NativeRasterResources(fake.Api), options, new NativeBackendOptions(NativeMode.Prefer));

        byte[] native = Draw(page, backend, budget);

        Assert.AreEqual(1, fake.Renders);
        CollectionAssert.AreEqual(DrawManaged(page, options), native);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code == DiagnosticCode.Parse("PS2604")));
    }

    [TestMethod]
    public void Draw_NoMaterializer_NeverAsksTheCore()
    {
        using var fake = new FakeNativeApi { Paints = true };
        DisplayList page = PageWithImage(BlobId.Compute(s_notAPicture));

        CollectionAssert.AreEqual(DrawManaged(page), Draw(page, fake.Api, new CollectingDiagnosticsSink()));

        Assert.AreEqual(0, fake.Renders);
    }

    [TestMethod]
    [Requirement("FR-RAS-004")]
    public void Draw_ForeignSurface_Throws()
    {
        using var fake = new FakeNativeApi();
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink());
        using NativeRasterBackend backend = Backend(fake.Api);
        using var other = new ManagedRasterSurface(4, 4, budget);

        Assert.ThrowsExactly<ArgumentException>(() => backend.Draw(Page(), other, new RasterDrawParameters { Budget = budget }, CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-NAT-096")]
    public void RentSurface_UsedBuffer_IsClearAndChargedUntilItIsReturned()
    {
        using var fake = new FakeNativeApi();
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink());
        using NativeRasterBackend backend = Backend(fake.Api);
        IRasterSurface first = backend.RentSurface(17, 3, budget);
        first.GetRow(2).Fill(9);
        Assert.AreEqual(384, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        first.Dispose();
        first.Dispose();
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));

        using IRasterSurface second = backend.RentSurface(17, 3, budget);

        Assert.AreEqual(-1, second.GetRow(2).IndexOfAnyExcept((byte)0));
        Assert.AreEqual(68, second.GetRow(2).Length);
    }

    [TestMethod]
    [Requirement("FR-RAS-265")]
    public void Render_PageAndLayerIslands_PassTheCommandIndexAndFallBackAlike()
    {
        var builder = new DisplayListBuilder(new SizeF(40f, 40f));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        PathId path = builder.AddPath(new PathBuilder().MoveTo(new Vector2(5f, 5f)).LineTo(new Vector2(25f, 5f)).LineTo(new Vector2(25f, 25f)).LineTo(new Vector2(5f, 25f)).Close().ToPath());
        builder.FillPath(path, paint, FillRule.NonZero);
        builder.PushLayer(new LayerParams(0.5f, isolated: true, bounds: new RectangleF(0f, 0f, 30f, 30f)));
        builder.FillPath(path, paint, FillRule.NonZero);
        builder.PopLayer();
        DisplayList page = builder.Build();
        using var fake = new FakeNativeApi { RenderStatus = PsStatus.Unsupported, Paints = true };
        using NativeRasterBackend backend = Backend(fake.Api);
        var bounds = new RectangleF(2f, 2f, 25f, 25f);
        IslandRequest[] requests =
        [
            IslandRequest.ForPage(page, bounds, 100f),
            IslandRequest.ForCommandRange(page, 1, 3, bounds, 100f, IslandBackground.Backdrop),
        ];
        int[] indices = [-1, 1];
        uint[] flags = [0, 1];
        for (int i = 0; i < requests.Length; i++)
        {
            using RasterIsland native = backend.Render(requests[i], CancellationToken.None);
            using RasterIsland managed = new ManagedRasterBackend().Render(requests[i], CancellationToken.None);

            Assert.AreEqual(indices[i], fake.IslandParameters.LayerCommandIndex);
            Assert.AreEqual(flags[i], fake.IslandParameters.Flags);
            Assert.AreEqual(managed.Placement, native.Placement);
            Assert.IsTrue(managed.Image.Pixels.SequenceEqual(native.Image.Pixels));
        }

        // One command is not a layer, and is handed over as a page of its own.
        backend.Render(IslandRequest.ForCommandRange(page, 0, 1, bounds, 100f), CancellationToken.None).Dispose();
        Assert.AreEqual(3, fake.Renders);
        Assert.AreEqual(-1, fake.IslandParameters.LayerCommandIndex);
    }

    [TestMethod]
    [Requirement("FR-NAT-098")]
    [DataRow(NativeMode.Prefer, false, true, true)]
    [DataRow(NativeMode.Auto, false, true, false)]
    [DataRow(NativeMode.Auto, true, true, true)]
    [DataRow(NativeMode.Disabled, true, false, false)]
    public void Factory_ModeAndGate_DecideTheAutomaticChoice(NativeMode mode, bool gated, bool available, bool enabled)
    {
        using var fake = new FakeNativeApi();
        IReadOnlyList<GateEntry> gate = gated ? [new GateEntry("win-x64", 0)] : [];
        var host = new NativeCoreHost(static _ => new NativeLoadResult(1, [], null), () => new NativeNegotiation(PsStatus.Ok, Api: fake.Api), gate, "win-x64");
        var factory = new NativeRasterBackendFactory(host, new NativeBackendOptions(mode));

        Assert.AreEqual(available, factory.IsAvailable);
        Assert.AreEqual(enabled, factory.IsEnabledForCurrentPlatform);
        Assert.AreEqual(available, factory.UnavailableReason is null);
        if (available)
        {
            using IRasterEngine engine = factory.CreateEngine(RasterBackendOptions.Default);
            Assert.AreEqual(RasterBackendKind.Native, engine.Kind);
            fake.Api.Disable();
            Assert.IsFalse(factory.IsAvailable);
            Assert.IsFalse(factory.IsEnabledForCurrentPlatform);
            Assert.IsNotNull(factory.UnavailableReason);
        }
        else
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => factory.CreateEngine(RasterBackendOptions.Default));
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-098")]
    public void CreateFactory_InvalidOptions_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NativeRenderCore.CreateFactory(new NativeBackendOptions(MaxThreads: 0)));
        Assert.IsFalse(NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Disabled)).IsAvailable);
    }

    /// <summary>Every scene of S03.12 with the library: the same bytes, whether the core drew the page or handed it back.</summary>
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Draw_EveryConformanceSceneWithTheLibrary_GivesTheManagedBytes()
    {
        IRasterBackendFactory factory = NativeBuild.FactoryOrInconclusive();
        List<string> different = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            ConformanceScene scene = ConformanceScenes.Load(info.Name);
            RasterParityOptions options = new()
            {
                Raster = new RasterOptions { Dpi = 72, Background = RasterBackground.Page, PixelFormat = RasterPixelFormat.Rgba32 },
            };
            using RasterParityResult result = RasterParityRenderer.RenderBoth(scene.List, options, factory);
            for (int y = 0; y < result.ManagedSurface.Height; y++)
            {
                if (!result.ManagedSurface.GetRowSpan(y).SequenceEqual(result.NativeSurface!.GetRowSpan(y)))
                {
                    different.Add($"{info.Name} row {y}");
                    break;
                }
            }
        }

        Assert.IsEmpty(different, string.Join(Environment.NewLine, different));
    }

    private static NativeRasterBackend Backend(INativeRenderApi api)
    {
        return new NativeRasterBackend(new NativeRasterResources(api), RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer));
    }

    private static ResourceBudget Budget(IDiagnosticsSink sink)
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);
    }

    private static byte[] Draw(DisplayList page, INativeRenderApi api, IDiagnosticsSink sink)
    {
        using ResourceBudget budget = Budget(sink);
        using NativeRasterBackend backend = Backend(api);
        return Draw(page, backend, budget);
    }

    private static byte[] DrawManaged(DisplayList page, RasterBackendOptions? options = null)
    {
        using ResourceBudget budget = Budget(DiagnosticsSinks.Null);
        using var engine = new ManagedRasterEngine(options ?? RasterBackendOptions.Default);
        return Draw(page, engine, budget);
    }

    // Over a surface whose rows differ, so that a wrong start of the fallback shows.
    private static byte[] Draw(DisplayList page, IRasterEngine engine, ResourceBudget budget)
    {
        using IRasterSurface surface = engine.RentSurface(50, 50, budget);
        for (int y = 0; y < surface.Height; y++)
        {
            surface.GetRow(y).Fill((byte)(255 - y));
        }

        engine.Draw(page, surface, new RasterDrawParameters { Budget = budget }, CancellationToken.None);
        byte[] pixels = new byte[50 * 50 * 4];
        for (int y = 0; y < surface.Height; y++)
        {
            surface.GetRow(y).CopyTo(pixels.AsSpan(y * 200));
        }

        return pixels;
    }

    private static DisplayList Page()
    {
        var builder = new DisplayListBuilder(new SizeF(50f, 50f));
        builder.FillPath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(5f, 5f)).LineTo(new Vector2(44f, 12f)).LineTo(new Vector2(20f, 45f)).Close().ToPath()),
            builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0.5f))),
            FillRule.NonZero);
        return builder.Build();
    }

    private static DisplayList PageWithImage(BlobId blob)
    {
        var builder = new DisplayListBuilder(new SizeF(50f, 50f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(blob, ImageFormat.Png, new Size2I(8, 8), 96f, 96f));
        builder.DrawImage(image, Matrix3x2.CreateScale(30f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
        return builder.Build();
    }
}
