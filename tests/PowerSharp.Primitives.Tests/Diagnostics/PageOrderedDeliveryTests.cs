// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Tests of <see cref="PageOrderedDelivery"/> (T05.10.01, FR-DIA-047, FR-DIA-050, TR-DIA-002): diagnostics of parallel page workers
/// reach the reporter by page index and then raise order, so the sink and the summary equal those of a sequential run whatever order
/// the threads finish in, with caps and de-duplication applied globally.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-050")]
[Requirement("TR-DIA-002")]
public sealed class PageOrderedDeliveryTests
{
    private const int ThreadCount = 16;
    private const int PageCount = 64;

    private static readonly DiagnosticCode s_clampedCode = DiagnosticCode.Parse("PS0411");
    private static readonly DiagnosticCode s_directCode = DiagnosticCode.Parse("PS0413");

    private static readonly DiagnosticDescriptor s_clamped = new(
        s_clampedCode,
        "ValueClamped",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("The value {value} of {attribute} was clamped."),
        "ps0411");

    private static readonly DiagnosticDescriptor s_other = new(
        DiagnosticCode.Parse("PS0412"),
        "OtherProblem",
        DiagnosticSeverity.Info,
        DiagnosticCategory.UnexpectedContent,
        CompositeFormatTemplate.Parse("Something else happened on {page}."),
        "ps0412");

    private static readonly string[] s_attributes = ["w", "h", "x"];

    private static readonly string[] s_allFourMessages = ["Something else happened on 0.", "Something else happened on 1.", "Something else happened on 2.", "Something else happened on 3."];

    private static readonly string[] s_cappedMessages = ["The value 0 of a was clamped.", "The value 1 of a was clamped.", "The value 100 of a was clamped."];

    private static readonly string[] s_openMessages = ["Something else happened on 0.", "Something else happened on 2.", "Something else happened on 3."];

    // ---------------------------------------------------------------- Determinism against a sequential run (TR-DIA-002)

    [TestMethod]
    [DoNotParallelize] // Its threads must get processors: with the other tests of the assembly they wait longer for one than the limit allows.
    [DataRow(0, 0)]
    [DataRow(20, 0)]
    [DataRow(1000, 60)]
    [DataRow(5, 25)]
    [Requirement("FR-DIA-047")]
    public void Parallel_With16ThreadsAndRandomCompletionOrder_EqualsTheSequentialRun(int maxPerCode, int maxTotal)
    {
        List<string> expected = RunSequential(maxPerCode, maxTotal, out DiagnosticSummary expectedSummary);

        for (int seed = 1; seed <= 8; seed++)
        {
            List<string> actual = RunParallel(maxPerCode, maxTotal, seed, out DiagnosticSummary summary);

            CollectionAssert.AreEqual(expected, actual, "Seed " + seed);
            AssertSameSummary(expectedSummary, summary);
        }

        Assert.IsNotEmpty(expected);
    }

    [TestMethod]
    public void Parallel_DeliversPagesInIndexOrderAndRaiseOrderWithinThePage()
    {
        List<string> delivered = RunParallel(maxPerCode: 100_000, maxTotal: 100_000, seed: 3, out _);

        int lastPage = -1;
        int lastItem = -1;
        foreach (string line in delivered.Where(static line => line.StartsWith(s_clampedCode.Value, StringComparison.Ordinal)))
        {
            string[] fields = line.Split('|');
            int value = int.Parse(fields[2].Split(' ')[2], CultureInfo.InvariantCulture);
            int page = value / 100;
            int item = value % 100;
            Assert.IsTrue(page > lastPage || (page == lastPage && item > lastItem), "Out of order at " + line);
            (lastPage, lastItem) = (page, item);
        }

        Assert.AreEqual(PageCount - 1, lastPage);
    }

    [TestMethod]
    [Requirement("FR-DIA-047")]
    public void Parallel_SinkSeesOneDiagnosticAtATime()
    {
        int inside = 0;
        int overlaps = 0;
        int calls = 0;
        var reporter = new DiagnosticsReporter(
            DiagnosticsSinks.Callback(_ =>
            {
                if (Interlocked.Increment(ref inside) > 1)
                {
                    Interlocked.Increment(ref overlaps);
                }

                calls++;
                Interlocked.Decrement(ref inside);
                return DiagnosticAction.Continue;
            }),
            maxPerCode: 100_000,
            maxTotal: 100_000);
        var delivery = new PageOrderedDelivery(reporter, PageCount);

        RunThreads(delivery, Shuffle(PageCount, seed: 5), pageWork: null);

        Assert.AreEqual(0, overlaps);
        Assert.AreEqual(PageCount, delivery.DeliveredPages);
        Assert.AreEqual(RunSequential(100_000, 100_000, out _).Count, calls);
    }

