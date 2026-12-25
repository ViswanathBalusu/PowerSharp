// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Workers;

/// <summary>The faults that the self-test targets plant (T36.06.03): one per way a worker can fail.</summary>
internal enum PlantedFault
{
    /// <summary>No fault: the target returns.</summary>
    None,

    /// <summary>An exception the oracle does not accept, thrown by the run itself: an ordinary finding that the worker reports.</summary>
    Throw,

    /// <summary><see cref="Environment.FailFast(string)"/>: the process ends at once.</summary>
    Crash,

    /// <summary>An unhandled exception on another thread, which ends the process.</summary>
    ThreadCrash,

    /// <summary><see cref="Environment.Exit(int)"/> from inside the run.</summary>
    Exit,

    /// <summary>A run that never returns.</summary>
    Hang,

    /// <summary>A run that keeps allocating and touching memory until it reaches <see cref="PlantedFaultTarget.AllocationCapBytes"/>.</summary>
    Allocate,

    /// <summary>Unbounded recursion: a stack overflow, which no handler can catch.</summary>
    Recurse,

    /// <summary>A run that loops without ever waiting: it uses processor time until something ends it (T36.06.09).</summary>
    Spin,

    /// <summary>No fault: for every input, with or without the trigger, the run reports whether its limits equal <c>ResourceLimits.Untrusted</c> (T36.06.09).</summary>
    ReportLimits,

    /// <summary>A run that starts a process of its own and reports how it ended: a worker under the active-process limit of a job object cannot (T36.06.09).</summary>
    SpawnProcess,

    /// <summary>No fault: a run that leaves <see cref="PlantedFaultTarget.LitterBytes"/> for the garbage collector, which does not come by itself.</summary>
    Litter,
}

/// <summary>
/// The targets of the <c>self-test</c> registry, which the worker tests run in child processes: each plants one <see cref="PlantedFault"/>
/// and fires it for an input that contains <see cref="Trigger"/>. They live in the tool, not in the test assembly, because the worker
/// process has to find them by name; they refer to no parser and are not in <see cref="TargetRegistry.CreateDefault"/>.
/// </summary>
internal static class SelfTestTargets
{
    /// <summary>The bytes that make a self-test target fire its fault.</summary>
    public static ReadOnlySpan<byte> Trigger => "BOOM"u8;

    /// <summary>Gets the name of the target that plants a fault.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The name, for example <c>self-test.thread-crash</c>.</returns>
    public static string NameOf(PlantedFault fault)
    {
        return fault switch
        {
            PlantedFault.None => "self-test.clean",
            PlantedFault.Throw => "self-test.throw",
            PlantedFault.Crash => "self-test.crash",
            PlantedFault.ThreadCrash => "self-test.thread-crash",
            PlantedFault.Exit => "self-test.exit",
            PlantedFault.Hang => "self-test.hang",
            PlantedFault.Allocate => "self-test.allocate",
            PlantedFault.Recurse => "self-test.recurse",
            PlantedFault.Spin => "self-test.spin",
            PlantedFault.ReportLimits => "self-test.limits",
            PlantedFault.SpawnProcess => "self-test.spawn",
            PlantedFault.Litter => "self-test.litter",
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, null),
        };
    }

    /// <summary>Creates the registry of every self-test target.</summary>
    /// <returns>The registry.</returns>
    public static TargetRegistry CreateRegistry()
    {
        var registry = new TargetRegistry();
        foreach (PlantedFault fault in Enum.GetValues<PlantedFault>())
        {
            _ = registry.Register(new PlantedFaultTarget(fault));
        }

        return registry;
    }
}

/// <summary>A target that returns for every input except those that contain <see cref="SelfTestTargets.Trigger"/>, where it fires its fault.</summary>
/// <param name="fault">The fault.</param>
internal sealed class PlantedFaultTarget(PlantedFault fault) : IFuzzTarget
{
    /// <summary>The most memory the allocation fault takes when no watchdog stops it: it then returns, and the worker's oracle reports the allocation.</summary>
    public const long AllocationCapBytes = 1L << 30;

    /// <summary>The memory that a run of the litter target leaves behind.</summary>
    public const long LitterBytes = 60L << 20;

