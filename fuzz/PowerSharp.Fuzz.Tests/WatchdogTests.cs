// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Fuzz.Workers;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the parts of T36.06.03 (FR-TST-217) that need no child process: the watchdog's decisions with simulated workers, the reading of
/// crash reports, the worker protocol and the worker loop on in-memory streams.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WatchdogTests
{
    private static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(20);

    // ------------------------------------------------------------------ the watchdog

    [TestMethod]
    [DataRow(0, 0L, null)]
    [DataRow(100, 500L, null)]
    [DataRow(101, 0L, "Hang")]
    [DataRow(0, 501L, "Memory")]
    [DataRow(101, 501L, "Memory")]
    public void Decide_StopsOnlyPastTheDeadlineOrTheMemoryLimit(int milliseconds, long growth, string? verdict)
    {
        using var watchdog = new Watchdog(TimeSpan.FromSeconds(10), 500);

        Assert.AreEqual(verdict, watchdog.Decide(TimeSpan.FromMilliseconds(milliseconds), growth, TimeSpan.FromMilliseconds(100))?.ToString());
    }

    [TestMethod]
    public void Watch_Answer_IsRespondedWithoutAKillOrAMemoryCheck()
    {
        using var watchdog = new Watchdog(TimeSpan.FromSeconds(10), 100, s_step);
        var worker = new FakeWorker { Answer = [1, 2], Memory = static () => long.MaxValue };

        WatchResult result = watchdog.Watch(worker, 0);

        Assert.AreEqual(WatchdogVerdict.Responded, result.Verdict);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, result.Response);
        Assert.IsFalse(worker.Killed);
        Assert.AreEqual(0, worker.MemoryChecks);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void Watch_EndedWorker_IsEndedWithoutAKill()
    {
        using var watchdog = new Watchdog(TimeSpan.FromSeconds(10), 100, s_step);
        var worker = new FakeWorker { EndAtOnce = true };

        WatchResult result = watchdog.Watch(worker, 0);

        Assert.AreEqual(WatchdogVerdict.Ended, result.Verdict);
        Assert.IsFalse(worker.Killed);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void Watch_NoAnswer_KillsTheWorkerOncePastTheDeadline()
    {
        using var watchdog = new Watchdog(TimeSpan.FromMilliseconds(60), 1L << 40, s_step);
        var worker = new FakeWorker();

        WatchResult result = watchdog.Watch(worker, 0);

        Assert.AreEqual(WatchdogVerdict.Hang, result.Verdict);
        Assert.IsTrue(worker.Killed);
        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(60), result.Elapsed);
        Assert.IsNull(result.Response);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void Watch_MemoryGrowth_KillsTheWorkerOncePastTheLimitOverTheBaseline()
    {
        using var watchdog = new Watchdog(TimeSpan.FromSeconds(10), 500, s_step);
        var worker = new FakeWorker { Memory = static () => 1_000 + 600 };

        WatchResult result = watchdog.Watch(worker, 1_000);

        Assert.AreEqual(WatchdogVerdict.Memory, result.Verdict);
        Assert.IsTrue(worker.Killed);
        Assert.AreEqual(600L, result.MemoryGrowth);
        Assert.IsLessThan(TimeSpan.FromSeconds(5), result.Elapsed);
    }

    [TestMethod]
    public void Watch_WithoutMemoryChecks_UsesItsOwnDeadline()
    {
        // The start-up wait: a worker that loads a large target may use memory, and has its own timeout.
        using var watchdog = new Watchdog(TimeSpan.FromSeconds(10), 500, s_step);
        var worker = new FakeWorker { Memory = static () => long.MaxValue };

        WatchResult result = watchdog.Watch(worker, 0, TimeSpan.FromMilliseconds(40), checkMemory: false);

        Assert.AreEqual(WatchdogVerdict.Hang, result.Verdict);
        Assert.AreEqual(0, worker.MemoryChecks);
    }

    [TestMethod]
    public void Watch_AfterAKill_WatchesTheNextWorker()
    {
        using var watchdog = new Watchdog(TimeSpan.FromMilliseconds(30), 1L << 40, s_step);
        _ = watchdog.Watch(new FakeWorker(), 0);
        var next = new FakeWorker { Answer = [7] };

        WatchResult result = watchdog.Watch(next, 0);
        Thread.Sleep(100);

        Assert.AreEqual(WatchdogVerdict.Responded, result.Verdict);
        Assert.IsFalse(next.Killed, "The watchdog killed a worker after its input was answered.");
    }

    [TestMethod]
    public void Watchdog_InvalidSettingsAndUseAfterDispose_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Watchdog(TimeSpan.Zero, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Watchdog(TimeSpan.FromSeconds(1), 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Watchdog(TimeSpan.FromSeconds(1), 1, TimeSpan.Zero));
        var watchdog = new Watchdog(TimeSpan.FromSeconds(1), 1);
        watchdog.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => watchdog.Watch(new FakeWorker { Answer = [1] }, 0));
    }
    // ------------------------------------------------------------------ crash reports

    [TestMethod]
    [DataRow(CrashReport.WindowsStackOverflow, "", WorkerFault.StackOverflow)]
    [DataRow(134, "Stack overflow.\nRepeat 100 times:\n   at Ns.Type.Recurse(Int32)\n", WorkerFault.StackOverflow)]
    [DataRow(134, "Process terminated. planted crash\n   at System.Environment.FailFast(System.String)\n", WorkerFault.Crash)]
    [DataRow(-2146232797, "", WorkerFault.Crash)]
    [DataRow(3, "", WorkerFault.Crash)]
    public void Classify_TellsStackOverflowsFromOtherCrashes(int exitCode, string error, WorkerFault fault)
    {
        Assert.AreEqual(fault, CrashReport.Classify(exitCode, error));
    }

    [TestMethod]
    [DataRow("Unhandled exception. System.InvalidOperationException: boom\n   at A.B.C()\n", "System.InvalidOperationException")]
    [DataRow("noise\r\nUnhandled exception. System.IO.IOException\r\n", "System.IO.IOException")]
    [DataRow("Unhandled exception. Ns.Outer+Inner`1: x", "Ns.Outer+Inner`1")]
    [DataRow("Unhandled exception. not a type name: x", null)]
    [DataRow("Process terminated. planted crash", null)]
    public void FindExceptionType_ReadsTheUnhandledExceptionLine(string error, string? type)
    {
        Assert.AreEqual(type, CrashReport.FindExceptionType(error));
    }

    [TestMethod]
    public void Describe_HasTheExitCodeAndTheFirstLineOfStandardError()
    {
        string message = CrashReport.Describe(WorkerFault.Crash, -2146232797, "\r\nProcess terminated.\r\nplanted crash\r\n   at X.Y()\r\n   at X.Z()\r\n");
        string unhandled = CrashReport.Describe(WorkerFault.Crash, 1, "Unhandled exception. System.Exception: boom\n   at X.Y()\n");
        string overflow = CrashReport.Describe(WorkerFault.StackOverflow, CrashReport.WindowsStackOverflow, "Stack overflow.\nRepeated 24044 times:\n------\n   at X.Y()\n------\n   at X.Z()\n");
        string empty = CrashReport.Describe(WorkerFault.StackOverflow, 134, string.Empty);
        string longLine = CrashReport.Describe(WorkerFault.Crash, 1, new string('x', 1_000));

        Assert.AreEqual("The worker ended abnormally (exit code -2146232797, 0x80131623): Process terminated. planted crash", message);
        Assert.AreEqual("The worker ended abnormally (exit code 1, 0x00000001): Unhandled exception. System.Exception: boom", unhandled);
        Assert.AreEqual("The worker ended with a stack overflow (exit code -1073741571, 0xC00000FD): Stack overflow.", overflow);
        Assert.AreEqual("The worker ended with a stack overflow (exit code 134, 0x00000086).", empty);
        Assert.IsLessThan(300, longLine.Length);
        Assert.EndsWith("...", longLine);
    }

    // ------------------------------------------------------------------ the protocol

    [TestMethod]
    public void Frames_RoundTrip_AndEndAtTheEndOfTheStream()
    {
        using var stream = new MemoryStream();
        WorkerProtocol.WriteFrame(stream, "first"u8);
        WorkerProtocol.WriteFrame(stream, []);
        stream.Write([9, 0, 0, 0, 1, 2]);
        stream.Position = 0;

        CollectionAssert.AreEqual("first"u8.ToArray(), WorkerProtocol.ReadFrame(stream));
        Assert.IsEmpty(WorkerProtocol.ReadFrame(stream)!);
        Assert.IsNull(WorkerProtocol.ReadFrame(stream), "A truncated frame is the end of the stream.");
        Assert.IsNull(WorkerProtocol.ReadFrame(stream));
    }

    [TestMethod]
    public void ReadFrame_ImpossibleLength_Throws()
    {
        using var stream = new MemoryStream([0xFF, 0xFF, 0xFF, 0xFF]);

        _ = Assert.ThrowsExactly<InvalidDataException>(() => WorkerProtocol.ReadFrame(stream));
    }

    [TestMethod]
    public void ReadyFrame_RoundTrips_AndOtherBytesAreRefused()
    {
        (string target, int processId) = WorkerProtocol.DecodeReady(WorkerProtocol.EncodeReady("self-test.clean", 42));

        Assert.AreEqual("self-test.clean", target);
        Assert.AreEqual(42, processId);
        _ = Assert.ThrowsExactly<InvalidDataException>(() => WorkerProtocol.DecodeReady("nonsense"u8.ToArray()));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => WorkerProtocol.DecodeReady([]));
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    public void ExecutionFrame_KeepsWhatTheOracleAndTheEngineNeed()
    {
        FuzzExecution[] executions =
        [
            Engine.RunInput(new PlantedBugTarget(), "a BUG"u8),
            Engine.RunInput(new RejectingTarget(), [1]),
            Engine.RunInput(new NondeterministicTarget(), [7]),
            Engine.RunInput(new RecordingTarget("recording"), "12345"u8),
        ];

        foreach (FuzzExecution original in executions)
        {
            FuzzExecution copy = WorkerProtocol.DecodeExecution(WorkerProtocol.EncodeExecution(original));

            Assert.AreEqual(original.Behaviour, copy.Behaviour);
            Assert.AreEqual(original.Result, copy.Result);
            Assert.AreEqual(original.Verdict.Outcome, copy.Verdict.Outcome);
            Assert.AreEqual(original.Verdict.AcceptedExceptionType, copy.Verdict.AcceptedExceptionType);
            Assert.HasCount(original.Verdict.Violations.Count, copy.Verdict.Violations);
            for (int i = 0; i < original.Verdict.Violations.Count; i++)
            {
                Assert.AreEqual(original.Verdict.Violations[i], copy.Verdict.Violations[i]);
            }

            Assert.AreEqual(original.Observation.Elapsed, copy.Observation.Elapsed);
            Assert.AreEqual(original.Observation.MemoryBytes, copy.Observation.MemoryBytes);
            Assert.AreEqual(original.Observation.Determinism, copy.Observation.Determinism);
            Assert.AreEqual(original.Observation.Exception?.GetType().FullName, copy.Observation.ExceptionTypeName);
            Assert.IsNull(copy.Observation.Exception);
        }

        Assert.Contains("planted bug", WorkerProtocol.DecodeExecution(WorkerProtocol.EncodeExecution(executions[0])).Verdict.Primary!.Message);
        Assert.IsNotNull(WorkerProtocol.DecodeExecution(WorkerProtocol.EncodeExecution(executions[0])).Observation.StackTraceText, "A failing run keeps its stack trace.");
    }

    [TestMethod]
    public void ExecutionFrame_Damaged_IsRefused()
    {
        byte[] frame = WorkerProtocol.EncodeExecution(Engine.RunInput(new PlantedBugTarget(), "BUG"u8));

        _ = Assert.ThrowsExactly<InvalidDataException>(() => WorkerProtocol.DecodeExecution(frame[..^3]));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => WorkerProtocol.DecodeExecution([.. frame, 0]));
    }

    // ------------------------------------------------------------------ the worker loop

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void WorkerServer_AnswersEveryInputAfterTheReadyFrame_AndStopsAtTheEndOfItsInput()
    {
        using var requests = new MemoryStream();
        WorkerProtocol.WriteFrame(requests, "ok"u8);
        WorkerProtocol.WriteFrame(requests, SelfTestTargets.Trigger);
        requests.Position = 0;
        using var responses = new MemoryStream();
        using var error = new StringWriter();

        int exitCode = WorkerServer.Run(["worker", "self-test.throw", "--registry", "self-test", "--time-budget-ticks", "100000000", "--memory-budget", "1000000000"], requests, responses, error);

        Assert.AreEqual(WorkerServer.Stopped, exitCode, error.ToString());
        responses.Position = 0;
        Assert.AreEqual("self-test.throw", WorkerProtocol.DecodeReady(WorkerProtocol.ReadFrame(responses)!).Target);
        Assert.AreEqual(RunOutcome.Clean, WorkerProtocol.DecodeExecution(WorkerProtocol.ReadFrame(responses)!).Verdict.Outcome);
        Assert.AreEqual(FindingKind.UnexpectedException, WorkerProtocol.DecodeExecution(WorkerProtocol.ReadFrame(responses)!).Verdict.Primary?.Kind);
        Assert.IsNull(WorkerProtocol.ReadFrame(responses));
    }

    [TestMethod]
    [DataRow("worker")]
    [DataRow("worker", "--registry", "self-test")]
    [DataRow("worker", "self-test.clean", "--registry", "nowhere")]
    [DataRow("worker", "no-such-target", "--registry", "self-test")]
    [DataRow("worker", "self-test.clean", "--time-budget-ticks", "0")]
    [DataRow("worker", "self-test.clean", "--memory-budget")]
    [DataRow("worker", "self-test.clean", "--colour", "red")]
    public void WorkerServer_BadArguments_AreUsageErrors(params string[] args)
    {
        using var requests = new MemoryStream();
        using var responses = new MemoryStream();
        using var error = new StringWriter();

        int exitCode = WorkerServer.Run(args, requests, responses, error);

        Assert.AreEqual(WorkerServer.UsageError, exitCode);
        Assert.StartsWith("PowerSharp.Fuzz worker: ", error.ToString());
        Assert.AreEqual(0L, responses.Length, "No ready frame may follow a usage error.");
    }

    [TestMethod]
    public void SelfTestRegistry_HasOneTargetPerFault_AndIsNotInTheDefaultRegistry()
    {
        TargetRegistry registry = SelfTestTargets.CreateRegistry();

        Assert.HasCount(Enum.GetValues<PlantedFault>().Length, registry.Targets);
        Assert.IsTrue(TargetRegistry.CreateDefault().Targets.All(static target => !target.Name.StartsWith("self-test.", StringComparison.Ordinal)));
        Assert.AreEqual(RunOutcome.Clean, Engine.RunInput(new PlantedFaultTarget(PlantedFault.Hang), "ok"u8).Verdict.Outcome);
    }

    /// <summary>A worker that answers at once, ends at once, or waits until it is killed; its memory is a function.</summary>
    private sealed class FakeWorker : IWatchedWorker
    {
        private readonly object _gate = new();
        private bool _killed;
        private int _memoryChecks;

        public byte[]? Answer { get; init; }

        public bool EndAtOnce { get; init; }

        public Func<long> Memory { get; init; } = static () => 0;

        public bool Killed
        {
            get
            {
                lock (_gate)
                {
                    return _killed;
                }
            }
        }

        public int MemoryChecks => Volatile.Read(ref _memoryChecks);

        public long MemoryBytes
        {
            get
            {
                _ = Interlocked.Increment(ref _memoryChecks);
                return Memory();
            }
        }

        public byte[]? Receive()
        {
            if (Answer is not null || EndAtOnce)
            {
                return Answer;
            }

            lock (_gate)
            {
                if (!_killed)
                {
                    _ = Monitor.Wait(_gate, TimeSpan.FromSeconds(10));
                }
            }

            return null;
        }

        public void Kill()
        {
            lock (_gate)
            {
                _killed = true;
                Monitor.PulseAll(_gate);
            }
        }
    }
}
