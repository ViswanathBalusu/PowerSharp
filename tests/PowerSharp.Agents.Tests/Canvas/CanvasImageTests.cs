// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>The images of slides that a front end shows.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-160")]
public sealed class CanvasImageTests
{
    private static readonly SlideImageOptions s_box = new(640, 640);

    [TestMethod]
    [Requirement("RR-AGT-003")]
    [DataRow(960, 540, 1000, 1000, 1000)]
    [DataRow(960, 540, 1000, 500, 889)]
    [DataRow(960, 540, 960, 540, 960)]
    [DataRow(960, 540, 1, 1, 1)]
    [DataRow(540, 960, 1000, 1000, 1000)]
    [DataRow(540, 960, 300, 1000, 533)]
    [DataRow(720, 720, 300, 100, 100)]
    [DataRow(960, 540, int.MaxValue, int.MaxValue, 16_384)]
    public void Sizing_FitsTheBox(int slideWidth, int slideHeight, int width, int height, int longEdge)
    {
        var sizing = ImageSizing.Fit(new SlideImageOptions(width, height), new SizeF(slideWidth, slideHeight), 4_000_000);
        Assert.AreEqual(longEdge, sizing.LongEdge);
        Assert.AreEqual(4_000_000L, sizing.MaxPixels);
    }

