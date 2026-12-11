// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Operations;

/// <summary>
/// Tests of <see cref="OperationScope"/> (T05.03.04, FR-DIA-045, FR-DIA-193, FR-DIA-194, FR-DIA-214, spec 05 section 6.7): the parts
/// the scope bundles, the cleanup sequence after success, failure, cancellation, time-out and abort, secondary exceptions that are
/// recorded and not thrown, and nested scopes that share the outer budget.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-193")]
public sealed class OperationScopeTests
{
    private const string TestSourceName = "powersharp.tests.operation-scope";

    private static readonly ActivitySource s_source = new(TestSourceName);

    private static readonly ResourceLimits s_limits = ResourceLimits.Server;

    private static DiagnosticsReporter NewReporter(DiagnosticSeverity? abortAt = null)
    {
        return new DiagnosticsReporter(new CollectingDiagnosticsSink(), abortAt: abortAt);
    }

    private static OperationScope NewScope(
        TestTempDirectory temp,
        ResourceLimits? limits = null,
        DiagnosticsReporter? reporter = null,
        IProgress<ProgressInfo>? progress = null,
        TimeProvider? clock = null,
        Activity? activity = null,
        CancellationToken cancellation = default)
    {
        return new OperationScope(
            limits ?? s_limits,
            reporter ?? NewReporter(),
            progress,
            clock,
            temp.Path,
            activity,
            cancellation);
    }

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == TestSourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static string Create(OperationScope scope, string name = "t")
    {
        FileStream stream = scope.TemporaryFiles.Create(name);
        string path = stream.Name;
        _ = scope.Register(stream);
        return path;
    }

    private static Dictionary<string, object?> TagsOf(ActivityEvent activityEvent)
    {
        return activityEvent.Tags.ToDictionary(static pair => pair.Key, static pair => pair.Value);
    }

    // ---- Construction ----

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        DiagnosticsReporter reporter = NewReporter();

        Assert.ThrowsExactly<ArgumentNullException>(() => new OperationScope(null!, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OperationScope(s_limits, null!));
        Assert.Throws<ArgumentException>(() => new OperationScope(s_limits, reporter, temporaryDirectory: " "));
    }

    [TestMethod]
    public void Constructor_BundlesReporterBudgetCheckpointsProgressAndTemporaryFiles()
    {
        using var temp = new TestTempDirectory();
        using var source = new CancellationTokenSource();
        DiagnosticsReporter reporter = NewReporter();
        var clock = new TestClock();
        var received = new List<ProgressInfo>();

        using var scope = new OperationScope(s_limits, reporter, new Progress<ProgressInfo>(received.Add), clock, temp.Path, null, source.Token);

        Assert.AreSame(reporter, scope.Diagnostics);
        Assert.AreSame(reporter, scope.Budget.Diagnostics);
        Assert.AreSame(s_limits, scope.Limits);
        Assert.AreSame(s_limits, scope.Budget.Limits);
        Assert.AreEqual(source.Token, scope.CallerCancellation);
        Assert.AreEqual(source.Token, scope.Cancellation);
        Assert.AreSame(clock, scope.TimeProvider);
        Assert.AreSame(scope.Budget.Buffers, scope.Buffers);
        Assert.IsNotNull(scope.Progress);
        Assert.AreEqual(Path.GetFullPath(temp.Path), scope.TemporaryFiles.Directory);
        Assert.IsNull(scope.Parent);
        Assert.IsFalse(scope.IsClosed);
        Assert.IsFalse(scope.Succeeded);
        Assert.IsNull(scope.Failure);
        Assert.IsNull(scope.Summary);
        Assert.IsEmpty(scope.CleanupFailures);
        Assert.IsEmpty(scope.LeakedBuffers);
    }

    [TestMethod]
    public void Constructor_WithoutAnActivity_UsesTheCurrentOne()
    {
        using var temp = new TestTempDirectory();
        using ActivityListener listener = Listen();
        using Activity? activity = s_source.StartActivity("current");

        using OperationScope scope = NewScope(temp);

        Assert.IsNotNull(activity);
        Assert.AreSame(activity, scope.Activity);
    }

