// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="DepthScope"/> and <c>ResourceBudget.EnterDepth</c> (T05.02.04, FR-DIA-162, spec 05 section 6.2): recursion to
/// the limit, failure one level deeper, counters restored after exceptions, independent threads and the explicit hand-over of the
/// depth to a worker thread.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-162")]
public sealed class DepthScopeTests
{
    private const int Limit = 5;
    private const int Rounds = 50;

    private static readonly int[] s_levelsToTheLimit = [1, 2, 3, 4, 5];
    private static readonly int[] s_workerLevels = [3, 4];

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(int limit = Limit)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxGroupDepth = limit, MaxXmlDepth = limit * 2 };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None), sink);
    }

    /// <summary>Runs the work on a thread of its own: tasks may be inlined into the waiting thread, which would share its counters.</summary>
    private static T OnAnotherThread<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result;
    }

    private static void OnAnotherThread(Action work)
    {
        _ = OnAnotherThread(() =>
        {
            work();
            return 0;
        });
    }

    private static void Recurse(ResourceBudget budget, int levels, List<int> depths, DiagnosticLocation? location = null)
    {
        if (levels == 0)
        {
            return;
        }

        using DepthScope scope = budget.EnterDepth(LimitIds.MaxGroupDepth, location);
        depths.Add(scope.Depth);
        Recurse(budget, levels - 1, depths, location);
    }

    // ---- Recursion to the limit ----

    [TestMethod]
    public void EnterDepth_RecursionToTheLimit_Succeeds()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var depths = new List<int>();

        Recurse(budget, Limit, depths);

        CollectionAssert.AreEqual(s_levelsToTheLimit, depths);
        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void EnterDepth_OneLevelBeyondTheLimit_ReportsPs0511ThenThrows()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var location = new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", Line: 7, Column: 2);
        var depths = new List<int>();

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Recurse(budget, Limit + 1, depths, location));

        Assert.HasCount(Limit, depths);
        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(LimitIds.MaxGroupDepth, thrown.LimitId);
        Assert.AreEqual(Limit, thrown.ConfiguredValue);
        Assert.AreEqual(Limit + 1, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(location, sink.Diagnostics[0].Location);
    }

    [TestMethod]
    public void EnterDepth_AfterTheFailure_TheCountersAreBackAtZero()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Recurse(budget, Limit + 1, []));

        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
        var depths = new List<int>();
        Recurse(budget, Limit, depths);
        Assert.HasCount(Limit, depths);
    }

    [TestMethod]
    public void EnterDepth_FailureLeavesTheDepthOfTheOpenScopes()
    {
        (ResourceBudget budget, _) = Create(2);

        using DepthScope outer = budget.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope inner = budget.EnterDepth(LimitIds.MaxGroupDepth);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.EnterDepth(LimitIds.MaxGroupDepth));
        Assert.AreEqual(2, budget.GetDepth(LimitIds.MaxGroupDepth));
        Assert.AreEqual(1, outer.Depth);
        Assert.AreEqual(2, inner.Depth);
    }

    [TestMethod]
    public void EnterDepth_LimitOfOne_AllowsOneLevel()
    {
        (ResourceBudget budget, _) = Create(1);

        using (budget.EnterDepth(LimitIds.MaxGroupDepth))
        {
            Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.EnterDepth(LimitIds.MaxGroupDepth));
        }

        using DepthScope again = budget.EnterDepth(LimitIds.MaxGroupDepth);
        Assert.AreEqual(1, again.Depth);
    }

    [TestMethod]
    public void EnterDepth_PresetLimit_IsTheLimitOfThePreset()
    {
        var budget = new ResourceBudget(ResourceLimits.Untrusted, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        Assert.AreEqual(1, budget.Limits.MaxEmbeddedPackageDepth);

        using DepthScope scope = budget.EnterDepth(LimitIds.MaxEmbeddedPackageDepth);

        Assert.AreEqual(1, scope.Depth);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.EnterDepth(LimitIds.MaxEmbeddedPackageDepth));
    }

    // ---- Counters are restored ----

    [TestMethod]
    public void Dispose_RestoresTheDepthLevelByLevel()
    {
        (ResourceBudget budget, _) = Create();

        DepthScope first = budget.EnterDepth(LimitIds.MaxGroupDepth);
        DepthScope second = budget.EnterDepth(LimitIds.MaxGroupDepth);
        Assert.AreEqual(2, budget.GetDepth(LimitIds.MaxGroupDepth));

        second.Dispose();
        Assert.AreEqual(1, budget.GetDepth(LimitIds.MaxGroupDepth));
        first.Dispose();
        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void Dispose_AfterAnExceptionInTheBody_RestoresTheDepth()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            using DepthScope outer = budget.EnterDepth(LimitIds.MaxGroupDepth);
            using DepthScope inner = budget.EnterDepth(LimitIds.MaxGroupDepth);
            throw new InvalidOperationException("The body failed.");
        });

        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void Dispose_Twice_RestoresOnlyOnce()
    {
        (ResourceBudget budget, _) = Create();
        using DepthScope outer = budget.EnterDepth(LimitIds.MaxGroupDepth);
        DepthScope inner = budget.EnterDepth(LimitIds.MaxGroupDepth);

        inner.Dispose();
        inner.Dispose();

        Assert.AreEqual(1, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void Dispose_OfTheDefaultScope_DoesNothing()
    {
        DepthScope scope = default;

        scope.Dispose();

        Assert.AreEqual(0, scope.Depth);
    }

    [TestMethod]
    public void Dispose_OnAnotherThread_LeavesTheCountersOfTheEnteringThread()
    {
        (ResourceBudget budget, _) = Create();
        DepthScope scope = budget.EnterDepth(LimitIds.MaxGroupDepth);

        OnAnotherThread(() => scope.Dispose());

        Assert.AreEqual(1, budget.GetDepth(LimitIds.MaxGroupDepth));
        scope.Dispose();
        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    // ---- Independence ----

    [TestMethod]
    public void EnterDepth_DifferentLimits_HaveTheirOwnCounters()
    {
        (ResourceBudget budget, _) = Create();

        using DepthScope group = budget.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope xml = budget.EnterDepth(LimitIds.MaxXmlDepth);

        Assert.AreEqual(1, group.Depth);
        Assert.AreEqual(1, xml.Depth);
        Assert.AreEqual(1, budget.GetDepth(LimitIds.MaxGroupDepth));
        Assert.AreEqual(1, budget.GetDepth(LimitIds.MaxXmlDepth));
    }

    [TestMethod]
    public void EnterDepth_DifferentBudgets_HaveTheirOwnCounters()
    {
        (ResourceBudget first, _) = Create(2);
        (ResourceBudget second, _) = Create(2);

        using DepthScope a1 = first.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope a2 = first.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope b1 = second.EnterDepth(LimitIds.MaxGroupDepth);

        Assert.AreEqual(1, b1.Depth);
        Assert.AreEqual(2, first.GetDepth(LimitIds.MaxGroupDepth));
        Assert.AreEqual(1, second.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void EnterDepth_NestedOperationSharingTheBudget_CountsOnTopOfTheOuterDepth()
    {
        (ResourceBudget outer, _) = Create(3);
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var nested = ResourceBudget.ForNested(outer, ResourceLimits.Untrusted, reporter, CancellationToken.None);

        using DepthScope first = outer.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope second = nested.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope third = outer.EnterDepth(LimitIds.MaxGroupDepth);

        Assert.AreEqual(3, third.Depth);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => nested.EnterDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void EnterDepth_ManyThreads_EachRecursesToTheLimitIndependently()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        const int Threads = 16;
        using var start = new Barrier(Threads);
        int[] reached = new int[Threads];
        int[] failures = new int[Threads];

        Task[] tasks = [.. Enumerable.Range(0, Threads).Select(index => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                for (int round = 0; round < Rounds; round++)
                {
                    var depths = new List<int>();
                    try
                    {
                        Recurse(budget, Limit + 1, depths);
                    }
                    catch (ResourceLimitExceededException)
                    {
                        failures[index]++;
                    }

                    reached[index] = Math.Max(reached[index], depths.Count);
                }
            },
            TaskCreationOptions.LongRunning))];
        Task.WaitAll(tasks);

        Assert.IsTrue(reached.All(static value => value == Limit), "Every thread reached exactly the limit.");
        Assert.IsTrue(failures.All(static value => value == Rounds), "Every round failed one level beyond the limit.");
        Assert.IsGreaterThanOrEqualTo(1, sink.Count);
        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void GetDepth_OnAnotherThread_IsZero()
    {
        (ResourceBudget budget, _) = Create();
        using DepthScope scope = budget.EnterDepth(LimitIds.MaxGroupDepth);

        int onWorker = OnAnotherThread(() => budget.GetDepth(LimitIds.MaxGroupDepth));

        Assert.AreEqual(0, onWorker);
        Assert.AreEqual(1, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    // ---- Hand-over to worker threads ----

    [TestMethod]
    public void EnterInheritedDepth_WorkerContinuesAtTheDepthOfTheCaller()
    {
        (ResourceBudget budget, _) = Create();
        using DepthScope a = budget.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope b = budget.EnterDepth(LimitIds.MaxGroupDepth);
        int handedOver = budget.GetDepth(LimitIds.MaxGroupDepth);

        var workerDepths = new List<int>();
        OnAnotherThread(() =>
        {
            using DepthScope first = budget.EnterInheritedDepth(LimitIds.MaxGroupDepth, handedOver);
            workerDepths.Add(first.Depth);
            using DepthScope second = budget.EnterDepth(LimitIds.MaxGroupDepth);
            workerDepths.Add(second.Depth);
        });

        CollectionAssert.AreEqual(s_workerLevels, workerDepths);
        Assert.AreEqual(2, budget.GetDepth(LimitIds.MaxGroupDepth));
        Assert.AreEqual(0, OnAnotherThread(() => budget.GetDepth(LimitIds.MaxGroupDepth)));
    }

    [TestMethod]
    public void EnterInheritedDepth_BeyondTheLimit_Fails()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => OnAnotherThread(() => budget.EnterInheritedDepth(LimitIds.MaxGroupDepth, Limit)));

        Assert.AreEqual(Limit + 1, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void EnterInheritedDepth_AtLimitMinusOne_AllowsExactlyOneLevel()
    {
        (ResourceBudget budget, _) = Create();

        OnAnotherThread(() =>
        {
            using DepthScope scope = budget.EnterInheritedDepth(LimitIds.MaxGroupDepth, Limit - 1);
            Assert.AreEqual(Limit, scope.Depth);
            Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.EnterDepth(LimitIds.MaxGroupDepth));
        });
    }

    [TestMethod]
    public void EnterInheritedDepth_OnAThreadWithADeeperOwnDepth_KeepsTheLargerDepth()
    {
        (ResourceBudget budget, _) = Create();
        using DepthScope a = budget.EnterDepth(LimitIds.MaxGroupDepth);
        using DepthScope b = budget.EnterDepth(LimitIds.MaxGroupDepth);

        using (DepthScope inherited = budget.EnterInheritedDepth(LimitIds.MaxGroupDepth, 1))
        {
            Assert.AreEqual(3, inherited.Depth);
        }

        Assert.AreEqual(2, budget.GetDepth(LimitIds.MaxGroupDepth));
    }

    [TestMethod]
    public void EnterInheritedDepth_NegativeDepth_Throws()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.EnterInheritedDepth(LimitIds.MaxGroupDepth, -1));
    }

    [TestMethod]
    public void EnterInheritedDepth_HugeDepth_FailsWithoutOverflow()
    {
        (ResourceBudget budget, _) = Create();

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.EnterInheritedDepth(LimitIds.MaxGroupDepth, int.MaxValue));

        Assert.AreEqual((long)int.MaxValue + 1, thrown.ObservedValue);
    }

    // ---- Arguments ----

    [TestMethod]
    public void EnterDepth_UnknownLimit_ThrowsArgumentException()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentException>(() => budget.EnterDepth(new LimitId("MaxNothing")));
        Assert.ThrowsExactly<ArgumentException>(() => budget.GetDepth(default));
        Assert.AreEqual(0, budget.GetDepth(LimitIds.MaxGroupDepth));
    }
}