    [TestMethod]
    [Requirement("RR-AGT-003")]
    public async Task Image_SaysWhatItShows()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        _ = await host.ApplyAsync(TestHost.Ann, id, """{"op":"setSlideHidden","slides":["slide:257"],"hidden":false}""");
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        Assert.AreEqual((640, 360), (image.Width, image.Height));
        Assert.AreEqual(640f / 960, image.Scale, 1e-6f);
        Assert.AreEqual(state.Workspace.Version, image.DeckVersion);
        Assert.AreEqual(state.Slides[0].Rev, image.Rev);
        Assert.IsLessThan(image.DeckVersion, image.Rev, "The change was one of the other slide.");
        Assert.AreEqual(CanvasDeck.Slide(), image.Slide);
        Assert.AreEqual("image/png", image.MediaType);
        using RasterImage pixels = CanvasDeck.Decode(image);
        Assert.AreEqual((640, 360), (pixels.Width, pixels.Height));
    }

    [TestMethod]
    [Requirement("RR-AGT-001")]
    [Requirement("RR-AGT-002")]
    public async Task Image_IsThatOfAnImageExport()
    {
        byte[] deck = CanvasDeck.Create();
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(deck);
        using var presentation = Presentation.Load(deck);
        foreach (Slide slide in presentation.Slides)
        {
            SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, ElementRef.Of(slide), s_box);
            using RenderedImage exported = slide.RenderToImage(new RasterOptions { Width = image.Width, Height = image.Height });
            using RasterImage pixels = CanvasDeck.Decode(image);
            for (int y = 0; y < image.Height; y++)
            {
                Assert.IsTrue(
                    pixels.GetRowSpan(y)[..(4 * image.Width)].SequenceEqual(exported.Pixels.GetRowSpan(y)[..(4 * image.Width)]), $"Slide {slide.Id}, row {y}.");
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    [DataRow(256U, "groups-and-rotation")]
    [DataRow(257U, "hidden-slide")]
    [DataRow(258U, "ellipse-with-outline")]
    public async Task Slide_LooksAsInItsBaseline(uint slide, string name)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        ImageBaseline.Match(await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(slide), new SlideImageOptions(480, 480)), name);
    }

    [TestMethod]
    public async Task HiddenSlide_IsDrawnLikeAnyOther()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(257), s_box);
        using RasterImage pixels = CanvasDeck.Decode(image);
        Assert.AreEqual((10, 20, 30), CanvasDeck.Pixel(pixels, 150, 150));
    }

    [TestMethod]
    public async Task SameSlideAndRev_GiveTheSameBytes()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());

        // A field with the time, seconds and all: with the clock of the host the image would change with every call.
        HitMap map = await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        _ = await host.ApplyAsync(TestHost.Ann, id, $$"""{"op":"insertField","target":"{{map.Entries[^1].Ref}}/text/para:0@0..0","type":"datetime13"}""");
        SlideImage first = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);

        // Neither the time nor a change of another slide makes the image another one.
        clock.Advance(TimeSpan.FromMinutes(5));
        _ = await host.ApplyAsync(TestHost.Ann, id, """{"op":"setSlideHidden","slides":["slide:257"],"hidden":false}""");
        SlideImage[] others = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box).AsTask()));
        foreach (SlideImage other in others)
        {
            Assert.AreEqual(first.Rev, other.Rev);
            Assert.IsTrue(first.Data.Span.SequenceEqual(other.Data.Span));
        }
    }

    [TestMethod]
    public async Task ChangedSlide_HasAnotherRevAndImage()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage before = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        HitMap map = await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        _ = await host.ApplyAsync(TestHost.Ann, id, $$"""{"op":"deleteElement","targets":["{{map.Entries[^1].Ref}}"]}""");
        SlideImage after = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        Assert.AreNotEqual(before.Rev, after.Rev);
        Assert.IsFalse(before.Data.Span.SequenceEqual(after.Data.Span));
    }

    [TestMethod]
    [Requirement("RR-AGT-006")]
    public async Task Jpeg_IsTheSecondFormat()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box with { Format = VisionImageFormat.Jpeg });
        Assert.AreEqual("image/jpeg", image.MediaType);
        Assert.IsTrue(image.Data.Span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]));
    }

    [TestMethod]
    [Requirement("RR-AGT-003")]
    [DataRow(333, 1000)]
    [DataRow(1000, 111)]
    [DataRow(641, 360)]
    [DataRow(1, 1)]
    public async Task Image_StaysInItsBox(int width, int height)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), new SlideImageOptions(width, height));
        Assert.IsLessThanOrEqualTo(width, image.Width);
        Assert.IsLessThanOrEqualTo(height, image.Height);
        Assert.IsTrue(width - image.Width <= 1 || height - image.Height <= 1, "Up to a rounded pixel, it fills the box in one direction.");
    }

    [TestMethod]
    public async Task LargeBox_IsCappedByTheHost()
    {
        await using var host = new AgentHost(TestHost.Options() with { Limits = new AgentHostLimits { MaxCanvasPixels = 10_000 } });
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), new SlideImageOptions(int.MaxValue, int.MaxValue));
        Assert.IsLessThanOrEqualTo(10_000, image.Width * image.Height);
        Assert.AreEqual((133, 75), (image.Width, image.Height));
    }

    [TestMethod]
    public async Task WhatIsNotThere_IsRefused()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        ICanvasService canvas = host.Canvas;
        _ = await TestHost.FailsAsync("PSA4101", async () => await canvas.GetSlideImageAsync(TestHost.Bob, id, CanvasDeck.Slide(), s_box));
        _ = await TestHost.FailsAsync("PSA4101", async () => await canvas.GetHitMapAsync(TestHost.Bob, id, CanvasDeck.Slide(), s_box));
        _ = await TestHost.FailsAsync("PSA4101", async () => await canvas.GetThumbnailAsync(TestHost.Bob, id, CanvasDeck.Slide()));
        foreach (string slide in (string[])["slide:999", "slide:256/shape:2", "deck", "layout:1"])
        {
            AgentHostException missing = await TestHost.FailsAsync(
                "PSA3803", async () => await canvas.GetSlideImageAsync(TestHost.Ann, id, ElementRef.Parse(slide), s_box));
            Assert.AreEqual("/slide", missing.RequestPointer);
        }

        Assert.AreEqual("/width", (await TestHost.FailsAsync(
            "PSA4110", async () => await canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), new SlideImageOptions(0, 10)))).RequestPointer);
        Assert.AreEqual("/height", (await TestHost.FailsAsync(
            "PSA4110", async () => await canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), new SlideImageOptions(10, -1)))).RequestPointer);
        Assert.AreEqual("/format", (await TestHost.FailsAsync(
            "PSA4110", async () => await canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box with { Format = (VisionImageFormat)7 }))).RequestPointer);
        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box, new CancellationToken(canceled: true)));
    }
}
