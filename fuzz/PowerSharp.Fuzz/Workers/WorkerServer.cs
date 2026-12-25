// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace PowerSharp.Fuzz.Workers;

/// <summary>
/// The worker side of FR-TST-217: the <c>worker</c> command of the fuzz tool, which the parent (<see cref="WorkerHost"/>) starts. It loads
/// one target, writes a ready frame, then runs every input frame it reads with <see cref="Engine.RunInput"/> (an
/// <see cref="Primitives.Operations.OperationScope"/> with <c>ResourceLimits.Untrusted</c>, the oracle of FR-TST-213) and writes the result
/// frame, until the parent closes its input.
/// </summary>
/// <remarks>
/// Command line: <c>worker &lt;target&gt; [--registry default|self-test] [--time-budget-ticks &lt;n&gt;] [--memory-budget &lt;bytes&gt;]
/// [--parent-pid &lt;id&gt;]</c>. The budgets are those of the parent's <see cref="OracleOptions"/>, so a run that returns late or allocates too
/// much is judged here exactly as it is in process; a run that never returns is the parent's watchdog's business. With <c>--parent-pid</c>
/// the worker ends as soon as that process is gone, also while it runs an input: a worker must not outlive a fuzz tool that was killed
/// (FR-TST-501; on Windows the job object does the same from outside, this is the way on Unix).
/// </remarks>
internal static class WorkerServer
{
    /// <summary>The command name.</summary>
    public const string Command = "worker";

    /// <summary>Exit code after the parent closed the input.</summary>
    public const int Stopped = 0;

    /// <summary>Exit code for bad arguments or an unknown target.</summary>
    public const int UsageError = 2;

    /// <summary>Exit code when the input stream broke inside a frame or carried an invalid frame.</summary>
    public const int ProtocolError = 3;

    /// <summary>Exit code of a worker that ended because its parent process was gone.</summary>
    public const int ParentGone = 4;

    /// <summary>Creates the registry that a worker loads its target from.</summary>
    /// <param name="name"><see cref="WorkerOptions.DefaultRegistry"/> or <see cref="WorkerOptions.SelfTestRegistry"/>.</param>
    /// <returns>The registry, or <see langword="null"/> for another name.</returns>
    public static TargetRegistry? CreateRegistry(string name)
    {
        return name switch
        {
            WorkerOptions.DefaultRegistry => TargetRegistry.CreateDefault(),
            WorkerOptions.SelfTestRegistry => SelfTestTargets.CreateRegistry(),
            _ => null,
        };
    }

    /// <summary>Builds the arguments of the <c>worker</c> command.</summary>
    /// <param name="target">The target name.</param>
    /// <param name="registry">The registry name.</param>
    /// <param name="oracle">The budgets.</param>
    /// <param name="parentProcessId">The process that the worker watches and ends with, or <see langword="null"/> for none.</param>
    /// <returns>The arguments, starting with <see cref="Command"/>.</returns>
    public static string[] Arguments(string target, string registry, OracleOptions oracle, int? parentProcessId = null)
    {
        string[] arguments =
        [
            Command,
            target,
            "--registry",
            registry,
            "--time-budget-ticks",
            oracle.TimeBudget.Ticks.ToString(CultureInfo.InvariantCulture),
            "--memory-budget",
            oracle.MemoryBudgetBytes.ToString(CultureInfo.InvariantCulture),
        ];
        return parentProcessId is { } parent ? [.. arguments, "--parent-pid", parent.ToString(CultureInfo.InvariantCulture)] : arguments;
    }

    /// <summary>Runs the worker loop.</summary>
    /// <param name="args">The arguments, starting with <see cref="Command"/>.</param>
    /// <param name="input">The stream of input frames (standard input).</param>
    /// <param name="output">The stream of result frames (standard output).</param>
    /// <param name="error">Standard error, for usage and protocol errors.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, Stream input, Stream output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (args.Count < 2 || args[0] != Command || args[1].StartsWith("--", StringComparison.Ordinal))
        {
            return Fail(error, "worker needs a target name.");
        }

