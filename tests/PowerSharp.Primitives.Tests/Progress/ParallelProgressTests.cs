// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Progress;

/// <summary>
/// Tests of <see cref="ParallelProgress"/> (T05.10.02, FR-DIA-217, FR-DIA-212): the counters of parallel workers feed one phase of
/// one reporter, whose fractions stay monotonic across threads and follow the throttling rules.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-217")]
public sealed class ParallelProgressTests
{
    private const int WorkerCount = 8;

    // ---------------------------------------------------------------- Aggregation across 8 workers

    [TestMethod]
    public void EightWorkers_ReportMonotonicFractionsThatEndAtOne()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new SteppingClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 8_000, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);

        RunWorkers(parallel, unitsPerWorker: 1_000);
        parallel.Complete();
        reporter.Complete();

        List<ProgressInfo> reports = sink.Reports;
        Assert.IsGreaterThan(10, reports.Count, "The stepping clock lets every growth of 0.01 through.");
        Assert.AreEqual(0.0, reports[0].Fraction);
        Assert.AreEqual(1.0, reports[^1].Fraction);
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.IsTrue(reports[i].Fraction >= reports[i - 1].Fraction, $"Fraction fell at report {i}: {reports[i - 1].Fraction} then {reports[i].Fraction}.");
            Assert.IsTrue(reports[i].Completed >= reports[i - 1].Completed, $"Completed fell at report {i}.");
            Assert.IsTrue(reports[i].Fraction is >= 0 and <= 1);
        }

        Assert.AreEqual(8_000, parallel.Completed);
        Assert.AreEqual(WorkerCount, parallel.WorkerCount);
    }

    [TestMethod]
    [DoNotParallelize] // Its threads must get processors: with the other tests of the assembly they wait longer for one than the limit allows.
    public void EightWorkers_WithSeveralRuns_AlwaysEndWithTheSameTotals()
    {
        for (int run = 0; run < 5; run++)
        {
            var sink = new RecordingSink();
            var reporter = new ProgressReporter(sink, new SteppingClock());
            using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 4_000, ProgressUnit.Slides);
            var parallel = new ParallelProgress(scope);

            RunWorkers(parallel, unitsPerWorker: 500);
            parallel.Complete();
            reporter.Complete();

            Assert.AreEqual(4_000, parallel.Completed);
            Assert.AreEqual(4_000, scope.Completed);
            Assert.AreEqual(new ProgressInfo(ProgressPhase.Rendering, 1, 4_000, 4_000, ProgressUnit.Slides), sink.Reports[^1] with { CurrentItem = null, SlideIndex = null });
        }
    }

    [TestMethod]
    public void EightWorkers_WithAnUnknownTotal_StayMonotonicAndBelowTheCapUntilComplete()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new SteppingClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Resolving, 1, null, ProgressUnit.Items);
        var parallel = new ParallelProgress(scope);

        RunWorkers(parallel, unitsPerWorker: 50);

        List<ProgressInfo> reports = sink.Reports;
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.IsTrue(reports[i].Fraction >= reports[i - 1].Fraction);
        }

        Assert.IsTrue(reports[^1].Fraction <= 0.9 + 1e-9, "An unknown total stops at 90% of the phase until it completes.");
        Assert.AreEqual(400, parallel.Completed);

        parallel.Complete();
        reporter.Complete();
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
    }

    [TestMethod]
    public void EightWorkers_InsideALargerOperation_KeepTheOperationFractionMonotonic()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new SteppingClock());
        using (ProgressScope reading = reporter.BeginPhase(ProgressPhase.Reading, 0.2, 1, ProgressUnit.Parts))
        {
            reading.Advance();
            reading.Complete();
        }

        using (ProgressScope rendering = reporter.BeginPhase(ProgressPhase.Rendering, 0.8, 2_400, ProgressUnit.Slides))
        {
            var parallel = new ParallelProgress(rendering);
            RunWorkers(parallel, unitsPerWorker: 300);
            parallel.Complete();
        }

        reporter.Complete();

        List<ProgressInfo> reports = sink.Reports;
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.IsTrue(reports[i].Fraction >= reports[i - 1].Fraction);
        }

        Assert.AreEqual(1.0, reports[^1].Fraction);
        Assert.IsTrue(reports.Any(static report => report.Phase == ProgressPhase.Rendering && report.Fraction is > 0.2 and < 1));
    }

    // ---------------------------------------------------------------- Throttling

    [TestMethod]
    public void FrozenClock_PublishesOnlyTheStartUntilTheReporterCompletes()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 800, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);

        RunWorkers(parallel, unitsPerWorker: 100);

        Assert.AreEqual(1, sink.Reports.Count, "Fewer than 50 ms passed, so only the start was reported.");
        Assert.AreEqual(800, parallel.Completed);

        reporter.Complete();
        Assert.AreEqual(2, sink.Reports.Count);
        Assert.AreEqual(1.0, sink.Reports[^1].Fraction);
        Assert.AreEqual(800, sink.Reports[^1].Completed);
    }

    [TestMethod]
    public void SlowClock_ThrottlesByTheMinimumFractionAndInterval()
    {
        var sink = new RecordingSink();
        var clock = new TestClock();
        var reporter = new ProgressReporter(sink, clock);
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 1_000, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);
        ParallelProgress.Worker one = parallel.CreateWorker();
        ParallelProgress.Worker two = parallel.CreateWorker();

        clock.Advance(TimeSpan.FromSeconds(1));
        one.Advance(5);
        two.Advance(4);
        Assert.AreEqual(1, sink.Reports.Count, "9 of 1000 is below the growth of 0.01.");

        two.Advance(1);
        Assert.AreEqual(2, sink.Reports.Count);
        Assert.AreEqual(10, sink.Reports[^1].Completed);

        two.Advance(50);
        Assert.AreEqual(2, sink.Reports.Count, "The interval of 50 ms has not passed since the last report.");

        clock.Advance(TimeSpan.FromMilliseconds(50));
        one.Advance();
        Assert.AreEqual(3, sink.Reports.Count);
        Assert.AreEqual(61, sink.Reports[^1].Completed);
    }

    // ---------------------------------------------------------------- Counters

    [TestMethod]
    public void Completed_IsTheSumOfTheWorkersAndNeverDecreases()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 100, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);
        ParallelProgress.Worker one = parallel.CreateWorker();
        ParallelProgress.Worker two = parallel.CreateWorker();

        one.Advance(3);
        two.Advance(4);
        Assert.AreEqual(7, parallel.Completed);
        Assert.AreEqual(3, one.Completed);
        Assert.AreEqual(4, two.Completed);
        Assert.AreEqual(7, scope.Completed);

        ParallelProgress.Worker three = parallel.CreateWorker();
        three.Advance(0);
        one.Advance();
        Assert.AreEqual(8, parallel.Completed);
        Assert.AreEqual(3, parallel.WorkerCount);
    }

    [TestMethod]
    public void Advance_BeyondTheTotal_IsClampedByTheScope()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new SteppingClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 10, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);

        parallel.CreateWorker().Advance(8);
        parallel.CreateWorker().Advance(8);

        Assert.AreEqual(16, parallel.Completed);
        Assert.AreEqual(10, scope.Completed);
        Assert.IsTrue(sink.Reports.All(static report => report.Fraction <= 1));
    }

    [TestMethod]
    public void Advance_PassesTheCurrentItemAndSlideIndexToTheReport()
    {
        var sink = new RecordingSink();
        var reporter = new ProgressReporter(sink, new SteppingClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 10, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);

        parallel.CreateWorker().Advance(5, "ppt/slides/slide6.xml", 5);

        ProgressInfo last = sink.Reports[^1];
        Assert.AreEqual("ppt/slides/slide6.xml", last.CurrentItem);
        Assert.AreEqual(5, last.SlideIndex);
        Assert.AreEqual(5, last.Completed);
    }

    // ---------------------------------------------------------------- Errors

    [TestMethod]
    public void Advance_WithANegativeDelta_Throws()
    {
        var reporter = new ProgressReporter(null, new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 10, ProgressUnit.Slides);
        ParallelProgress.Worker worker = new ParallelProgress(scope).CreateWorker();

        Assert.Throws<ArgumentOutOfRangeException>(() => worker.Advance(-1));
        Assert.AreEqual(0, worker.Completed);
    }

    [TestMethod]
    public void Constructor_WithoutAScope_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ParallelProgress(null!));
    }

    [TestMethod]
    public void Advance_AfterTheSharedPhaseCompleted_Throws()
    {
        var reporter = new ProgressReporter(new RecordingSink(), new TestClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 10, ProgressUnit.Slides);
        var parallel = new ParallelProgress(scope);
        ParallelProgress.Worker worker = parallel.CreateWorker();
        worker.Advance(10);
        parallel.Complete();

        Assert.Throws<InvalidOperationException>(() => worker.Advance());
    }

    [TestMethod]
    public void Advance_WhenTheHandlerThrows_PropagatesToTheWorkerAndKeepsTheCounts()
    {
        var failure = new InvalidOperationException("The handler failed.");
        var reporter = new ProgressReporter(new ThrowingSink(failure, failAt: 2), new SteppingClock());
        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Rendering, 1, 100, ProgressUnit.Slides);
        ParallelProgress.Worker worker = new ParallelProgress(scope).CreateWorker();

        InvalidOperationException caught = Assert.Throws<InvalidOperationException>(() => worker.Advance(50));

        Assert.AreSame(failure, caught);
        Assert.AreEqual(50, worker.Completed);
    }

    // ---------------------------------------------------------------- Helpers

    private static void RunWorkers(ParallelProgress parallel, int unitsPerWorker)
    {
        using var start = new Barrier(WorkerCount);
        var threads = new Thread[WorkerCount];
        Exception? failure = null;
        for (int w = 0; w < WorkerCount; w++)
        {
            ParallelProgress.Worker worker = parallel.CreateWorker();
            int index = w;
            threads[w] = new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    for (int i = 0; i < unitsPerWorker; i++)
                    {
                        worker.Advance(1, "slide" + index, i);
                    }
                }
                catch (Exception ex)
                {
                    Interlocked.CompareExchange(ref failure, ex, null);
                }
            });
            threads[w].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        if (failure is not null)
        {
            Assert.Fail("A worker failed: " + failure);
        }
    }

    /// <summary>A clock that moves 60 ms forward at every reading, from any thread, so that the 50 ms throttle never holds a report back.</summary>
    private sealed class SteppingClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp()
        {
            return Interlocked.Add(ref _timestamp, 60);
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

    private sealed class ThrowingSink(Exception failure, int failAt = 1) : IProgress<ProgressInfo>
    {
        private int _calls;

        public void Report(ProgressInfo value)
        {
            if (++_calls == failAt)
            {
                throw failure;
            }
        }
    }
}
