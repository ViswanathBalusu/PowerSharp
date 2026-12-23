// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Operations.ProbeEngine;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Progress and cancellation of a batch (T38.11.05, FR-AIX-143, FR-DIA-196, FR-DIA-210 to FR-DIA-214).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-143")]
[Requirement("FR-DIA-196")]
public sealed class CancellationTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Apply_CancelledInTheSecondOperation_RollsBackTheWholeBatch(bool atomic)
    {
        using Presentation deck = Deck();
        using var source = new CancellationTokenSource();
        OperationEngine engine = Create((operation, context) =>
        {
            _ = AddTextShape(AddSlide(context.Presentation), "new");
            if (operation.N == 1)
            {
                source.Cancel();
                context.Scope.Cancellation.ThrowIfCancellationRequested();
            }
        });
        var dump = new ModelStateDump();
        string before = dump.Dump(deck);
        long version = deck.Version;

        ApplyResult result = engine.Apply(deck, Batch(3), new ApplyOptions(Atomic: atomic, Lint: true), source.Token);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("RolledBack,RolledBack,Skipped", Statuses(result));
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA0502", error.Code);
        Assert.IsNull(error.OperationIndex);
        Assert.StartsWith("The batch was cancelled and rolled back.", error.Message);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(version, result.VersionAfter);
        Assert.IsNull(result.Lint);
        Assert.IsNull(DeckTransaction.GetOpen(deck));
        ModelStateDump.AssertSame(before, dump.Dump(deck));
    }

    [TestMethod]
    public void Apply_AfterACancelledBatch_AssignsTheSameIdsAsWithoutIt()
    {
        using Presentation cancelled = Deck();
        using Presentation plain = Deck();
        using var source = new CancellationTokenSource();
        OperationEngine adding = Create(static (_, context) => context.ReportCreated(ElementRef.Of(AddTextShape(AddSlide(context.Presentation)))));
        OperationEngine stop = Create((operation, context) =>
        {
            _ = AddTextShape(AddSlide(context.Presentation));
            source.Cancel();
        });

        _ = stop.Apply(cancelled, Batch(1), null, source.Token);

        Assert.AreEqual(
            adding.Apply(plain, Batch(1)).Operations[0].Created[0].ToString(),
            adding.Apply(cancelled, Batch(1)).Operations[0].Created[0].ToString());
    }

    [TestMethod]
    public void Apply_CancelledBefore_RunsNothing()
    {
        using Presentation deck = Deck();
        int calls = 0;
        OperationEngine engine = Create((_, _) => calls++);
        var cancelled = new CancellationToken(canceled: true);

        ApplyResult typed = engine.Apply(deck, Batch(2), null, cancelled);
        ApplyResult json = engine.ApplyJson(deck, """{"ops":[{"op":"probe"}]}""", null, null, null, cancelled);
        ApplyResult bytes = engine.ApplyJson(deck, """{"ops":[{"op":"probe"}]}"""u8.ToArray(), null, null, null, cancelled);
        ApplyResult entry = deck.Apply([], null, cancelled);

        Assert.AreEqual(0, calls);
        foreach (ApplyResult result in new[] { typed, json, bytes, entry })
        {
            Assert.AreEqual(ApplyStatus.Rejected, result.Status);
            Assert.AreEqual("PSA0502", Assert.ContainsSingle(result.Errors).Code);
        }

        Assert.AreEqual("Skipped,Skipped", Statuses(typed));
    }

    [TestMethod]
    public void Apply_OperationThatThrowsCancellationOfItsOwn_IsAnInternalError()
    {
        using Presentation deck = Deck();

        ApplyResult result = Create(static (_, _) => throw new OperationCanceledException()).Apply(deck, Batch(1), null, CancellationToken.None);

        Assert.AreEqual("PSA3809", Assert.ContainsSingle(result.Errors).Code);
    }

    [TestMethod]
    public void Apply_CancelledByTheLastProgressReport_IsStillCommitted()
    {
        using Presentation deck = Deck();
        using var source = new CancellationTokenSource();
        var options = new ApplyOptions { Progress = new Handler(info => { if (info.Fraction == 1) { source.Cancel(); } }) };

        ApplyResult result = Create(Rename).Apply(deck, [new ProbeOperation { Target = ShapeRef(deck), N = 7 }], options, source.Token);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual("n7", ShapeOf(deck).Name);
    }

    [TestMethod]
    public void Apply_ReportsProgressPerOperationAndFromInsideLongOnes()
    {
        using Presentation deck = Deck();
        var clock = new TestClock();
        var reports = new List<ProgressInfo>();
        IProgress<ProgressInfo>? late = null;
        OperationEngine engine = Create((operation, context) =>
        {
            late?.Report(new ProgressInfo(ProgressPhase.Importing, 1, 1, 1, ProgressUnit.Slides));
            late = context.Progress;
            clock.Advance(TimeSpan.FromSeconds(1));
            context.Progress!.Report(new ProgressInfo(ProgressPhase.Importing, 0.5, 5, 10, ProgressUnit.Slides));
            clock.Advance(TimeSpan.FromSeconds(1));
        });

        ApplyResult result = engine.Apply(deck, Batch(2), new ApplyOptions { Progress = new Handler(reports.Add), TimeProvider = clock });

        // Two operations share 0.95 of the batch: half of the first is 0.2375, its end 0.475, half of the second 0.7125. Lint starts at 0.95.
        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        double[] expected = [0, 0.2375, 0.475, 0.7125, 0.95, 0.95, 1];
        Assert.HasCount(expected.Length, reports);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], reports[i].Fraction, 1e-9);
        }

        Assert.AreEqual(ProgressPhase.Importing, reports[1].Phase);
        Assert.AreEqual(ProgressPhase.Applying, reports[2].Phase);
        Assert.AreEqual(1L, reports[2].Completed);
        Assert.AreEqual(2L, reports[2].Total);
        Assert.AreEqual(ProgressUnit.Operations, reports[2].Unit);
        Assert.AreEqual(ProgressPhase.Linting, reports[5].Phase);
    }

    [TestMethod]
    [DataRow(true, "0:Applying,0.95:Linting,1:Applying")]
    [DataRow(false, "0:Applying,1:Applying")]
    public void Apply_ProgressOfManyFastOperations_IsThrottled(bool lint, string expected)
    {
        using Presentation deck = Deck();
        var reports = new List<ProgressInfo>();

        _ = Create(static (_, _) => { }).Apply(deck, Batch(50), new ApplyOptions { Lint = lint, Progress = new Handler(reports.Add), TimeProvider = new TestClock() });

        // The clock stands still, so only the first report, the start of lint and the last report pass.
        Assert.AreEqual(expected, string.Join(",", reports.Select(static r => FormattableString.Invariant($"{r.Fraction}:{r.Phase}"))));
    }

    [TestMethod]
    public void Apply_RejectedBatch_NeverReportsTheEnd()
    {
        using Presentation deck = Deck();
        var reports = new List<ProgressInfo>();
        var options = new ApplyOptions { Progress = new Handler(reports.Add) };

        _ = Create(static (_, _) => throw new InvalidOperationException()).Apply(deck, Batch(1), options);

        Assert.IsNotEmpty(reports);
        Assert.IsLessThan(1.0, reports[^1].Fraction);
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.5)]
    [DataRow(1.0)]
    public void Apply_HandlerThatThrows_RollsBackAndItsExceptionPropagates(double at)
    {
        using Presentation deck = Deck();
        var failure = new FormatException("handler");
        var options = new ApplyOptions
        {
            Progress = new Handler(info =>
            {
                if (info.Fraction >= at * 0.95 && (at < 1 || info.Fraction == 1))
                {
                    throw failure;
                }
            }),
        };
        OperationEngine engine = Create(static (operation, context) =>
        {
            Rename(operation, context);
            context.Progress!.Report(new ProgressInfo(ProgressPhase.Importing, 0.6, 6, 10, ProgressUnit.Slides));
        });
        var dump = new ModelStateDump();
        string before = dump.Dump(deck);
        long version = deck.Version;

        FormatException thrown = Assert.ThrowsExactly<FormatException>(() => engine.Apply(deck, [new ProbeOperation { Target = ShapeRef(deck), N = 1 }], options));

        Assert.AreSame(failure, thrown);
        Assert.AreEqual(version, deck.Version);
        Assert.IsNull(DeckTransaction.GetOpen(deck));
        ModelStateDump.AssertSame(before, dump.Dump(deck));
    }

    private static DeckOperation[] Batch(int count)
    {
        return [.. Enumerable.Range(0, count).Select(static i => new ProbeOperation { N = i })];
    }

    private sealed class Handler(Action<ProgressInfo> report) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            report(value);
        }
    }
}
