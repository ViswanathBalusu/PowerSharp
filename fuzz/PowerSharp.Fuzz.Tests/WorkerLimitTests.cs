// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Fuzz.Workers;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of T36.06.09 (FR-TST-501): workers run with <c>ResourceLimits.Untrusted</c> and under operating-system memory and time limits.
/// The planted targets allocate past the memory limit, spin past the time limit and start a process; the operating system, not the
/// watchdog, must stop them (the watchdog's budgets are set out of the way), and a worker must not outlive a killed fuzz tool. The
/// enforcement is implemented and verified on Windows; elsewhere the tests that need the operating system's enforcement are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class WorkerLimitTests
{
    private static readonly byte[] s_trigger = SelfTestTargets.Trigger.ToArray();
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(30);

    private static void RequireEnforcement(bool needsMemory = false)
    {
        if (!WorkerLimits.IsEnforced || (needsMemory && !WorkerLimits.IsMemoryEnforced))
        {
            Assert.Inconclusive("This platform does not enforce the limit with the operating system.");
        }
    }

    private static WorkerOptions Options(WorkerLimits? limits = null, TimeSpan? grace = null)
    {
        return new WorkerOptions { Registry = WorkerOptions.SelfTestRegistry, Limits = limits ?? new WorkerLimits(), HangGrace = grace ?? WorkerOptions.DefaultHangGrace };
    }

    private static ProcessStartInfo ToolInfo(params string[] arguments)
    {
        var command = WorkerCommand.ForThisTool();
        var info = new ProcessStartInfo(command.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in command.Arguments.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    // ------------------------------------------------------------------ the limits themselves

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void Defaults_AreTheOracleMemoryBudgetPlusHeadroom_AndTenMinutesOfProcessorTime()
    {
        var oracle = new OracleOptions { MemoryBudgetBytes = 100L << 20 };

        ResolvedWorkerLimits resolved = new WorkerLimits().Resolve(oracle);

        Assert.AreEqual((100L << 20) + WorkerLimits.DefaultMemoryHeadroomBytes, resolved.MemoryBytes);
        Assert.AreEqual(TimeSpan.FromMinutes(10), resolved.CpuTime);
        Assert.AreEqual(600L, resolved.CpuSeconds);
        Assert.IsTrue(resolved.MemoryBytes > oracle.MemoryBudgetBytes, "The operating system's memory limit must lie above the watchdog's budget.");
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void ExplicitLimits_ReplaceTheDefaults()
    {
        ResolvedWorkerLimits resolved = new WorkerLimits { MemoryBytes = 123456, CpuTime = TimeSpan.FromMilliseconds(1500) }.Resolve(new OracleOptions());

        Assert.AreEqual(123456L, resolved.MemoryBytes);
        Assert.AreEqual(2L, resolved.CpuSeconds, "The time limit of the shell's ulimit is in whole seconds, rounded up.");
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void InvalidLimits_AreRefused()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new WorkerLimits { MemoryBytes = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new WorkerLimits { CpuTime = TimeSpan.Zero });
        _ = Assert.Throws<ArgumentNullException>(static () => new WorkerOptions { Limits = null! });
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void EveryWorkerOptionsHasTheLimitsOn_ThereIsNoWayToTurnThemOff()
    {
        Assert.IsNotNull(new WorkerOptions().Limits);
        Assert.AreEqual(new WorkerLimits(), new WorkerOptions().Limits);
    }

    // ------------------------------------------------------------------ the untrusted profile in the worker

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void TheWorkersResourceLimits_EqualUntrusted()
    {
        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.ReportLimits), options: Options());

        FuzzExecution plain = host.Run("ok"u8);
        FuzzExecution withTrigger = host.Run(s_trigger);
        FuzzExecution inProcess = Engine.RunInput(new PlantedFaultTarget(PlantedFault.ReportLimits), "ok"u8);

        Assert.AreEqual(PlantedFaultTarget.LimitsAreUntrusted, plain.Result.Outcome, "The worker's scope did not carry ResourceLimits.Untrusted.");
        Assert.AreEqual(PlantedFaultTarget.LimitsAreUntrusted, withTrigger.Result.Outcome);
        Assert.AreEqual(PlantedFaultTarget.LimitsAreUntrusted, inProcess.Result.Outcome);
        Assert.AreEqual(1, host.WorkersStarted);
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void TheUntrustedProfile_IsNotTheServerProfile()
    {
        // The planted check compares with Equals; this keeps it from passing for a profile that only looks similar.
        Assert.IsFalse(ResourceLimits.Server.Equals(ResourceLimits.Untrusted));
        Assert.IsFalse(ResourceLimits.TrustedDesktop.Equals(ResourceLimits.Untrusted));
    }

    // ------------------------------------------------------------------ memory

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AllocationPastTheMemoryLimit_IsStoppedByTheOperatingSystem_AndTheNextInputGetsANewWorker()
    {
        RequireEnforcement(needsMemory: true);

        // The watchdog's budget is out of reach (8 GiB) and the target would take 1 GiB if nothing stopped it: only the operating system's
        // limit of 400 MiB can end this run.
        var oracle = new OracleOptions { MemoryBudgetBytes = 8L << 30 };
        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.Allocate), oracle, Options(new WorkerLimits { MemoryBytes = 400L << 20 }));

        FuzzExecution run = host.Run(s_trigger);

        Assert.AreNotEqual(RunOutcome.Clean, run.Verdict.Outcome, "The allocation reached 1 GiB although the operating system's limit is 400 MiB.");
        Assert.IsTrue(
            run.Verdict.Primary?.Kind is FindingKind.MemoryBudgetExceeded or FindingKind.WorkerCrash,
            $"The input was not recorded as a memory or crash finding: {run.Verdict.Primary?.Kind}: {run.Verdict.Primary?.Message}");

        FuzzExecution next = host.Run("ok"u8);
        Assert.AreEqual(RunOutcome.Clean, next.Verdict.Outcome, "The input after the overrun did not run cleanly.");
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void TheWatchdogStillStopsAnAllocationBelowTheOperatingSystemLimit()
    {
        RequireEnforcement();

        // The default limit lies above the oracle's budget, so the watchdog (budget 200 MiB) ends the run first and records it as before.
        var oracle = new OracleOptions { MemoryBudgetBytes = 200L << 20 };
        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.Allocate), oracle, Options());

        FuzzExecution run = host.Run(s_trigger);

        Assert.AreEqual(FindingKind.MemoryBudgetExceeded, run.Verdict.Primary?.Kind);
        Assert.AreEqual(WorkerEvent.KilledForMemory, run.Worker);
        Assert.AreEqual(RunOutcome.Clean, host.Run("ok"u8).Verdict.Outcome);
        Assert.AreEqual(1, host.Restarts);
    }

    // ------------------------------------------------------------------ time

    [TestMethod]
    [Requirement("FR-TST-501")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ALoopPastTheProcessorTimeLimit_IsKilledByTheOperatingSystemAndRecorded_AndTheNextInputGetsANewWorker()
    {
        RequireEnforcement();

        // The watchdog's deadline is 70 s; only the operating system's limit of 3 s of processor time can end the spin sooner.
        using var host = new WorkerHost(
            new PlantedFaultTarget(PlantedFault.Spin),
            options: Options(new WorkerLimits { CpuTime = TimeSpan.FromSeconds(3) }, grace: TimeSpan.FromSeconds(60)));
        var clock = Stopwatch.StartNew();

        FuzzExecution run = host.Run(s_trigger);

        Assert.IsLessThan(TimeSpan.FromSeconds(40), clock.Elapsed, "The watchdog, not the operating system, ended the run.");
        Assert.AreEqual(WorkerEvent.KilledByLimit, run.Worker, run.Verdict.Primary?.Message);
        Assert.AreEqual(FindingKind.TimeBudgetExceeded, run.Verdict.Primary?.Kind);
        Assert.Contains("processor-time limit", run.Verdict.Primary!.Message);
        Assert.AreEqual("w:os-limit", run.Behaviour);

        FuzzExecution next = host.Run("ok"u8);
        Assert.AreEqual(RunOutcome.Clean, next.Verdict.Outcome);
        Assert.AreEqual(2, host.WorkersStarted);
        Assert.AreEqual(1, host.Restarts);
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AWorkerThatHasUsedMostOfItsProcessorTime_IsReplacedBeforeTheNextInput_NotKilledMidInput()
    {
        RequireEnforcement();

        // The deadline is 2 s, so two runs of it (4 s) do not fit in the 4 s limit once the worker has used some time: after its first
        // input the worker is replaced, not left to be killed by the operating system in the middle of an input.
        var oracle = new OracleOptions { TimeBudget = TimeSpan.FromSeconds(1) };
        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.None), oracle, Options(new WorkerLimits { CpuTime = TimeSpan.FromSeconds(4) }));

        for (int i = 0; i < 3; i++)
        {
            FuzzExecution run = host.Run("ok"u8);
            Assert.AreEqual(RunOutcome.Clean, run.Verdict.Outcome);
            Assert.AreEqual(WorkerEvent.None, run.Worker);
        }

        Assert.AreEqual(2, host.Recycles);
        Assert.AreEqual(3, host.WorkersStarted);
        Assert.AreEqual(0, host.Restarts, "A replaced worker is not a crash.");
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AWorkerWithPlentyOfProcessorTimeLeft_IsNotReplaced()
    {
        RequireEnforcement();
        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.None), options: Options());

        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(RunOutcome.Clean, host.Run("ok"u8).Verdict.Outcome);
        }

        Assert.AreEqual(0, host.Recycles);
        Assert.AreEqual(1, host.WorkersStarted);
    }

    // ------------------------------------------------------------------ the worker's process

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AWorkerCannotStartAProcessOfItsOwn_OnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("The active-process limit is a job-object limit of Windows.");
        }

        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.SpawnProcess), options: Options());

        FuzzExecution run = host.Run(s_trigger);

        Assert.AreNotEqual("spawn:exit=0", run.Result.Outcome, "The worker started a process and it ran.");
        Assert.IsNotNull(run.Result.Outcome, run.Verdict.Primary?.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void WithoutTheJobObject_TheSamePlantedSpawnRuns()
    {
        // The control of the test above: a worker that was not put under the limits can start the process, so the result there is the
        // limit's doing and not that of the platform or the tool.
        var oracle = new OracleOptions();
        var target = new PlantedFaultTarget(PlantedFault.SpawnProcess);

        FuzzExecution inProcess = Engine.RunInput(target, s_trigger, new Oracle(oracle));

        Assert.AreEqual("spawn:exit=0", inProcess.Result.Outcome, inProcess.Verdict.Primary?.Message);
    }

    // ------------------------------------------------------------------ a killed tool takes its workers down

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AHardKilledTool_TakesItsWorkerDown()
    {
        RequireEnforcement();
        ProcessStartInfo info = ToolInfo(WorkerParentProbe.Command);
        using Process parent = Process.Start(info)!;
        try
        {
            string? line = parent.StandardOutput.ReadLine();
            if (line is null)
            {
                Assert.Fail("The probe wrote nothing.");
            }

            Assert.StartsWith("worker ", line);
            int workerId = int.Parse(line["worker ".Length..], NumberStyles.None, CultureInfo.InvariantCulture);
            using var worker = Process.GetProcessById(workerId);
            Assert.IsFalse(worker.HasExited, "The worker was gone before the tool was killed.");

            parent.Kill();
            _ = parent.WaitForExit(s_wait);

            Assert.IsTrue(worker.WaitForExit(s_wait), "The worker outlived its killed parent.");
        }
        finally
        {
            if (!parent.HasExited)
            {
                parent.Kill(entireProcessTree: true);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AWorkerWatchingItsParent_EndsWhenTheParentIsGone_WithoutAJobObject()
    {
        // The Unix mechanism, run here on every platform: this process starts two plain processes, so no job object ties them together.
        RequireEnforcement();
        using Process parent = Process.Start(ToolInfo(WorkerServer.Command, "self-test.clean", "--registry", WorkerOptions.SelfTestRegistry))!;
        using Process worker = Process.Start(ToolInfo(WorkerServer.Command, "self-test.hang", "--registry", WorkerOptions.SelfTestRegistry, "--parent-pid", parent.Id.ToString(CultureInfo.InvariantCulture)))!;
        try
        {
            _ = parent.StandardOutput.BaseStream.ReadByte();
            _ = worker.StandardOutput.BaseStream.ReadByte();
            Assert.IsFalse(worker.HasExited);

            parent.Kill();

            Assert.IsTrue(worker.WaitForExit(s_wait), "The worker did not end with its parent.");
            Assert.AreEqual(WorkerServer.ParentGone, worker.ExitCode);
        }
        finally
        {
            if (!worker.HasExited)
            {
                worker.Kill();
            }

            if (!parent.HasExited)
            {
                parent.Kill();
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void AWorkerWhoseParentIsAlreadyGone_EndsAtOnce()
    {
        RequireEnforcement();
        int vanished;
        using (Process gone = Process.Start(ToolInfo(WorkerServer.Command, "self-test.clean", "--registry", WorkerOptions.SelfTestRegistry))!)
        {
            vanished = gone.Id;
            gone.Kill();
            _ = gone.WaitForExit(s_wait);
        }

        using Process worker = Process.Start(ToolInfo(WorkerServer.Command, "self-test.hang", "--registry", WorkerOptions.SelfTestRegistry, "--parent-pid", vanished.ToString(CultureInfo.InvariantCulture)))!;
        try
        {
            Assert.IsTrue(worker.WaitForExit(s_wait), "The worker of a vanished parent kept running.");
            Assert.AreEqual(WorkerServer.ParentGone, worker.ExitCode);
        }
        finally
        {
            if (!worker.HasExited)
            {
                worker.Kill();
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-501")]
    public void TheWorkerArguments_CarryTheParentProcessOnlyWhenOneIsGiven()
    {
        var oracle = new OracleOptions();

        string[] without = WorkerServer.Arguments("t", WorkerOptions.SelfTestRegistry, oracle);
        string[] with = WorkerServer.Arguments("t", WorkerOptions.SelfTestRegistry, oracle, 4711);

        CollectionAssert.DoesNotContain(without, "--parent-pid");
        CollectionAssert.AreEqual(new[] { "--parent-pid", "4711" }, with[^2..]);
    }
}
