// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Workers;

/// <summary>What happened to the worker process while it ran an input (FR-TST-217).</summary>
public enum WorkerEvent
{
    /// <summary>The input ran in process, or the worker answered and lives on.</summary>
    None,

    /// <summary>The worker ended by itself while it ran the input: a crash, a stack overflow, an exit.</summary>
    Ended,

    /// <summary>The watchdog killed the worker because the input ran past its deadline.</summary>
    KilledForHang,

    /// <summary>The watchdog killed the worker because its memory grew past the budget.</summary>
    KilledForMemory,

    /// <summary>The operating system ended the worker because it used up the processor time that <see cref="WorkerLimits.CpuTime"/> allows (FR-TST-501).</summary>
    KilledByLimit,
}

/// <summary>The watchdog's decision for one input.</summary>
internal enum WatchdogVerdict
{
    /// <summary>The worker answered.</summary>
    Responded,

    /// <summary>The worker's output ended (the process ended) before it answered.</summary>
    Ended,

    /// <summary>The input ran past the deadline; the watchdog killed the worker.</summary>
    Hang,

    /// <summary>The worker's memory grew past the limit; the watchdog killed the worker.</summary>
    Memory,
}

/// <summary>The side of a worker that the watchdog observes.</summary>
internal interface IWatchedWorker
{
    /// <summary>Gets the worker's memory now, in bytes (private bytes on Windows, the resident set elsewhere); 0 once it has ended.</summary>
    long MemoryBytes { get; }

    /// <summary>Waits for the worker's next frame.</summary>
    /// <returns>The frame, or <see langword="null"/> when the worker's output ended: it exited, crashed, was killed or broke the protocol.</returns>
    byte[]? Receive();

    /// <summary>Kills the worker, which ends a pending <see cref="Receive"/>.</summary>
    void Kill();
}

/// <summary>The outcome of watching one input.</summary>
/// <param name="Verdict">The decision.</param>
/// <param name="Response">The answer when <paramref name="Verdict"/> is <see cref="WatchdogVerdict.Responded"/>.</param>
/// <param name="Elapsed">The time from the start of the watch to the answer, the end or the kill.</param>
/// <param name="MemoryGrowth">The growth of the worker's memory over its baseline at the last check; 0 when it was never measured.</param>
internal readonly record struct WatchResult(WatchdogVerdict Verdict, byte[]? Response, TimeSpan Elapsed, long MemoryGrowth);

/// <summary>
/// The hang and memory watchdog of FR-TST-217 (spec 36 section 6.7). The caller's thread waits for the worker's answer directly, so an
/// input costs one round trip and no extra thread switch; the watchdog's own thread checks the input in flight every
/// <see cref="PollInterval"/> and kills the worker when the input runs past the deadline or the worker's memory grows past the limit,
/// which ends the caller's wait.
/// </summary>
/// <remarks>
/// Memory is measured only for an input that an earlier check already saw, that is one that has run for at least one step, so fast inputs
/// cost no measurement and a burst of allocation is seen at most two steps late. The measure is the growth of the whole process over its
/// baseline after start-up, garbage not yet collected included, so a worker that ran many inputs is judged a little early, never late.
/// </remarks>
internal sealed class Watchdog : IDisposable
{
    /// <summary>The default step: short enough to stop a fast allocation soon, long enough to cost nothing next to a run.</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(20);

