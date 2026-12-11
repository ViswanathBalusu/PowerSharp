// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="TimeBudget"/> and the time budget of <see cref="ResourceBudget"/> (T05.02.07, FR-DIA-166, spec 05 section 6.4):
/// expiry of the <c>MaxDuration</c> timer on a test clock, the caller's cancellation winning, and no timer when no duration is set.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-166")]
public sealed class TimeBudgetTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(60);

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(
        TestClock clock,
        TimeSpan? maxDuration,
        CancellationToken caller = default)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxDuration = maxDuration };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), clock, caller), sink);
    }

    // ---- No timer when unset ----

    [TestMethod]
    public void NoMaxDuration_CreatesNoTimerAndKeepsTheCallerToken()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();

        using var time = new TimeBudget(null, clock, caller.Token);

        Assert.IsFalse(time.HasTimer);
        Assert.AreEqual(0, clock.ActiveTimerCount);
        Assert.AreEqual(caller.Token, time.Token);
        Assert.IsNull(time.MaxDuration);
        clock.Advance(TimeSpan.FromDays(10));
        Assert.IsFalse(time.Token.IsCancellationRequested);
        Assert.IsFalse(time.IsExpired);
    }

    [TestMethod]
    public void ResourceBudget_WithoutMaxDuration_UsesTheCallerTokenItself()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();

        (ResourceBudget budget, _) = Create(clock, null, caller.Token);

        Assert.AreEqual(caller.Token, budget.Cancellation);
        Assert.AreEqual(caller.Token, budget.CallerCancellation);
        Assert.AreEqual(0, clock.ActiveTimerCount);
        Assert.AreSame(clock, budget.TimeProvider);
    }

    [TestMethod]
    public void ResourceBudget_ServerPreset_HasNoTimer()
    {
        var sink = new CollectingDiagnosticsSink();
        var clock = new TestClock();

        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), clock, CancellationToken.None);

        Assert.AreEqual(0, clock.ActiveTimerCount);
    }

    [TestMethod]
    public void MaxDuration_LongerThanATimerCanBeArmed_IsNoLimit()
    {
        var clock = new TestClock();

        using var time = new TimeBudget(TimeSpan.FromDays(100), clock, CancellationToken.None);

        Assert.IsFalse(time.HasTimer);
        Assert.AreEqual(0, clock.ActiveTimerCount);
        clock.Advance(TimeSpan.FromDays(200));
        Assert.IsFalse(time.Token.IsCancellationRequested);
        time.CreateCheckpoint(null, 1).Check();
    }

    [TestMethod]
    public void MaxDuration_Negative_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TimeBudget(TimeSpan.FromSeconds(-1), new TestClock(), CancellationToken.None));
    }

    // ---- Expiry ----

    [TestMethod]
    public void MaxDuration_ArmsOneTimerAndLinksTheToken()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();

        (ResourceBudget budget, _) = Create(clock, s_limit, caller.Token);

        Assert.AreEqual(1, clock.ActiveTimerCount);
        Assert.AreNotEqual(caller.Token, budget.Cancellation);
        Assert.AreEqual(caller.Token, budget.CallerCancellation);
        Assert.IsTrue(budget.Cancellation.CanBeCanceled);
    }

    [TestMethod]
    public void Check_BeforeTheDeadline_Passes()
    {
        var clock = new TestClock();
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(clock, s_limit);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        clock.Advance(s_limit - TimeSpan.FromMilliseconds(1));

        checkpoint.Check();
        Assert.IsFalse(budget.Cancellation.IsCancellationRequested);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Check_AtTheDeadline_ThrowsResourceLimitExceededWithPs0512()
    {
        var clock = new TestClock();
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(clock, s_limit);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        clock.Advance(s_limit);

        Assert.IsTrue(budget.Cancellation.IsCancellationRequested);
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());
        Assert.AreEqual("PS0512", thrown.Code.Value);
        Assert.AreEqual(LimitIds.MaxDuration, thrown.LimitId);
        Assert.AreEqual(60_000L, thrown.ConfiguredValue);
        Assert.AreEqual(60_000L, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0512", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void Check_AfterTheDeadline_ReportsTheTimeSinceTheBudgetWasCreated()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, s_limit);
        clock.Advance(TimeSpan.FromSeconds(30));

        // The checkpoint is created half way; the observed time still counts from the budget.
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);
        clock.Advance(TimeSpan.FromSeconds(31));

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());
        Assert.AreEqual(61_000L, thrown.ObservedValue);
    }

    [TestMethod]
    public void Tick_AfterTheDeadline_ThrowsOnTheIntervalBoundary()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, s_limit);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(3);
        clock.Advance(s_limit);

        checkpoint.Tick();
        checkpoint.Tick();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Tick());
    }

    [TestMethod]
    public void Expiry_IsNotAnOperationCanceledException()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, s_limit);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);
        clock.Advance(s_limit);

        Exception thrown = Assert.Throws<ResourceLimitExceededException>(() => checkpoint.Check());

        Assert.IsNotInstanceOfType<OperationCanceledException>(thrown);
    }

    [TestMethod]
    public void IsExpired_TimerFired_IsTrueOnlyWhileTheCallerHasNotCancelled()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        using var time = new TimeBudget(s_limit, clock, caller.Token);
        Assert.IsFalse(time.IsExpired);

        clock.Advance(s_limit);

        Assert.IsTrue(time.IsExpired);
        caller.Cancel();
        Assert.IsFalse(time.IsExpired);
    }

    [TestMethod]
    public void Elapsed_FollowsTheClock()
    {
        var clock = new TestClock();
        using var time = new TimeBudget(s_limit, clock, CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(12));

        Assert.AreEqual(TimeSpan.FromSeconds(12), time.Elapsed);
    }

    [TestMethod]
    public void Expiry_CancelsRegistrationsOfTheBudgetToken()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, s_limit);
        int called = 0;
        using CancellationTokenRegistration registration = budget.Cancellation.Register(() => called++);

        clock.Advance(s_limit);

        Assert.AreEqual(1, called);
    }

    [TestMethod]
    public void ZeroMaxDuration_ExpiresAtTheFirstAdvance()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, TimeSpan.Zero);

        clock.Advance(TimeSpan.Zero);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.CreateCheckpoint(1).Check());
    }

    [TestMethod]
    public void Expiry_WithTheSystemClock_FiresInRealTime()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxDuration = TimeSpan.FromMilliseconds(30) };
        using var budget = new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        Assert.IsTrue(SpinWait.SpinUntil(() => budget.Cancellation.IsCancellationRequested, TimeSpan.FromSeconds(30)));

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());
        Assert.AreEqual("PS0512", thrown.Code.Value);
    }

    // ---- The caller's cancellation ----

    [TestMethod]
    public void Check_CallerCancelsBeforeTheDeadline_ThrowsOperationCanceledWithTheCallerToken()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(clock, s_limit, caller.Token);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        caller.Cancel();

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
        Assert.AreEqual(caller.Token, thrown.CancellationToken);
        Assert.AreEqual(0, sink.Count);
        Assert.IsTrue(budget.Cancellation.IsCancellationRequested);
    }

    [TestMethod]
    public void Check_CallerCancelsFirstThenTheTimerFires_StillThrowsOperationCanceled()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(clock, s_limit, caller.Token);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        caller.Cancel();
        clock.Advance(s_limit + TimeSpan.FromSeconds(1));

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
        Assert.AreEqual(caller.Token, thrown.CancellationToken);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Check_TimerFiresFirstThenTheCallerCancels_TheCallerStillWins()
    {
        // The checkpoint tests the caller's token first (spec 05 section 6.4), so a caller that cancelled before the look is honoured.
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        (ResourceBudget budget, _) = Create(clock, s_limit, caller.Token);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        clock.Advance(s_limit);
        caller.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
    }

    [TestMethod]
    public void Constructor_CallerAlreadyCancelled_TokenIsCancelledAndTheCheckpointThrowsOperationCanceled()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        caller.Cancel();

        (ResourceBudget budget, _) = Create(clock, s_limit, caller.Token);

        Assert.IsTrue(budget.Cancellation.IsCancellationRequested);
        Assert.ThrowsExactly<OperationCanceledException>(() => budget.CreateCheckpoint(1).Check());
    }

    [TestMethod]
    public void Cancel_TokenWithoutMaxDuration_ThrowsOperationCanceled()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        (ResourceBudget budget, _) = Create(clock, null, caller.Token);
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);

        caller.Cancel();

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
        Assert.AreEqual(caller.Token, thrown.CancellationToken);
    }

    // ---- Disposal ----

    [TestMethod]
    public void Dispose_StopsTheTimerAndKeepsTheTokenUsable()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, s_limit);
        CancellationToken token = budget.Cancellation;

        budget.Dispose();
        clock.Advance(s_limit + s_limit);

        Assert.AreEqual(0, clock.ActiveTimerCount);
        Assert.IsFalse(token.IsCancellationRequested);
        Assert.IsFalse(budget.Cancellation.IsCancellationRequested);
    }

    [TestMethod]
    public void Dispose_Twice_IsHarmless()
    {
        var clock = new TestClock();
        (ResourceBudget budget, _) = Create(clock, s_limit);

        budget.Dispose();
        budget.Dispose();

        Assert.AreEqual(0, clock.ActiveTimerCount);
    }

    [TestMethod]
    public void Dispose_WithoutMaxDuration_IsHarmless()
    {
        (ResourceBudget budget, _) = Create(new TestClock(), null);

        budget.Dispose();
        budget.Dispose();
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void ForNested_SharesTheTokenAndTheTimerOfTheOuterBudget()
    {
        var clock = new TestClock();
        (ResourceBudget outer, _) = Create(clock, s_limit);
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        var nested = ResourceBudget.ForNested(outer, ResourceLimits.Untrusted, reporter, CancellationToken.None);

        Assert.AreSame(outer, nested);
        Assert.AreEqual(1, clock.ActiveTimerCount);
        clock.Advance(s_limit);
        Assert.IsTrue(nested.Cancellation.IsCancellationRequested);
    }

    // ---- Direct use of the time budget ----

    [TestMethod]
    public void TimeBudget_CreateCheckpoint_WithoutReporter_StillThrowsPs0512Exception()
    {
        var clock = new TestClock();
        using var time = new TimeBudget(TimeSpan.FromMilliseconds(500), clock, CancellationToken.None);
        CancellationCheckpoint checkpoint = time.CreateCheckpoint(null, 1);

        clock.Advance(TimeSpan.FromSeconds(1));

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());
        Assert.AreEqual("PS0512", thrown.Code.Value);
        Assert.AreEqual(500L, thrown.ConfiguredValue);
        Assert.AreEqual(1000L, thrown.ObservedValue);
    }

    [TestMethod]
    public void CreateCheckpoint_IntervalBelowOne_Throws()
    {
        (ResourceBudget budget, _) = Create(new TestClock(), s_limit);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.CreateCheckpoint(0));
    }
}
