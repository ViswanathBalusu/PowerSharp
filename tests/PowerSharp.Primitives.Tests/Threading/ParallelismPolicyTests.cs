// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Primitives.Threading;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Threading;

/// <summary>
/// Tests of <see cref="ParallelismPolicy"/> (FR-PLT-012, FR-PLT-014). Most tests choose the mode through the internal
/// seam, which keeps them independent of each other. The tests that set the process-wide AppContext switch
/// <c>PowerSharp.Threading.ForceSequential</c> need exclusivity, so the class does not run in parallel.
/// </summary>
[TestClass]
[DoNotParallelize] // Resource: the process-wide AppContext switch PowerSharp.Threading.ForceSequential.
[TestCategory(TestCategories.Unit)]
public sealed class ParallelismPolicyTests
{
    private static readonly int[] s_firstFour = [0, 1, 2, 3];
    private static readonly int[] s_firstThree = [0, 1, 2];
    private static readonly bool s_platformHasThreads = !OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi();

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void SwitchName_IsTheDocumentedName()
    {
        Assert.AreEqual("PowerSharp.Threading.ForceSequential", ParallelismPolicy.ForceSequentialSwitchName);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void IsParallelismSupported_NoSwitchOnThreadedPlatform_IsTrue()
    {
        Assert.IsTrue(s_platformHasThreads, "The test host must be a platform with threads.");

        using (new ForceSequentialScope(false))
        {
            Assert.IsTrue(ParallelismPolicy.IsParallelismSupported);
        }
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void IsParallelismSupported_SwitchSet_IsFalse()
    {
        using (new ForceSequentialScope(true))
        {
            Assert.IsFalse(ParallelismPolicy.IsParallelismSupported);
        }
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void EffectiveDegree_SwitchSet_IsOneForEveryRequest()
    {
        using (new ForceSequentialScope(true))
        {
            Assert.AreEqual(1, ParallelismPolicy.EffectiveDegree(null));
            Assert.AreEqual(1, ParallelismPolicy.EffectiveDegree(1));
            Assert.AreEqual(1, ParallelismPolicy.EffectiveDegree(64));
        }
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void EffectiveDegree_ParallelMode_DefaultsToProcessorCount()
    {
        Assert.AreEqual(Environment.ProcessorCount, ParallelismPolicy.EffectiveDegree(null, sequential: false));
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void EffectiveDegree_ParallelMode_ClampsToProcessorCount()
    {
        Assert.AreEqual(Environment.ProcessorCount, ParallelismPolicy.EffectiveDegree(int.MaxValue, sequential: false));
        Assert.AreEqual(Environment.ProcessorCount, ParallelismPolicy.EffectiveDegree(Environment.ProcessorCount, sequential: false));
        Assert.AreEqual(1, ParallelismPolicy.EffectiveDegree(1, sequential: false));
        Assert.AreEqual(Math.Min(2, Environment.ProcessorCount), ParallelismPolicy.EffectiveDegree(2, sequential: false));
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void EffectiveDegree_LessThanOne_Throws(int requested)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ParallelismPolicy.EffectiveDegree(requested, sequential: false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ParallelismPolicy.EffectiveDegree(requested, sequential: true));
    }

    [TestMethod]
    [Requirement("FR-PLT-012")]
    [Requirement("FR-PLT-014")]
    public void ForEach_SwitchSet_RunsInlineOnTheCallingThreadInIndexOrder()
    {
        int[] items = Enumerable.Range(100, 50).ToArray();
        List<int> indexes = [];
        List<int> values = [];
        int testThread = Environment.CurrentManagedThreadId;
        bool otherThread = false;

        using (new ForceSequentialScope(true))
        {
            ParallelismPolicy.ForEach(
                items,
                8,
                (item, index) =>
                {
                    otherThread |= Environment.CurrentManagedThreadId != testThread;
                    indexes.Add(index);
                    values.Add(item);
                },
                CancellationToken.None);
        }

        Assert.IsFalse(otherThread, "Every callback must run on the calling thread.");
        CollectionAssert.AreEqual(Enumerable.Range(0, 50).ToArray(), indexes);
        CollectionAssert.AreEqual(items, values);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_SequentialMode_DoesNotStartTasksOrThreads()
    {
        int testThread = Environment.CurrentManagedThreadId;
        int calls = 0;

        ParallelismPolicy.ForEachCore(
            new int[1000],
            null,
            (_, _) =>
            {
                Assert.AreEqual(testThread, Environment.CurrentManagedThreadId);
                calls++;
            },
            sequential: true,
            CancellationToken.None);

        Assert.AreEqual(1000, calls);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_ParallelMode_VisitsEveryIndexOnceWithItsItem()
    {
        string[] items = Enumerable.Range(0, 2000).Select(static i => "item" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        int[] visits = new int[items.Length];

        using (new ForceSequentialScope(false))
        {
            ParallelismPolicy.ForEach(
                items,
                null,
                (item, index) =>
                {
                    Assert.AreSame(items[index], item);
                    Interlocked.Increment(ref visits[index]);
                },
                CancellationToken.None);
        }

        Assert.IsTrue(visits.All(static count => count == 1), "Every index must be visited exactly once.");
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_ParallelMode_NeverExceedsTheEffectiveDegree()
    {
        const int Requested = 2;
        int limit = ParallelismPolicy.EffectiveDegree(Requested, sequential: false);
        int running = 0;
        int peak = 0;

        ParallelismPolicy.ForEachCore(
            new int[400],
            Requested,
            (_, _) =>
            {
                int now = Interlocked.Increment(ref running);
                int seen;
                while (now > (seen = Volatile.Read(ref peak)) && Interlocked.CompareExchange(ref peak, now, seen) != seen)
                {
                }

                Thread.SpinWait(2_000);
                Interlocked.Decrement(ref running);
            },
            sequential: false,
            CancellationToken.None);

        Assert.IsLessThanOrEqualTo(limit, peak);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_DegreeOne_RunsInlineInIndexOrderEvenWhenParallelismIsSupported()
    {
        List<int> indexes = [];
        int testThread = Environment.CurrentManagedThreadId;

        ParallelismPolicy.ForEachCore(
            new int[20],
            1,
            (_, index) =>
            {
                Assert.AreEqual(testThread, Environment.CurrentManagedThreadId);
                indexes.Add(index);
            },
            sequential: false,
            CancellationToken.None);

        CollectionAssert.AreEqual(Enumerable.Range(0, 20).ToArray(), indexes);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_EmptyList_CallsNothing()
    {
        int calls = 0;

        ParallelismPolicy.ForEachCore(Array.Empty<int>(), null, (_, _) => calls++, sequential: false, CancellationToken.None);
        ParallelismPolicy.ForEachCore(Array.Empty<int>(), null, (_, _) => calls++, sequential: true, CancellationToken.None);

        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_InvalidArguments_Throw()
    {
        int[] items = [1, 2, 3];

        Assert.ThrowsExactly<ArgumentNullException>(() => ParallelismPolicy.ForEach<int>(null!, null, static (_, _) => { }, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => ParallelismPolicy.ForEach(items, null, null!, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ParallelismPolicy.ForEach(items, 0, static (_, _) => { }, CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    [DataRow(true)]
    [DataRow(false)]
    public void ForEach_TokenAlreadyCancelled_RunsNothing(bool sequential)
    {
        using CancellationTokenSource source = new();
        source.Cancel();
        int calls = 0;

        Assert.ThrowsExactly<OperationCanceledException>(
            () => ParallelismPolicy.ForEachCore(new int[100], null, (_, _) => Interlocked.Increment(ref calls), sequential, source.Token));

        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_SequentialMode_CancelledInsideCallback_StopsBeforeTheNextItem()
    {
        using CancellationTokenSource source = new();
        List<int> indexes = [];

        Assert.ThrowsExactly<OperationCanceledException>(
            () => ParallelismPolicy.ForEachCore(
                new int[10],
                null,
                (_, index) =>
                {
                    indexes.Add(index);
                    if (index == 3)
                    {
                        source.Cancel();
                    }
                },
                sequential: true,
                source.Token));

        CollectionAssert.AreEqual(s_firstFour, indexes);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_ParallelMode_CancelledInsideCallback_StopsStartingItems()
    {
        using CancellationTokenSource source = new();
        int calls = 0;

        Assert.ThrowsExactly<OperationCanceledException>(
            () => ParallelismPolicy.ForEachCore(
                new int[100_000],
                null,
                (_, _) =>
                {
                    if (Interlocked.Increment(ref calls) == 1)
                    {
                        source.Cancel();
                    }
                },
                sequential: false,
                source.Token));

        Assert.IsLessThan(100_000, calls, "Cancellation must stop the loop before all items run.");
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_SequentialMode_CallbackThrows_PropagatesTheOriginalExceptionAndStops()
    {
        List<int> indexes = [];
        InvalidOperationException failure = new("boom");

        InvalidOperationException caught = Assert.ThrowsExactly<InvalidOperationException>(
            () => ParallelismPolicy.ForEachCore(
                new int[10],
                null,
                (_, index) =>
                {
                    indexes.Add(index);
                    if (index == 2)
                    {
                        throw failure;
                    }
                },
                sequential: true,
                CancellationToken.None));

        Assert.AreSame(failure, caught);
        CollectionAssert.AreEqual(s_firstThree, indexes);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_ParallelMode_SingleFailure_PropagatesTheOriginalException()
    {
        InvalidOperationException failure = new("boom");

        InvalidOperationException caught = Assert.ThrowsExactly<InvalidOperationException>(
            () => ParallelismPolicy.ForEachCore(
                new int[500],
                null,
                (_, index) =>
                {
                    if (index == 250)
                    {
                        throw failure;
                    }
                },
                sequential: false,
                CancellationToken.None));

        Assert.AreSame(failure, caught);
    }

    [TestMethod]
    [Requirement("FR-PLT-014")]
    public void ForEach_ParallelMode_ManyFailures_ThrowsTheOriginalOrAnAggregateOfThem()
    {
        ConcurrentBag<Exception> thrown = [];

        Exception caught = Assert.Throws<Exception>(
            () => ParallelismPolicy.ForEachCore(
                new int[500],
                null,
                (_, index) =>
                {
                    InvalidOperationException failure = new("boom " + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    thrown.Add(failure);
                    throw failure;
                },
                sequential: false,
                CancellationToken.None));

        if (caught is AggregateException aggregate)
        {
            Assert.IsTrue(aggregate.InnerExceptions.Count > 1, "A single failure must not be wrapped.");
            Assert.IsTrue(aggregate.InnerExceptions.All(inner => thrown.Contains(inner)));
        }
        else
        {
            Assert.IsInstanceOfType<InvalidOperationException>(caught);
            Assert.IsTrue(thrown.Contains(caught));
        }
    }

    /// <summary>Sets the AppContext switch for the duration of a scope and restores "not set" afterwards. Tests only.</summary>
    private sealed class ForceSequentialScope : IDisposable
    {
        public ForceSequentialScope(bool value)
        {
            AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, value);
        }

        public void Dispose()
        {
            AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, false);
        }
    }
}
