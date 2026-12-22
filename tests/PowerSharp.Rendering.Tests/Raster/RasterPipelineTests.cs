// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Tests.Raster.Output;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-005")]
[Requirement("FR-RAS-284")]
[Requirement("FR-RAS-305")]
public sealed class RasterPipelineTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private static DisplayList RedOnBlue(float width = 20f)
    {
        return OutputPages.Page(width, 10f, s_blue, (new RectangleF(0f, 0f, 10f, 10f), s_red));
    }

    [TestMethod]
    public void Render_WithoutADocument_GivesStraightPixels()
    {
        using RenderedImage image = new ManagedRasterBackend().Render(RedOnBlue(), new RasterOptions { Scale = 2f });

        Assert.AreEqual((40, 20, 144f), (image.Width, image.Height, image.Dpi));
        Assert.AreEqual((144.0, 144.0), (image.Pixels.DpiX, image.Pixels.DpiY));
        Assert.AreEqual(PixelFormat.Rgba32, image.Pixels.PixelFormat);
        Assert.AreEqual((0L, RasterBackendKind.Managed), (image.PresentationVersion, image.Backend));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, image.Pixels.GetRowSpan(19)[..4].ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, image.Pixels.GetRowSpan(0)[^4..].ToArray());
    }

    [TestMethod]
    public void Stages_RunInOrder()
    {
        PostProcessingStage[] all = PostProcessor.Plan(
            new RasterOptions { Simulation = VisionSimulation.Tritanopia },
            new BackgroundPolicy(null, false, new Rgba32(255, 255, 255, 255)));
        CollectionAssert.AreEqual(new[] { PostProcessingStage.Simulation, PostProcessingStage.Flattening, PostProcessingStage.PixelFormat }, all);
        CollectionAssert.AreEqual(new[] { PostProcessingStage.PixelFormat }, PostProcessor.Plan(new RasterOptions(), new BackgroundPolicy(null, false, null)));
    }

    [TestMethod]
    public void AnotherEngine_GetsTheFilledSurfaceAndTheSamePostProcessing()
    {
        DisplayList page = RedOnBlue();
        foreach (RasterPixelFormat format in Enum.GetValues<RasterPixelFormat>())
        {
            var options = new RasterOptions { Dpi = 72f, PixelFormat = format, Antialias = false };
            var engine = new FakeEngine(static surface =>
            {
                Assert.AreEqual(255, surface.GetRow(0)[2], "The background is there before the engine draws.");
                for (int y = 0; y < 10; y++)
                {
                    for (int x = 0; x < 10; x++)
                    {
                        new byte[] { 255, 0, 0, 255 }.CopyTo(surface.GetRow(y)[(x * 4)..]);
                    }
                }
            });
            using RenderedImage other = RasterPipeline.Render(page, options, engine, RasterBackendOptions.Default, 7, CancellationToken.None);
            using RenderedImage managed = new ManagedRasterBackend().Render(page, options);

            Assert.AreEqual("rent 20x10, draw", string.Join(", ", engine.Calls));
            Assert.IsTrue(engine.Surfaces[0].IsDisposed);
            Assert.IsFalse(engine.Parameters!.Antialias);
            Assert.AreEqual((RasterBackendKind.Native, 7L), (other.Backend, other.PresentationVersion));
            CollectionAssert.AreEqual(OutputPages.Bytes(managed.Pixels), OutputPages.Bytes(other.Pixels), format.ToString());
            Assert.IsTrue(managed.Palette.Span.SequenceEqual(other.Palette.Span));
        }
    }

    [TestMethod]
    public void Document_GivesItsPagesToTheSinkInOrder()
    {
        var widths = new List<int>();
        var backend = new ManagedRasterBackend(new RasterBackendOptions
        {
            PageOptions = new RasterOptions { Dpi = 72f },
            PageSink = image =>
            {
                widths.Add(image.Width);
                image.Dispose();
            },
        });

        BackendRunner.Render(backend, [RedOnBlue(20f), RedOnBlue(30f), RedOnBlue(40f)], null, CancellationToken.None);

        Assert.AreEqual("20, 30, 40", string.Join(", ", widths));
    }

    [TestMethod]
    public void Document_WithoutASink_Throws()
    {
        var backend = new ManagedRasterBackend();
        backend.BeginDocument(DocumentInfo.Default);
        Assert.ThrowsExactly<InvalidOperationException>(() => backend.RenderPage(RedOnBlue(), CancellationToken.None));
    }

    [TestMethod]
    public void Rasterize_GivesThePremultipliedSize_WithoutTheBackgroundColour()
    {
        var rasterizer = new ManagedRasterBackend();
        DisplayList page = OutputPages.Page(20f, 10f, s_blue, (new RectangleF(0f, 0f, 10f, 10f), new ColorF(1f, 0f, 0f, 128f / 255f)));

        using RasterImage image = rasterizer.Rasterize(page, new PixelSize(4, 6), CancellationToken.None);

        Assert.AreEqual((4, 6, PixelFormat.Rgba32Premultiplied), (image.Width, image.Height, image.PixelFormat));
        CollectionAssert.AreEqual(new byte[] { 128, 0, 0, 128, 128, 0, 0, 128, 0, 0, 0, 0, 0, 0, 0, 0 }, image.GetRowSpan(5).ToArray());
    }

    [TestMethod]
    public void Rasterize_AboveALimit_ThrowsInsteadOfShrinking()
    {
        var backend = new ManagedRasterBackend(new RasterBackendOptions { Limits = RasterLimits.Default with { MaxRenderDimension = 8 } });
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => backend.Rasterize(RedOnBlue(), new PixelSize(9, 2), CancellationToken.None));
        Assert.Contains("MaxRenderDimension", exception.Message);
    }

    [TestMethod]
    public void TheMemory_IsReturned_AfterSuccessFailureAndCancellation()
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var options = new RasterBackendOptions { Budget = budget };
        long before = budget.GetCharged(LimitIds.MemoryBudgetBytes);
        new ManagedRasterBackend(options).Render(RedOnBlue()).Dispose();
        Assert.AreEqual(before, budget.GetCharged(LimitIds.MemoryBudgetBytes), "success");

        var failing = new FakeEngine(static _ => throw new InvalidOperationException("engine"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => RasterPipeline.Render(RedOnBlue(), new RasterOptions(), failing, options, 0, CancellationToken.None));
        Assert.IsTrue(failing.Surfaces[0].IsDisposed, "failure");

        using var source = new CancellationTokenSource();
        var cancelling = new FakeEngine(_ => source.Cancel());
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => RasterPipeline.Render(RedOnBlue(), new RasterOptions(), cancelling, options, 0, source.Token));
        Assert.IsTrue(cancelling.Surfaces[0].IsDisposed, "cancellation");
        Assert.AreEqual(before, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void TheManagedEngine_RefusesASurfaceOfAnother()
    {
        using var engine = new ManagedRasterEngine(RasterBackendOptions.Default);
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        _ = Assert.ThrowsExactly<ArgumentException>(() => engine.Draw(RedOnBlue(), new ArraySurface(1, 1), new RasterDrawParameters { Budget = budget }, CancellationToken.None));
    }
}
