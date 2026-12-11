// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Progress;

/// <summary>
/// Tests of <see cref="CancellationCheckpoint"/> (T05.03.03, FR-DIA-190, FR-DIA-192, FR-DIA-198, spec 05 section 6.4): the
/// interval accounting of <c>Tick</c>, the immediate <c>Check</c>, and the mapping of each signal to its exception.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-198")]
public sealed class CheckpointTests
{
    private static readonly string[] s_expectedCodes = ["PS0511", "PS0504"];

    // ---- Interval accounting (FR-DIA-198) ----

    [TestMethod]
    public void Tick_CancelledToken_ThrowsOnlyOnTheIntervalthCall()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var checkpoint = new CancellationCheckpoint(source.Token, 4);

        checkpoint.Tick();
        checkpoint.Tick();
        checkpoint.Tick();

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Tick());
    }

    [TestMethod]
    public void Tick_TokenCancelledMidWay_IsNoticedAtTheNextIntervalBoundary()
    {
        using var source = new CancellationTokenSource();
        var checkpoint = new CancellationCheckpoint(source.Token, 3);

        checkpoint.Tick();
        checkpoint.Tick();
        source.Cancel();

        // The third call is the interval boundary and sees the cancellation.
        TickOrThrow(ref checkpoint, out OperationCanceledException? thrown);
        Assert.IsNotNull(thrown);
    }

    [TestMethod]
    public void Tick_AfterASuccessfulLook_StartsANewInterval()
    {
        using var source = new CancellationTokenSource();
        var checkpoint = new CancellationCheckpoint(source.Token, 3);

        for (int i = 0; i < 3; i++)
        {
            checkpoint.Tick();
        }

        source.Cancel();
        checkpoint.Tick();
        checkpoint.Tick();

        // Calls 4 and 5 did not look; call 6 is the next boundary.
        TickOrThrow(ref checkpoint, out OperationCanceledException? thrown);
        Assert.IsNotNull(thrown);
    }

    [TestMethod]
    public void Tick_DefaultInterval_Is1024()
    {
        Assert.AreEqual(1024, CancellationCheckpoint.DefaultInterval);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var checkpoint = new CancellationCheckpoint(source.Token);

        for (int i = 0; i < 1023; i++)
        {
            checkpoint.Tick();
        }

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Tick());
    }

    [TestMethod]
    public void Tick_IntervalOfOne_LooksEveryTime()
    {
        using var source = new CancellationTokenSource();
        var checkpoint = new CancellationCheckpoint(source.Token, 1);
        checkpoint.Tick();

        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Tick());
    }

    [TestMethod]
    public void Tick_UncancelledToken_NeverThrows()
    {
        using var source = new CancellationTokenSource();
        var checkpoint = new CancellationCheckpoint(source.Token, 2);

        for (int i = 0; i < 10_000; i++)
        {
            checkpoint.Tick();
        }
    }

    [TestMethod]
    public void Tick_NoneToken_NeverThrows()
    {
        var checkpoint = new CancellationCheckpoint(CancellationToken.None, 1);

        for (int i = 0; i < 100; i++)
        {
            checkpoint.Tick();
        }

        checkpoint.Check();
    }

    [TestMethod]
    public void Tick_DefaultStruct_LooksAtNothingAndNeverThrows()
    {
        CancellationCheckpoint checkpoint = default;

        checkpoint.Tick();
        checkpoint.Check();
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void Constructor_IntervalBelowOne_ThrowsArgumentOutOfRange(int interval)
    {
        ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() => new CancellationCheckpoint(CancellationToken.None, interval));

        Assert.AreEqual("interval", thrown.ParamName);
    }

    [TestMethod]
    public void Tick_CopiesCountOnTheirOwn()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var original = new CancellationCheckpoint(source.Token, 3);
        original.Tick();
        CancellationCheckpoint copy = original;

        // The copy has one tick behind it, so its second tick is the third call and looks at the token.
        copy.Tick();
        TickOrThrow(ref copy, out OperationCanceledException? copyThrown);
        Assert.IsNotNull(copyThrown);

        // The original did not move: it needs two more ticks.
        original.Tick();
        TickOrThrow(ref original, out OperationCanceledException? originalThrown);
        Assert.IsNotNull(originalThrown);
    }

    // ---- Check (FR-DIA-190) ----

    [TestMethod]
    [Requirement("FR-DIA-190")]
    public void Check_CancelledToken_ThrowsAtOnceWhateverTheCount()
    {
        using var source = new CancellationTokenSource();
        var checkpoint = new CancellationCheckpoint(source.Token, 1_000_000);

        checkpoint.Check();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
    }

    [TestMethod]
    [Requirement("FR-DIA-190")]
    public void Check_DoesNotCountAsATick()
    {
        using var source = new CancellationTokenSource();
        var checkpoint = new CancellationCheckpoint(source.Token, 2);
        checkpoint.Check();
        checkpoint.Check();
        checkpoint.Check();
        checkpoint.Tick();
        source.Cancel();

        // Only one tick so far, so the cancellation is not noticed until the second.
        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Tick());
    }

    // ---- Caller's cancellation (FR-DIA-192) ----

    [TestMethod]
    [Requirement("FR-DIA-192")]
    public void Check_Cancelled_CarriesTheCallersToken()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var checkpoint = new CancellationCheckpoint(source.Token);

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());

        Assert.AreEqual(source.Token, thrown.CancellationToken);
    }

    [TestMethod]
    [Requirement("FR-DIA-192")]
    public void Check_CallerCancelsALinkedBudget_CarriesTheCallersTokenNotTheLinkedOne()
    {
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(null, TimeSpan.FromSeconds(5), new TestClock(), 1, caller.Token, budget.Token);

        caller.Cancel();

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
        Assert.AreEqual(caller.Token, thrown.CancellationToken);
        Assert.AreNotEqual(budget.Token, thrown.CancellationToken);
    }

    [TestMethod]
    [Requirement("FR-DIA-192")]
    public void Tick_CallerCancels_NoDiagnosticIsDelivered()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using var caller = new CancellationTokenSource();
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, null, null, 1, caller.Token, caller.Token);
        caller.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Tick());

        Assert.AreEqual(0, sink.Count);
    }

    // ---- Time budget (spec 05 section 6.4, FR-DIA-166) ----

    [TestMethod]
    [Requirement("FR-DIA-166")]
    public void Check_TimerFires_ThrowsResourceLimitExceededWithPs0512()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        using ITimer timer = clock.CreateTimer(_ => budget.Cancel(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        var checkpoint = CancellationCheckpoint.ForBudget(null, TimeSpan.FromSeconds(5), clock, 1, caller.Token, budget.Token);

        checkpoint.Check();
        clock.Advance(TimeSpan.FromSeconds(6));

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());
        Assert.AreEqual("PS0512", thrown.Code.Value);
        Assert.AreEqual(LimitIds.MaxDuration, thrown.LimitId);
        Assert.AreEqual(5000L, thrown.ConfiguredValue);
        Assert.AreEqual(6000L, thrown.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-DIA-166")]
    public void Tick_TimerFires_IsNotAnOperationCanceledException()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(null, TimeSpan.FromMilliseconds(100), clock, 1, caller.Token, budget.Token);
        budget.Cancel();

        Exception thrown = Assert.Throws<ResourceLimitExceededException>(() => checkpoint.Tick());

        Assert.IsNotInstanceOfType<OperationCanceledException>(thrown);
        Assert.IsFalse(caller.IsCancellationRequested);
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void Check_TimerFires_DeliversPs0512BeforeThrowing()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, TimeSpan.FromSeconds(5), clock, 1, caller.Token, budget.Token);
        budget.Cancel();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());

        Diagnostic delivered = sink.Diagnostics.Single();
        Assert.AreEqual("PS0512", delivered.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, delivered.Severity);
        Assert.AreEqual("The operation exceeded its time limit of 00:00:05.", delivered.Message);
    }

    [TestMethod]
    public void Check_TimerFiresBeforeAnyTimePassed_ReportsAtLeastTheConfiguredValueAsObserved()
    {
        var clock = new TestClock();
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(null, TimeSpan.FromSeconds(2), clock, 1, caller.Token, budget.Token);
        budget.Cancel();

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());

        Assert.AreEqual(2000L, thrown.ConfiguredValue);
        Assert.AreEqual(2000L, thrown.ObservedValue);
    }

    [TestMethod]
    public void Check_BudgetCancelledWithoutAMaxDuration_SurfacesAsCancellationOfTheBudgetToken()
    {
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(null, null, null, 1, caller.Token, budget.Token);
        budget.Cancel();

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());

        Assert.AreEqual(budget.Token, thrown.CancellationToken);
    }

    [TestMethod]
    public void Check_CallerAndBudgetBothCancelled_TheCallerWins()
    {
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(null, TimeSpan.FromSeconds(1), new TestClock(), 1, caller.Token, budget.Token);
        budget.Cancel();
        caller.Cancel();

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());

        Assert.AreEqual(caller.Token, thrown.CancellationToken);
    }

    [TestMethod]
    public void ForBudget_NegativeMaxDuration_ThrowsArgumentOutOfRange()
    {
        ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(
            () => CancellationCheckpoint.ForBudget(null, TimeSpan.FromSeconds(-1), null, 1, CancellationToken.None, CancellationToken.None));

        Assert.AreEqual("maxDuration", thrown.ParamName);
    }

    [TestMethod]
    public void ForBudget_IntervalBelowOne_ThrowsArgumentOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CancellationCheckpoint.ForBudget(null, null, null, 0, CancellationToken.None, CancellationToken.None));
    }

    // ---- Abort flag (FR-DIA-045) ----

    [TestMethod]
    [Requirement("FR-DIA-045")]
    public void Check_ReporterAborted_ThrowsDiagnosticAbortedExceptionAfterPs0504()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, abortAt: DiagnosticSeverity.Error);
        reporter.Report(DiagnosticDescriptors.LimitExceeded, arguments: [new("limit", "MaxSlides"), new("configured", "1"), new("observed", "2")]);
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, null, null, 1, CancellationToken.None, CancellationToken.None);

        DiagnosticAbortedException thrown = Assert.ThrowsExactly<DiagnosticAbortedException>(() => checkpoint.Check());

        Assert.AreEqual("PS0504", thrown.Code.Value);
        Assert.AreSame(reporter.AbortDiagnostic, thrown.Diagnostic);
        Assert.AreEqual("PS0511", thrown.Diagnostic.Code.Value);
        CollectionAssert.AreEqual(s_expectedCodes, sink.Diagnostics.Select(d => d.Code.Value).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-045")]
    public void Tick_ReporterAborted_ThrowsAtTheIntervalBoundary()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, abortAt: DiagnosticSeverity.Error);
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, null, null, 3, CancellationToken.None, CancellationToken.None);
        reporter.Report(DiagnosticDescriptors.LimitExceeded, arguments: [new("limit", "L"), new("configured", "1"), new("observed", "2")]);

        checkpoint.Tick();
        checkpoint.Tick();

        Assert.ThrowsExactly<DiagnosticAbortedException>(() => checkpoint.Tick());
    }

    [TestMethod]
    public void Check_ReporterNotAborted_DoesNothing()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, TimeSpan.FromSeconds(1), new TestClock(), 1, CancellationToken.None, CancellationToken.None);

        checkpoint.Check();
        checkpoint.Tick();
    }

    [TestMethod]
    public void Check_AbortedAndCancelled_CancellationOfTheCallerComesFirst()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, abortAt: DiagnosticSeverity.Error);
        reporter.Report(DiagnosticDescriptors.LimitExceeded, arguments: [new("limit", "L"), new("configured", "1"), new("observed", "2")]);
        using var caller = new CancellationTokenSource();
        caller.Cancel();
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, null, null, 1, caller.Token, caller.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
    }

    [TestMethod]
    public void Check_TimerFiredAndAborted_TheTimeLimitComesBeforeTheAbort()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null, abortAt: DiagnosticSeverity.Error);
        reporter.Report(DiagnosticDescriptors.LimitExceeded, arguments: [new("limit", "L"), new("configured", "1"), new("observed", "2")]);
        using var caller = new CancellationTokenSource();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var checkpoint = CancellationCheckpoint.ForBudget(reporter, TimeSpan.FromSeconds(1), new TestClock(), 1, caller.Token, budget.Token);
        budget.Cancel();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => checkpoint.Check());
    }

    private static void TickOrThrow(ref CancellationCheckpoint checkpoint, out OperationCanceledException? thrown)
    {
        try
        {
            checkpoint.Tick();
            thrown = null;
        }
        catch (OperationCanceledException exception)
        {
            thrown = exception;
        }
    }
}
