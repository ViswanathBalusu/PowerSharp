// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The cache of math layouts (T19.13.04, FR-MTH-193): a layout is kept per (math item version, size, provider version), an edit of the item,
/// another size or another provider is a different key, and a hit returns the very box that was stored.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-193")]
public sealed class MathLayoutCacheTests
{
    // ---- Fixtures ----

    // An equation attached to a presentation, so that it has a version.
    private static (Presentation Presentation, MathItem Item, MathZone Zone) NewEquation()
    {
        var presentation = new Presentation();
        var hosts = new BodyHostCollection(presentation);
        BodyHost host = hosts.Add(new BodyHost());
        var body = new TextBody();
        host.SetBody(body);
        var zone = new MathZone();
        zone.Add(new MathRun("x"));
        var item = MathItem.FromContent(zone);
        body.Paragraphs[0].InsertItem(0, item);
        return (presentation, item, zone);
    }

    private static MathLayoutBox Box(float width)
    {
        return new MathLayoutBox(width, 1, 1);
    }

    private static MathLayoutCacheKey Key(object item, long itemVersion = 1, float size = 18, long providerVersion = 1, int variant = 0)
    {
        return new MathLayoutCacheKey(item, itemVersion, size, providerVersion, variant);
    }

    // ---- The key ----