    private readonly Lock _lock = new();
    private readonly ManualResetEventSlim _stop = new();
    private Session? _current;
    private Thread? _thread;
    private bool _disposed;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="deadline">The longest an input may run before the worker is killed.</param>
    /// <param name="memoryLimitBytes">The most the worker's memory may grow over its baseline.</param>
    /// <param name="pollInterval">The step, or <see langword="null"/> for <see cref="DefaultPollInterval"/>.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    public Watchdog(TimeSpan deadline, long memoryLimitBytes, TimeSpan? pollInterval = null, TimeProvider? clock = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(deadline, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(memoryLimitBytes, 0L);
        TimeSpan step = pollInterval ?? DefaultPollInterval;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(step, TimeSpan.Zero, nameof(pollInterval));
        Deadline = deadline;
        MemoryLimitBytes = memoryLimitBytes;
        PollInterval = step;
        Clock = clock ?? TimeProvider.System;
    }

    /// <summary>Gets the longest an input may run.</summary>
    public TimeSpan Deadline { get; }

    /// <summary>Gets the most the worker's memory may grow over its baseline, in bytes.</summary>
    public long MemoryLimitBytes { get; }

    /// <summary>Gets the step between two checks.</summary>
    public TimeSpan PollInterval { get; }

    /// <summary>Gets the clock.</summary>
    public TimeProvider Clock { get; }

    /// <summary>Decides whether an input in flight must be stopped.</summary>
    /// <param name="elapsed">How long it has run.</param>
    /// <param name="growth">How much the worker's memory has grown over its baseline.</param>
    /// <param name="deadline">The deadline that applies.</param>
    /// <returns><see cref="WatchdogVerdict.Memory"/> past the memory limit, else <see cref="WatchdogVerdict.Hang"/> past the deadline, else <see langword="null"/>.</returns>
    public WatchdogVerdict? Decide(TimeSpan elapsed, long growth, TimeSpan deadline)
    {
        return growth > MemoryLimitBytes ? WatchdogVerdict.Memory : elapsed > deadline ? WatchdogVerdict.Hang : null;
    }

    /// <summary>Waits for the answer of a worker that has just been given an input, killing it on a hang or a memory overrun.</summary>
    /// <param name="worker">The worker.</param>
    /// <param name="baselineMemory">The worker's memory after start-up.</param>
    /// <param name="deadline">The deadline of this wait, or <see langword="null"/> for <see cref="Deadline"/>.</param>
    /// <param name="checkMemory">Whether to measure memory (not while a worker starts).</param>
    /// <returns>The decision. A kill wins over an answer that arrived as the worker was killed.</returns>
    public WatchResult Watch(IWatchedWorker worker, long baselineMemory, TimeSpan? deadline = null, bool checkMemory = true)
    {
        ArgumentNullException.ThrowIfNull(worker);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var session = new Session(worker, baselineMemory, deadline ?? Deadline, checkMemory, Clock.GetTimestamp());
        lock (_lock)
        {
            _current = session;
            if (_thread is null)
            {
                _thread = new Thread(WatchLoop) { IsBackground = true, Name = "PowerSharp.Fuzz watchdog" };
                _thread.Start();
            }
        }

        byte[]? frame = null;
        try
        {
            frame = worker.Receive();
        }
        finally
        {
            lock (_lock)
            {
                _current = null;
            }
        }

        return session.Verdict is { } killed
            ? new WatchResult(killed, null, session.Elapsed, session.Growth)
            : new WatchResult(frame is null ? WatchdogVerdict.Ended : WatchdogVerdict.Responded, frame, Clock.GetElapsedTime(session.Started), session.Growth);
    }

    /// <summary>Stops the watchdog's thread.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Set();
        if (_thread is null || _thread.Join(TimeSpan.FromSeconds(5)))
        {
            _stop.Dispose();
        }
    }

    private void WatchLoop()
    {
        while (!_stop.Wait(PollInterval))
        {
            Session? session;
            lock (_lock)
            {
                session = _current;
            }

            if (session is null || session.Verdict is not null)
            {
                continue;
            }

            // Only an input that an earlier check already saw has run for a step: measuring memory for every input would cost more than
            // most runs. The measurement happens outside the lock, so a slow probe never delays the caller.
            long growth = session.Growth;
            if (session.CheckMemory && session.Seen)
            {
                growth = Math.Max(growth, session.Worker.MemoryBytes - session.Baseline);
            }

            TimeSpan elapsed = Clock.GetElapsedTime(session.Started);
            WatchdogVerdict? verdict = Decide(elapsed, session.CheckMemory ? growth : 0, session.Deadline);
            lock (_lock)
            {
                session.Seen = true;
                session.Growth = growth;
                if (verdict is not null && ReferenceEquals(_current, session))
                {
                    // Under the lock, so the caller cannot finish this input and start the next one in between.
                    session.Verdict = verdict;
                    session.Elapsed = elapsed;
                    session.Worker.Kill();
                }
            }
        }
    }

    /// <summary>One input in flight.</summary>
    private sealed class Session(IWatchedWorker worker, long baseline, TimeSpan deadline, bool checkMemory, long started)
    {
        public IWatchedWorker Worker => worker;

        public long Baseline => baseline;

        public TimeSpan Deadline => deadline;

        public bool CheckMemory => checkMemory;

        public long Started => started;

        public bool Seen { get; set; }

        public long Growth { get; set; }

        public WatchdogVerdict? Verdict { get; set; }

        public TimeSpan Elapsed { get; set; }
    }
}

