// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="ResourceBudget"/> and <see cref="LimitDecision"/> (T05.02.03, FR-DIA-160, FR-DIA-161, FR-DIA-167, spec 05
/// section 6.2): per-item checks at the boundary, clamp versus fail with their diagnostics, cumulative charges that leave the total
/// unchanged when they fail, release, nested budgets, and a 16-thread charge stress test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ResourceBudgetTests
{
    private const int StressThreads = 16;

    private static readonly DiagnosticLocation s_location = new(PartName: "/ppt/slides/slide1.xml", Line: 12, Column: 3);

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        var sink = new CollectingDiagnosticsSink();
        var budget = new ResourceBudget(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation);
        return (budget, sink);
    }

    // ---- Construction ----

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Constructor_NullArguments_Throw()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceBudget(null!, reporter, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceBudget(ResourceLimits.Server, null!, CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Properties_ReturnWhatWasPassed()
    {
        using var source = new CancellationTokenSource();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        ResourceLimits limits = ResourceLimits.Server;

        var budget = new ResourceBudget(limits, reporter, source.Token);

        Assert.AreSame(limits, budget.Limits);
        Assert.AreSame(reporter, budget.Diagnostics);
        Assert.AreEqual(source.Token, budget.Cancellation);
    }

    // ---- Check (FR-DIA-160) ----

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_AtTheLimit_IsWithinLimitAndDeliversNothing()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        long limit = budget.Limits.MaxXmlDepth;

        Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(LimitIds.MaxXmlDepth, limit));
        Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(LimitIds.MaxXmlDepth, 0));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_OneAboveTheLimitWithFailAction_ReportsPs0511ThenThrows()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        long limit = budget.Limits.MaxXmlDepth;

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Check(LimitIds.MaxXmlDepth, limit + 1, s_location));

        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(limit, thrown.ConfiguredValue);
        Assert.AreEqual(limit + 1, thrown.ObservedValue);
        Assert.Contains("MaxXmlDepth", thrown.Message, StringComparison.Ordinal);
        Assert.AreEqual(1, sink.Count);
        Diagnostic reported = sink.Diagnostics[0];
        Assert.AreEqual("PS0511", reported.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
        Assert.AreEqual(s_location, reported.Location);
        Assert.Contains("MaxXmlDepth", reported.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_FailsForEveryFailOnlyLimitAtLimitPlusOne_AndPassesAtTheLimit()
    {
        foreach (LimitId id in LimitIds.All)
        {
            if (id == LimitIds.MaxDuration || ResourceLimits.IsActionAllowed(id, LimitAction.Clamp))
            {
                continue;
            }

            (ResourceBudget budget, _) = Create();
            long limit = budget.Limits.Get(id);

            Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(id, limit), id.Name);
            Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Check(id, limit + 1), id.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_OneAboveTheLimitWithClampAction_ReportsPs0510AndReturnsClamp()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        long limit = budget.Limits.MaxImagePixels;
        Assert.AreEqual(LimitAction.Clamp, budget.Limits.GetAction(LimitIds.MaxImagePixels));

        LimitDecision decision = budget.Check(LimitIds.MaxImagePixels, limit + 1, s_location);

        Assert.AreEqual(LimitDecision.Clamp, decision);
        Assert.AreEqual(1, sink.Count);
        Diagnostic reported = sink.Diagnostics[0];
        Assert.AreEqual("PS0510", reported.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, reported.Severity);
        Assert.AreEqual(s_location, reported.Location);
        Assert.Contains("MaxImagePixels", reported.Message, StringComparison.Ordinal);
        Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(LimitIds.MaxImagePixels, limit));
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    [Requirement("FR-DIA-135")]
    public void Check_ClampLimitOverriddenToFail_ThrowsInsteadOfClamping()
    {
        ResourceLimits limits = ResourceLimits.Server with
        {
            ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Fail },
        };
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(limits);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Check(LimitIds.MaxImagePixels, limits.MaxImagePixels + 1));

        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_UsesTheLimitsOfTheBudget()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 4 };
        (ResourceBudget budget, _) = Create(limits);

        Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(LimitIds.MaxXmlDepth, 4));
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Check(LimitIds.MaxXmlDepth, 5));
        Assert.AreEqual(4, thrown.ConfiguredValue);
        Assert.AreEqual(5, thrown.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_TimeLimit_UsesPs0512AndMilliseconds()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxDuration = TimeSpan.FromSeconds(2) };
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(limits);

        Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(LimitIds.MaxDuration, 2000));
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Check(LimitIds.MaxDuration, 2001));

        Assert.AreEqual("PS0512", thrown.Code.Value);
        Assert.AreEqual(2000, thrown.ConfiguredValue);
        Assert.AreEqual(2001, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0512", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_UnsetTimeLimit_NeverExceeds()
    {
        (ResourceBudget budget, _) = Create(ResourceLimits.Server with { MaxDuration = null });

        Assert.AreEqual(LimitDecision.WithinLimit, budget.Check(LimitIds.MaxDuration, long.MaxValue));
    }

    [TestMethod]
    [Requirement("FR-DIA-160")]
    public void Check_UnknownLimit_ThrowsArgumentException()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentException>(() => budget.Check(new LimitId("MaxNothing"), 1));
        Assert.ThrowsExactly<ArgumentException>(() => budget.Check(default, 1));
    }

    // ---- Charge and Release (FR-DIA-161) ----

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_UpToTheLimit_Succeeds_AndOneMoreFailsLeavingTheTotalUnchanged()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxTotalUncompressedBytes = 1_000 };
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(limits);
        budget.Charge(LimitIds.MaxTotalUncompressedBytes, 400);
        budget.Charge(LimitIds.MaxTotalUncompressedBytes, 600);
        Assert.AreEqual(1_000, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        Assert.AreEqual(0, sink.Count);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Charge(LimitIds.MaxTotalUncompressedBytes, 1, s_location));

        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(1_000, thrown.ConfiguredValue);
        Assert.AreEqual(1_001, thrown.ObservedValue);
        Assert.AreEqual(1_000, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(s_location, sink.Diagnostics[0].Location);
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_ASingleAmountAboveTheLimit_FailsWithoutChangingTheTotal()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxTotalUncompressedBytes = 1_000 };
        (ResourceBudget budget, _) = Create(limits);
        budget.Charge(LimitIds.MaxTotalUncompressedBytes, 300);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Charge(LimitIds.MaxTotalUncompressedBytes, 701));

        Assert.AreEqual(1_001, thrown.ObservedValue);
        Assert.AreEqual(300, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_NearTheTopOfTheRange_SaturatesTheObservedValueInsteadOfOverflowing()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxInputBytes = long.MaxValue };
        (ResourceBudget budget, _) = Create(limits);
        budget.Charge(LimitIds.MaxInputBytes, long.MaxValue - 1);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Charge(LimitIds.MaxInputBytes, long.MaxValue));

        Assert.AreEqual(long.MaxValue, thrown.ObservedValue);
        Assert.AreEqual(long.MaxValue - 1, budget.GetCharged(LimitIds.MaxInputBytes));
        budget.Charge(LimitIds.MaxInputBytes, 1);
        Assert.AreEqual(long.MaxValue, budget.GetCharged(LimitIds.MaxInputBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_ClampLimit_StillFailsBecauseATotalCannotBeReduced()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxImagePixels = 100 };
        (ResourceBudget budget, _) = Create(limits);
        Assert.AreEqual(LimitAction.Clamp, limits.GetAction(LimitIds.MaxImagePixels));

        budget.Charge(LimitIds.MaxImagePixels, 100);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Charge(LimitIds.MaxImagePixels, 1));
        Assert.AreEqual(100, budget.GetCharged(LimitIds.MaxImagePixels));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_ZeroAmount_ChangesNothing_AndNegativeAmountThrows()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();

        budget.Charge(LimitIds.MaxPackageEntries, 0);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MaxPackageEntries));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.Charge(LimitIds.MaxPackageEntries, -1));
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MaxPackageEntries));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_UnknownLimit_ThrowsArgumentException()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentException>(() => budget.Charge(new LimitId("MaxNothing"), 1));
        Assert.ThrowsExactly<ArgumentException>(() => budget.Release(new LimitId("MaxNothing"), 1));
        Assert.ThrowsExactly<ArgumentException>(() => budget.GetCharged(new LimitId("MaxNothing")));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Charge_TotalsOfDifferentLimitsAreIndependent()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxPackageEntries = 10, MaxTotalUncompressedBytes = 10 };
        (ResourceBudget budget, _) = Create(limits);

        budget.Charge(LimitIds.MaxPackageEntries, 10);
        budget.Charge(LimitIds.MaxTotalUncompressedBytes, 10);

        Assert.AreEqual(10, budget.GetCharged(LimitIds.MaxPackageEntries));
        Assert.AreEqual(10, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MaxExternalResources));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Release_MakesRoomForALaterCharge()
    {
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = 100 };
        (ResourceBudget budget, _) = Create(limits);
        budget.Charge(LimitIds.MemoryBudgetBytes, 100);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Charge(LimitIds.MemoryBudgetBytes, 1));

        budget.Release(LimitIds.MemoryBudgetBytes, 60);

        Assert.AreEqual(40, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        budget.Charge(LimitIds.MemoryBudgetBytes, 60);
        Assert.AreEqual(100, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    public void Release_MoreThanTheTotalOrNothingCharged_LeavesZero_AndNegativeAmountThrows()
    {
        (ResourceBudget budget, _) = Create();

        budget.Release(LimitIds.MemoryBudgetBytes, 10);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        budget.Charge(LimitIds.MemoryBudgetBytes, 5);
        budget.Release(LimitIds.MemoryBudgetBytes, 10);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.Release(LimitIds.MemoryBudgetBytes, -1));
    }

    // ---- Nested operations (FR-DIA-167) ----

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void ForNested_WithAnOuterBudget_ReturnsItAndSharesTheTotals()
    {
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = 100 };
        (ResourceBudget outer, _) = Create(limits);
        outer.Charge(LimitIds.MemoryBudgetBytes, 70);

        var nested = ResourceBudget.ForNested(
            outer,
            ResourceLimits.TrustedDesktop,
            new DiagnosticsReporter(new CollectingDiagnosticsSink()),
            CancellationToken.None);

        Assert.AreSame(outer, nested);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => nested.Charge(LimitIds.MemoryBudgetBytes, 31));
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void ForNested_WithoutAnOuterBudget_CreatesAnIndependentOne()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        using var source = new CancellationTokenSource();

        var first = ResourceBudget.ForNested(null, ResourceLimits.Untrusted, reporter, source.Token);
        var second = ResourceBudget.ForNested(null, ResourceLimits.Untrusted, reporter, source.Token);

        Assert.AreNotSame(first, second);
        Assert.AreSame(ResourceLimits.Untrusted, first.Limits);
        Assert.AreSame(reporter, first.Diagnostics);
        Assert.AreEqual(source.Token, first.CallerCancellation);
        first.Charge(LimitIds.MaxPackageEntries, 5);
        Assert.AreEqual(0, second.GetCharged(LimitIds.MaxPackageEntries));
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void ForNested_WithoutAnOuterBudgetAndWithoutLimits_Throws()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceBudget.ForNested(null, null!, reporter, CancellationToken.None));
    }

    // ---- Stress (FR-DIA-161) ----

    [TestMethod]
    [Requirement("FR-DIA-161")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Charge_SixteenThreadsCompeting_AdmitsExactlyTheLimit()
    {
        const long Limit = 100_000;
        const int AttemptsPerThread = 10_000;
        ResourceLimits limits = ResourceLimits.Server with { MaxInputBytes = Limit };
        (ResourceBudget budget, _) = Create(limits);
        long succeeded = 0;
        long failed = 0;
        using var start = new Barrier(StressThreads);

        RunThreads(() =>
        {
            start.SignalAndWait();
            for (int attempt = 0; attempt < AttemptsPerThread; attempt++)
            {
                try
                {
                    budget.Charge(LimitIds.MaxInputBytes, 1);
                    Interlocked.Increment(ref succeeded);
                }
                catch (ResourceLimitExceededException)
                {
                    Interlocked.Increment(ref failed);
                }
            }
        });

        Assert.AreEqual(Limit, succeeded);
        Assert.AreEqual((StressThreads * (long)AttemptsPerThread) - Limit, failed);
        Assert.AreEqual(Limit, budget.GetCharged(LimitIds.MaxInputBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-161")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void ChargeAndRelease_SixteenThreads_NeverExceedTheLimitAndEndAtZero()
    {
        const long Limit = 64;
        const int Rounds = 20_000;
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = Limit };
        (ResourceBudget budget, _) = Create(limits);
        long highest = 0;
        using var start = new Barrier(StressThreads);

        RunThreads(() =>
        {
            start.SignalAndWait();
            for (int round = 0; round < Rounds; round++)
            {
                try
                {
                    budget.Charge(LimitIds.MemoryBudgetBytes, 4);
                }
                catch (ResourceLimitExceededException)
                {
                    continue;
                }

                long observed = budget.GetCharged(LimitIds.MemoryBudgetBytes);
                long seen;
                do
                {
                    seen = Interlocked.Read(ref highest);
                }
                while (observed > seen && Interlocked.CompareExchange(ref highest, observed, seen) != seen);

                budget.Release(LimitIds.MemoryBudgetBytes, 4);
            }
        });

        Assert.IsLessThanOrEqualTo(Limit, Interlocked.Read(ref highest));
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    private static void RunThreads(Action body)
    {
        var threads = new Thread[StressThreads];
        Exception? failure = null;
        for (int index = 0; index < threads.Length; index++)
        {
            threads[index] = new Thread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception exception)
                {
                    Interlocked.CompareExchange(ref failure, exception, null);
                }
            });
            threads[index].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        if (failure is not null)
        {
            Assert.Fail("A worker thread failed: " + failure);
        }
    }
}