    [TestMethod]
    public void CreateCheckpoint_WatchesTheCallersToken()
    {
        using var temp = new TestTempDirectory();
        using var source = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cancellation: source.Token);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);

        checkpoint.Check();
        source.Cancel();

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => checkpoint.Check());
        Assert.AreEqual(source.Token, thrown.CancellationToken);
        Assert.Throws<ArgumentOutOfRangeException>(() => scope.CreateCheckpoint(0));
    }

    // ---- Success ----

    [TestMethod]
    public void Complete_ReleasesEverythingThatIsStillRegisteredAndFreezesTheSummary()
    {
        using var temp = new TestTempDirectory();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        OperationScope scope = NewScope(temp, reporter: reporter);
        string tempFile = Create(scope);
        Probe probe = scope.Register(new Probe("stream"));
        int released = 0;
        scope.RegisterCleanup(() => released++);
        reporter.Report(DiagnosticDescriptors.LimitClamped, arguments: [new("limit", "MaxImagePixels"), new("configured", "1"), new("observed", "2")]);

        scope.Complete();

        Assert.IsTrue(scope.IsClosed);
        Assert.IsTrue(scope.Succeeded);
        Assert.IsNull(scope.Failure);
        Assert.AreEqual(1, probe.DisposeCount);
        Assert.AreEqual(1, released);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.IsTrue(scope.TemporaryFiles.IsClosed);
        Assert.IsNotNull(scope.Summary);
        Assert.AreSame(reporter.Complete(), scope.Summary);
        Assert.AreEqual("PS0510", scope.Summary.Entries.Single().Code.Value);
        Assert.IsEmpty(scope.CleanupFailures);
    }

    [TestMethod]
    public void Complete_FilesAndResourcesThatTheResultTookOver_AreLeftAlone()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        string kept = Create(scope, "kept");
        string dropped = Create(scope, "dropped");
        var keptResource = new Probe("kept");
        var droppedResource = new Probe("dropped");
        _ = scope.Register(keptResource);
        _ = scope.Register(droppedResource);
        _ = scope.Unregister(keptResource);
        Assert.IsTrue(scope.TemporaryFiles.Detach(kept));

        // The streams of both files are registered resources and are closed by the cleanup; only the dropped file is deleted.
        scope.Complete();

        Assert.AreEqual(0, keptResource.DisposeCount);
        Assert.AreEqual(1, droppedResource.DisposeCount);
        Assert.IsTrue(File.Exists(kept));
        Assert.IsFalse(File.Exists(dropped));
        Assert.IsFalse(scope.Unregister(keptResource));
    }

    [TestMethod]
    public void Complete_DeliversTheFinalProgressReport()
    {
        using var temp = new TestTempDirectory();
        var received = new List<ProgressInfo>();
        var clock = new TestClock();
        using OperationScope scope = NewScope(temp, progress: new SynchronousProgress(received.Add), clock: clock);
        using (ProgressScope phase = scope.Progress.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts))
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            phase.Advance(5);
        }

        scope.Complete();

        Assert.AreEqual(1d, received[^1].Fraction);
    }

    [TestMethod]
    public void Complete_Twice_IsANoOpAndDisposeAfterwardsToo()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        Probe probe = scope.Register(new Probe("stream"));

        scope.Complete();
        scope.Complete();
        scope.Dispose();
        scope.Fail(new InvalidOperationException("late"));

        Assert.AreEqual(1, probe.DisposeCount);
        Assert.IsTrue(scope.Succeeded);
        Assert.IsNull(scope.Failure);
    }

    [TestMethod]
    public void Run_ReturnsTheResultAndCompletesTheScope()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);

        int result = scope.Run(s => Create(s).Length > 0 ? 42 : 0);

        Assert.AreEqual(42, result);
        Assert.IsTrue(scope.Succeeded);
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    [TestMethod]
    public void RunAction_CompletesTheScope()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);

        scope.Run(s => Create(s));

        Assert.IsTrue(scope.Succeeded);
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
        Assert.Throws<ArgumentNullException>(() => scope.Run((Action<OperationScope>)null!));
        Assert.Throws<ArgumentNullException>(() => scope.Run((Func<OperationScope, int>)null!));
    }

    // ---- Failure ----

    [TestMethod]
    public void Run_OperationThrows_CleansUpAndRethrowsTheSameException()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);
        var failure = new InvalidDataException("boom");
        string tempFile = string.Empty;
        Probe? probe = null;

        InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => scope.Run<int>(s =>
        {
            tempFile = Create(s);
            probe = s.Register(new Probe("stream"));
            throw failure;
        }));

        Assert.AreSame(failure, thrown);
        Assert.AreSame(failure, scope.Failure);
        Assert.IsTrue(scope.IsClosed);
        Assert.IsFalse(scope.Succeeded);
        Assert.AreEqual(1, probe!.DisposeCount);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.IsNotNull(scope.Summary);
    }

    [TestMethod]
    public void Fail_ReturnsSoThatTheCallerRethrowsWithItsStack()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);
        string tempFile = Create(scope);

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            try
            {
                throw new InvalidOperationException("work failed");
            }
            catch (InvalidOperationException exception)
            {
                scope.Fail(exception);
                throw;
            }
        });

        Assert.AreSame(thrown, scope.Failure);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.Throws<ArgumentNullException>(() => scope.Fail(null!));
    }

    [TestMethod]
    public void Dispose_WithoutCompleteOrFail_CountsAsAFailureWithoutAnException()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        string tempFile = Create(scope);
        Probe probe = scope.Register(new Probe("stream"));

        scope.Dispose();
        scope.Dispose();

        Assert.IsTrue(scope.IsClosed);
        Assert.IsFalse(scope.Succeeded);
        Assert.IsNull(scope.Failure);
        Assert.AreEqual(1, probe.DisposeCount);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.IsNotNull(scope.Summary);
    }

    [TestMethod]
    public void Complete_AfterAFailure_Throws()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);
        scope.Fail(new IOException("x"));

        Assert.ThrowsExactly<InvalidOperationException>(() => scope.Complete());
    }

    // ---- Cancellation, time-out, abort (FR-DIA-045, FR-DIA-193) ----

    [TestMethod]
    [Requirement("FR-DIA-192")]
    public void Run_CancelledByTheCaller_DeletesTemporaryFilesReturnsBuffersAndCarriesTheCallersToken()
    {
        using var temp = new TestTempDirectory();
        using var source = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cancellation: source.Token);
        string tempFile = string.Empty;
        RentedBuffer<byte> buffer = default!;
        Probe? probe = null;

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => scope.Run(s =>
        {
            tempFile = Create(s);
            probe = s.Register(new Probe("stream"));
            buffer = s.Buffers.Rent<byte>(1000);
            CancellationCheckpoint checkpoint = s.CreateCheckpoint(1);
            source.Cancel();
            checkpoint.Check();
        }));

        Assert.AreEqual(source.Token, thrown.CancellationToken);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
        Assert.IsTrue(buffer.IsReturned);
        Assert.AreEqual(0, scope.Buffers.OutstandingCount);
        Assert.AreEqual(0, scope.Budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, probe!.DisposeCount);
        Assert.AreSame(thrown, scope.Failure);
        Assert.HasCount(1, scope.LeakedBuffers);
    }

    [TestMethod]
    [Requirement("FR-DIA-166")]
    public void Run_TimeBudgetSpent_CleansUpAndThrowsTheLimitException()
    {
        using var temp = new TestTempDirectory();
        var clock = new TestClock();
        ResourceLimits limits = s_limits with { MaxDuration = TimeSpan.FromSeconds(5) };
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(temp, limits, new DiagnosticsReporter(sink), clock: clock);
        string tempFile = string.Empty;

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => scope.Run(s =>
        {
            tempFile = Create(s);
            CancellationCheckpoint checkpoint = s.CreateCheckpoint(1);
            checkpoint.Check();
            clock.Advance(TimeSpan.FromSeconds(6));
            checkpoint.Check();
        }));

        Assert.AreEqual("PS0512", thrown.Code.Value);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0512"));
    }

    [TestMethod]
    [Requirement("FR-DIA-045")]
    public void Run_SinkAbortsTheOperation_CleansUpBeforeTheAbortExceptionReachesTheCaller()
    {
        using var temp = new TestTempDirectory();
        DiagnosticsReporter reporter = NewReporter(DiagnosticSeverity.Error);
        using OperationScope scope = NewScope(temp, reporter: reporter);
        string tempFile = string.Empty;
        Probe? probe = null;

        DiagnosticAbortedException thrown = Assert.ThrowsExactly<DiagnosticAbortedException>(() => scope.Run(s =>
        {
            tempFile = Create(s);
            probe = s.Register(new Probe("stream"));
            s.Diagnostics.Report(DiagnosticDescriptors.LimitExceeded, arguments: [new("limit", "MaxSlides"), new("configured", "1"), new("observed", "2")]);
            s.CreateCheckpoint(1).Check();
        }));

        Assert.AreEqual("PS0504", thrown.Code.Value);
        Assert.AreEqual("PS0511", thrown.Diagnostic.Code.Value);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.AreEqual(1, probe!.DisposeCount);
        Assert.IsTrue(scope.IsClosed);
        Assert.IsNotNull(scope.Summary);
    }

    // ---- Progress handlers (FR-DIA-214) ----

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void Run_ProgressHandlerThrows_PropagatesAbortsAndRunsTheCleanup()
    {
        using var temp = new TestTempDirectory();
        var handlerFailure = new InvalidOperationException("handler");
        using OperationScope scope = NewScope(temp, progress: new SynchronousProgress(_ => throw handlerFailure));
        string tempFile = string.Empty;

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => scope.Run(s =>
        {
            tempFile = Create(s);
            using ProgressScope phase = s.Progress.BeginPhase(ProgressPhase.Reading, 1, 1, ProgressUnit.Parts);
        }));

        Assert.AreSame(handlerFailure, thrown);
        Assert.AreSame(handlerFailure, scope.Failure);
        Assert.IsFalse(File.Exists(tempFile));
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void Complete_ProgressHandlerThrowsOnTheFinalReport_EndsTheScopeAsFailedAndRethrows()
    {
        using var temp = new TestTempDirectory();
        int reports = 0;
        var handlerFailure = new InvalidOperationException("final");
        using OperationScope scope = NewScope(
            temp,
            progress: new SynchronousProgress(_ =>
            {
                if (++reports == 2)
                {
                    throw handlerFailure;
                }
            }));
        string tempFile = Create(scope);
        _ = scope.Progress.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => scope.Complete());

        Assert.AreSame(handlerFailure, thrown);
        Assert.IsFalse(scope.Succeeded);
        Assert.AreSame(handlerFailure, scope.Failure);
        Assert.IsFalse(File.Exists(tempFile));
        Assert.IsTrue(scope.IsClosed);
    }

    // ---- Secondary exceptions (spec 05 section 6.7: cleanup never throws) ----

    [TestMethod]
    public void Run_ResourceFailsToDispose_TheSecondaryExceptionIsRecordedAndThePrimaryOneSurvives()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);
        var primary = new InvalidDataException("primary");
        var secondary = new IOException("secondary");
        var log = new List<string>();
        string tempFile = string.Empty;

        InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => scope.Run<int>(s =>
        {
            tempFile = Create(s);
            _ = s.Register(new Probe("first", log));
            _ = s.Register(new Probe("failing", log, secondary));
            _ = s.Register(new Probe("last", log));
            throw primary;
        }));

        Assert.AreSame(primary, thrown);
        Assert.AreSame(primary, scope.Failure);
        Assert.HasCount(1, scope.CleanupFailures);
        Assert.AreSame(secondary, scope.CleanupFailures[0]);
        Assert.AreEqual("dispose:last,dispose:failing,dispose:first", string.Join(',', log));
        Assert.IsFalse(File.Exists(tempFile));
        Assert.IsNotNull(scope.Summary);
    }

    [TestMethod]
    public void Complete_ResourceFailsToDispose_DoesNotThrowAndTheScopeStillSucceeded()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        var secondary = new IOException("secondary");
        Probe other = scope.Register(new Probe("other"));
        _ = scope.Register(new Probe("failing", failure: secondary));

        scope.Complete();

        Assert.IsTrue(scope.Succeeded);
        Assert.AreEqual(1, other.DisposeCount);
        Assert.AreSame(secondary, scope.CleanupFailures.Single());
    }

    [TestMethod]
    public void Fail_TemporaryFileThatCannotBeDeleted_IsRecordedNotThrownAndTheOthersAreDeleted()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);
        string good = Create(scope, "good");
        string stubborn = temp.GetPath("stubborn");
        Directory.CreateDirectory(stubborn);
        _ = scope.TemporaryFiles.Register(stubborn);
        int releases = 0;
        scope.RegisterCleanup(() => releases++);

        scope.Fail(new InvalidDataException("primary"));

        Assert.IsFalse(File.Exists(good));
        Assert.HasCount(1, scope.CleanupFailures);
        Assert.AreEqual(1, releases);
        Assert.IsNotNull(scope.Summary);
    }

    [TestMethod]
    public void Fail_ReleaseActionThrows_IsRecordedAndTheOtherActionsStillRun()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);
        var log = new List<string>();
        scope.RegisterCleanup(() => log.Add("first"));
        scope.RegisterCleanup(() => throw new InvalidOperationException("cache"));
        scope.RegisterCleanup(() => log.Add("last"));

        scope.Fail(new IOException("primary"));

        Assert.AreEqual("last,first", string.Join(',', log));
        Assert.IsInstanceOfType<InvalidOperationException>(scope.CleanupFailures.Single());
    }

    [TestMethod]
    [Requirement("FR-DIA-072")]
    public void CleanupFailure_IsRecordedAsAnActivityEventWithTypeAndStepButNoMessage()
    {
        using var temp = new TestTempDirectory();
        using ActivityListener listener = Listen();
        using Activity? activity = s_source.StartActivity("operation");
        using OperationScope scope = NewScope(temp, activity: activity);
        _ = scope.Register(new Probe("failing", failure: new IOException("C:\\secret\\document.pptx")));

        scope.Fail(new InvalidDataException("primary"));

        ActivityEvent recorded = activity!.Events.Single(static e => e.Name == OperationScope.CleanupFailureEventName);
        Dictionary<string, object?> tags = TagsOf(recorded);
        Assert.AreEqual(typeof(IOException).FullName, tags["exception.type"]);
        Assert.AreEqual("streams", tags[OperationScope.CleanupStepAttribute]);
        Assert.AreEqual(2, tags.Count);
    }

    // ---- The order of the cleanup (spec 05 section 6.7) ----

    [TestMethod]
    public void Cleanup_RunsStreamsThenBuffersThenTemporaryFilesThenReleaseActionsThenTheSummary()
    {
        using var temp = new TestTempDirectory();
        var log = new List<string>();
        OperationScope scope = NewScope(temp);
        FileStream tempStream = scope.TemporaryFiles.Create("order");
        string tempFile = tempStream.Name;
        _ = scope.Register(tempStream);
        _ = scope.Register(new Probe("stream", log));
        RentedBuffer<byte> buffer = scope.Buffers.Rent<byte>(64);
        scope.RegisterCleanup(() => log.Add(
            string.Concat(
                "release tempFileExists=", File.Exists(tempFile),
                " bufferReturned=", buffer.IsReturned,
                " closed=", scope.IsClosed,
                " summaryFrozen=", scope.Summary is not null)));

        scope.Fail(new IOException("x"));

        Assert.AreEqual(
            "dispose:stream|release tempFileExists=False bufferReturned=True closed=True summaryFrozen=False",
            string.Join('|', log));
        Assert.IsNotNull(scope.Summary);
    }

    [TestMethod]
    public void Cleanup_StopsAcceptingWorkFirst_RegistrationsDuringTheCleanupAreReleasedAtOnce()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        var late = new Probe("late");
        bool lateReleaseRan = false;
        _ = scope.Register(new CallbackDisposable(() =>
        {
            Assert.IsTrue(scope.IsClosed);
            _ = scope.Register(late);
            scope.RegisterCleanup(() => lateReleaseRan = true);
        }));

        scope.Complete();

        Assert.AreEqual(1, late.DisposeCount);
        Assert.IsTrue(lateReleaseRan);
    }

    [TestMethod]
    public void Register_AfterTheScopeEnded_DisposesTheResourceAtOnceAndRunsTheReleaseAtOnce()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        scope.Complete();
        var probe = new Probe("late");
        int released = 0;

        Probe returned = scope.Register(probe);
        scope.RegisterCleanup(() => released++);

        Assert.AreSame(probe, returned);
        Assert.AreEqual(1, probe.DisposeCount);
        Assert.AreEqual(1, released);
    }

    [TestMethod]
    public void Register_NullArguments_Throw()
    {
        using var temp = new TestTempDirectory();
        using OperationScope scope = NewScope(temp);

        Assert.Throws<ArgumentNullException>(() => scope.Register<Probe>(null!));
        Assert.Throws<ArgumentNullException>(() => scope.Unregister(null!));
        Assert.Throws<ArgumentNullException>(() => scope.RegisterCleanup(null!));
    }

    [TestMethod]
    public void Register_Concurrently_EveryResourceIsDisposedExactlyOnce()
    {
        using var temp = new TestTempDirectory();
        OperationScope scope = NewScope(temp);
        var probes = new System.Collections.Concurrent.ConcurrentBag<Probe>();

        Parallel.For(0, 16, _ =>
        {
            for (int i = 0; i < 100; i++)
            {
                probes.Add(scope.Register(new Probe("p")));
            }
        });
        scope.Complete();

        Assert.AreEqual(1600, probes.Count);
        Assert.IsTrue(probes.All(static p => p.DisposeCount == 1));
    }

    [TestMethod]
    [Requirement("FR-DIA-194")]
    public void Fail_AStreamThatTheCallerOwnsAndNeverRegistered_IsLeftOpenAndUntouched()
    {
        using var temp = new TestTempDirectory();
        using var callerStream = new MemoryStream();
        callerStream.Write([1, 2, 3]);
        using OperationScope scope = NewScope(temp);

        scope.Fail(new IOException("save failed"));

        Assert.IsTrue(callerStream.CanWrite);
        Assert.AreEqual(3, callerStream.Length);
        Assert.AreEqual(3, callerStream.Position);
    }

    // ---- Pooled buffers (FR-DIA-163, FR-DIA-193) ----

    [TestMethod]
    [Requirement("FR-DIA-163")]
    public void Complete_BuffersStillRented_AreReturnedAndListedAsLeaked()
    {
        using var temp = new TestTempDirectory();
        using ActivityListener listener = Listen();
        using Activity? activity = s_source.StartActivity("operation");
        OperationScope scope = NewScope(temp, activity: activity);
        RentedBuffer<byte> bytes = scope.Buffers.Rent<byte>(100);
        RentedBuffer<long> longs = scope.Buffers.Rent<long>(10);
        scope.Buffers.Rent<int>(5).Dispose();

        scope.Complete();

        Assert.IsTrue(bytes.IsReturned);
        Assert.IsTrue(longs.IsReturned);
        Assert.AreEqual(0, scope.Budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.HasCount(2, scope.LeakedBuffers);
        Assert.AreEqual(typeof(byte).FullName, scope.LeakedBuffers[0].ElementType);
        Assert.AreEqual(typeof(long).FullName, scope.LeakedBuffers[1].ElementType);
        ActivityEvent recorded = activity!.Events.Single(static e => e.Name == OperationScope.BuffersLeakedEventName);
        Dictionary<string, object?> tags = TagsOf(recorded);
        Assert.AreEqual(2, tags[OperationScope.BufferCountAttribute]);
        Assert.AreEqual(scope.LeakedBuffers.Sum(static b => b.Bytes), tags[OperationScope.BufferBytesAttribute]);
    }

    [TestMethod]
    [Requirement("FR-DIA-163")]
    public void Complete_AllBuffersReturned_ListsNoneAndRecordsNoEvent()
    {
        using var temp = new TestTempDirectory();
        using ActivityListener listener = Listen();
        using Activity? activity = s_source.StartActivity("operation");
        OperationScope scope = NewScope(temp, activity: activity);
        scope.Buffers.Rent<byte>(100).Dispose();

        scope.Complete();

        Assert.IsEmpty(scope.LeakedBuffers);
        Assert.IsFalse(activity!.Events.Any(static e => e.Name == OperationScope.BuffersLeakedEventName));
    }

    // ---- Activity (FR-DIA-073) ----

    [TestMethod]
    [Requirement("FR-DIA-073")]
    public void Fail_RecordsTheExceptionOnTheActivityWithItsCodeAndNoMessage()
    {
        using var temp = new TestTempDirectory();
        using ActivityListener listener = Listen();
        using Activity? activity = s_source.StartActivity("operation");
        OperationScope scope = NewScope(temp, activity: activity);
        var exception = new ResourceLimitExceededException(LimitIds.MaxSlides, 1, 2);

        scope.Fail(exception);

        ActivityEvent recorded = activity!.Events.Single(static e => e.Name == "exception");
        Dictionary<string, object?> tags = TagsOf(recorded);
        Assert.AreEqual(typeof(ResourceLimitExceededException).FullName, tags["exception.type"]);
        Assert.AreEqual("PS0511", tags[DiagnosticsTelemetry.CodeAttribute]);
        Assert.IsFalse(tags.ContainsKey("exception.message"));
        Assert.AreEqual(ActivityStatusCode.Error, activity.Status);
    }

    [TestMethod]
    [Requirement("FR-DIA-073")]
    public void Complete_RecordsNoExceptionOnTheActivity()
    {
        using var temp = new TestTempDirectory();
        using ActivityListener listener = Listen();
        using Activity? activity = s_source.StartActivity("operation");
        OperationScope scope = NewScope(temp, activity: activity);

        scope.Complete();

        Assert.IsEmpty(activity!.Events);
        Assert.AreNotEqual(ActivityStatusCode.Error, activity.Status);
    }

    // ---- Nested scopes (FR-DIA-167) ----

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void BeginNested_SharesTheBudgetReporterAndCancellationOfTheOuterScope()
    {
        using var temp = new TestTempDirectory();
        using var source = new CancellationTokenSource();
        using OperationScope outer = NewScope(temp, cancellation: source.Token);

        using OperationScope nested = outer.BeginNested();

        Assert.AreSame(outer, nested.Parent);
        Assert.AreSame(outer.Budget, nested.Budget);
        Assert.AreSame(outer.Diagnostics, nested.Diagnostics);
        Assert.AreSame(outer.Limits, nested.Limits);
        Assert.AreSame(outer.Buffers, nested.Buffers);
        Assert.AreEqual(outer.Cancellation, nested.Cancellation);
        Assert.AreEqual(outer.CallerCancellation, nested.CallerCancellation);
        Assert.AreSame(outer.TimeProvider, nested.TimeProvider);
        Assert.AreNotSame(outer.Progress, nested.Progress);
        Assert.AreNotSame(outer.TemporaryFiles, nested.TemporaryFiles);
        Assert.AreEqual(outer.TemporaryFiles.Directory, nested.TemporaryFiles.Directory);
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void BeginNested_WorkOfTheNestedScopeCountsAgainstTheOuterTotals()
    {
        using var temp = new TestTempDirectory();
        ResourceLimits limits = s_limits with { MemoryBudgetBytes = 1000 };
        using OperationScope outer = NewScope(temp, limits);
        outer.Budget.Charge(LimitIds.MemoryBudgetBytes, 600);
        using OperationScope nested = outer.BeginNested();

        Assert.AreEqual(600, nested.Budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => nested.Budget.Charge(LimitIds.MemoryBudgetBytes, 600));
        nested.Budget.Charge(LimitIds.MemoryBudgetBytes, 400);

        Assert.AreEqual(1000, outer.Budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void BeginNested_WhenItEnds_ReleasesItsOwnResourcesOnlyAndKeepsTheOuterBudgetRunning()
    {
        using var temp = new TestTempDirectory();
        var clock = new TestClock();
        ResourceLimits limits = s_limits with { MaxDuration = TimeSpan.FromSeconds(5) };
        var sink = new CollectingDiagnosticsSink();
        OperationScope outer = NewScope(temp, limits, new DiagnosticsReporter(sink), clock: clock);
        string outerFile = Create(outer, "outer");
        Probe outerProbe = outer.Register(new Probe("outer"));
        OperationScope nested = outer.BeginNested();
        string nestedFile = Create(nested, "nested");
        Probe nestedProbe = nested.Register(new Probe("nested"));

        nested.Complete();

        Assert.IsTrue(nested.Succeeded);
        Assert.AreEqual(1, nestedProbe.DisposeCount);
        Assert.IsFalse(File.Exists(nestedFile));
        Assert.IsNull(nested.Summary, "The summary of the shared reporter belongs to the outer scope.");
        Assert.IsFalse(outer.IsClosed);
        Assert.AreEqual(0, outerProbe.DisposeCount);
        Assert.IsTrue(File.Exists(outerFile));
        outer.Diagnostics.ThrowIfAborted();

        // The shared MaxDuration timer was not stopped by the end of the nested scope.
        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => outer.CreateCheckpoint(1).Check());

        outer.Fail(new IOException("outer failed"));
        Assert.IsFalse(File.Exists(outerFile));
        Assert.AreEqual(1, outerProbe.DisposeCount);
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void BeginNested_FailureOfTheNestedScope_LeavesTheOuterOperationRunning()
    {
        using var temp = new TestTempDirectory();
        OperationScope outer = NewScope(temp);
        OperationScope nested = outer.BeginNested();
        string nestedFile = Create(nested, "nested");

        Assert.ThrowsExactly<InvalidDataException>(() => nested.Run<int>(_ => throw new InvalidDataException("thumbnail")));

        Assert.IsFalse(File.Exists(nestedFile));
        Assert.IsFalse(outer.IsClosed);
        Assert.IsNull(outer.Failure);
        outer.Complete();
        Assert.IsTrue(outer.Succeeded);
    }

    [TestMethod]
    public void BeginNested_OuterScopeEndsWhileNestedIsOpen_EndsTheNestedScopeToo()
    {
        using var temp = new TestTempDirectory();
        OperationScope outer = NewScope(temp);
        OperationScope nested = outer.BeginNested();
        string nestedFile = Create(nested, "nested");
        Probe nestedProbe = nested.Register(new Probe("nested"));

        outer.Fail(new IOException("outer failed"));

        Assert.IsTrue(nested.IsClosed);
        Assert.IsFalse(nested.Succeeded);
        Assert.AreEqual(1, nestedProbe.DisposeCount);
        Assert.IsFalse(File.Exists(nestedFile));
    }

    [TestMethod]
    [Requirement("FR-DIA-163")]
    public void BeginNested_PooledBuffersBelongToTheSharedBudgetAndAreReturnedByTheOuterScope()
    {
        using var temp = new TestTempDirectory();
        OperationScope outer = NewScope(temp);
        OperationScope nested = outer.BeginNested();
        RentedBuffer<byte> buffer = nested.Buffers.Rent<byte>(100);

        nested.Complete();

        Assert.IsFalse(buffer.IsReturned);
        Assert.IsEmpty(nested.LeakedBuffers);

        outer.Complete();

        Assert.IsTrue(buffer.IsReturned);
        Assert.HasCount(1, outer.LeakedBuffers);
    }

    [TestMethod]
    public void BeginNested_AfterTheOuterScopeEnded_Throws()
    {
        using var temp = new TestTempDirectory();
        OperationScope outer = NewScope(temp);
        outer.Complete();

        Assert.ThrowsExactly<ObjectDisposedException>(() => outer.BeginNested());
    }

    [TestMethod]
    public void BeginNested_NestedProgress_GoesToItsOwnHandler()
    {
        using var temp = new TestTempDirectory();
        var outerReports = new List<ProgressInfo>();
        var nestedReports = new List<ProgressInfo>();
        using OperationScope outer = NewScope(temp, progress: new SynchronousProgress(outerReports.Add));

        using OperationScope nested = outer.BeginNested(new SynchronousProgress(nestedReports.Add));
        using ProgressScope phase = nested.Progress.BeginPhase(ProgressPhase.Rendering, 1, 1, ProgressUnit.Pages);

        Assert.IsEmpty(outerReports);
        Assert.HasCount(1, nestedReports);
    }

    // ---- Test doubles ----

    private sealed class Probe(string name, List<string>? log = null, Exception? failure = null) : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose()
        {
            DisposeCount++;
            log?.Add("dispose:" + name);
            if (failure is not null)
            {
                throw failure;
            }
        }
    }

    private sealed class CallbackDisposable(Action onDispose) : IDisposable
    {
        public void Dispose()
        {
            onDispose();
        }
    }

    /// <summary>A progress handler that runs on the reporting thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SynchronousProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            handler(value);
        }
    }
}
