// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Fuzz.Workers;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of worker isolation and the watchdog of T36.06.03 (FR-TST-217): planted crash, exit, hang, allocation and recursion targets run in
/// real child processes, and each fault must become a finding for its input while the next input runs in a new worker.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class WorkerTests
{
    private static readonly byte[] s_trigger = SelfTestTargets.Trigger.ToArray();

    private static WorkerOptions SelfTest(TimeSpan? grace = null)
    {
        return new WorkerOptions { Registry = WorkerOptions.SelfTestRegistry, HangGrace = grace ?? WorkerOptions.DefaultHangGrace };
    }

    private static void RequireProcesses()
    {
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD()))
        {
            Assert.Inconclusive("This platform cannot start child processes.");
        }
    }

    private static WorkerHost Host(PlantedFault fault, OracleOptions? oracle = null, TimeSpan? grace = null)
    {
        RequireProcesses();
        return new WorkerHost(new PlantedFaultTarget(fault), oracle, SelfTest(grace));
    }

    private static void AssertWorkerGoesOn(WorkerHost host, int restarts)
    {
        FuzzExecution next = host.Run("ok"u8);

        Assert.AreEqual(RunOutcome.Clean, next.Verdict.Outcome, "The input after the fault did not run cleanly in a new worker.");
        Assert.AreEqual(WorkerEvent.None, next.Worker);
        Assert.AreEqual(restarts, host.Restarts);
        Assert.AreEqual(restarts + 1, host.WorkersStarted);
    }

    // ------------------------------------------------------------------ inputs that return

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void CleanInputs_RunInOneWorkerWithTheResultsOfARunInProcess()
    {
        using WorkerHost host = Host(PlantedFault.None);
        var local = new PlantedFaultTarget(PlantedFault.None);

        foreach (byte[] input in new[] { "ok"u8.ToArray(), [], "some longer input"u8.ToArray(), s_trigger })
        {
            FuzzExecution isolated = host.Run(input);
            FuzzExecution inProcess = Engine.RunInput(local, input);

            Assert.AreEqual(inProcess.Behaviour, isolated.Behaviour);
            Assert.AreEqual(inProcess.Result, isolated.Result);
            Assert.AreEqual(RunOutcome.Clean, isolated.Verdict.Outcome);
            Assert.AreEqual(WorkerEvent.None, isolated.Worker);
        }

        Assert.AreEqual(1, host.WorkersStarted);
        Assert.AreEqual(0, host.Restarts);
        Assert.AreNotEqual(Environment.ProcessId, host.WorkerProcessId);
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    public void UnexpectedException_IsJudgedInTheWorkerWithTheSignatureOfARunInProcess()
    {
        using WorkerHost host = Host(PlantedFault.Throw);
        FuzzExecution inProcess = Engine.RunInput(new PlantedFaultTarget(PlantedFault.Throw), s_trigger);

        FuzzExecution isolated = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.UnexpectedException, isolated.Verdict.Primary?.Kind);
        Assert.AreEqual(inProcess.Verdict.Primary?.Signature, isolated.Verdict.Primary?.Signature);
        Assert.AreEqual(inProcess.Verdict.Primary?.Message, isolated.Verdict.Primary?.Message);
        Assert.AreEqual("System.InvalidOperationException", isolated.Observation.ExceptionTypeName);
        Assert.AreEqual(WorkerEvent.None, isolated.Worker, "An exception the run throws must not end the worker.");
        int? worker = host.WorkerProcessId;
        Assert.AreEqual(RunOutcome.Clean, host.Run("ok"u8).Verdict.Outcome);
        Assert.AreEqual(worker, host.WorkerProcessId);
        Assert.AreEqual(1, host.WorkersStarted);
    }

    // ------------------------------------------------------------------ workers that end

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void FailFast_IsAWorkerCrashWithTheRuntimeMessage_AndTheNextInputGetsANewWorker()
    {
        using WorkerHost host = Host(PlantedFault.Crash);

        FuzzExecution crash = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.WorkerCrash, crash.Verdict.Primary?.Kind);
        Assert.AreEqual(WorkerEvent.Ended, crash.Worker);
        Assert.AreEqual(WorkerFault.Crash, crash.Observation.Fault);
        Assert.Contains("planted crash", crash.Verdict.Primary!.Message);
        Assert.Contains("exit code", crash.Verdict.Primary.Message);
        AssertWorkerGoesOn(host, restarts: 1);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void UnhandledExceptionOnAThread_IsAWorkerCrashWithTheExceptionType()
    {
        using WorkerHost host = Host(PlantedFault.ThreadCrash);

        FuzzExecution crash = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.WorkerCrash, crash.Verdict.Primary?.Kind);
        Assert.AreEqual("System.InvalidOperationException", crash.Verdict.Primary!.Signature.ExceptionType);
        Assert.Contains("planted crash on a thread", crash.Observation.StackTraceText ?? string.Empty);
        AssertWorkerGoesOn(host, restarts: 1);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void ExitDuringARun_IsAWorkerCrashWithTheExitCode()
    {
        using WorkerHost host = Host(PlantedFault.Exit);

        FuzzExecution exit = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.WorkerCrash, exit.Verdict.Primary?.Kind);
        Assert.Contains("exit code 3,", exit.Verdict.Primary!.Message);
        AssertWorkerGoesOn(host, restarts: 1);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    public void Recursion_IsAStackOverflowFinding()
    {
        using WorkerHost host = Host(PlantedFault.Recurse);

        FuzzExecution overflow = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.StackOverflow, overflow.Verdict.Primary?.Kind, overflow.Verdict.Primary?.Message);
        Assert.AreEqual(WorkerFault.StackOverflow, overflow.Observation.Fault);
        Assert.AreEqual(WorkerEvent.Ended, overflow.Worker);

        // The runtime writes the recursing frames to standard error; with the harness's own frames counted, they lead the signature.
        var frames = StackSignature.FromStackTraceText(FindingKind.StackOverflow, null, overflow.Observation.StackTraceText, new StackSignatureOptions { ExcludePrefixes = [] });
        Assert.AreEqual("PowerSharp.Fuzz.Workers.PlantedFaultTarget.Recurse", frames.Frames[0]);
        AssertWorkerGoesOn(host, restarts: 1);
    }

    // ------------------------------------------------------------------ the watchdog

    [TestMethod]
    [Requirement("FR-TST-217")]
    [Requirement("FR-TST-213")]
    public void Hang_IsKilledAtTheDeadlineAndIsATimeBudgetFinding()
    {
        var oracle = new OracleOptions { TimeBudget = TimeSpan.FromMilliseconds(300) };
        using WorkerHost host = Host(PlantedFault.Hang, oracle, grace: TimeSpan.FromMilliseconds(200));
        Assert.AreEqual(TimeSpan.FromMilliseconds(500), host.Deadline);
        _ = host.Run("ok"u8);

        var watch = Stopwatch.StartNew();
        FuzzExecution hang = host.Run(s_trigger);
        watch.Stop();

        Assert.AreEqual(FindingKind.TimeBudgetExceeded, hang.Verdict.Primary?.Kind);
        Assert.AreEqual(WorkerEvent.KilledForHang, hang.Worker);
        Assert.IsGreaterThan(host.Deadline, hang.Observation.Elapsed);
        Assert.IsLessThan(TimeSpan.FromSeconds(8), watch.Elapsed, "The watchdog did not kill the hung worker soon after the deadline.");
        Assert.Contains("the watchdog killed the worker", hang.Verdict.Primary!.Message);
        AssertWorkerGoesOn(host, restarts: 1);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    [Requirement("FR-TST-213")]
    public void Allocation_IsKilledAtTheMemoryBudgetAndIsAMemoryFinding()
    {
        var oracle = new OracleOptions { MemoryBudgetBytes = 64L << 20, TimeBudget = TimeSpan.FromSeconds(30) };
        using WorkerHost host = Host(PlantedFault.Allocate, oracle);

        FuzzExecution allocation = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.MemoryBudgetExceeded, allocation.Verdict.Primary?.Kind, allocation.Verdict.Primary?.Message);
        Assert.AreEqual(WorkerEvent.KilledForMemory, allocation.Worker, "The watchdog did not stop the allocation; the worker's oracle saw it after the run.");
        Assert.IsGreaterThan(64L << 20, allocation.Observation.MemoryBytes);
        Assert.IsLessThan(PlantedFaultTarget.AllocationCapBytes, allocation.Observation.MemoryBytes);
        AssertWorkerGoesOn(host, restarts: 1);
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    [Requirement("FR-TST-217")]
    public void GarbageOfEarlierInputs_DoesNotCountAgainstTheNextOne()
    {
        var oracle = new OracleOptions { MemoryBudgetBytes = 200L << 20, TimeBudget = TimeSpan.FromSeconds(30) };
        using WorkerHost host = Host(PlantedFault.Litter, oracle);

        for (int i = 0; i < 10; i++)
        {
            FuzzExecution run = host.Run(s_trigger);
            Assert.AreEqual(RunOutcome.Clean, run.Verdict.Outcome, $"Input {i}: {run.Verdict.Primary?.Message}");
        }

        Assert.AreEqual(1, host.WorkersStarted);
    }

    // ------------------------------------------------------------------ campaigns

    [TestMethod]
    [Requirement("FR-TST-217")]
    [TestCategory(TestCategories.Determinism)]
    public void Campaign_GoesOnAfterACrash_AndRepeatsForTheSameSeed()
    {
        var options = new FuzzCampaignOptions { Seed = 5, MaxInputs = 40, MaxDuration = Timeout.InfiniteTimeSpan, Workers = SelfTest() };
        RequireProcesses();

        FuzzCampaignResult first = new Engine().Run(new PlantedFaultTarget(PlantedFault.Crash), options);
        FuzzCampaignResult second = new Engine().Run(new PlantedFaultTarget(PlantedFault.Crash), options);

        Assert.AreEqual(40L, first.Executions);
        Assert.AreEqual(CampaignStopReason.InputLimit, first.StopReason);
        Assert.HasCount(1, first.Findings);
        Assert.AreEqual(FindingKind.WorkerCrash, first.Findings[0].Kind);
        CollectionAssert.AreEqual(s_trigger, first.Findings[0].Input.ToArray());
        Assert.IsGreaterThanOrEqualTo(1, first.WorkerRestarts);

        Assert.AreEqual(first.Findings[0].Signature, second.Findings[0].Signature);
        Assert.AreEqual(first.WorkerRestarts, second.WorkerRestarts);
        Assert.HasCount(first.Corpus.Count, second.Corpus);
        for (int i = 0; i < first.Corpus.Count; i++)
        {
            CollectionAssert.AreEqual(first.Corpus[i].ToArray(), second.Corpus[i].ToArray(), $"Corpus entry {i} differs.");
        }
    }

    [TestMethod]
    [Requirement("FR-TST-210")]
    [TestCategory(TestCategories.Determinism)]
    public void Campaign_InWorkers_KeepsTheCorpusOfTheCampaignInProcess()
    {
        var inProcess = new FuzzCampaignOptions { Seed = 9, MaxInputs = 300, MaxDuration = Timeout.InfiniteTimeSpan };
        var isolated = new FuzzCampaignOptions { Seed = 9, MaxInputs = 300, MaxDuration = Timeout.InfiniteTimeSpan, Workers = SelfTest() };
        RequireProcesses();

        FuzzCampaignResult local = new Engine().Run(new PlantedFaultTarget(PlantedFault.None), inProcess);
        FuzzCampaignResult worker = new Engine().Run(new PlantedFaultTarget(PlantedFault.None), isolated);

        Assert.AreEqual(local.Behaviours, worker.Behaviours);
        Assert.HasCount(local.Corpus.Count, worker.Corpus);
        for (int i = 0; i < local.Corpus.Count; i++)
        {
            CollectionAssert.AreEqual(local.Corpus[i].ToArray(), worker.Corpus[i].ToArray(), $"Corpus entry {i} differs.");
        }

        Assert.AreEqual(0, worker.WorkerRestarts);
    }

    [TestMethod]
    [Requirement("FR-TST-217")]
    [Requirement("FR-TST-214")]
    public void Smoke_InWorkers_WritesTheCrashFinding()
    {
        RequireProcesses();
        using var temp = new TestTempDirectory();
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Program.Run(
            ["smoke", "--target", SelfTestTargets.NameOf(PlantedFault.Crash), "--inputs", "20", "--findings", temp.Path],
            output,
            error,
            SelfTestTargets.CreateRegistry(),
            WorkerOptions.SelfTestRegistry);

        Assert.AreEqual(Program.FindingsFound, exitCode, error.ToString() + output);
        Assert.Contains("self-test.crash: 20 inputs, ", output.ToString());
        Assert.Contains("1 findings, 1 worker restarts;", output.ToString());
        string[] folders = Directory.GetDirectories(Path.Combine(temp.Path, "self-test.crash"));
        Assert.HasCount(1, folders);
        var metadata = FindingMetadata.Parse(File.ReadAllText(Path.Combine(folders[0], FindingLayout.MetadataFileName)));
        Assert.AreEqual(FindingKind.WorkerCrash, metadata.Kind);
        CollectionAssert.AreEqual(s_trigger, File.ReadAllBytes(Path.Combine(folders[0], FindingLayout.InputFileName)));
    }

    // ------------------------------------------------------------------ errors of the harness

    [TestMethod]
    public void TargetUnknownToTheWorker_FailsToStartWithTheWorkersMessage()
    {
        RequireProcesses();
        using var host = new WorkerHost(new RecordingTarget("not-in-the-registry"), null, SelfTest());

        InvalidOperationException failure = Assert.ThrowsExactly<InvalidOperationException>(() => host.Run("ok"u8));

        Assert.Contains("unknown target 'not-in-the-registry'", failure.Message);
        Assert.AreEqual(0, host.WorkersStarted);
    }

    [TestMethod]
    public void OracleRulesThatCannotCrossTheProcessBoundary_AreRefused()
    {
        var target = new PlantedFaultTarget(PlantedFault.None);

        _ = Assert.ThrowsExactly<ArgumentException>(() => new WorkerHost(target, new OracleOptions { IsDocumentedArgumentException = static _ => true }, SelfTest()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new WorkerHost(target, new OracleOptions { Signature = new StackSignatureOptions { MaxFrames = 2 } }, SelfTest()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new WorkerOptions { Registry = "elsewhere" });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WorkerOptions { HangGrace = TimeSpan.FromSeconds(-1) });
    }

    [TestMethod]
    public void Deadline_DoublesTheBudgetForADeterminismCheck()
    {
        var oracle = new OracleOptions { TimeBudget = TimeSpan.FromSeconds(2) };
        var options = new WorkerOptions { HangGrace = TimeSpan.FromSeconds(1), Command = new WorkerCommand("unused") };

        using var single = new WorkerHost(new PlantedFaultTarget(PlantedFault.None), oracle, options);
        using var twice = new WorkerHost(new NondeterministicTarget(), oracle, options);

        Assert.AreEqual(TimeSpan.FromSeconds(3), single.Deadline);
        Assert.AreEqual(TimeSpan.FromSeconds(5), twice.Deadline);
    }

    [TestMethod]
    public void ForThisTool_FindsTheToolNextToTheTests()
    {
        var command = WorkerCommand.ForThisTool();

        Assert.IsTrue(File.Exists(command.FileName) || command.FileName == "dotnet", command.FileName);
        Assert.Contains("PowerSharp.Fuzz", string.Join(' ', [command.FileName, .. command.Arguments]));
    }
}
