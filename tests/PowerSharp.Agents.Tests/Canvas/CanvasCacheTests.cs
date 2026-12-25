// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>The canvas with the render cache of the host.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-162")]
public sealed class CanvasCacheTests
{
    private static readonly SlideImageOptions s_box = new(640, 640);

    [TestMethod]
    public async Task Image_OfAnUnchangedSlide_ComesFromTheCache()
    {
        var store = new MemoryRenderCacheStore();
        await using var host = new AgentHost(TestHost.Options() with { RenderCache = store });
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage drawn = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        Assert.AreEqual((0L, 1), (store.Hits, store.Count));
        SlideImage kept = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        Assert.AreEqual((1L, 1), (store.Hits, store.Count));
        Assert.IsTrue(kept.Data.Span.SequenceEqual(drawn.Data.Span));
        Assert.AreEqual(drawn with { Data = default }, kept with { Data = default });

        // Another workspace with the same slide has the same picture.
        string other = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        _ = await host.Canvas.GetSlideImageAsync(TestHost.Ann, other, CanvasDeck.Slide(), s_box);
        Assert.AreEqual((2L, 1), (store.Hits, store.Count));
    }

    [TestMethod]
    public async Task Image_AfterAChangeOfThatSlide_IsDrawnAgain()
    {
        var store = new MemoryRenderCacheStore();
        await using var host = new AgentHost(TestHost.Options() with { RenderCache = store });
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        SlideImage first = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        SlideImage third = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(258), s_box);
        HitMap map = await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(258), s_box);
        string shape = map.Entries[^1].Ref.ToString();
        _ = await host.ApplyAsync(TestHost.Ann, id, $$"""{"op":"deleteElement","targets":["{{shape}}"]}""");

        long hits = store.Hits;
        SlideImage changed = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(258), s_box);
        Assert.AreEqual(hits, store.Hits);
        Assert.IsFalse(changed.Data.Span.SequenceEqual(third.Data.Span));
        Assert.IsGreaterThan(third.Rev, changed.Rev);
        SlideImage same = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        Assert.AreEqual(hits + 1, store.Hits);
        Assert.IsTrue(same.Data.Span.SequenceEqual(first.Data.Span));
        Assert.AreEqual(changed.DeckVersion, same.DeckVersion);
    }

    [TestMethod]
    [Requirement("FR-AGT-160")]
    public async Task Bytes_AreTheSameWithAndWithoutTheCache()
    {
        await using var plain = new AgentHost(TestHost.Options());
        await using var cached = new AgentHost(TestHost.Options() with { RenderCache = new MemoryRenderCacheStore() });
        string fromPlain = await plain.CreateWorkspaceAsync(CanvasDeck.Create());
        string fromCached = await cached.CreateWorkspaceAsync(CanvasDeck.Create());
        foreach (VisionImageFormat format in (VisionImageFormat[])[VisionImageFormat.Png, VisionImageFormat.Jpeg])
        {
            foreach (uint slide in (uint[])[256, 257, 258, 256])
            {
                SlideImage expected = await plain.Canvas.GetThumbnailAsync(TestHost.Ann, fromPlain, CanvasDeck.Slide(slide), format: format);
                SlideImage drawn = await cached.Canvas.GetThumbnailAsync(TestHost.Ann, fromCached, CanvasDeck.Slide(slide), format: format);
                SlideImage kept = await cached.Canvas.GetThumbnailAsync(TestHost.Ann, fromCached, CanvasDeck.Slide(slide), format: format);
                Assert.IsTrue(drawn.Data.Span.SequenceEqual(expected.Data.Span));
                Assert.IsTrue(kept.Data.Span.SequenceEqual(expected.Data.Span));
            }
        }
    }

    [TestMethod]
    public async Task StoreThatFails_CountsAsAnEmptyOne()
    {
        await using var plain = new AgentHost(TestHost.Options());
        await using var failing = new AgentHost(TestHost.Options() with { RenderCache = new FailingStore() });
        SlideImage expected = await plain.Canvas.GetSlideImageAsync(TestHost.Ann, await plain.CreateWorkspaceAsync(CanvasDeck.Create()), CanvasDeck.Slide(), s_box);
        SlideImage image = await failing.Canvas.GetSlideImageAsync(TestHost.Ann, await failing.CreateWorkspaceAsync(CanvasDeck.Create()), CanvasDeck.Slide(), s_box);
        Assert.IsTrue(image.Data.Span.SequenceEqual(expected.Data.Span));
    }

    private sealed class FailingStore : IRenderCacheStore
    {
        public ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken)
        {
            throw new IOException("The store cannot be reached.");
        }

        public ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
        {
            return ValueTask.FromException(new IOException("The store cannot be reached."));
        }
    }
}
