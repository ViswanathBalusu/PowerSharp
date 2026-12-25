// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace PowerSharp.Fuzz.Workers;

/// <summary>
/// The operating-system limits of a worker process (FR-TST-501, spec 36 section 8): a memory limit and a processor-time limit that the
/// operating system enforces on the process, whatever the target does and even when the fuzz tool cannot watch it. They are the backstop
/// behind the <see cref="Watchdog"/>, which kills a worker at the oracle's budgets: a burst of allocation that outruns the watchdog's step,
/// or a tool that is suspended or killed, still cannot leave a worker running without bounds.
/// </summary>
/// <remarks>
/// <para>
/// Windows: a job object holds the worker (memory limit of the process, user-mode processor-time limit of the process, one active process,
/// kill on close), so a worker whose parent is killed ends with it. Linux and macOS: the worker is started through <c>/bin/sh</c> with
/// <c>ulimit -t</c> (processor time) and, on Linux, <c>ulimit -v</c> (address space, <c>RLIMIT_AS</c>; the runtime's heap is also given a
/// hard limit with <c>DOTNET_GCHeapHardLimit</c>, because the runtime reserves far more address space than it commits), and every worker
/// watches its parent process and ends when the parent is gone (<see cref="WorkerServer"/>, <c>--parent-pid</c>). macOS does not enforce
/// <c>RLIMIT_AS</c>, so there only the processor-time limit and the heap limit of the runtime apply. The Unix path is written for the
/// platforms' documented behaviour and has not been run on Linux or macOS in the repository's own environment (the tests that
/// need the operating system's enforcement are inconclusive there).
/// </para>
/// <para>
/// The processor-time limit is on the worker's whole life, because that is what the operating systems offer. The host therefore replaces a
/// worker that has used so much that a further input could reach the limit (<see cref="WorkerHost.Recycles"/>) before it sends the next
/// input, so an input is never killed for the time that earlier inputs used. The wall-clock deadline of the watchdog still ends a hanging
/// input first; the limit catches what a watchdog cannot.
/// </para>
/// </remarks>
public sealed record WorkerLimits
{
    /// <summary>The memory a worker may use beyond the oracle's memory budget: the runtime's own start-up memory, thread stacks and slack.</summary>
    public const long DefaultMemoryHeadroomBytes = 256L << 20;

    /// <summary>The default processor time of a worker's life: ten minutes, which a campaign of the nightly length rarely reaches.</summary>
    public static readonly TimeSpan DefaultCpuTime = TimeSpan.FromMinutes(10);

    private readonly long? _memoryBytes;
    private readonly TimeSpan? _cpuTime;

    /// <summary>
    /// Gets the most memory the operating system lets the worker commit, or <see langword="null"/> for the oracle's memory budget plus
    /// <see cref="DefaultMemoryHeadroomBytes"/>, so that the watchdog, which stops a worker at the budget, acts first.
    /// </summary>
    public long? MemoryBytes
    {
        get => _memoryBytes;
        init
        {
            if (value is { } bytes)
            {
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(bytes, 0L);
            }

            _memoryBytes = value;
        }
    }

    /// <summary>
    /// Gets the most processor time the operating system lets a worker use in its life (user-mode time on Windows, user and kernel time
    /// elsewhere, whole seconds on Unix), or <see langword="null"/> for <see cref="DefaultCpuTime"/>.
    /// </summary>
    public TimeSpan? CpuTime
    {
        get => _cpuTime;
        init
        {
            if (value is { } time)
            {
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(time, TimeSpan.Zero);
            }

            _cpuTime = value;
        }
    }

    /// <summary>Gets a value indicating whether the operating system enforces memory and time limits on workers of this platform: Windows, Linux and macOS.</summary>
    public static bool IsEnforced => OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    /// <summary>Gets a value indicating whether the operating system enforces the memory limit on workers of this platform (macOS enforces only the time limit).</summary>
    public static bool IsMemoryEnforced => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    /// <summary>Gets a value indicating whether the operating system kills a worker when the fuzz tool is killed (a job object on Windows; elsewhere the worker watches its parent).</summary>
    public static bool IsKillOnParentExit => OperatingSystem.IsWindows();

