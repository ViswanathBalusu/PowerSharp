// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>Tests of the concurrent mutation detector (T01.04.04, FR-ARC-071, spec 01 section 8).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-071")]
public sealed class MutationGuardTests
{
    private static readonly TimeSpan s_syncTimeout = TimeSpan.FromSeconds(5);

    public TestContext TestContext { get; set; } = null!;

    // ---- Fixtures ----

    /// <summary>A presentation with two pages whose detector is switched on, whatever the build configuration.</summary>
    private static (Presentation Presentation, TestNodeCollection Pages, TestNode PageA, TestNode PageB) NewGuarded(bool guarded = true)
    {
        var presentation = new Presentation();
        presentation.VersionStamp.UseConcurrentMutationDetection(guarded);
        var pages = new TestNodeCollection(presentation);
        TestNode pageA = pages.Add(new TestNode("a"));
        TestNode pageB = pages.Add(new TestNode("b"));
        return (presentation, pages, pageA, pageB);
    }

    private static Task RunOnOwnThread(Action action)
    {
        return Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private static void Join(Task task)
    {
        Assert.IsTrue(task.Wait(s_syncTimeout), "The helper thread did not finish.");
    }

    private static void Sync(Barrier barrier)
    {
        Assert.IsTrue(barrier.SignalAndWait(s_syncTimeout), "A thread did not reach the barrier.");
    }

    private static void AssertPS0101(InvalidOperationException exception)
    {
        StringAssert.Contains(exception.Message, "PS0101");
        StringAssert.Contains(exception.Message, "ConcurrentMutation");
        Assert.AreEqual("PS0101", exception.Data["PowerSharp.DiagnosticCode"]);
    }

    /// <summary>
    /// Runs <paramref name="holder"/> on a second thread and keeps it inside its mutation until <paramref name="intruder"/>
    /// has run on the calling thread. Two barrier phases make the overlap certain: the first releases the intruder once the
    /// holder is inside the mutation (the change feed runs inside it), the second keeps the holder there until the intruder
    /// is done.
    /// </summary>
    private static void RaceWithIntruder(Presentation presentation, Action holder, Action intruder)
    {
        using var barrier = new Barrier(2);
        bool armed = true;
        presentation.VersionStamp.Changed += _ =>
        {
            if (!armed)
            {
                return;
            }

            armed = false;
            Sync(barrier);
            Sync(barrier);
        };

        Task task = RunOnOwnThread(holder);
        try
        {
            Sync(barrier);
            try
            {
                intruder();
            }
            finally
            {
                Sync(barrier);
            }
        }
        finally
        {
            Join(task);
        }
    }

    // ---- The race ----

    [TestMethod]
    public void Mutate_WhileAnotherThreadIsMutating_CollectionThrowsPS0101AndLeavesTheModelAlone()
    {
        (Presentation presentation, TestNodeCollection pages, TestNode pageA, TestNode pageB) = NewGuarded();
        InvalidOperationException? caught = null;
        long baseline = presentation.Version;

        RaceWithIntruder(
            presentation,
            () => pages.Add(new TestNode("holder")),
            () =>
            {
                caught = Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Add(new TestNode("intruder")));
            });

        Assert.IsNotNull(caught);
        AssertPS0101(caught);
        Assert.AreEqual(0, pageB.Children.Count, "The rejected mutation must not have changed the collection.");
        Assert.AreEqual(3, pages.Count);
        Assert.AreEqual(baseline + 1, presentation.Version, "Only the holder's mutation was recorded.");
        Assert.AreEqual(0, pageA.Children.Count);
    }

