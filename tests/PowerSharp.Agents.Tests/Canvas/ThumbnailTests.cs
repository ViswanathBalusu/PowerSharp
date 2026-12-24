// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>Thumbnails are slide images of a small size.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-162")]
public sealed class ThumbnailTests
{
    [TestMethod]
    public async Task Thumbnail_IsTheSlideImageOfThatSize()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage small = await host.Canvas.GetThumbnailAsync(TestHost.Ann, id, CanvasDeck.Slide());
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), new SlideImageOptions(320, 320));
        Assert.AreEqual((320, 180), (small.Width, small.Height));
        Assert.IsTrue(small.Data.Span.SequenceEqual(image.Data.Span));
        Assert.AreEqual(image with { Data = default }, small with { Data = default });
        SlideImage jpeg = await host.Canvas.GetThumbnailAsync(TestHost.Ann, id, CanvasDeck.Slide(), longEdge: 96, VisionImageFormat.Jpeg);
        Assert.AreEqual((96, 54, "image/jpeg"), (jpeg.Width, jpeg.Height, jpeg.MediaType));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Canvas.GetThumbnailAsync(TestHost.Ann, id, CanvasDeck.Slide(), longEdge: 0));
    }
}
