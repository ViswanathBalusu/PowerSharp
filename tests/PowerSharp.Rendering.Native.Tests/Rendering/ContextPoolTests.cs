// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize] // One test sets an AppContext switch, which holds for the process.
[Requirement("FR-NAT-031")]
public sealed class ContextPoolTests
{
    [TestMethod]
    public void Rent_FourThreadsHundredRendersEach_MakesOneContextPerThread()
    {
        var store = new CountingStore();
        var handles = new ConcurrentDictionary<nint, int>();
        using (var pool = new ContextPool(store, Options))
        {
            var start = new Barrier(4);
            Thread[] threads = [.. Enumerable.Range(0, 4).Select(_ => new Thread(() =>
            {
                start.SignalAndWait();
                for (int i = 0; i < 100; i++)
                {
                    Assert.AreEqual(PsStatus.Ok, pool.Rent(1f, out NativeContext? context));
                    handles.AddOrUpdate(context!.Handle, 1, static (_, count) => count + 1);
                    pool.Return(context);
                }
            }))];
            Array.ForEach(threads, static thread => thread.Start());
            Array.ForEach(threads, static thread => thread.Join());

            Assert.AreEqual(4, store.Created);
            Assert.IsEmpty(store.Destroyed);
            Assert.HasCount(4, handles);
            Assert.IsTrue(handles.Values.All(static count => count == 100));
        }

        Assert.AreEqual(4, store.Destroyed.Count);
        Assert.IsTrue(store.Destroyed.Values.All(static count => count == 1));
    }

    [TestMethod]
    public void Dispose_WhileAContextIsInUse_DestroysItOnceWhenItReturns()
    {
        var store = new CountingStore();
        var pool = new ContextPool(store, Options);
        _ = pool.Rent(1f, out NativeContext? used);
        var other = new Thread(() =>
        {
            _ = pool.Rent(1f, out NativeContext? idle);
            pool.Return(idle!);
        });
        other.Start();
        other.Join();

        pool.Dispose();

        Assert.HasCount(1, store.Destroyed);
        Assert.IsFalse(store.Destroyed.ContainsKey(used!.Handle));
        pool.Return(used);
        pool.Dispose();
        Assert.HasCount(2, store.Destroyed);
        Assert.AreEqual(1, store.Destroyed[used.Handle]);
        Assert.ThrowsExactly<ObjectDisposedException>(() => pool.Rent(1f, out _));
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void Rent_Sequential_MakesAContextOfOneThreadForEachRender()
    {
        var store = new CountingStore();
        AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, true);
        try
        {
            using var pool = new ContextPool(store, Options);
            for (int i = 1; i <= 3; i++)
            {
                _ = pool.Rent(1f, out NativeContext? context);
                Assert.AreEqual(1u, store.LastOptions.MaxThreads);
                Assert.AreEqual(i, store.Created);
                pool.Return(context!);
                Assert.HasCount(i, store.Destroyed);
            }
        }
        finally
        {
            AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, false);
        }

        Assert.HasCount(3, store.Destroyed);
    }

    [TestMethod]
    public void Rent_InsideARenderOfTheSameThread_MakesAContextForTheInnerRenderOnly()
    {
        var store = new CountingStore();
        using var pool = new ContextPool(store, Options);
        _ = pool.Rent(1f, out NativeContext? outer);

        _ = pool.Rent(1f, out NativeContext? inner);
        pool.Return(inner!);

        Assert.AreNotEqual(outer!.Handle, inner!.Handle);
        Assert.AreEqual(1, store.Destroyed[inner.Handle]);
        pool.Return(outer);
        _ = pool.Rent(1f, out NativeContext? again);
        Assert.AreSame(outer, again);
        pool.Return(again!);
    }

    [TestMethod]
    public void Rent_OtherEffectRadius_ReplacesTheContext()
    {
        var store = new CountingStore();
        using var pool = new ContextPool(store, Options);
        _ = pool.Rent(1f, out NativeContext? first);
        pool.Return(first!);

        _ = pool.Rent(2f, out NativeContext? second);
        pool.Return(second!);

        Assert.AreEqual(2f, store.LastOptions.MaxEffectRadiusPx);
        Assert.AreEqual(1, store.Destroyed[first!.Handle]);
        Assert.AreEqual(2, store.Created);
    }

    [TestMethod]
    [Requirement("FR-NAT-093")]
    public void Rent_CreationFails_ReportsTheStatusOnceForTheThread()
    {
        var store = new CountingStore { Status = PsStatus.OutOfMemory };
        using var pool = new ContextPool(store, Options);

        Assert.AreEqual(PsStatus.OutOfMemory, pool.Rent(1f, out NativeContext? context));
        Assert.IsNull(context);
        Assert.IsNull(pool.Rent(1f, out _));
        Assert.AreEqual(1, store.Created);
    }

    private static PsContextOptions Options(float radius)
    {
        return new PsContextOptions { MaxThreads = 4, MaxEffectRadiusPx = radius };
    }

    private sealed class CountingStore : INativeContextStore
    {
        private int _created;

        public PsStatus Status { get; init; }

        public int Created => _created;

        public ConcurrentDictionary<nint, int> Destroyed { get; } = [];

        public PsContextOptions LastOptions { get; private set; }

        public PsStatus CreateContext(PsContextOptions options, out nint context)
        {
            LastOptions = options;
            context = Interlocked.Increment(ref _created);
            return Status;
        }

        public void DestroyContext(nint context)
        {
            Destroyed.AddOrUpdate(context, 1, static (_, count) => count + 1);
        }
    }
}
