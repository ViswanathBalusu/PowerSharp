// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Shaping;

namespace PowerSharp.Text.Tests.Caching;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-412")]
public sealed class ShapingCacheTests
{
    private const string Text = "abcab cxcabc abcab a\u0301b cab cba xbc abcab";

    // Kerning (a, b), (b, c) and (c, a) in the legacy table, so that neighbours change the advances.
    private static FontFace Face()
    {
        return ShapingTestFaces.Build(
            ShapingTestFaces.LatinMap(space: true),
            kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40), (ShapingTestFaces.B, ShapingTestFaces.C, 25), (ShapingTestFaces.C, ShapingTestFaces.A, -10)));
    }

    private static void AreSame(ShapedText expected, ShapedText actual, string what, bool flags = true)
    {
        Assert.AreSame(expected.Face, actual.Face, what);
        Assert.AreEqual(expected.TextStart, actual.TextStart, what);
        Assert.AreEqual(expected.TextLength, actual.TextLength, what);
        CollectionAssert.AreEqual(expected.GlyphIds.ToArray(), actual.GlyphIds.ToArray(), what);
        CollectionAssert.AreEqual(expected.Clusters.ToArray(), actual.Clusters.ToArray(), what);
        CollectionAssert.AreEqual(expected.Positions.ToArray(), actual.Positions.ToArray(), what);
        if (flags)
        {
            CollectionAssert.AreEqual(expected.Flags.ToArray(), actual.Flags.ToArray(), what);
        }
    }

    [TestMethod]
    [DataRow(TextDirection.LeftToRight)]
    [DataRow(TextDirection.RightToLeft)]
    public void Shape_GivesTheSameAsTheShaper_WhereverTheWordStands(TextDirection direction)
    {
        FontFace face = Face();
        ShapingRequest request = ShapingTestFaces.Request(face) with { Direction = direction };
        var cache = new ShapingCache();

        // Every word twice, so that the second round comes from the cache.
        for (int round = 0; round < 2; round++)
        {
            int start = 0;
            foreach (string word in Text.Split(' '))
            {
                AreSame(TextShaper.Shared.Shape(Text, start, word.Length, request), cache.Shape(Text, start, word.Length, request), word + "@" + start);
                start += word.Length + 1;
            }
        }

        // The 8 words of the second round at least are found again.
        Assert.AreEqual(16, cache.Hits + cache.Misses);
        Assert.IsGreaterThanOrEqualTo(8, cache.Hits);
    }

    [TestMethod]
    public void Shape_KeysOnTheFaceFeaturesAndDirection_NotOnTheEmSizeAlone()
    {
        FontFace face = Face();
        ShapingRequest request = ShapingTestFaces.Request(face);
        var cache = new ShapingCache();

        _ = cache.Shape("abc", 0, 3, request);
        _ = cache.Shape("abc", 0, 3, request with { EmSize = 40 });
        Assert.AreEqual(1, cache.Count);

        _ = cache.Shape("abc", 0, 3, request with { Direction = TextDirection.RightToLeft });
        _ = cache.Shape("abc", 0, 3, request with { Features = new FeatureSettings { DisableLigatures = true } });
        ShapedText unkerned = cache.Shape("abc", 0, 3, request with { Features = new FeatureSettings { KerningMinSize = PowerSharp.Primitives.Length.Zero } });
        AreSame(TextShaper.Shared.Shape("abc", 0, 3, request with { Features = new FeatureSettings { KerningMinSize = PowerSharp.Primitives.Length.Zero } }), unkerned, "no kerning");
        _ = cache.Shape("abc", 0, 3, request with { Face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap()) });

        Assert.AreEqual(5, cache.Count);
        cache.Clear();
        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(0, cache.SizeInBytes);
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void ShapeSlice_AtEveryPosition_GivesTheGlyphsOfShapingThePart()
    {
        FontFace face = Face();
        ShapingRequest request = ShapingTestFaces.Request(face);
        var cache = new ShapingCache();
        const string Item = "abcab\u0301cxcabc";

        for (int start = 0; start < Item.Length; start++)
        {
            for (int end = start + 1; end <= Item.Length; end++)
            {
                AreSame(TextShaper.Shared.Shape(Item, start, end - start, request), cache.ShapeSlice(Item, 0, Item.Length, start, end - start, request), start + ".." + end, flags: false);
            }
        }
    }

    [TestMethod]
    public void ShapeSlice_AtASafeBreak_ReusesTheShapedItem()
    {
        FontFace face = Face();
        ShapingRequest request = ShapingTestFaces.Request(face);
        var cache = new ShapingCache();

        // "a x" has no kerning pair, so the break before the space is safe.
        _ = cache.Shape("a xa", 0, 4, request);
        _ = cache.ShapeSlice("a xa", 0, 4, 0, 1, request);

        Assert.AreEqual(1, cache.Count);
        Assert.AreEqual(1, cache.Hits);
    }

    [TestMethod]
    public void Shape_FromManyThreads_GivesOneResult()
    {
        FontFace face = Face();
        ShapingRequest request = ShapingTestFaces.Request(face);
        var cache = new ShapingCache(maxEntries: 4);
        string[] words = ["ab", "bc", "ca", "abc", "cab", "x"];
        ShapedText[] expected = [.. words.Select(w => TextShaper.Shared.Shape(w, 0, w.Length, request))];

        Parallel.For(0, 600, i => AreSame(expected[i % 6], cache.Shape(words[i % 6], 0, words[i % 6].Length, request), words[i % 6]));

        Assert.IsLessThanOrEqualTo(4, cache.Count);
    }
}
