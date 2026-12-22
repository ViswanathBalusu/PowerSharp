// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Runtime.CompilerServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EncodedListCacheTests
{
    [TestMethod]
    [Requirement("FR-NAT-095")]
    public void Get_SecondRender_ReusesTheBytesAndTheHandle()
    {
        var store = new FakeStore();
        using var cache = new EncodedListCache(store);
        DisplayList list = TestLists.ImageAndGlyphs();
        var expected = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, expected);

        Assert.AreEqual(PsStatus.Ok, cache.Get(list, 1, out EncodedList first));
        Assert.AreEqual(PsStatus.Ok, cache.Get(list, 2, out EncodedList second));

        CollectionAssert.AreEqual(expected.WrittenSpan.ToArray(), first.Bytes);
        Assert.AreSame(first.Bytes, second.Bytes);
        Assert.AreSame(first.Handle, second.Handle);
        Assert.AreEqual(1, store.Loads);
    }

    [TestMethod]
    [Requirement("FR-NAT-095")]
    public void Get_FailedLoad_ReturnsTheStatusAndTriesAgain()
    {
        var store = new FakeStore { Status = PsStatus.Decode };
        using var cache = new EncodedListCache(store);
        DisplayList list = TestLists.ImageAndGlyphs();

        Assert.AreEqual(PsStatus.Decode, cache.Get(list, 1, out _));
        store.Status = PsStatus.Ok;
        Assert.AreEqual(PsStatus.Ok, cache.Get(list, 1, out _));
        Assert.AreEqual(2, store.Loads);
    }

    [TestMethod]
    [Requirement("FR-NAT-095")]
    public void Dispose_ReleasesEveryHandleOnce()
    {
        var store = new FakeStore();
        var cache = new EncodedListCache(store);
        DisplayList list = TestLists.ImageAndGlyphs();
        cache.Get(list, 1, out _);

        cache.Dispose();
        cache.Dispose();

        Assert.HasCount(1, store.Released);
        Assert.ThrowsExactly<ObjectDisposedException>(() => cache.Get(list, 1, out _));
        GC.KeepAlive(list);
    }

    [TestMethod]
    [Requirement("FR-NAT-095")]
    public void Collected_List_ReleasesItsNativeHandle()
    {
        var store = new FakeStore();
        using var cache = new EncodedListCache(store);
        LoadAndDrop(cache);

        for (int i = 0; i < 20 && store.Released.Count == 0; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.HasCount(1, store.Released);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LoadAndDrop(EncodedListCache cache)
    {
        cache.Get(TestLists.ImageAndGlyphs(), 1, out _);
    }

    private sealed class FakeStore : INativeListStore
    {
        public PsStatus Status { get; set; }

        public int Loads { get; private set; }

        public List<nint> Released { get; } = [];

        public PsStatus LoadList(nint context, ReadOnlySpan<byte> data, out nint list)
        {
            Loads++;
            list = Status == PsStatus.Ok ? 100 + Loads : 0;
            return Status;
        }

        public void ReleaseList(nint list)
        {
            lock (Released)
            {
                Released.Add(list);
            }
        }
    }
}