    [TestMethod]
    [Requirement("FR-DIA-047")]
    public void Page_RaisedFromSeveralThreads_KeepsEveryDiagnostic()
    {
        var sink = new CollectingDiagnosticsSink(maxCount: 10_000);
        var reporter = new DiagnosticsReporter(sink, maxPerCode: 10_000, maxTotal: 10_000);
        var delivery = new PageOrderedDelivery(reporter, 1);

        using (PageOrderedDelivery.Page page = delivery.BeginPage(0))
        {
            Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, worker =>
            {
                for (int i = 0; i < 100; i++)
                {
                    page.Report(s_clamped, arguments: Args(worker * 1000 + i, "a"));
                }
            });
        }

        Assert.AreEqual(800, sink.Count);
    }

    // ---------------------------------------------------------------- Delivery order and the moment of delivery

    [TestMethod]
    public void EndPage_DeliversOnlyOnceEveryEarlierPageEnded()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 4);
        PageOrderedDelivery.Page[] pages = [.. Enumerable.Range(0, 4).Select(delivery.BeginPage)];
        foreach (PageOrderedDelivery.Page page in pages)
        {
            page.Report(s_other, arguments: [new("page", page.Index.ToString(CultureInfo.InvariantCulture))]);
        }

        pages[2].Complete();
        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(0, delivery.DeliveredPages);

        pages[0].Complete();
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(1, delivery.DeliveredPages);

        pages[3].Complete();
        Assert.AreEqual(1, sink.Count);

        pages[1].Complete();
        Assert.AreEqual(4, delivery.DeliveredPages);
        CollectionAssert.AreEqual(
            s_allFourMessages,
            sink.Diagnostics.Select(static diagnostic => diagnostic.Message).ToArray());
    }

    [TestMethod]
    public void EndPage_NothingIsDeliveredBeforeThePageEnds()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 2);

        PageOrderedDelivery.Page page = delivery.BeginPage(0);
        page.Report(s_other, arguments: PageArgs("0"));

        Assert.AreEqual(0, sink.Count);
        page.Dispose();
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void Skip_LetsLaterPagesThrough()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 3);
        using (PageOrderedDelivery.Page last = delivery.BeginPage(2))
        {
            last.Report(s_other, arguments: PageArgs("2"));
        }

        delivery.Skip(0);
        Assert.AreEqual(0, sink.Count);
        delivery.Skip(1);

        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(3, delivery.DeliveredPages);
    }

    [TestMethod]
    public void Dispose_OfAFailedWorker_StillDeliversWhatThePageRaised()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 1);

        try
        {
            using PageOrderedDelivery.Page page = delivery.BeginPage(0);
            page.Report(s_other, arguments: PageArgs("0"));
            throw new InvalidOperationException("The page failed.");
        }
        catch (InvalidOperationException)
        {
            // The page ended while the exception propagated.
        }

        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void Abort_IsSetWhenThePageWithTheErrorIsDelivered_NotWhenItIsRaised()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink(), abortAt: DiagnosticSeverity.Error);
        var delivery = new PageOrderedDelivery(reporter, 2);
        PageOrderedDelivery.Page first = delivery.BeginPage(0);
        PageOrderedDelivery.Page second = delivery.BeginPage(1);
        first.Report(s_other, arguments: PageArgs("0"));
        second.Report(Make(DiagnosticSeverity.Error, "Error on page 1."));

        second.Complete();
        Assert.IsFalse(reporter.IsAborted);

        first.Complete();
        Assert.IsTrue(reporter.IsAborted);
        Assert.AreEqual("Error on page 1.", reporter.AbortDiagnostic?.Message);
    }

    // ---------------------------------------------------------------- Caps, de-duplication, overflow

    [TestMethod]
    public void Caps_AreGlobalAndCountEverythingTheSequentialRunCounts()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, maxPerCode: 3);
        var delivery = new PageOrderedDelivery(reporter, 4);
        for (int page = 3; page >= 0; page--)
        {
            using PageOrderedDelivery.Page buffer = delivery.BeginPage(page);
            for (int i = 0; i < 2; i++)
            {
                buffer.Report(s_clamped, arguments: Args((page * 100) + i, "a"));
            }
        }

        DiagnosticSummary summary = reporter.Complete();

        // Page 0 delivers two, page 1 one more; the cap of 3 stops everything after, and PS0501 follows at the end.
        Assert.AreEqual(3, sink.Diagnostics.Count(static diagnostic => diagnostic.Code == s_clampedCode));
        Assert.AreEqual(8, summary.Entries.Single(static entry => entry.Code == s_clampedCode).Count);
        Assert.AreEqual(5, summary.Dropped);
        CollectionAssert.AreEqual(
            s_cappedMessages,
            sink.Diagnostics.Where(static diagnostic => diagnostic.Code == s_clampedCode).Select(static diagnostic => diagnostic.Message).ToArray());
    }

    [TestMethod]
    public void Deduplication_IsGlobalAcrossPages_TheLowestPageWins()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 3);
        for (int page = 2; page >= 0; page--)
        {
            using PageOrderedDelivery.Page buffer = delivery.BeginPage(page);
            buffer.Report(s_clamped, arguments: Args(page, "a"), deduplicationKey: "same");
        }

        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("The value 0 of a was clamped.", sink.Diagnostics[0].Message);
    }

    [TestMethod]
    public void Overflow_MergesByCodeAndSeverityAndKeepsTheCounts()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var delivery = new PageOrderedDelivery(reporter, 1, maxBufferedPerPage: 3);

        using (PageOrderedDelivery.Page page = delivery.BeginPage(0))
        {
            for (int i = 0; i < 10; i++)
            {
                page.Report(s_clamped, arguments: Args(i, "a"));
            }

            page.Report(Make(DiagnosticSeverity.Warning, "Direct."));
        }

        DiagnosticSummary summary = reporter.Complete();

        Assert.AreEqual(5, sink.Count, "Three buffered, one merged for PS0411, one merged for the direct diagnostic.");
        Diagnostic merged = sink.Diagnostics[3];
        Assert.AreEqual(s_clampedCode, merged.Code);
        Assert.AreEqual(7, merged.Occurrences);
        Assert.AreEqual("The value 3 of a was clamped.", merged.Message);
        Assert.AreEqual(10, summary.Entries.Single(static entry => entry.Code == s_clampedCode).Count);
        Assert.AreEqual(1, summary.Entries.Single(static entry => entry.Code == s_directCode).Count);
    }

    [TestMethod]
    public void Report_OfADiagnosticObject_ReachesTheReporterWithItsDeduplicationKey()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 2);
        using (PageOrderedDelivery.Page one = delivery.BeginPage(1))
        using (PageOrderedDelivery.Page zero = delivery.BeginPage(0))
        {
            zero.Report(Make(DiagnosticSeverity.Warning, "First text."), "key");
            one.Report(Make(DiagnosticSeverity.Warning, "Other text."), "key");
        }

        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("First text.", sink.Diagnostics[0].Message);
    }

    // ---------------------------------------------------------------- Complete, misuse and arguments

    [TestMethod]
    public void Complete_DeliversTheOpenAndFinishedPagesInOrderAndIgnoresUnbegunOnes()
    {
        var sink = new CollectingDiagnosticsSink();
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(sink), 4);
        PageOrderedDelivery.Page two = delivery.BeginPage(2);
        PageOrderedDelivery.Page zero = delivery.BeginPage(0);
        two.Report(s_other, arguments: PageArgs("2"));
        zero.Report(s_other, arguments: PageArgs("0"));
        PageOrderedDelivery.Page three = delivery.BeginPage(3);
        three.Report(s_other, arguments: PageArgs("3"));
        three.Complete();
        Assert.AreEqual(0, sink.Count);

        delivery.Complete();

        Assert.AreEqual(4, delivery.DeliveredPages);
        CollectionAssert.AreEqual(
            s_openMessages,
            sink.Diagnostics.Select(static diagnostic => diagnostic.Message).ToArray());
        Assert.Throws<ObjectDisposedException>(() => two.Report(s_other, arguments: PageArgs("late")));
        two.Dispose();
        zero.Dispose();
        Assert.AreEqual(3, sink.Count, "Ending a page after Complete delivers nothing twice.");
        Assert.Throws<InvalidOperationException>(() => delivery.BeginPage(1));
        Assert.Throws<InvalidOperationException>(() => delivery.Skip(1));
        delivery.Complete();
        Assert.AreEqual(3, sink.Count);
    }

    [TestMethod]
    public void Page_AfterItEnded_RejectsFurtherDiagnostics()
    {
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(new CollectingDiagnosticsSink()), 1);
        PageOrderedDelivery.Page page = delivery.BeginPage(0);
        page.Complete();

        Assert.Throws<ObjectDisposedException>(() => page.Report(Make(DiagnosticSeverity.Info, "Late.")));
        page.Complete();
        page.Dispose();
    }

    [TestMethod]
    public void BeginPage_Twice_OrAfterSkip_Throws()
    {
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(new CollectingDiagnosticsSink()), 3);
        using PageOrderedDelivery.Page page = delivery.BeginPage(1);
        delivery.Skip(2);

        Assert.Throws<InvalidOperationException>(() => delivery.BeginPage(1));
        Assert.Throws<InvalidOperationException>(() => delivery.BeginPage(2));
        Assert.Throws<InvalidOperationException>(() => delivery.Skip(1));
        Assert.Throws<InvalidOperationException>(() => delivery.Skip(2));
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var delivery = new PageOrderedDelivery(reporter, 2);

        Assert.Throws<ArgumentNullException>(() => new PageOrderedDelivery(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageOrderedDelivery(reporter, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageOrderedDelivery(reporter, 1, maxBufferedPerPage: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => delivery.BeginPage(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => delivery.BeginPage(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => delivery.Skip(2));
        using PageOrderedDelivery.Page page = delivery.BeginPage(0);
        Assert.Throws<ArgumentNullException>(() => page.Report((Diagnostic)null!));
        Assert.Throws<ArgumentNullException>(() => page.Report((DiagnosticDescriptor)null!));
    }

    [TestMethod]
    public void EmptyDelivery_CompletesAtOnce()
    {
        var delivery = new PageOrderedDelivery(new DiagnosticsReporter(new CollectingDiagnosticsSink()), 0);

        delivery.Complete();

        Assert.AreEqual(0, delivery.PageCount);
        Assert.AreEqual(0, delivery.DeliveredPages);
    }

    [TestMethod]
    public void IsEnabled_FollowsTheReporter()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        var delivery = new PageOrderedDelivery(reporter, 1);
        using PageOrderedDelivery.Page page = delivery.BeginPage(0);

        Assert.AreEqual(reporter.IsEnabled(s_clamped), page.IsEnabled(s_clamped));
        Assert.AreEqual(reporter.IsEnabled(s_clampedCode, DiagnosticSeverity.Error), page.IsEnabled(s_clampedCode, DiagnosticSeverity.Error));
    }

    // ---------------------------------------------------------------- Helpers

    private static KeyValuePair<string, string>[] Args(int value, string attribute)
    {
        return [new("value", MessageText.Invariant(value)), new("attribute", attribute)];
    }

    private static KeyValuePair<string, string>[] PageArgs(string page)
    {
        return [new("page", page)];
    }

    private static Diagnostic Make(DiagnosticSeverity severity, string message)
    {
        return new Diagnostic
        {
            Code = s_directCode,
            Severity = severity,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = message,
        };
    }

    private static int[] Shuffle(int count, int seed)
    {
        int[] order = [.. Enumerable.Range(0, count)];
        var random = new Random(seed);
        random.Shuffle(order);
        return order;
    }

    // The work of one page: the same raises whichever way they reach the reporter.
    private static void Raise(int page, Action<DiagnosticDescriptor, DiagnosticLocation?, KeyValuePair<string, string>[], string?> descriptorRaise, Action<Diagnostic, string?> diagnosticRaise)
    {
        int items = 3 + (page % 5);
        for (int i = 0; i < items; i++)
        {
            var location = new DiagnosticLocation(PageIndex: page);
            descriptorRaise(s_clamped, location, Args((page * 100) + i, s_attributes[i % 3]), null);
            descriptorRaise(s_other, null, PageArgs("shared" + (i % 2).ToString(CultureInfo.InvariantCulture)), "shared-" + (i % 2).ToString(CultureInfo.InvariantCulture));
            if ((page + i) % 7 == 0)
            {
                diagnosticRaise(
                    Make(DiagnosticSeverity.Error, "Direct " + page.ToString(CultureInfo.InvariantCulture) + "-" + i.ToString(CultureInfo.InvariantCulture) + "."),
                    null);
            }
        }
    }

    private static List<string> RunSequential(int maxPerCode, int maxTotal, out DiagnosticSummary summary)
    {
        var sink = new CollectingDiagnosticsSink(maxCount: 100_000);
        DiagnosticsReporter reporter = CreateReporter(sink, maxPerCode, maxTotal);
        for (int page = 0; page < PageCount; page++)
        {
            Raise(
                page,
                (descriptor, location, arguments, key) => reporter.Report(descriptor, location, arguments, key),
                (diagnostic, key) => reporter.Report(diagnostic, key));
        }

        summary = reporter.Complete();
        return Project(sink);
    }

    private static List<string> RunParallel(int maxPerCode, int maxTotal, int seed, out DiagnosticSummary summary)
    {
        var sink = new CollectingDiagnosticsSink(maxCount: 100_000);
        DiagnosticsReporter reporter = CreateReporter(sink, maxPerCode, maxTotal);
        var delivery = new PageOrderedDelivery(reporter, PageCount);

        RunThreads(delivery, Shuffle(PageCount, seed), pageWork: null);

        Assert.AreEqual(PageCount, delivery.DeliveredPages, "Every page was delivered when the last worker finished.");
        summary = reporter.Complete();
        return Project(sink);
    }

    private static void RunThreads(PageOrderedDelivery delivery, int[] order, Action<int>? pageWork)
    {
        int next = -1;
        var random = new Random(order[0] + 17);
        int[] spins = [.. order.Select(_ => random.Next(0, 400))];
        using var start = new Barrier(ThreadCount);
        var threads = new Thread[ThreadCount];
        Exception? failure = null;
        for (int t = 0; t < ThreadCount; t++)
        {
            threads[t] = new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    while (true)
                    {
                        int slot = Interlocked.Increment(ref next);
                        if (slot >= order.Length)
                        {
                            return;
                        }

                        int page = order[slot];
                        using PageOrderedDelivery.Page buffer = delivery.BeginPage(page);
                        Raise(
                            page,
                            (descriptor, location, arguments, key) => buffer.Report(descriptor, location, arguments, key),
                            (diagnostic, key) => buffer.Report(diagnostic, key));
                        pageWork?.Invoke(page);
                        Thread.SpinWait(spins[slot]);
                    }
                }
                catch (Exception ex)
                {
                    Interlocked.CompareExchange(ref failure, ex, null);
                }
            });
            threads[t].Start();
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

    private static DiagnosticsReporter CreateReporter(CollectingDiagnosticsSink sink, int maxPerCode, int maxTotal)
    {
        return new DiagnosticsReporter(
            sink,
            maxPerCode: maxPerCode > 0 ? maxPerCode : DiagnosticsReporter.DefaultMaxPerCode * 1000,
            maxTotal: maxTotal > 0 ? maxTotal : DiagnosticsReporter.DefaultMaxTotal * 10);
    }

    private static List<string> Project(CollectingDiagnosticsSink sink)
    {
        return
        [
            .. sink.Diagnostics.Select(static diagnostic => string.Join(
                '|',
                diagnostic.Code.Value,
                diagnostic.Severity,
                diagnostic.Message,
                diagnostic.Location?.PageIndex?.ToString(CultureInfo.InvariantCulture),
                diagnostic.Occurrences.ToString(CultureInfo.InvariantCulture),
                string.Join(",", diagnostic.Arguments.Select(static pair => pair.Key + "=" + pair.Value)))),
        ];
    }

    private static void AssertSameSummary(DiagnosticSummary expected, DiagnosticSummary actual)
    {
        Assert.AreEqual(expected.Dropped, actual.Dropped);
        Assert.HasCount(expected.Entries.Count, actual.Entries);
        for (int i = 0; i < expected.Entries.Count; i++)
        {
            Assert.AreEqual(expected.Entries[i].Code, actual.Entries[i].Code);
            Assert.AreEqual(expected.Entries[i].Severity, actual.Entries[i].Severity);
            Assert.AreEqual(expected.Entries[i].Count, actual.Entries[i].Count);
            Assert.AreEqual(expected.Entries[i].First.Message, actual.Entries[i].First.Message);
        }
    }
}