/// <summary>Reads what a crashed worker left behind: its exit code and the text the runtime wrote to standard error.</summary>
internal static class CrashReport
{
    /// <summary>The exit code of a Windows process that ended with a stack overflow (<c>STATUS_STACK_OVERFLOW</c>).</summary>
    public const int WindowsStackOverflow = unchecked((int)0xC00000FD);

    private const string StackOverflowLine = "Stack overflow.";
    private const string UnhandledPrefix = "Unhandled exception. ";
    private const int MaxDetailLength = 200;

    /// <summary>Decides between a stack overflow and any other crash.</summary>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="error">The worker's standard error since the input was sent.</param>
    /// <returns><see cref="WorkerFault.StackOverflow"/> or <see cref="WorkerFault.Crash"/>.</returns>
    public static WorkerFault Classify(int exitCode, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return exitCode == WindowsStackOverflow || error.Contains(StackOverflowLine, StringComparison.Ordinal)
            ? WorkerFault.StackOverflow
            : WorkerFault.Crash;
    }

    /// <summary>Finds the exception type of an <c>Unhandled exception. Ns.Type: message</c> line that the runtime writes before it ends a process.</summary>
    /// <param name="error">The worker's standard error.</param>
    /// <returns>The full type name, or <see langword="null"/> when there is no such line.</returns>
    public static string? FindExceptionType(string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        foreach (string raw in error.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (!line.StartsWith(UnhandledPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string rest = line[UnhandledPrefix.Length..];
            int colon = rest.IndexOf(':', StringComparison.Ordinal);
            string type = colon < 0 ? rest : rest[..colon];
            return type.Length > 0 && type.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '_' or '`') ? type : null;
        }

        return null;
    }

    /// <summary>
    /// Describes a crash in one line: the exit code and the first two lines of standard error that are not frames (the runtime writes
    /// <c>Process terminated.</c> and the fail-fast message on two lines, <c>Unhandled exception.</c> and the message on one).
    /// </summary>
    /// <param name="fault">The kind of crash.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="error">The worker's standard error.</param>
    /// <returns>The message of the finding.</returns>
    public static string Describe(WorkerFault fault, int exitCode, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        string what = fault == WorkerFault.StackOverflow ? "The worker ended with a stack overflow" : "The worker ended abnormally";
        string message = string.Create(CultureInfo.InvariantCulture, $"{what} (exit code {exitCode}, 0x{exitCode:X8})");
        string detail = string.Join(' ', error.Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0 && !IsTraceLine(line)).Take(2));
        return detail.Length == 0
            ? message + "."
            : string.Concat(message, ": ", detail.Length <= MaxDetailLength ? detail : string.Concat(detail.AsSpan(0, MaxDetailLength), "..."));
    }

    /// <summary>A frame, a separator or a repeat count of a stack trace that the runtime wrote.</summary>
    private static bool IsTraceLine(string line)
    {
        return line.StartsWith("at ", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal) || line.StartsWith("Repeat", StringComparison.Ordinal);
    }
}