    [TestMethod]
    public void Mutate_WhileAnotherThreadIsMutating_EveryStructuralPathThrows()
    {
        (Presentation presentation, TestNodeCollection pages, TestNode pageA, TestNode pageB) = NewGuarded();
        pageB.Children.Add(new TestNode("one"));
        pageB.Children.Add(new TestNode("two"));
        var detached = new TestNode("detached");
        var caught = new List<InvalidOperationException>();

        RaceWithIntruder(
            presentation,
            () => pageA.Children.Add(new TestNode("holder")),
            () =>
            {
                caught.Add(Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Insert(0, detached)));
                caught.Add(Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.RemoveAt(0)));
                caught.Add(Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Remove(pageB.Children[0])));
                caught.Add(Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Move(0, 1)));
                caught.Add(Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Clear()));
                caught.Add(Assert.ThrowsExactly<InvalidOperationException>(() => pageB.SetSlot(new TestNode("slot"))));
            });

        Assert.HasCount(6, caught);
        foreach (InvalidOperationException exception in caught)
        {
            AssertPS0101(exception);
        }

        Assert.AreEqual(2, pageB.Children.Count, "No rejected mutation may have changed the collection.");
        Assert.IsNull(pageB.Slot);
        Assert.IsFalse(detached.IsAttached);
        Assert.AreEqual(2, pages.Count);
    }

    [TestMethod]
    public void SetProperty_WhileAnotherThreadIsMutating_ThrowsPS0101WhenItRecords()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded();
        InvalidOperationException? caught = null;
        long baseline = presentation.Version;

        RaceWithIntruder(
            presentation,
            () => pageA.Value = 1,
            () => caught = Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Value = 2));

        Assert.IsNotNull(caught);
        AssertPS0101(caught);
        Assert.AreEqual(baseline + 1, presentation.Version, "The rejected change is not recorded.");
    }

    [TestMethod]
    public void Mutate_AfterTheOverlapEnded_Succeeds()
    {
        (Presentation presentation, TestNodeCollection pages, _, TestNode pageB) = NewGuarded();

        RaceWithIntruder(
            presentation,
            () => pages.Add(new TestNode("holder")),
            () => Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Add(new TestNode("intruder"))));
        long before = presentation.Version;
        pageB.Children.Add(new TestNode("later"));

        Assert.AreEqual(before + 1, presentation.Version);
        Assert.AreEqual(1, pageB.Children.Count);
    }

    // ---- What is allowed ----

    [TestMethod]
    public void Mutate_OneThreadAfterAnother_IsAllowed()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded();
        long baseline = presentation.Version;

        Join(RunOnOwnThread(() => pageA.Children.Add(new TestNode("first"))));
        Join(RunOnOwnThread(() => pageB.Children.Add(new TestNode("second"))));
        pageA.Value = 7;

        Assert.AreEqual(baseline + 3, presentation.Version);
    }

    [TestMethod]
    public void Read_WhileAnotherThreadIsMutating_IsNotChecked()
    {
        (Presentation presentation, TestNodeCollection pages, TestNode pageA, _) = NewGuarded();
        int readCount = -1;
        ModelNode? readParent = null;
        long baseline = presentation.Version;

        RaceWithIntruder(
            presentation,
            () => pageA.Children.Add(new TestNode("holder")),
            () =>
            {
                readCount = pages.Count;
                readParent = pageA.Children[0].Parent;
                Assert.IsNotNull(pageA.Presentation);
                long version = presentation.Version;
                Assert.IsGreaterThan(baseline, version);
            });

        Assert.AreEqual(2, readCount);
        Assert.AreSame(pageA, readParent);
    }

    [TestMethod]
    public void Mutate_DetachedSubtreeWhileAnotherThreadIsMutating_IsNotPartOfAnyPresentation()
    {
        (Presentation presentation, _, TestNode pageA, _) = NewGuarded();
        var detached = new TestNode("detached");
        long baseline = presentation.Version;

        RaceWithIntruder(
            presentation,
            () => pageA.Children.Add(new TestNode("holder")),
            () =>
            {
                detached.Children.Add(new TestNode("child"));
                detached.Value = 3;
            });

        Assert.AreEqual(1, detached.Children.Count);
        Assert.AreEqual(baseline + 1, presentation.Version, "Only the holder's mutation belongs to the presentation.");
    }

    [TestMethod]
    public void Mutate_WithTheDetectorOff_DoesNotCheck()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded(guarded: false);
        long baseline = presentation.Version;

        RaceWithIntruder(
            presentation,
            () => pageA.Children.Add(new TestNode("holder")),
            () => pageB.Children.Add(new TestNode("intruder")));

        Assert.AreEqual(1, pageA.Children.Count);
        Assert.AreEqual(1, pageB.Children.Count);
        Assert.AreEqual(baseline + 2, presentation.Version);
    }

    [TestMethod]
    public void Mutate_SameThreadFromAnObserver_IsNotAConcurrentMutation()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded();
        bool once = true;
        long baseline = presentation.Version;
        presentation.VersionStamp.Changed += _ =>
        {
            if (once)
            {
                once = false;
                pageB.Value = 9;
            }
        };

        pageA.Children.Add(new TestNode("child"));

        Assert.AreEqual(baseline + 2, presentation.Version);
        Assert.AreEqual(9, pageB.Value);

        // The nested scope must have been closed completely: another thread can mutate now.
        Join(RunOnOwnThread(() => pageB.Children.Add(new TestNode("other"))));
        Assert.AreEqual(baseline + 3, presentation.Version);
    }

    // ---- The scope is always closed ----

    [TestMethod]
    public void Mutate_WhenTheMutationThrows_ReleasesTheGuard()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded();
        TestNode child = pageA.Children.Add(new TestNode("owned"));
        long baseline = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => pageB.Children.Add(child));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pageB.Children.RemoveAt(5));
        Assert.ThrowsExactly<InvalidOperationException>(() => pageB.SetSlot(child));

        Join(RunOnOwnThread(() => pageB.Children.Add(new TestNode("fine"))));
        Assert.AreEqual(1, pageB.Children.Count);
        Assert.AreEqual(baseline + 1, presentation.Version);
    }

    [TestMethod]
    public void Mutate_WhenAnObserverThrows_ReleasesTheGuard()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded();
        Action<PresentationChange> thrower = _ => throw new FormatException("observer");
        presentation.VersionStamp.Changed += thrower;

        Assert.ThrowsExactly<FormatException>(() => pageA.Value = 1);
        presentation.VersionStamp.Changed -= thrower;

        Join(RunOnOwnThread(() => pageB.Value = 2));
        Assert.AreEqual(2, pageB.Value);
    }

    // ---- Unsynchronised race ----

    [TestMethod]
    public void Mutate_TwoThreadsWithoutCoordination_OnlyEverFailWithPS0101AndEndConsistent()
    {
        (Presentation presentation, _, TestNode pageA, TestNode pageB) = NewGuarded();
        const int Rounds = 20_000;
        using var start = new Barrier(2);
        long baseline = presentation.Version;
        int succeeded = 0;
        int rejected = 0;
        var unexpected = new List<Exception>();

        void Hammer(TestNode page)
        {
            Sync(start);
            for (int i = 1; i <= Rounds; i++)
            {
                try
                {
                    page.Value = i;
                    Interlocked.Increment(ref succeeded);
                }
                catch (InvalidOperationException exception) when (exception.Message.Contains("PS0101", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref rejected);
                }
                catch (Exception exception)
                {
                    lock (unexpected)
                    {
                        unexpected.Add(exception);
                    }
                }
            }
        }

        Task other = RunOnOwnThread(() => Hammer(pageB));
        Hammer(pageA);
        Join(other);

        Assert.IsEmpty(unexpected);
        Assert.AreEqual(2 * Rounds, succeeded + rejected);

        // A rejected change was applied to the property but never recorded: the version counts the accepted ones.
        Assert.AreEqual(baseline + succeeded, presentation.Version);
        TestContext.WriteLine("accepted " + succeeded + ", rejected " + rejected);

        pageA.Value = -1;
        Assert.AreEqual(baseline + succeeded + 1, presentation.Version);
    }

    // ---- Cost ----

    [TestMethod]
    public void Mutate_OnOneThread_DoesNotAllocate()
    {
        foreach (bool guarded in new[] { true, false })
        {
            (Presentation presentation, _, TestNode pageA, _) = NewGuarded(guarded);
            long baseline = presentation.Version;
            TestNode a = pageA.Children.Add(new TestNode("a"));
            pageA.Children.Add(new TestNode("b"));
            TestNode slotValue = new("slot");
            Warm(pageA, slotValue);

            // The best of several rounds, because the runtime itself adds to the count of this thread, once and whatever the code does: a garbage collection that another thread
            // starts counts the unused rest of the allocation buffer (a loop that only adds numbers then shows 5 to 8 KB too), and the cache of type casts doubles its table on
            // the thread that fills it. A mutation that allocates does so in every round.
            long allocated = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 10_000; i++)
                {
                    pageA.Value = i + 100;
                    pageA.Children.Move(0, 1);
                    pageA.Children.Move(1, 0);
                    pageA.SetSlot(null);
                    pageA.SetSlot(slotValue);
                }

                allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            Assert.AreEqual(0L, allocated, "guarded=" + guarded);
            Assert.AreSame(a, pageA.Children[0]);
            Assert.IsGreaterThan(50_000L, presentation.Version - baseline);
        }
    }

    [TestMethod]
    public void Mutate_OnOneThread_TimingOfTheGuardIsReported()
    {
        // Informational: the timing is written to the test output, not asserted (a machine-dependent bound would be flaky).
        foreach (bool guarded in new[] { false, true })
        {
            (_, _, TestNode pageA, _) = NewGuarded(guarded);
            pageA.Children.Add(new TestNode("a"));
            pageA.Children.Add(new TestNode("b"));
            const int Iterations = 2_000_000;
            for (int i = 0; i < 200_000; i++)
            {
                pageA.Children.Move(0, 1);
            }

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < Iterations; i++)
            {
                pageA.Children.Move(i & 1, 1 - (i & 1));
            }

            TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            TestContext.WriteLine("guarded=" + guarded + ": " + (elapsed.TotalNanoseconds / Iterations).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " ns per Move");
        }
    }

    // ---- Defaults ----

    [TestMethod]
    public void NewPresentation_FollowsTheBuildDefault()
    {
        var presentation = new Presentation();

        Assert.AreEqual(MutationGuard.EnabledByDefault, presentation.VersionStamp.Guard is not null);
    }

    [TestMethod]
    public void EnabledByDefault_WithoutSwitch_IsOnInDebugBuildsOnly()
    {
        if (AppContext.TryGetSwitch(MutationGuard.SwitchName, out bool configured))
        {
            Assert.AreEqual(configured, MutationGuard.EnabledByDefault);
            return;
        }

#if DEBUG
        Assert.IsTrue(MutationGuard.EnabledByDefault);
#else
        Assert.IsFalse(MutationGuard.EnabledByDefault);
#endif
    }

    [TestMethod]
    public void SwitchName_IsTheDocumentedOne()
    {
        Assert.AreEqual("PowerSharpDebug.DetectConcurrentMutation", MutationGuard.SwitchName);
    }

    private static void Warm(TestNode page, TestNode slotValue)
    {
        for (int i = 0; i < 100; i++)
        {
            page.Value = i;
            page.Children.Move(0, 1);
            page.SetSlot(null);
            page.SetSlot(slotValue);
        }
    }
}
