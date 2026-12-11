// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Progress;

/// <summary>
/// Tests of <see cref="ProgressReporter"/> and <see cref="ProgressScope"/> (T05.03.02, FR-DIA-211 to FR-DIA-214, spec 05 section
/// 6.5): monotonic sequences, throttling on a test clock, the weights of nested phases, the unknown-total cap and the propagation
/// of handler exceptions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-211")]
public sealed class ProgressReporterTests
{
    private const double Tolerance = 1e-9;

    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(50);

    // ---- First and last report (FR-DIA-211) ----

    [TestMethod]
    public void BeginPhase_FirstReport_IsFractionZeroWithThePhase()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());

        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);

        Assert.AreEqual(1, sink.Reports.Count);
        Assert.AreEqual(new ProgressInfo(ProgressPhase.Reading, 0, 0, 10, ProgressUnit.Parts), sink.Reports[0]);
    }

    [TestMethod]
    public void Complete_AfterTheLastPhase_ReportsExactlyOneAsTheLastReport()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);

        using (ProgressScope reading = reporter.BeginPhase(ProgressPhase.Reading, 0.85, 4, ProgressUnit.Parts))
        {
            Step(reading, clock, 4);
            reading.Complete();
        }

        using (ProgressScope resolving = reporter.BeginPhase(ProgressPhase.Resolving, 0.15, null, ProgressUnit.Items))
        {
            resolving.Advance();
            resolving.Complete();
        }

        reporter.Complete();

        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
        Assert.AreEqual(ProgressPhase.Resolving, sink.Reports[^1].Phase);
        Assert.AreEqual(0.0, sink.Reports[0].Fraction);
    }

    [TestMethod]
    public void Complete_WhenOpenScopesRemain_ReportsOneWithTheLastTouchedPhase()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Writing, 1, 10, ProgressUnit.Parts);

        reporter.Complete();

        ProgressInfo last = sink.Reports[^1];
        Assert.AreEqual(2, sink.Reports.Count);
        Assert.AreEqual(1.0, last.Fraction);
        Assert.AreEqual(ProgressPhase.Writing, last.Phase);
        Assert.AreEqual(10, last.Completed);
    }

    [TestMethod]
    public void Complete_WhenTheLastReportWasAlreadyTheFinalOne_DoesNotRepeatIt()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Writing, 1, 10, ProgressUnit.Parts);
        reporter.Complete();
        int count = sink.Reports.Count;

        reporter.Complete();

        Assert.AreEqual(count, sink.Reports.Count);
    }

    [TestMethod]
    public void Complete_WithoutAnyPhase_ReportsNothing()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());

        reporter.Complete();

        Assert.AreEqual(0, sink.Reports.Count);
    }

    [TestMethod]
    public void Dispose_OfAFailedPhase_DoesNotReportCompletion()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);

        try
        {
            using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 100, ProgressUnit.Parts);
            Step(scope, clock, 40);
            throw new InvalidOperationException("The operation failed.");
        }
        catch (InvalidOperationException)
        {
            // The scope was disposed while the exception propagated.
        }

        Assert.IsTrue(sink.Reports.All(report => report.Fraction < 1));
    }

    [TestMethod]
    public void Complete_WhenTheWeightsLeaveARemainder_StillEndsAtOne()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using (ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 0.4, 1, ProgressUnit.Parts))
        {
            scope.Complete();
        }

        reporter.Complete();

        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
    }

    // ---- Monotonic sequences (FR-DIA-211) ----

    [TestMethod]
    public void Reports_OverARun_AreWithinZeroAndOneAndNeverDecrease()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        var random = new Random(20261211);

        using (ProgressScope reading = reporter.BeginPhase(ProgressPhase.Reading, 0.5, 5000, ProgressUnit.Parts))
        {
            for (int i = 0; i < 5000; i++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(random.Next(0, 40)));
                reading.Advance(1, "/ppt/slides/slide" + i + ".xml", i);
            }

            reading.Complete();
        }

        using (ProgressScope resolving = reporter.BeginPhase(ProgressPhase.Resolving, 0.3, null, ProgressUnit.Items))
        {
            for (int i = 0; i < 300; i++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(random.Next(0, 40)));
                resolving.Advance();
            }

            resolving.Complete();
        }

        using (ProgressScope writing = reporter.BeginPhase(ProgressPhase.Writing, 0.2, 1000, ProgressUnit.Bytes))
        {
            for (int i = 0; i < 200; i++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(random.Next(0, 40)));
                writing.SetCompleted(random.Next(0, 1200));
            }

            writing.Complete();
        }

        reporter.Complete();

        AssertMonotonic(sink.Reports);
        Assert.AreEqual(0.0, sink.Reports[0].Fraction);
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
    }

    [TestMethod]
    public void Advance_OnAParentAfterANestedPhaseReported_NeverPullsTheFractionBack()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope parent = reporter.BeginPhase(ProgressPhase.Exporting, 1, 100, ProgressUnit.Pages);
        using (ProgressScope child = parent.BeginPhase(ProgressPhase.Rendering, 0.8, 10, ProgressUnit.Slides))
        {
            Step(child, clock, 10);
            child.Complete();
        }

        double reached = sink.Reports[^1].Fraction;
        clock.Advance(TimeSpan.FromSeconds(1));
        parent.Advance(50);

        AssertMonotonic(sink.Reports);
        Assert.IsTrue(sink.Reports[^1].Fraction >= reached);
    }

    // ---- Weights of nested phases (FR-DIA-213, spec 05 section 6.5) ----

    [TestMethod]
    [Requirement("FR-DIA-213")]
    public void BeginPhase_ThreeNestedPhases_SubdivideTheirParentsWeight()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);

        // The first top-level phase is 40% of the operation and holds three nested phases of 0.2, 0.3 and 0.5 of its own span.
        using ProgressScope export = reporter.BeginPhase(ProgressPhase.Exporting, 0.4, null, ProgressUnit.Items);
        using (ProgressScope one = export.BeginPhase(ProgressPhase.Reading, 0.2, 10, ProgressUnit.Parts))
        {
            AssertReport(sink, ProgressPhase.Reading, 0.0);
            clock.Advance(s_interval);
            one.Advance(10);
            AssertReport(sink, ProgressPhase.Reading, 0.4 * 0.2);
            one.Complete();
        }

        using (ProgressScope two = export.BeginPhase(ProgressPhase.Compressing, 0.3, 4, ProgressUnit.Bytes))
        {
            AssertReport(sink, ProgressPhase.Compressing, 0.4 * 0.2);
            clock.Advance(s_interval);
            two.Advance(2);
            AssertReport(sink, ProgressPhase.Compressing, 0.4 * (0.2 + (0.3 * 0.5)));
            two.Complete();
        }

        using (ProgressScope three = export.BeginPhase(ProgressPhase.Writing, 0.5, 8, ProgressUnit.Bytes))
        {
            AssertReport(sink, ProgressPhase.Writing, 0.4 * 0.5);
            clock.Advance(s_interval);
            three.Advance(8);
            AssertReport(sink, ProgressPhase.Writing, 0.4);
            three.Complete();
        }

        export.Complete();

        // The second top-level phase starts where the first one's span ends.
        using ProgressScope resolve = reporter.BeginPhase(ProgressPhase.Resolving, 0.6, 5, ProgressUnit.Items);
        AssertReport(sink, ProgressPhase.Resolving, 0.4);
        clock.Advance(s_interval);
        resolve.Advance(5);
        AssertReport(sink, ProgressPhase.Resolving, 1.0);
    }

    [TestMethod]
    [Requirement("FR-DIA-213")]
    public void BeginPhase_NestedPhaseInsideANestedPhase_MultipliesTheWeights()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope outer = reporter.BeginPhase(ProgressPhase.Exporting, 0.5, null, ProgressUnit.Items);
        using ProgressScope middle = outer.BeginPhase(ProgressPhase.Rendering, 0.5, null, ProgressUnit.Items);
        using ProgressScope inner = middle.BeginPhase(ProgressPhase.Compressing, 0.5, 2, ProgressUnit.Bytes);

        clock.Advance(s_interval);
        inner.Advance(2);

        AssertReport(sink, ProgressPhase.Compressing, 0.5 * 0.5 * 0.5);
    }

    [TestMethod]
    [Requirement("FR-DIA-213")]
    public void BeginPhase_WeightsThatOverrunTheirSpan_AreRejectedAndLeaveTheStateUsable()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());
        using (reporter.BeginPhase(ProgressPhase.Reading, 0.7, 1, ProgressUnit.Parts))
        {
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Writing, 0.31, 1, ProgressUnit.Parts));
        using ProgressScope rest = reporter.BeginPhase(ProgressPhase.Writing, 0.3, 1, ProgressUnit.Parts);

        Assert.AreEqual(ProgressPhase.Writing, rest.Phase);
    }

    [TestMethod]
    [Requirement("FR-DIA-213")]
    public void BeginPhase_TenTenthsAndAZeroWeightPhase_FitWithinTheSpan()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());

        for (int i = 0; i < 10; i++)
        {
            using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Applying, 0.1, 1, ProgressUnit.Operations);
            scope.Complete();
        }

        using ProgressScope empty = reporter.BeginPhase(ProgressPhase.Applying, 0, 1, ProgressUnit.Operations);
        Assert.AreEqual(ProgressUnit.Operations, empty.Unit);
    }

    // ---- Unknown total (spec 05 section 6.5) ----

    [TestMethod]
    public void Advance_UnknownTotal_StepsOnePercentPerCallAndCapsAtNinetyPercent()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, null, ProgressUnit.Parts);

        clock.Advance(s_interval);
        scope.Advance(1000);
        Assert.AreEqual(0.01, sink.Reports[^1].Fraction, Tolerance);

        for (int i = 0; i < 500; i++)
        {
            clock.Advance(s_interval);
            scope.Advance();
        }

        Assert.AreEqual(0.9, sink.Reports[^1].Fraction, Tolerance);
        Assert.IsTrue(sink.Reports.All(report => report.Fraction <= 0.9 + Tolerance));

        scope.Complete();
        reporter.Complete();

        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
        Assert.IsNull(sink.Reports[^1].Total);
    }

    [TestMethod]
    public void Advance_UnknownTotalInAPartialSpan_CapsAtNinetyPercentOfThatSpan()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 0.5, null, ProgressUnit.Parts);

        for (int i = 0; i < 200; i++)
        {
            clock.Advance(s_interval);
            scope.Advance();
        }

        Assert.AreEqual(0.45, sink.Reports[^1].Fraction, Tolerance);
    }

    // ---- Throttling (FR-DIA-212) ----

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Advance_WithoutTimePassing_DoesNotReportEvenWhenTheFractionJumps()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 100, ProgressUnit.Parts);

        scope.Advance(50);

        Assert.AreEqual(1, sink.Reports.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Advance_TimePassedButTheFractionGrewLessThanOnePercent_DoesNotReport()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1000, ProgressUnit.Parts);

        clock.Advance(TimeSpan.FromSeconds(10));
        scope.Advance(9);

        Assert.AreEqual(1, sink.Reports.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Advance_ExactlyOnePercentAndExactlyFiftyMilliseconds_Reports()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1000, ProgressUnit.Parts);

        clock.Advance(s_interval - TimeSpan.FromTicks(1));
        scope.Advance(10);
        Assert.AreEqual(1, sink.Reports.Count, "49.9999 ms is too early.");

        clock.Advance(TimeSpan.FromTicks(1));
        scope.Advance(0);
        Assert.AreEqual(2, sink.Reports.Count, "50 ms and 0.01 is the threshold.");
        Assert.AreEqual(0.01, sink.Reports[1].Fraction, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Advance_AfterAReport_MeasuresTheNextIntervalFromThatReport()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 100, ProgressUnit.Parts);

        clock.Advance(s_interval);
        scope.Advance(10);
        clock.Advance(TimeSpan.FromMilliseconds(30));
        scope.Advance(10);
        Assert.AreEqual(2, sink.Reports.Count);

        clock.Advance(TimeSpan.FromMilliseconds(20));
        scope.Advance(0);
        Assert.AreEqual(3, sink.Reports.Count);
        Assert.AreEqual(0.2, sink.Reports[2].Fraction, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Advance_ThousandStepsTenMillisecondsApart_DeliversTheExpectedNumberOfReports()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1000, ProgressUnit.Parts);

        for (int i = 0; i < 1000; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(10));
            scope.Advance();
        }

        scope.Complete();
        reporter.Complete();

        // One for the phase, one per 10 steps (0.01 and 100 ms), and nothing more for the completion of an already final report.
        Assert.AreEqual(101, sink.Reports.Count);
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
        AssertMonotonic(sink.Reports);
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void BeginPhase_AlwaysReportsEvenWithoutTimeOrFractionChange()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());

        using (ProgressScope one = reporter.BeginPhase(ProgressPhase.Opening, 0, 1, ProgressUnit.Parts))
        {
            one.Complete();
        }

        using (ProgressScope two = reporter.BeginPhase(ProgressPhase.Reading, 0, 1, ProgressUnit.Parts))
        {
            using ProgressScope nested = two.BeginPhase(ProgressPhase.Decrypting, 1, 1, ProgressUnit.Parts);
            Assert.AreEqual(ProgressPhase.Decrypting, nested.Phase);
        }

        CollectionAssert.AreEqual(
            new[] { ProgressPhase.Opening, ProgressPhase.Reading, ProgressPhase.Decrypting },
            sink.Reports.Select(report => report.Phase).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Complete_OfTheReporter_IsNotThrottled()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 100, ProgressUnit.Parts);
        scope.Advance(99);

        reporter.Complete();

        Assert.AreEqual(2, sink.Reports.Count);
        Assert.AreEqual(1.0, sink.Reports[1].Fraction);
        Assert.AreEqual(100, sink.Reports[1].Completed);
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Throttle_ThresholdsAreThoseOfTheSpec()
    {
        Assert.AreEqual(0.01, ProgressReporter.MinFractionDelta);
        Assert.AreEqual(TimeSpan.FromMilliseconds(50), ProgressReporter.MinInterval);
    }

    // ---- Report content ----

    [TestMethod]
    public void Advance_CarriesTheCurrentItemAndTheSlideIndexIntoTheReport()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 10, ProgressUnit.Slides);

        clock.Advance(s_interval);
        scope.Advance(3, "slide3.xml", 2);

        Assert.AreEqual(new ProgressInfo(ProgressPhase.Rendering, 0.3, 3, 10, ProgressUnit.Slides, "slide3.xml", 2), sink.Reports[^1]);
    }

    [TestMethod]
    public void Advance_PastTheTotal_ClampsCompletedAndTheFraction()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);

        clock.Advance(s_interval);
        scope.Advance(25);

        Assert.AreEqual(10, sink.Reports[^1].Completed);
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
        Assert.AreEqual(10, scope.Completed);
        Assert.AreEqual(10L, scope.Total);
    }

    [TestMethod]
    public void SetCompleted_BelowTheCurrentCount_IsIgnored()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Writing, 1, 1000, ProgressUnit.Bytes);

        clock.Advance(s_interval);
        scope.SetCompleted(500);
        clock.Advance(s_interval);
        scope.SetCompleted(100);

        Assert.AreEqual(500, scope.Completed);
        Assert.AreEqual(2, sink.Reports.Count);
    }

    [TestMethod]
    public void Advance_ZeroTotal_StaysAtTheStartUntilComplete()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Applying, 1, 0, ProgressUnit.Operations);

        clock.Advance(s_interval);
        scope.Advance();
        scope.Complete();

        Assert.AreEqual(0.0, sink.Reports[0].Fraction);
        Assert.AreEqual(2, sink.Reports.Count);
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
    }

    [TestMethod]
    public void Advance_HugeDeltas_SaturateInsteadOfOverflowing()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, null, ProgressUnit.Bytes);

        scope.Advance(long.MaxValue);
        scope.Advance(long.MaxValue);

        Assert.AreEqual(long.MaxValue, scope.Completed);
    }

    // ---- Handler exceptions (FR-DIA-214) ----

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void Advance_WhenTheHandlerThrows_ThePropagatedExceptionIsTheHandlers()
    {
        var failure = new InvalidOperationException("The handler failed.");
        var sink = new ThrowingSink(failAt: 3, failure);
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1000, ProgressUnit.Parts);

        clock.Advance(s_interval);
        scope.Advance(100);

        clock.Advance(s_interval);
        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => scope.Advance(100));
        Assert.AreSame(failure, thrown);
        Assert.AreEqual(3, sink.Calls);
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void BeginPhase_WhenTheHandlerThrows_PropagatesAndTheReporterStaysUsable()
    {
        var failure = new InvalidOperationException("The handler failed.");
        var sink = new ThrowingSink(failAt: 1, failure);
        var reporter = new ProgressReporter(sink, new TestClock());

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => reporter.BeginPhase(ProgressPhase.Reading, 0.5, 1, ProgressUnit.Parts));
        Assert.AreSame(failure, thrown);

        using ProgressScope next = reporter.BeginPhase(ProgressPhase.Writing, 0.5, 1, ProgressUnit.Parts);
        Assert.AreEqual(2, sink.Calls);
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void Complete_WhenTheHandlerThrows_Propagates()
    {
        var failure = new InvalidOperationException("The handler failed.");
        var sink = new ThrowingSink(failAt: 2, failure);
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1, ProgressUnit.Parts);

        Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() => reporter.Complete()));
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void ScopeComplete_WhenTheHandlerThrows_PropagatesAndDisposeStillDoesNotThrow()
    {
        var failure = new InvalidOperationException("The handler failed.");
        var sink = new ThrowingSink(failAt: 2, failure);
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1, ProgressUnit.Parts);
        clock.Advance(s_interval);

        Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() => scope.Complete()));
        scope.Dispose();
        scope.Dispose();
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void Reports_AreDeliveredSynchronouslyOnTheCallingThread()
    {
        int threadOfCall = Environment.CurrentManagedThreadId;
        var threads = new List<int>();
        var reporter = new ProgressReporter(new DelegateSink(_ => threads.Add(Environment.CurrentManagedThreadId)), new TestClock());

        using (ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 1, ProgressUnit.Parts))
        {
            Assert.AreEqual(1, threads.Count, "BeginPhase returns after the handler ran.");
            scope.Complete();
        }

        reporter.Complete();

        Assert.IsTrue(threads.All(thread => thread == threadOfCall));
    }

    // ---- No sink ----

    [TestMethod]
    public void NoSink_WholeRunWorksAndStillValidatesWeights()
    {
        var reporter = new ProgressReporter(null, new TestClock());

        using (ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 0.9, 10, ProgressUnit.Parts))
        {
            scope.Advance(5, "a.xml", 1);
            scope.Complete();
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Writing, 0.2, 1, ProgressUnit.Parts));
        reporter.Complete();
    }

    // ---- Argument and state validation ----

    [TestMethod]
    public void Constructor_NullTime_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ProgressReporter(new RecordingSink(), null!));
    }

    [TestMethod]
    public void BeginPhase_InvalidArguments_Throw()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Reading, -0.1, 1, ProgressUnit.Parts));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Reading, 1.1, 1, ProgressUnit.Parts));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Reading, double.NaN, 1, ProgressUnit.Parts));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Reading, 1, -1, ProgressUnit.Parts));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase((ProgressPhase)99, 1, 1, ProgressUnit.Parts));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reporter.BeginPhase(ProgressPhase.Reading, 1, 1, (ProgressUnit)99));
    }

    [TestMethod]
    public void Advance_NegativeArguments_Throw()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scope.Advance(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scope.SetCompleted(-1));
    }

    [TestMethod]
    public void Scope_AfterDispose_RejectsFurtherUse()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);
        scope.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => scope.Advance());
        Assert.ThrowsExactly<ObjectDisposedException>(() => scope.Complete());
        Assert.ThrowsExactly<ObjectDisposedException>(() => scope.BeginPhase(ProgressPhase.Writing, 1, 1, ProgressUnit.Parts));
        Assert.AreEqual(1, sink.Reports.Count, "Dispose reports nothing.");
    }

    [TestMethod]
    public void Scope_AfterComplete_RejectsAdvanceAndNestedPhasesButCompleteIsIdempotent()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);
        scope.Complete();
        int count = sink.Reports.Count;

        scope.Complete();

        Assert.AreEqual(count, sink.Reports.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => scope.Advance());
        Assert.ThrowsExactly<InvalidOperationException>(() => scope.BeginPhase(ProgressPhase.Writing, 1, 1, ProgressUnit.Parts));
    }

    [TestMethod]
    public void Reporter_AfterComplete_RejectsNewPhasesAndAdvance()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 0.5, 10, ProgressUnit.Parts);
        reporter.Complete();

        Assert.ThrowsExactly<InvalidOperationException>(() => reporter.BeginPhase(ProgressPhase.Writing, 0.5, 1, ProgressUnit.Parts));
        Assert.ThrowsExactly<InvalidOperationException>(() => scope.Advance());
        scope.Dispose();
    }

    // ---- Threads (FR-DIA-217 builds on this) ----

    [TestMethod]
    [Requirement("FR-DIA-217")]
    public void Advance_FromEightThreads_DeliversAMonotonicSequenceEndingAtOne()
    {
        const int Workers = 8;
        const int PerWorker = 2000;
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, TimeProvider.System);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, Workers * PerWorker, ProgressUnit.Pages);

        Parallel.For(0, Workers, new ParallelOptions { MaxDegreeOfParallelism = Workers }, _ =>
        {
            for (int i = 0; i < PerWorker; i++)
            {
                scope.Advance();
                if (i % 100 == 0)
                {
                    Thread.Sleep(1);
                }
            }
        });

        scope.Complete();
        reporter.Complete();

        AssertMonotonic(sink.Reports);
        Assert.AreEqual(Workers * PerWorker, scope.Completed);
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
    }

    // ---- Helpers ----

    // Moves the clock past the throttle between steps so that every step is reported.
    private static void Step(ProgressScope scope, TestClock clock, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            clock.Advance(s_interval);
            scope.Advance();
        }
    }

    private static void AssertReport(RecordingSink sink, ProgressPhase phase, double fraction)
    {
        ProgressInfo last = sink.Reports[^1];
        Assert.AreEqual(phase, last.Phase);
        Assert.AreEqual(fraction, last.Fraction, Tolerance);
    }

    private static void AssertMonotonic(List<ProgressInfo> reports)
    {
        double previous = 0;
        foreach (ProgressInfo report in reports)
        {
            Assert.IsTrue(report.Fraction is >= 0 and <= 1, "A fraction must be in [0, 1].");
            Assert.IsTrue(report.Fraction >= previous, "A fraction must not decrease.");
            previous = report.Fraction;
        }
    }

    private sealed class RecordingSink : IProgress<ProgressInfo>
    {
        private readonly object _gate = new();
        private readonly List<ProgressInfo> _reports = [];

        public List<ProgressInfo> Reports
        {
            get
            {
                lock (_gate)
                {
                    return [.. _reports];
                }
            }
        }

        public void Report(ProgressInfo value)
        {
            lock (_gate)
            {
                _reports.Add(value);
            }
        }
    }

    private sealed class ThrowingSink(int failAt, Exception failure) : IProgress<ProgressInfo>
    {
        public int Calls { get; private set; }

        public void Report(ProgressInfo value)
        {
            Calls++;
            if (Calls == failAt)
            {
                throw failure;
            }
        }
    }

    private sealed class DelegateSink(Action<ProgressInfo> action) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            action(value);
        }
    }
}
