// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Caching;

/// <summary>Raster outputs and pictures for vision models with a cache (T40.34.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CachingRendererTests
{
    [TestMethod]
    [Requirement("FR-ENH-342")]
    [DataRow(RasterFormat.Png, RasterPixelFormat.Rgba32)]
    [DataRow(RasterFormat.Jpeg, RasterPixelFormat.Rgb24)]
    [DataRow(RasterFormat.Png, RasterPixelFormat.Indexed8)]
    [DataRow(RasterFormat.Png, RasterPixelFormat.Indexed1)]
    public void AHit_GivesTheBytesOfAFreshRender(RasterFormat format, RasterPixelFormat pixels)
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        _ = CacheScene.AddText(scene, 0, "Cached");
        var store = new MemoryRenderCacheStore();
        var raster = new RasterOptions { Width = 240, Format = format, PixelFormat = pixels };
        byte[] fresh = CacheScene.Png(scene, store: null, raster: raster);

        byte[] miss = CacheScene.Png(scene, store, raster: raster);
        byte[] hit = CacheScene.Png(scene, store, raster: raster);

        CollectionAssert.AreEqual(fresh, miss);
        CollectionAssert.AreEqual(fresh, hit);
        Assert.AreEqual((1L, 1L, 1L), (store.Hits, store.Misses, CacheScene.Reuses(scene)));
    }

    [TestMethod]
    [Requirement("FR-ENH-340")]
    public void TheSlideRenderingMethod_UsesTheStoreOfTheOptions()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        Slide slide = scene.Presentation.Slides[0];
        var store = new MemoryRenderCacheStore();
        var render = new RenderOptions { Cache = store };

        using RenderedImage first = slide.RenderToImage(CacheScene.Small, render);
        using RenderedImage second = slide.RenderToImage(CacheScene.Small, render);
        using RenderedImage without = slide.RenderToImage(CacheScene.Small);

        CollectionAssert.AreEqual(without.Encode().ToArray(), first.Encode().ToArray());
        CollectionAssert.AreEqual(without.Encode().ToArray(), second.Encode().ToArray());
        Assert.AreEqual((1L, 1L, 1), (store.Hits, store.Misses, store.Count));
        Assert.AreEqual((without.Width, without.Height, without.Dpi, without.PresentationVersion, without.Backend),
            (second.Width, second.Height, second.Dpi, second.PresentationVersion, second.Backend));
    }

    [TestMethod]
    public void WithoutAStore_OrWithAMaterializerOfTheCaller_NothingIsStored()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        var store = new MemoryRenderCacheStore();
        var raster = new RasterOptions
        {
            Width = 240,
            BackendOptions = new RasterBackendOptions { Diagnostics = scene.Sink },
        };

        using RenderedImage image = scene.Presentation.Slides[0].RenderToImage(raster, new RenderOptions { Cache = store });

        Assert.AreEqual((0, 0L), (store.Count, store.Misses));
        Assert.IsNull(new RenderOptions().Cache);
    }

    [TestMethod]
    public void ADamagedOrForeignValue_IsAMiss()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        byte[] fresh = CacheScene.Png(scene, store: null);
        foreach (Func<byte[], byte[]> damage in new Func<byte[], byte[]>[]
        {
            static value => value[..(value.Length / 2)],
            static value => value[..10],
            static value => [.. value[..4], (byte)(value[4] ^ 1), .. value[5..]],
            static value => [.. value[..20], 0xFF, 0xFF, 0xFF, 0x7F, .. value[24..]],
            static value => [.. value[..^8], 1, 2, 3, 4, 5, 6, 7, 8],
        })
        {
            var store = new DamagingStore(damage);
            _ = CacheScene.Png(scene, store);

            CollectionAssert.AreEqual(fresh, CacheScene.Png(scene, store));
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-342")]
    public void AVisionImage_ComesFromTheStoreWithItsMarks()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(2);
        _ = CacheScene.AddText(scene, 0, "Marked");
        var store = new MemoryRenderCacheStore();
        var cached = new VisionRenderOptions { Render = new RenderOptions { Cache = store } };
        VisionImage fresh = Vision(scene, new VisionRenderOptions());

        VisionImage miss = Vision(scene, cached);
        VisionImage hit = Vision(scene, cached);

        CollectionAssert.AreEqual(fresh.Data.ToArray(), miss.Data.ToArray());
        CollectionAssert.AreEqual(fresh.Data.ToArray(), hit.Data.ToArray());
        CollectionAssert.AreEqual(fresh.Marks.Entries.ToArray(), hit.Marks.Entries.ToArray());
        Assert.HasCount(2, hit.Marks.Entries);
        Assert.AreEqual((fresh.Width, fresh.Height, fresh.Scale, fresh.Region, fresh.DeckVersion, fresh.Slide, fresh.MediaType),
            (hit.Width, hit.Height, hit.Scale, hit.Region, hit.DeckVersion, hit.Slide, hit.MediaType));
        Assert.AreEqual((1L, 1L, 1L), (store.Hits, store.Misses, CacheScene.Reuses(scene)));

        // Other marks are another picture.
        VisionImage plain = Vision(scene, cached with { Marks = false });
        CollectionAssert.AreNotEqual(hit.Data.ToArray(), plain.Data.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ENH-342")]
    public void AContactSheet_ComesFromTheStore()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(3);
        var store = new MemoryRenderCacheStore();
        var cached = new ContactSheetOptions { Render = new RenderOptions { Cache = store } };
        ContactSheet fresh = Sheet(scene, new ContactSheetOptions());

        ContactSheet miss = Sheet(scene, cached);
        ContactSheet hit = Sheet(scene, cached);

        CollectionAssert.AreEqual(fresh.Image.Data.ToArray(), miss.Image.Data.ToArray());
        CollectionAssert.AreEqual(fresh.Image.Data.ToArray(), hit.Image.Data.ToArray());
        CollectionAssert.AreEqual(fresh.Cells.ToArray(), hit.Cells.ToArray());
        Assert.AreEqual((1L, 1L, 3L), (store.Hits, store.Misses, CacheScene.Reuses(scene)));

        scene.Presentation.Slides[2].Shapes.Shapes.Clear();
        ContactSheet changed = Sheet(scene, cached);

        CollectionAssert.AreEqual(Sheet(scene, new ContactSheetOptions()).Image.Data.ToArray(), changed.Image.Data.ToArray());
        CollectionAssert.AreNotEqual(hit.Image.Data.ToArray(), changed.Image.Data.ToArray());
    }

    private static VisionImage Vision(TestSceneEnvironment scene, VisionRenderOptions options)
    {
        options = options with { Render = options.Render with { Time = scene.Clock } };
        return VisionRenderer.Render(scene.Presentation.Slides[0], options, scene.Fonts, CancellationToken.None);
    }

    private static ContactSheet Sheet(TestSceneEnvironment scene, ContactSheetOptions options)
    {
        options = options with { Render = options.Render with { Time = scene.Clock } };
        return ContactSheetRenderer.Render(scene.Presentation, options, scene.Fonts, CancellationToken.None);
    }

    // Returns what was stored, damaged.
    private sealed class DamagingStore(Func<byte[], byte[]> damage) : IRenderCacheStore
    {
        private readonly Dictionary<RenderCacheKey, byte[]> _values = [];

        public ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken)
        {
            ReadOnlyMemory<byte>? value = null;
            if (_values.TryGetValue(key, out byte[]? stored))
            {
                value = damage(stored);
            }

            return ValueTask.FromResult(value);
        }

        public ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
        {
            _values[key] = value.ToArray();
            return ValueTask.CompletedTask;
        }
    }
}