    [TestMethod]
    public void Key_SameValues_AreEqualWithTheSameHash()
    {
        object item = new();

        MathLayoutCacheKey a = Key(item, 5, 12.5f, 7, 3);
        MathLayoutCacheKey b = Key(item, 5, 12.5f, 7, 3);

        Assert.IsTrue(a.Equals(b));
        Assert.IsTrue(a == b);
        Assert.IsFalse(a != b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreEqual(5, a.ItemVersion);
        Assert.AreEqual(12.5f, a.FontSizePt);
        Assert.AreEqual(7, a.ProviderVersion);
        Assert.AreEqual(3, a.Variant);
        Assert.AreSame(item, a.Item);
    }

    [TestMethod]
    public void Key_EachPartAlone_MakesADifferentKey()
    {
        object item = new();
        MathLayoutCacheKey baseKey = Key(item);

        Assert.AreNotEqual(baseKey, Key(new object()));
        Assert.AreNotEqual(baseKey, Key(item, itemVersion: 2));
        Assert.AreNotEqual(baseKey, Key(item, size: 18.5f));
        Assert.AreNotEqual(baseKey, Key(item, providerVersion: 2));
        Assert.AreNotEqual(baseKey, Key(item, variant: 1));
        Assert.IsFalse(baseKey.Equals((object?)null));
        Assert.IsFalse(baseKey.Equals("key"));
    }

    [TestMethod]
    public void Key_ItemsAreComparedByReference()
    {
        // Two strings with the same text are different items.
        string first = new('x', 3);
        string second = new('x', 3);

        Assert.AreNotEqual(Key(first), Key(second));
        Assert.AreEqual(Key(first), Key(first));
    }

    [TestMethod]
    public void Key_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MathLayoutCacheKey(null!, 1, 18, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Key(new object(), size: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Key(new object(), size: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Key(new object(), size: float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Key(new object(), size: float.PositiveInfinity));
    }

    [TestMethod]
    public void TryCreate_ItemInAPresentation_UsesThePresentationVersionAndTheProviderVersion()
    {
        (Presentation presentation, MathItem item, _) = NewEquation();

        bool created = MathLayoutCacheKey.TryCreate(item, 20, 42, 9, out MathLayoutCacheKey key);

        Assert.IsTrue(created);
        Assert.AreSame(item, key.Item);
        Assert.AreEqual(presentation.Version, key.ItemVersion);
        Assert.AreEqual(20f, key.FontSizePt);
        Assert.AreEqual(42, key.ProviderVersion);
        Assert.AreEqual(9, key.Variant);
    }

    [TestMethod]
    public void TryCreate_AfterAnEdit_IsADifferentKey()
    {
        (Presentation presentation, MathItem item, MathZone zone) = NewEquation();
        Assert.IsTrue(MathLayoutCacheKey.TryCreate(item, 20, 1, 0, out MathLayoutCacheKey before));
        Assert.IsTrue(MathLayoutCacheKey.TryCreate(item, 20, 1, 0, out MathLayoutCacheKey unchanged));
        long version = presentation.Version;

        zone.Add(new MathRun("y"));

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(MathLayoutCacheKey.TryCreate(item, 20, 1, 0, out MathLayoutCacheKey after));
        Assert.AreEqual(before, unchanged);
        Assert.AreNotEqual(before, after);
        Assert.AreEqual(version + 1, after.ItemVersion);
    }

    [TestMethod]
    public void TryCreate_DetachedItem_HasNoKey()
    {
        var zone = new MathZone();
        zone.Add(new MathRun("x"));
        var item = MathItem.FromContent(zone);

        bool created = MathLayoutCacheKey.TryCreate(item, 20, 1, 0, out MathLayoutCacheKey key);

        Assert.IsFalse(created);
        Assert.AreEqual(default, key);
    }

    [TestMethod]
    public void TryCreate_InvalidArguments_Throw()
    {
        (_, MathItem item, _) = NewEquation();

        Assert.ThrowsExactly<ArgumentNullException>(() => MathLayoutCacheKey.TryCreate(null!, 20, 1, 0, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathLayoutCacheKey.TryCreate(item, 0, 1, 0, out _));
    }

    // ---- The cache ----

    [TestMethod]
    public void GetOrCreate_SameKey_LaysOutOnceAndSharesTheBox()
    {
        var cache = new MathLayoutCache();
        object item = new();
        int calls = 0;
        MathLayoutBox Layout()
        {
            calls++;
            return Box(10);
        }

        MathLayoutBox first = cache.GetOrCreate(Key(item), Layout);
        MathLayoutBox second = cache.GetOrCreate(Key(item), Layout);

        Assert.AreEqual(1, calls);
        Assert.AreSame(first, second);
        Assert.AreEqual(1, cache.Count);
        Assert.AreEqual(1, cache.HitCount);
        Assert.AreEqual(1, cache.MissCount);
    }

    [TestMethod]
    public void GetOrCreate_AnyPartOfTheKeyDiffering_LaysOutAgain()
    {
        var cache = new MathLayoutCache();
        object item = new();
        int calls = 0;
        MathLayoutBox Layout()
        {
            calls++;
            return Box(calls);
        }

        MathLayoutBox baseBox = cache.GetOrCreate(Key(item), Layout);
        MathLayoutBox otherSize = cache.GetOrCreate(Key(item, size: 24), Layout);
        MathLayoutBox otherProvider = cache.GetOrCreate(Key(item, providerVersion: 2), Layout);
        MathLayoutBox otherVariant = cache.GetOrCreate(Key(item, variant: 1), Layout);
        MathLayoutBox otherItem = cache.GetOrCreate(Key(new object()), Layout);

        Assert.AreEqual(5, calls);
        Assert.AreEqual(5, cache.Count);
        Assert.AreEqual(5, new[] { baseBox, otherSize, otherProvider, otherVariant, otherItem }.Distinct().Count());
        Assert.AreSame(baseBox, cache.GetOrCreate(Key(item), Layout));
        Assert.AreSame(otherSize, cache.GetOrCreate(Key(item, size: 24), Layout));
        Assert.AreEqual(5, calls);
    }

    [TestMethod]
    public void GetOrCreate_NewVersionOfAnItem_DropsItsOlderVersions()
    {
        var cache = new MathLayoutCache();
        object item = new();
        object other = new();
        _ = cache.GetOrCreate(Key(item, itemVersion: 1), () => Box(1));
        _ = cache.GetOrCreate(Key(item, itemVersion: 1, size: 30), () => Box(2));
        _ = cache.GetOrCreate(Key(other, itemVersion: 1), () => Box(3));
        Assert.AreEqual(3, cache.Count);

        _ = cache.GetOrCreate(Key(item, itemVersion: 2), () => Box(4));

        // Both layouts of version 1 of the item are gone, the other item keeps its layout.
        Assert.AreEqual(2, cache.Count);
        Assert.IsFalse(cache.TryGet(Key(item, itemVersion: 1), out _));
        Assert.IsFalse(cache.TryGet(Key(item, itemVersion: 1, size: 30), out _));
        Assert.IsTrue(cache.TryGet(Key(other, itemVersion: 1), out MathLayoutBox? kept));
        Assert.AreEqual(3, kept!.Width);
        Assert.IsTrue(cache.TryGet(Key(item, itemVersion: 2), out MathLayoutBox? current));
        Assert.AreEqual(4, current!.Width);
    }

    [TestMethod]
    public void GetOrCreate_OlderVersionThanHeld_IsStoredWithoutDroppingTheNewer()
    {
        var cache = new MathLayoutCache();
        object item = new();
        _ = cache.GetOrCreate(Key(item, itemVersion: 5), () => Box(5));

        _ = cache.GetOrCreate(Key(item, itemVersion: 3), () => Box(3));

        Assert.IsTrue(cache.TryGet(Key(item, itemVersion: 5), out _));
        Assert.IsTrue(cache.TryGet(Key(item, itemVersion: 3), out _));
    }

    [TestMethod]
    public void GetOrCreate_FullCache_DropsTheLeastRecentlyUsed()
    {
        var cache = new MathLayoutCache(3);
        object a = new();
        object b = new();
        object c = new();
        object d = new();
        _ = cache.GetOrCreate(Key(a), () => Box(1));
        _ = cache.GetOrCreate(Key(b), () => Box(2));
        _ = cache.GetOrCreate(Key(c), () => Box(3));

        // Using a makes b the least recently used.
        Assert.IsTrue(cache.TryGet(Key(a), out _));
        _ = cache.GetOrCreate(Key(d), () => Box(4));

        Assert.AreEqual(3, cache.Count);
        Assert.AreEqual(3, cache.Capacity);
        Assert.IsFalse(cache.TryGet(Key(b), out _));
        Assert.IsTrue(cache.TryGet(Key(a), out _));
        Assert.IsTrue(cache.TryGet(Key(c), out _));
        Assert.IsTrue(cache.TryGet(Key(d), out _));
    }

    [TestMethod]
    public void GetOrCreate_CapacityOne_HoldsTheLastLayout()
    {
        var cache = new MathLayoutCache(1);
        object a = new();
        object b = new();

        _ = cache.GetOrCreate(Key(a), () => Box(1));
        _ = cache.GetOrCreate(Key(b), () => Box(2));

        Assert.AreEqual(1, cache.Count);
        Assert.IsFalse(cache.TryGet(Key(a), out _));
        Assert.IsTrue(cache.TryGet(Key(b), out _));
    }

    [TestMethod]
    public void GetOrCreate_LayoutThatThrows_StoresNothing()
    {
        var cache = new MathLayoutCache();
        object item = new();

        Assert.ThrowsExactly<InvalidOperationException>(() => cache.GetOrCreate(Key(item), () => throw new InvalidOperationException("no")));

        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(1, cache.GetOrCreate(Key(item), () => Box(1)).Width);
        Assert.AreEqual(1, cache.Count);
    }

    [TestMethod]
    public void GetOrCreate_LayoutReturningNull_Throws()
    {
        var cache = new MathLayoutCache();

        Assert.ThrowsExactly<InvalidOperationException>(() => cache.GetOrCreate(Key(new object()), () => null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => cache.GetOrCreate(Key(new object()), null!));
        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    public void GetOrCreate_ConcurrentLayoutOfTheSameKey_KeepsTheFirstBox()
    {
        var cache = new MathLayoutCache();
        object item = new();
        MathLayoutBox? inner = null;

        // The layout function of the outer call finishes after another call has stored a box for the same key.
        MathLayoutBox outer = cache.GetOrCreate(Key(item), () =>
        {
            inner = cache.GetOrCreate(Key(item), () => Box(1));
            return Box(2);
        });

        Assert.AreSame(inner, outer);
        Assert.AreEqual(1, outer.Width);
        Assert.AreEqual(1, cache.Count);
    }

    [TestMethod]
    public void Set_ReplacesTheLayoutOfAKey()
    {
        var cache = new MathLayoutCache();
        object item = new();
        _ = cache.GetOrCreate(Key(item), () => Box(1));

        MathLayoutBox replacement = Box(9);
        cache.Set(Key(item), replacement);

        Assert.AreEqual(1, cache.Count);
        Assert.IsTrue(cache.TryGet(Key(item), out MathLayoutBox? found));
        Assert.AreSame(replacement, found);
        Assert.ThrowsExactly<ArgumentNullException>(() => cache.Set(Key(item), null!));
    }

    [TestMethod]
    public void Invalidate_DropsEveryLayoutOfTheItem()
    {
        var cache = new MathLayoutCache();
        object item = new();
        object other = new();
        _ = cache.GetOrCreate(Key(item), () => Box(1));
        _ = cache.GetOrCreate(Key(item, size: 30), () => Box(2));
        _ = cache.GetOrCreate(Key(item, providerVersion: 4), () => Box(3));
        _ = cache.GetOrCreate(Key(other), () => Box(4));

        int dropped = cache.Invalidate(item);

        Assert.AreEqual(3, dropped);
        Assert.AreEqual(1, cache.Count);
        Assert.IsTrue(cache.TryGet(Key(other), out _));
        Assert.AreEqual(0, cache.Invalidate(item));
        Assert.ThrowsExactly<ArgumentNullException>(() => cache.Invalidate(null!));
    }

    [TestMethod]
    public void Clear_DropsEverything()
    {
        var cache = new MathLayoutCache();
        _ = cache.GetOrCreate(Key(new object()), () => Box(1));
        _ = cache.GetOrCreate(Key(new object()), () => Box(2));

        cache.Clear();

        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    public void Constructor_CapacityOutOfRange_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathLayoutCache(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathLayoutCache(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathLayoutCache(MathLayoutCache.MaxCapacity + 1));
        Assert.AreEqual(MathLayoutCache.DefaultCapacity, new MathLayoutCache().Capacity);
        Assert.AreEqual(MathLayoutCache.MaxCapacity, new MathLayoutCache(MathLayoutCache.MaxCapacity).Capacity);
    }

    [TestMethod]
    public void EditedItem_IsLaidOutAgainAndTheStaleLayoutIsDropped()
    {
        (_, MathItem item, MathZone zone) = NewEquation();
        var cache = new MathLayoutCache();
        int calls = 0;
        MathLayoutBox Layout()
        {
            calls++;
            return Box(calls);
        }

        Assert.IsTrue(MathLayoutCacheKey.TryCreate(item, 18, 1, 0, out MathLayoutCacheKey before));
        MathLayoutBox first = cache.GetOrCreate(before, Layout);
        Assert.IsTrue(MathLayoutCacheKey.TryCreate(item, 18, 1, 0, out MathLayoutCacheKey again));
        Assert.AreSame(first, cache.GetOrCreate(again, Layout));

        zone.Add(new MathRun("y"));
        Assert.IsTrue(MathLayoutCacheKey.TryCreate(item, 18, 1, 0, out MathLayoutCacheKey after));
        MathLayoutBox second = cache.GetOrCreate(after, Layout);

        Assert.AreEqual(2, calls);
        Assert.AreNotSame(first, second);
        Assert.AreEqual(1, cache.Count);
        Assert.IsFalse(cache.TryGet(before, out _));
    }

    [TestMethod]
    public void ManyThreads_AskingForTheSameKeys_GetOneBoxPerKey()
    {
        var cache = new MathLayoutCache();
        object[] items = [new object(), new object(), new object(), new object()];
        var results = new MathLayoutBox[8, items.Length];

        Parallel.For(0, 8, thread =>
        {
            for (int i = 0; i < items.Length; i++)
            {
                results[thread, i] = cache.GetOrCreate(Key(items[i]), () => Box(i + 1));
            }
        });

        for (int i = 0; i < items.Length; i++)
        {
            for (int thread = 1; thread < 8; thread++)
            {
                Assert.AreSame(results[0, i], results[thread, i]);
            }

            Assert.AreEqual(i + 1, results[0, i].Width);
        }

        Assert.AreEqual(items.Length, cache.Count);
    }

    // ---- Fixtures: a host for the text body ----

    /// <summary>A node that holds one text body, standing in for a shape.</summary>
    private sealed class BodyHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class BodyHostCollection : ModelCollection<BodyHost>
    {
        public BodyHostCollection(Presentation owner)
            : base(owner)
        {
        }

        public BodyHost Add(BodyHost host)
        {
            AttachLast(host);
            return host;
        }
    }
}
