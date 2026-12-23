// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Samples.DistributedRenderCache;

namespace PowerSharp.Samples.Tests;

/// <summary>The sample of a render cache that processes share (T40.34.04), over a cache in memory.</summary>
[TestClass]
public sealed class DistributedRenderCacheSampleTests
{
    [TestMethod]
    public void ASecondWorker_TakesThePicturesOfTheFirst()
    {
        var cache = new FakeByteCache();
        byte[] deck = Workers.CreateDeck();
        var first = new SharedRenderCacheStore(cache);
        var second = new SharedRenderCacheStore(cache);

        List<byte[]> rendered = Workers.Render(deck, first);
        List<byte[]> taken = Workers.Render(deck, second);

        Assert.AreEqual((0, 3, 3, 0), (first.Hits, first.Misses, second.Hits, second.Misses));
        for (int i = 0; i < rendered.Count; i++)
        {
            CollectionAssert.AreEqual(rendered[i], taken[i]);
        }

        CollectionAssert.AreNotEqual(rendered[0], rendered[1]);
    }

    [TestMethod]
    public void ACacheThatFails_CostsARenderingOnly()
    {
        var store = new SharedRenderCacheStore(new FakeByteCache { Broken = true });

        List<byte[]> pictures = Workers.Render(Workers.CreateDeck(), store);

        Assert.HasCount(3, pictures);
        Assert.AreEqual((0, 3), (store.Hits, store.Misses));
    }

    private sealed class FakeByteCache : IByteCache
    {
        private readonly ConcurrentDictionary<string, byte[]> _values = new(StringComparer.Ordinal);

        public bool Broken { get; init; }

        public Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
        {
            return Broken ? Task.FromException<byte[]?>(new IOException("No connection.")) : Task.FromResult(_values.GetValueOrDefault(key));
        }

        public Task SetAsync(string key, byte[] value, CancellationToken cancellationToken)
        {
            if (Broken)
            {
                return Task.FromException(new IOException("No connection."));
            }

            _values[key] = value;
            return Task.CompletedTask;
        }
    }
}
