// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.Variations;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Tests.Caching;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-414")]
public sealed class FaceOutlineCacheTests
{
    private static FontFace Face()
    {
        return FontFace.Load(VariableFontTestData.Font(vertical: false)).Single();
    }

    [TestMethod]
    public void Lru_EvictsTheLeastRecentlyUsedByBytes()
    {
        var cache = new ByteBoundedLru<string, int>("test", 100);
        cache.Add("a", 1, 40);
        cache.Add("b", 2, 40);
        Assert.IsTrue(cache.TryGet("a", out _), "a becomes the most recent");

        cache.Add("c", 3, 40);

        Assert.IsFalse(cache.TryGet("b", out _));
        Assert.IsTrue(cache.TryGet("a", out int a));
        Assert.IsTrue(cache.TryGet("c", out int c));
        Assert.AreEqual(4, a + c);
        Assert.AreEqual(80, cache.SizeInBytes);
        Assert.AreEqual(3, cache.Hits);
        Assert.AreEqual(1, cache.Misses);
    }

    [TestMethod]
    public void Lru_KeepsTheFirstValue_RefusesTooLargeOnes_BoundsTheCount_AndClears()
    {
        var cache = new ByteBoundedLru<int, string>("test", 100, maxEntries: 2);

        Assert.AreEqual("x", cache.Add(1, "x", 10));
        Assert.AreEqual("x", cache.Add(1, "y", 30));
        Assert.AreEqual(10, cache.SizeInBytes);
        Assert.AreEqual("big", cache.Add(2, "big", 101));
        Assert.AreEqual(1, cache.Count);
        cache.Add(3, "z", 10);
        cache.Add(4, "w", 10);
        Assert.AreEqual(2, cache.Count);
        Assert.IsFalse(cache.TryPeek(1, out _));

        cache.Clear();

        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(0, cache.SizeInBytes);
    }

    [TestMethod]
    public void Lru_StaysWithinItsBoundUnderConcurrentAccess()
    {
        var cache = new ByteBoundedLru<int, int>("test", 500);

        Parallel.For(0, 20_000, i =>
        {
            int key = i % 97;
            if (cache.TryGet(key, out int value))
            {
                Assert.AreEqual(key * 3, value);
            }
            else
            {
                Assert.AreEqual(key * 3, cache.Add(key, key * 3, 10));
            }
        });

        Assert.AreEqual(50, cache.Count);
        Assert.AreEqual(500, cache.SizeInBytes);
        Assert.AreEqual(20_000, cache.Hits + cache.Misses);
    }

    [TestMethod]
    [Requirement("FR-LYT-411")]
    public void Outlines_AreCachedPerFaceInstanceAndGlyph()
    {
        FontFace face = Face();
        GlyphOutline fresh = face.GetOutline(1);
        var cache = new OutlineCache();
        face.OutlineCache = cache;

        GlyphOutline first = face.GetOutline(1);
        GlyphOutline second = face.GetOutline(1);
        GlyphOutline bold = face.GetOutline(1, VariationCoordinates.FromNormalized([16384]));

        Assert.AreSame(first, second);
        Assert.AreEqual(fresh.Path, first.Path);
        Assert.AreNotSame(first, bold);
        Assert.AreEqual(2, cache.Count);
        Assert.AreEqual(1, cache.Hits);
        Assert.AreEqual(2, cache.Misses);
    }

    [TestMethod]
    [Requirement("FR-LYT-411")]
    public void Outlines_OfTheDisplayListReference_AreSharedAndInEmUnits()
    {
        FontFace face = Face();
        face.OutlineCache = new OutlineCache();
        IFontFaceRef reference = face;

        Path first = reference.GetOutline(1);

        Assert.AreSame(first, reference.GetOutline(1));

        // The face has 1000 units per em.
        Assert.AreEqual(PathTransform.Transform(face.ReadOutline(1, default).Path, Matrix3x2.CreateScale(0.001f)), first);
    }

    [TestMethod]
    [Requirement("FR-LYT-411")]
    public void Outlines_ChargeTheArraysAndEvictByBytes()
    {
        FontFace face = Face();
        long one = OutlineCache.SizeOf(face.GetOutline(1).Path);
        Assert.AreEqual(200 + (face.GetOutline(1).Path.VerbCount * sizeof(PathVerb)) + (face.GetOutline(1).Path.PointCount * 8), one);
        var cache = new OutlineCache(one);
        face.OutlineCache = cache;

        GlyphOutline first = face.GetOutline(1);
        _ = face.GetOutline(0);

        Assert.AreEqual(1, cache.Count);
        Assert.IsLessThanOrEqualTo(one, cache.SizeInBytes);
        Assert.AreNotSame(first, face.GetOutline(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-410")]
    [Requirement("FR-LYT-052")]
    public void Provider_SharesItsOutlineCacheWithItsFaces_AndClearCachesEmptiesIt()
    {
        byte[] data = VariableFontTestData.Font(vertical: false);
        using var provider = FontProvider.Create(new FontOptions
        {
            Sources = new FontSources { MemoryFonts = [data], IncludeSystemFonts = false },
        });
        FontFace face = provider.Resolve(new FontRequest("Var Test")).Face!;

        _ = face.GetOutline(1);

        Assert.IsNotNull(face.OutlineCache);
        Assert.AreEqual(1, face.OutlineCache.Count);
        provider.ClearCaches();
        Assert.AreEqual(0, face.OutlineCache.Count);
        Assert.AreEqual(0, provider.Shaping.Count);
    }
}
