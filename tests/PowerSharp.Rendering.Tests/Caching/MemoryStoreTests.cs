// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Metrics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Caching;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Caching;

/// <summary>The store of rendered pictures in memory (T40.34.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MemoryStoreTests
{
    [TestMethod]
    [Requirement("FR-ENH-409")]
    public async Task TheEntryUsedLongestAgo_GoesFirst()
    {
        var store = new MemoryRenderCacheStore(30);
        await Set(store, 1, 10);
        await Set(store, 2, 10);
        await Set(store, 3, 10);

        // Entry 1 is used, so entry 2 is now the oldest.
        Assert.IsNotNull(await Get(store, 1));
        await Set(store, 4, 10);

        Assert.IsNull(await Get(store, 2));
        Assert.IsNotNull(await Get(store, 1));
        Assert.IsNotNull(await Get(store, 3));
        Assert.IsNotNull(await Get(store, 4));
        Assert.AreEqual((3, 30L), (store.Count, store.SizeInBytes));
        Assert.AreEqual((4L, 1L), (store.Hits, store.Misses));
    }

    [TestMethod]
    [Requirement("FR-ENH-409")]
    public async Task TheBudget_Holds()
    {
        var store = new MemoryRenderCacheStore(25);
        await Set(store, 1, 10);
        await Set(store, 2, 26);

        Assert.IsNull(await Get(store, 2), "A value above the budget is not stored.");
        Assert.AreEqual((1, 10L), (store.Count, store.SizeInBytes));

        await Set(store, 1, 20);
        Assert.AreEqual((1, 20L), (store.Count, store.SizeInBytes));

        await Set(store, 3, 25);
        Assert.AreEqual((1, 25L), (store.Count, store.SizeInBytes));
        Assert.AreEqual(256L * 1024 * 1024, new MemoryRenderCacheStore().MaxBytes);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MemoryRenderCacheStore(0));
    }

    [TestMethod]
    public async Task AValue_IsCopied()
    {
        var store = new MemoryRenderCacheStore();
        byte[] value = [1, 2, 3];
        await store.SetAsync(new RenderCacheKey(1), value, CancellationToken.None);
        value[0] = 9;

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, (await Get(store, 1))!.Value.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ENH-341")]
    public async Task ManyThreads_KeepTheBudget()
    {
        var store = new MemoryRenderCacheStore(1000);

        await Parallel.ForAsync(0, 4000, async (i, cancellationToken) =>
        {
            var key = new RenderCacheKey((ulong)(i % 250));
            byte[] value = new byte[10 + (i % 30)];
            value.AsSpan().Fill((byte)(i % 250));
            await store.SetAsync(key, value, cancellationToken);
            if (await store.GetAsync(key, cancellationToken) is { } found)
            {
                Assert.AreEqual((byte)(i % 250), found.Span[0]);
            }
        });

        Assert.IsLessThanOrEqualTo(1000L, store.SizeInBytes);
        Assert.IsGreaterThan(0, store.Count);
    }

    [TestMethod]
    public async Task HitsAndMisses_AreCountedOnTheMeter()
    {
        long hits = 0;
        long misses = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meters) =>
        {
            if (instrument.Meter.Name == PowerSharpTelemetry.SourceName)
            {
                meters.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (tag.Value is "render")
                {
                    Interlocked.Add(ref instrument.Name == PowerSharpTelemetry.InstrumentNames.CacheHits ? ref hits : ref misses, value);
                }
            }
        });
        listener.Start();
        var store = new MemoryRenderCacheStore();

        _ = await Get(store, 1);
        await Set(store, 1, 3);
        _ = await Get(store, 1);

        // Other tests of the process may count at the same time.
        Assert.IsGreaterThanOrEqualTo(1, Interlocked.Read(ref hits));
        Assert.IsGreaterThanOrEqualTo(1, Interlocked.Read(ref misses));
    }

    private static async Task Set(MemoryRenderCacheStore store, ulong key, int length)
    {
        await store.SetAsync(new RenderCacheKey(key), new byte[length], CancellationToken.None);
    }

    private static async Task<ReadOnlyMemory<byte>?> Get(MemoryRenderCacheStore store, ulong key)
    {
        return await store.GetAsync(new RenderCacheKey(key), CancellationToken.None);
    }
}