        string registryName = WorkerOptions.DefaultRegistry;
        TimeSpan timeBudget = OracleOptions.DefaultTimeBudget;
        long memoryBudget = OracleOptions.DefaultMemoryBudgetBytes;
        int? parentId = null;
        for (int i = 2; i < args.Count; i += 2)
        {
            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{args[i]} needs a value.");
            }

            string value = args[i + 1];
            bool valid;
            switch (args[i])
            {
                case "--registry":
                    registryName = value;
                    valid = true;
                    break;
                case "--time-budget-ticks":
                    valid = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) && ticks > 0;
                    timeBudget = TimeSpan.FromTicks(ticks);
                    break;
                case "--memory-budget":
                    valid = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out memoryBudget) && memoryBudget > 0;
                    break;
                case "--parent-pid":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parent) && parent > 0;
                    parentId = parent;
                    break;
                default:
                    return Fail(error, $"unknown worker option '{args[i]}'.");
            }

            if (!valid)
            {
                return Fail(error, $"{args[i]} has the invalid value '{value}'.");
            }
        }

        if (CreateRegistry(registryName) is not { } registry)
        {
            return Fail(error, $"unknown registry '{registryName}'.");
        }

        if (!registry.TryGet(args[1], out IFuzzTarget? target))
        {
            return Fail(error, $"unknown target '{args[1]}' in the registry '{registryName}'.");
        }

        var oracle = new Oracle(new OracleOptions { TimeBudget = timeBudget, MemoryBudgetBytes = memoryBudget });
        if (parentId is { } parentProcess)
        {
            WatchParent(parentProcess);
        }

        WorkerProtocol.WriteFrame(output, WorkerProtocol.EncodeReady(target.Name, Environment.ProcessId));
        var garbage = new GarbageCleaner(memoryBudget);
        while (true)
        {
            byte[]? request;
            try
            {
                request = WorkerProtocol.ReadFrame(input);
            }
            catch (InvalidDataException exception)
            {
                error.WriteLine("PowerSharp.Fuzz worker: " + exception.Message);
                return ProtocolError;
            }

            if (request is null)
            {
                return Stopped;
            }

            FuzzExecution execution = Engine.RunInput(target, request, oracle);
            WorkerProtocol.WriteFrame(output, WorkerProtocol.EncodeExecution(execution));
            garbage.CleanUp();
        }
    }

    /// <summary>Ends this process when the parent process ends, whatever this process is doing.</summary>
    private static void WatchParent(int processId)
    {
        Process? parent = null;
        try
        {
            parent = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            // The parent has already ended.
        }

        var watcher = new Thread(() =>
        {
            try
            {
                parent?.WaitForExit();
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // The parent cannot be waited for any longer; it is gone or its state is unreadable, and either way this worker is orphaned.
            }

            Environment.Exit(ParentGone);
        })
        {
            IsBackground = true,
            Name = "PowerSharp.Fuzz parent watch",
        };
        watcher.Start();
    }

    /// <summary>
    /// Gives the memory that earlier inputs left for the garbage collector back to the system. The watchdog measures how much this process has grown since it
    /// started, and the collector lets garbage lie while its limit is far, so an input that needs little would be stopped for what the ones before it needed.
    /// Memory that the target really keeps stays, and is still found.
    /// </summary>
    /// <param name="memoryBudget">The memory budget of an input.</param>
    private sealed class GarbageCleaner(long memoryBudget)
    {
        private readonly long _share = memoryBudget / 4;
        private long _threshold = memoryBudget / 4;

        public void CleanUp()
        {
            if (Math.Max(GC.GetTotalMemory(forceFullCollection: false), GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes) <= _threshold)
            {
                return;
            }

            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

            // What is left is in use: the next time is when a share of the budget has come on top of it, not after every input.
            _threshold = GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes + _share;
        }
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz worker: " + message);
        return UsageError;
    }
}