    /// <summary>Applies the defaults for the oracle's budgets.</summary>
    /// <param name="oracle">The budgets of the worker's oracle.</param>
    /// <returns>The limits.</returns>
    internal ResolvedWorkerLimits Resolve(OracleOptions oracle)
    {
        ArgumentNullException.ThrowIfNull(oracle);
        long memory = _memoryBytes ?? (oracle.MemoryBudgetBytes > long.MaxValue - DefaultMemoryHeadroomBytes ? long.MaxValue : oracle.MemoryBudgetBytes + DefaultMemoryHeadroomBytes);
        return new ResolvedWorkerLimits(memory, _cpuTime ?? DefaultCpuTime);
    }
}

/// <summary>The limits of one worker with every default applied.</summary>
/// <param name="MemoryBytes">The most memory the worker may commit.</param>
/// <param name="CpuTime">The most processor time the worker may use in its life.</param>
internal readonly record struct ResolvedWorkerLimits(long MemoryBytes, TimeSpan CpuTime)
{
    /// <summary>The factor of the address-space limit over the memory limit on Linux: the runtime reserves address space for its heap regions that it does not commit.</summary>
    private const long AddressSpaceFactor = 8;

    /// <summary>The address space beyond that factor on Linux: code, libraries and thread stacks.</summary>
    private const long AddressSpaceSlackBytes = 4L << 30;

    /// <summary>Gets the limit on a worker's address space in bytes (Linux), or 0 when the platform does not enforce one.</summary>
    public long AddressSpaceBytes
    {
        get
        {
            if (!OperatingSystem.IsLinux())
            {
                return 0;
            }

            return MemoryBytes > (long.MaxValue - AddressSpaceSlackBytes) / AddressSpaceFactor ? long.MaxValue : (MemoryBytes * AddressSpaceFactor) + AddressSpaceSlackBytes;
        }
    }

    /// <summary>Gets the processor time limit in whole seconds, rounded up (the unit of <c>ulimit -t</c>).</summary>
    public long CpuSeconds => Math.Max(1L, (long)Math.Ceiling(CpuTime.TotalSeconds));

    /// <summary>
    /// Changes how the worker is started so that the operating system limits it: on Unix the program runs behind <c>/bin/sh</c> with
    /// <c>ulimit</c>, and the runtime gets a heap limit. Nothing changes on Windows, where the limits come from the job object after start.
    /// </summary>
    /// <param name="info">The start information that is being built, with the program and its arguments.</param>
    public void Wrap(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string[] original = [info.FileName, .. info.ArgumentList];
        info.FileName = "/bin/sh";
        info.ArgumentList.Clear();
        info.ArgumentList.Add("-c");

        // The hard limit of the time is higher than the soft one: at the soft one the system sends SIGXCPU, which says what happened. Linux
        // sends SIGKILL when both are the same, and that looks like any other end.
        // $1 is the processor time in seconds, $2 the address space in kilobytes (0: none). A limit that cannot be set ends the shell
        // with 125, so the worker never runs without the limits it was promised.
        info.ArgumentList.Add("ulimit -S -t \"$1\" || exit 125; ulimit -H -t $(($1 + 5)) || exit 125; if [ \"$2\" != 0 ]; then ulimit -v \"$2\" || exit 125; fi; shift 2; exec \"$@\"");
        info.ArgumentList.Add("powersharp-worker");
        info.ArgumentList.Add(CpuSeconds.ToString(CultureInfo.InvariantCulture));
        info.ArgumentList.Add((AddressSpaceBytes / 1024).ToString(CultureInfo.InvariantCulture));
        foreach (string argument in original)
        {
            info.ArgumentList.Add(argument);
        }

        // The runtime's heap hard limit is a hexadecimal value without a prefix; past it the runtime throws OutOfMemoryException.
        info.Environment["DOTNET_GCHeapHardLimit"] = MemoryBytes.ToString("X", CultureInfo.InvariantCulture);
    }
}
