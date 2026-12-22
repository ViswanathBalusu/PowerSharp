// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="BudgetedBufferPool"/> and <see cref="RentedBuffer{T}"/> (T05.02.06, FR-DIA-163): charging and releasing
/// <c>MemoryBudgetBytes</c>, budget exhaustion, release on dispose, the report of outstanding rentals with their allocation stacks, and
/// concurrent rentals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-163")]
public sealed class BufferPoolTests
{
    private const long MiB = 1024 * 1024;

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(long memoryBudgetBytes = 64 * MiB)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = memoryBudgetBytes };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None), sink);
    }

    // ---- Renting and returning ----

    [TestMethod]
    public void Rent_ChargesTheLengthOfTheArrayAndDisposeReleasesIt()
    {
        (ResourceBudget budget, _) = Create();

        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(100);

        Assert.AreEqual(100, buffer.Length);
        Assert.IsGreaterThanOrEqualTo(100, buffer.Array.Length);
        Assert.AreEqual(buffer.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(buffer.Array.Length, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);

        buffer.Dispose();

        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.IsTrue(buffer.IsReturned);
    }

    [TestMethod]
    public void Rent_ChargesBytesNotElements()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<long> buffer = budget.Buffers.Rent<long>(1000);

        Assert.AreEqual(buffer.Array.Length * 8L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Rent_SpanAndMemoryCoverTheRequestedLength()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<int> buffer = budget.Buffers.Rent<int>(10);
        buffer.Span.Fill(7);

        Assert.AreEqual(10, buffer.Span.Length);
        Assert.AreEqual(10, buffer.Memory.Length);
        Assert.AreEqual(7, buffer.Array[9]);
        Assert.AreEqual(7, buffer.Memory.Span[9]);
    }

    // The shared pool keeps what it is given for the life of the process, so a large array must not go there.
    [TestMethod]
    [DoNotParallelize]
    public void Rent_ALargeArray_HasItsExactLengthAndIsNotKeptAlive()
    {
        (ResourceBudget budget, _) = Create();
        int length = BudgetedBufferPool.MaxSharedBytes + 1;

        WeakReference array = RentAndReturn(budget, length);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(array.IsAlive);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RentAndReturn(ResourceBudget budget, int length)
    {
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(length);
        Assert.AreEqual(length, buffer.Array.Length);
        Assert.AreEqual(length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        var array = new WeakReference(buffer.Array);
        buffer.Dispose();
        return array;
    }

    [TestMethod]
    public void Rent_ZeroLength_ChargesNothing()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(0);

        Assert.AreEqual(0, buffer.Length);
        Assert.AreEqual(0, buffer.Span.Length);
        Assert.AreEqual(buffer.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Rent_NegativeLength_Throws()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.Buffers.Rent<byte>(-1));
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Dispose_Twice_ReleasesOnce()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> first = budget.Buffers.Rent<byte>(1000);
        using RentedBuffer<byte> second = budget.Buffers.Rent<byte>(1000);
        long secondBytes = second.Array.Length;

        first.Dispose();
        first.Dispose();

        Assert.AreEqual(secondBytes, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Dispose_FromManyThreads_ReturnsTheArrayOnce()
    {
        (ResourceBudget budget, _) = Create();
        using RentedBuffer<byte> keep = budget.Buffers.Rent<byte>(1000);
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(1000);

        Parallel.For(0, 32, _ => buffer.Dispose());

        Assert.AreEqual(keep.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Members_AfterDispose_ThrowObjectDisposedException()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(10);
        buffer.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => buffer.Array.GetType());
        Assert.ThrowsExactly<ObjectDisposedException>(() => buffer.Memory.GetType());
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = buffer.Span.Length);
        Assert.AreEqual(10, buffer.Length);
    }

    [TestMethod]
    public void Dispose_WithClearOnReturn_ClearsTheArray()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64, clearOnReturn: true);
        byte[] array = buffer.Array;
        array.AsSpan().Fill(0xAB);

        buffer.Dispose();

        Assert.IsTrue(array.All(static value => value == 0));
    }

    [TestMethod]
    public void Rent_ReferenceType_IsTracked()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<string> buffer = budget.Buffers.Rent<string>(10);

        Assert.AreEqual(buffer.Array.Length * IntPtr.Size, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual("System.String", budget.Buffers.GetOutstanding()[0].ElementType);
    }

    // ---- Budget exhaustion ----

    [TestMethod]
    public void Rent_ExactlyTheBudget_Succeeds()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(MiB);

        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(1_000_000);

        Assert.AreEqual(MiB, buffer.Array.Length);
        Assert.AreEqual(MiB, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Rent_OneByteBeyondTheBudget_ReportsPs0511AndChangesNothing()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(MiB);
        using RentedBuffer<byte> held = budget.Buffers.Rent<byte>(1_000_000);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(1));

        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(LimitIds.MemoryBudgetBytes, thrown.LimitId);
        Assert.AreEqual(MiB, thrown.ConfiguredValue);
        Assert.AreEqual(MiB + 1, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(MiB, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Rent_RequestLargerThanTheBudget_FailsBeforeTheArrayIsRented()
    {
        (ResourceBudget budget, _) = Create(MiB);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Buffers.Rent<byte>(int.MaxValue / 2));

        Assert.AreEqual(int.MaxValue / 2, thrown.ObservedValue);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Rent_RequestFitsButTheRoundedUpArrayDoesNot_ReleasesEverything()
    {
        // 100 bytes fit into a 100-byte budget, but the pool hands out a 128-byte array.
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(100);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(100));

        Assert.AreEqual(100, thrown.ConfiguredValue);
        Assert.IsGreaterThan(100, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
    }

    [TestMethod]
    public void Rent_AfterDispose_TheBudgetIsAvailableAgain()
    {
        (ResourceBudget budget, _) = Create(MiB);
        RentedBuffer<byte> first = budget.Buffers.Rent<byte>(1_000_000);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(1_000_000));

        first.Dispose();

        using RentedBuffer<byte> second = budget.Buffers.Rent<byte>(1_000_000);
        Assert.AreEqual(MiB, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // ---- The pool of the budget ----

    [TestMethod]
    public void Buffers_IsOnePoolPerBudget()
    {
        (ResourceBudget first, _) = Create();
        (ResourceBudget second, _) = Create();

        BudgetedBufferPool pool = first.Buffers;

        Assert.AreSame(pool, first.Buffers);
        Assert.AreNotSame(first.Buffers, second.Buffers);
    }

    [TestMethod]
    public void Buffers_FromManyThreads_IsOnePool()
    {
        (ResourceBudget budget, _) = Create();
        var seen = new BudgetedBufferPool[32];

        Parallel.For(0, seen.Length, index => seen[index] = budget.Buffers);

        Assert.IsTrue(seen.All(pool => ReferenceEquals(pool, seen[0])));
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void Buffers_NestedOperationSharingTheBudget_ChargesTheOuterBudget()
    {
        (ResourceBudget outer, _) = Create();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var nested = ResourceBudget.ForNested(outer, ResourceLimits.Untrusted, reporter, CancellationToken.None);

        using RentedBuffer<byte> buffer = nested.Buffers.Rent<byte>(1000);

        Assert.AreEqual(buffer.Array.Length, outer.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Constructor_NullBudget_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new BudgetedBufferPool(null!));
    }

    // ---- Leak report ----

    [TestMethod]
    public void GetOutstanding_ListsUnreturnedBuffersInRentalOrderWithTheirStack()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new BudgetedBufferPool(budget, captureAllocationStacks: true);
        RentedBuffer<byte> first = pool.Rent<byte>(10);
        RentedBuffer<int> second = pool.Rent<int>(10);
        RentedBuffer<byte> returned = pool.Rent<byte>(10);
        returned.Dispose();

        IReadOnlyList<OutstandingBuffer> outstanding = pool.GetOutstanding();

        Assert.IsTrue(pool.CapturesAllocationStacks);
        Assert.HasCount(2, outstanding);
        Assert.AreEqual("System.Byte", outstanding[0].ElementType);
        Assert.AreEqual(first.Array.Length, outstanding[0].Bytes);
        Assert.AreEqual("System.Int32", outstanding[1].ElementType);
        Assert.AreEqual(second.Array.Length * 4L, outstanding[1].Bytes);
        Assert.IsNotNull(outstanding[0].AllocationStack);
        Assert.Contains(nameof(GetOutstanding_ListsUnreturnedBuffersInRentalOrderWithTheirStack), outstanding[0].AllocationStack!, StringComparison.Ordinal);
        Assert.IsFalse(outstanding[0].AllocationStack!.Contains("BudgetedBufferPool.Rent", StringComparison.Ordinal), "The stack starts at the caller of Rent.");
    }

    [TestMethod]
    public void GetOutstanding_WithoutStackCapture_HasNoStack()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new BudgetedBufferPool(budget, captureAllocationStacks: false);
        using RentedBuffer<byte> buffer = pool.Rent<byte>(10);

        OutstandingBuffer entry = pool.GetOutstanding().Single();

        Assert.IsFalse(pool.CapturesAllocationStacks);
        Assert.IsNull(entry.AllocationStack);
    }

    [TestMethod]
    public void GetOutstanding_BuildDefault_CapturesStacksInDebugBuildsOnly()
    {
        (ResourceBudget budget, _) = Create();
        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(10);

#if DEBUG
        Assert.IsTrue(budget.Buffers.CapturesAllocationStacks);
        Assert.IsNotNull(budget.Buffers.GetOutstanding().Single().AllocationStack);
#else
        Assert.IsFalse(budget.Buffers.CapturesAllocationStacks);
        Assert.IsNull(budget.Buffers.GetOutstanding().Single().AllocationStack);
#endif
    }

    [TestMethod]
    public void GetOutstanding_AllReturned_IsEmpty()
    {
        (ResourceBudget budget, _) = Create();
        budget.Buffers.Rent<byte>(10).Dispose();

        Assert.IsEmpty(budget.Buffers.GetOutstanding());
    }

    [TestMethod]
    public void ReturnOutstanding_ReturnsEveryBufferAndReleasesTheBudget()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> first = budget.Buffers.Rent<byte>(1000);
        RentedBuffer<int> second = budget.Buffers.Rent<int>(1000);
        RentedBuffer<byte> third = budget.Buffers.Rent<byte>(1000);
        third.Dispose();

        int returned = budget.Buffers.ReturnOutstanding();

        Assert.AreEqual(2, returned);
        Assert.IsTrue(first.IsReturned);
        Assert.IsTrue(second.IsReturned);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, budget.Buffers.ReturnOutstanding());

        // Disposing the owners afterwards is harmless and does not release twice.
        using RentedBuffer<byte> other = budget.Buffers.Rent<byte>(1000);
        first.Dispose();
        second.Dispose();
        Assert.AreEqual(other.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // ---- Concurrency ----

    [TestMethod]
    public void Rent_ManyThreadsWithEnoughBudget_ChargesAndReleasesBalance()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(1024 * MiB);
        const int Threads = 16;
        const int Rounds = 200;
        using var start = new Barrier(Threads);

        Task[] tasks = [.. Enumerable.Range(0, Threads).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                for (int round = 0; round < Rounds; round++)
                {
                    using RentedBuffer<byte> a = budget.Buffers.Rent<byte>(1000 + round);
                    using RentedBuffer<int> b = budget.Buffers.Rent<int>(100);
                    a.Span.Fill(1);
                    b.Span.Fill(2);
                }
            },
            TaskCreationOptions.LongRunning))];
        Task.WaitAll(tasks);

        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Rent_ManyThreadsWithATightBudget_NeverHoldsMoreThanTheBudget()
    {
        // Each rental is 64 KiB; the budget holds four of them at the same time.
        const long Budget = 4 * 64 * 1024;
        (ResourceBudget budget, _) = Create(Budget);
        const int Threads = 16;
        const int Rounds = 200;
        using var start = new Barrier(Threads);
        long peak = 0;
        int failures = 0;
        int successes = 0;

        Task[] tasks = [.. Enumerable.Range(0, Threads).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                for (int round = 0; round < Rounds; round++)
                {
                    try
                    {
                        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64 * 1024);
                        long held = budget.GetCharged(LimitIds.MemoryBudgetBytes);
                        long seen;
                        do
                        {
                            seen = Interlocked.Read(ref peak);
                        }
                        while (held > seen && Interlocked.CompareExchange(ref peak, held, seen) != seen);

                        _ = Interlocked.Increment(ref successes);
                    }
                    catch (ResourceLimitExceededException)
                    {
                        _ = Interlocked.Increment(ref failures);
                    }
                }
            },
            TaskCreationOptions.LongRunning))];
        Task.WaitAll(tasks);

        Assert.IsLessThanOrEqualTo(Budget, peak);
        Assert.AreEqual(Threads * Rounds, successes + failures);
        Assert.IsGreaterThan(0, successes);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }
}