    /// <summary>The outcome of the limits target when its scope carries <c>ResourceLimits.Untrusted</c>.</summary>
    public const string LimitsAreUntrusted = "limits:untrusted";

    /// <summary>The outcome of the limits target when its scope carries other limits.</summary>
    public const string LimitsAreNotUntrusted = "limits:other";

    private const int ChunkBytes = 4 << 20;
    private const int PageBytes = 4096;

    /// <inheritdoc/>
    public string Name { get; } = SelfTestTargets.NameOf(fault);

    /// <summary>Gets the planted fault.</summary>
    public PlantedFault Fault => fault;

    /// <inheritdoc/>
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc/>
    /// <remarks>A clean seed, then the trigger, so a campaign meets the fault on its second input and has to go on after it.</remarks>
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = ["ok"u8.ToArray(), SelfTestTargets.Trigger.ToArray()];

    /// <inheritdoc/>
    public IReadOnlyList<string> Dictionary => [];

    /// <inheritdoc/>
    public bool CheckDeterminism => false;

    /// <inheritdoc/>
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (fault == PlantedFault.ReportLimits)
        {
            return new FuzzRunResult(input.Length, scope.Limits.Equals(ResourceLimits.Untrusted) ? LimitsAreUntrusted : LimitsAreNotUntrusted);
        }

        if (fault == PlantedFault.SpawnProcess && input.IndexOf(SelfTestTargets.Trigger) >= 0)
        {
            return new FuzzRunResult(input.Length, SpawnProcess());
        }

        if (input.IndexOf(SelfTestTargets.Trigger) >= 0)
        {
            Fire(fault);
        }

        return new FuzzRunResult(input.Length, "ok");
    }

    private static void Fire(PlantedFault fault)
    {
        switch (fault)
        {
            case PlantedFault.Throw:
                throw new InvalidOperationException("planted exception");
            case PlantedFault.Crash:
                Environment.FailFast("planted crash");
                break;
            case PlantedFault.ThreadCrash:
                var thread = new Thread(static () => throw new InvalidOperationException("planted crash on a thread"));
                thread.Start();
                thread.Join();
                break;
            case PlantedFault.Exit:
                Environment.Exit(3);
                break;
            case PlantedFault.Hang:
                Thread.Sleep(Timeout.Infinite);
                break;
            case PlantedFault.Allocate:
                Allocate(AllocationCapBytes);
                break;
            case PlantedFault.Recurse:
                _ = Recurse(0);
                break;
            case PlantedFault.Spin:
                Spin();
                break;
            case PlantedFault.Litter:
                // The collector does not take garbage of the oldest generation back by itself in this mode, as when much memory is free.
                GCSettings.LatencyMode = GCLatencyMode.LowLatency;
                Allocate(LitterBytes);
                break;
            default:
                break;
        }
    }

    private static string SpawnProcess()
    {
        // A shell that ends at once with exit code 0 when it is allowed to run.
        try
        {
            var info = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", OperatingSystem.IsWindows() ? "/c exit 0" : "-c \"exit 0\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var child = Process.Start(info);
            if (child is null)
            {
                return "spawn:none";
            }

            _ = child.StandardOutput.ReadToEnd();
            if (!child.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                child.Kill();
                return "spawn:timeout";
            }

            return string.Create(CultureInfo.InvariantCulture, $"spawn:exit={child.ExitCode}");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return "spawn:failed";
        }
    }

    private static void Spin()
    {
        // Volatile access keeps the loop from being removed; the loop never waits, so it uses a processor for as long as it runs.
        long counter = 0;
        while (true)
        {
            _ = Volatile.Read(ref counter);
            Volatile.Write(ref counter, counter + 1);
        }
    }

    private static void Allocate(long bytes)
    {
        // Chunks are touched page by page so that they count as memory on every platform, and kept so the collector cannot free them.
        List<byte[]> kept = [];
        for (long total = 0; total < bytes; total += ChunkBytes)
        {
            byte[] chunk = new byte[ChunkBytes];
            for (int offset = 0; offset < chunk.Length; offset += PageBytes)
            {
                chunk[offset] = 1;
            }

            kept.Add(chunk);
            Thread.Sleep(5);
        }

        GC.KeepAlive(kept);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Recurse(int depth)
    {
        // The addition after the call keeps it from being a tail call.
        return Recurse(depth + 1) + 1;
    }
}
