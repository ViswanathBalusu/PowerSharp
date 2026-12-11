// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PowerSharp.Fuzz.Workers;

/// <summary>The program that runs a worker: the fuzz tool itself, started with the <c>worker</c> command.</summary>
public sealed class WorkerCommand
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="fileName">The executable.</param>
    /// <param name="arguments">The arguments that come before the <c>worker</c> command, for example the path of the tool's assembly when <paramref name="fileName"/> is the <c>dotnet</c> host.</param>
    public WorkerCommand(string fileName, IReadOnlyList<string>? arguments = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        FileName = fileName;
        Arguments = arguments is null ? [] : [.. arguments];
    }

    /// <summary>Gets the executable.</summary>
    public string FileName { get; }

    /// <summary>Gets the arguments that come before the <c>worker</c> command.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>
    /// Finds the fuzz tool next to the running code: its application host (<c>PowerSharp.Fuzz.exe</c> or <c>PowerSharp.Fuzz</c>) when it
    /// exists, else its assembly run by the <c>dotnet</c> host, else this process (a single-file or native AOT build of the tool). A test
    /// assembly that references the tool finds the copy in its own output folder.
    /// </summary>
    /// <returns>The command.</returns>
    public static WorkerCommand ForThisTool()
    {
        string name = typeof(WorkerCommand).Assembly.GetName().Name ?? "PowerSharp.Fuzz";
        string directory = AppContext.BaseDirectory;
        string host = Path.Combine(directory, OperatingSystem.IsWindows() ? name + ".exe" : name);
        if (File.Exists(host))
        {
            return new WorkerCommand(host);
        }

        string assembly = Path.Combine(directory, name + ".dll");
        if (File.Exists(assembly))
        {
            return new WorkerCommand(DotnetHost(), [assembly]);
        }

        return new WorkerCommand(Environment.ProcessPath ?? throw new InvalidOperationException("The path of the fuzz tool is unknown, so no worker can be started."));
    }

    private static string DotnetHost()
    {
        // The SDK sets DOTNET_HOST_PATH for the processes it starts (dotnet test, dotnet run).
        if (Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path && File.Exists(path))
        {
            return path;
        }

        string? current = Environment.ProcessPath;
        return current is not null && string.Equals(Path.GetFileNameWithoutExtension(current), "dotnet", StringComparison.OrdinalIgnoreCase) ? current : "dotnet";
    }
}

/// <summary>The settings of worker isolation (FR-TST-217).</summary>
public sealed class WorkerOptions
{
    /// <summary>The registry of every target of the harness, <see cref="TargetRegistry.CreateDefault"/>.</summary>
    public const string DefaultRegistry = "default";

    /// <summary>The registry of the self-test targets that plant crashes, hangs, allocations and recursion (the worker tests).</summary>
    public const string SelfTestRegistry = "self-test";

    /// <summary>The default time a worker gets after the time budget before the watchdog kills it.</summary>
    public static readonly TimeSpan DefaultHangGrace = TimeSpan.FromSeconds(1);

    /// <summary>The default time a worker gets to load its target and answer with the ready frame.</summary>
    public static readonly TimeSpan DefaultStartupTimeout = TimeSpan.FromSeconds(30);

    private readonly string _registry = DefaultRegistry;
    private readonly TimeSpan _hangGrace = DefaultHangGrace;
    private readonly TimeSpan _startupTimeout = DefaultStartupTimeout;
    private readonly WorkerLimits _limits = new();

    /// <summary>Gets the program that runs the workers, or <see langword="null"/> for <see cref="WorkerCommand.ForThisTool"/>.</summary>
    public WorkerCommand? Command { get; init; }

    /// <summary>
    /// Gets the registry that the worker loads the target from by name: <see cref="DefaultRegistry"/> or <see cref="SelfTestRegistry"/>.
    /// A target object of another registry runs in a worker only if a target of the same name and behaviour is in this one.
    /// </summary>
    public string Registry
    {
        get => _registry;
        init => _registry = value is DefaultRegistry or SelfTestRegistry
            ? value
            : throw new ArgumentException($"The worker registry must be '{DefaultRegistry}' or '{SelfTestRegistry}'.", nameof(value));
    }

    /// <summary>
    /// Gets the time a worker gets after the input's time budget before the watchdog kills it: the deadline is
    /// <see cref="OracleOptions.TimeBudget"/> (twice that for a target with a determinism check, which runs every input twice) plus this grace.
    /// A run that returns within the grace is still a time budget finding, judged by the worker's oracle.
    /// </summary>
    public TimeSpan HangGrace
    {
        get => _hangGrace;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            _hangGrace = value;
        }
    }

    /// <summary>Gets the time a worker gets to start and load its target; a worker that misses it is an error of the harness, not a finding.</summary>
    public TimeSpan StartupTimeout
    {
        get => _startupTimeout;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            _startupTimeout = value;
        }
    }

    /// <summary>Gets the step of the watchdog, or <see langword="null"/> for its default of 20 milliseconds.</summary>
    public TimeSpan? PollInterval { get; init; }

    /// <summary>
    /// Gets the limits that the operating system enforces on every worker (FR-TST-501). There is no way to start a worker without them:
    /// the default value gives the memory limit and processor-time limit that <see cref="WorkerLimits"/> describes.
    /// </summary>
    public WorkerLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }
}

/// <summary>
/// Runs the inputs of one target in a child worker process with a watchdog (FR-TST-217, spec 36 section 6.7): a crash, a stack overflow,
/// an exit, a hang past the deadline or a memory overrun ends or kills the worker, becomes an observation for the oracle with the input
/// that caused it, and the next input starts a new worker. A campaign therefore survives everything a target can do to its process.
/// </summary>
/// <remarks>
/// <para>
/// The worker is the fuzz tool started with the <c>worker</c> command (<see cref="WorkerServer"/>). It loads the target by name from
/// <see cref="WorkerOptions.Registry"/>, runs each input with <see cref="Engine.RunInput"/> (its own <c>OperationScope</c> with
/// <c>ResourceLimits.Untrusted</c>) and judges it with an oracle of the same budgets, so an input that returns gives the same verdict,
/// signature and behaviour as in process. <see cref="OracleOptions.IsDocumentedArgumentException"/> and a non-default
/// <see cref="OracleOptions.Signature"/> cannot cross the process boundary and are refused.
/// </para>
/// <para>
/// What the parent sees of a worker that ends: the exit code and up to 64 KiB of standard error written since the input was sent. The runtime
/// writes the frames of a fail-fast, of an unhandled exception and of a stack overflow there, so their findings get stack signatures (and
/// the exception type of an <c>Unhandled exception.</c> line); a native fault or an exit leaves only the exit code. A hang or a memory
/// overrun is killed from outside, with no stack to sample, so all hangs of a target share one signature, and so do all its memory overruns.
/// </para>
/// <para>
/// Determinism: with a deterministic target the same inputs give the same results in a worker as in process, so a campaign's inputs depend
/// only on its seed. Two things depend on timing and are not repeatable to the input: whether an input close to the deadline or to the memory
/// budget is killed, and which input a crash is charged to when a previous input left a thread behind that crashed later (the input that
/// was running or about to be sent). A new worker also starts with cold caches, which a target with process-wide state may notice.
/// </para>
/// </remarks>
public sealed class WorkerHost : IDisposable
{
    private static readonly TimeSpan s_endTimeout = TimeSpan.FromSeconds(10);

    private readonly string _name;
    private readonly Oracle _oracle;
    private readonly WorkerOptions _options;
    private readonly WorkerCommand _command;
    private readonly ResolvedWorkerLimits _limits;
    private readonly Watchdog _watchdog;
    private WorkerProcess? _worker;
    private bool _replacing;
    private bool _disposed;

    /// <summary>Initializes a new instance; the first worker starts with the first input.</summary>
    /// <param name="target">The target; the worker loads the target of the same name from <see cref="WorkerOptions.Registry"/>.</param>
    /// <param name="oracle">The oracle's rules, or <see langword="null"/> for <see cref="OracleOptions.Default"/>.</param>
    /// <param name="options">The worker settings, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">The oracle options use a rule that cannot cross the process boundary.</exception>
    public WorkerHost(IFuzzTarget target, OracleOptions? oracle = null, WorkerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        oracle ??= OracleOptions.Default;
        if (oracle.IsDocumentedArgumentException is not null || !ReferenceEquals(oracle.Signature, StackSignatureOptions.Default))
        {
            throw new ArgumentException("A worker judges with the time and memory budgets only: IsDocumentedArgumentException and custom signature options cannot cross the process boundary.", nameof(oracle));
        }

        _name = FindingLayout.ValidateTargetName(target.Name);
        _oracle = new Oracle(oracle);
        _options = options ?? new WorkerOptions();
        _command = _options.Command ?? WorkerCommand.ForThisTool();
        _limits = _options.Limits.Resolve(oracle);
        _watchdog = new Watchdog(DeadlineOf(oracle.TimeBudget, target.CheckDeterminism ? 2 : 1, _options.HangGrace), oracle.MemoryBudgetBytes, _options.PollInterval);
    }

    /// <summary>Gets the time after which the watchdog kills a worker that has not answered.</summary>
    public TimeSpan Deadline => _watchdog.Deadline;

    /// <summary>Gets the number of worker processes started.</summary>
    public int WorkersStarted { get; private set; }

    /// <summary>Gets the number of workers started to replace one that crashed or was killed.</summary>
    public int Restarts { get; private set; }

    /// <summary>
    /// Gets the number of workers that were replaced before they crashed because the processor time that they had used left too little of
    /// the operating system's limit for another input (<see cref="WorkerLimits.CpuTime"/>).
    /// </summary>
    public int Recycles { get; private set; }

    /// <summary>Gets the process ID of the current worker, or <see langword="null"/> when none runs.</summary>
    public int? WorkerProcessId => _worker?.ProcessId;

    /// <summary>Runs one input in the worker, starting a worker first when none runs.</summary>
    /// <param name="input">The input.</param>
    /// <returns>What happened; <see cref="FuzzExecution.Worker"/> says whether the worker ended or was killed.</returns>
    /// <exception cref="InvalidOperationException">No worker could be started, or it did not load the target.</exception>
    public FuzzExecution Run(ReadOnlySpan<byte> input)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RecycleWhenWorn();
        WorkerProcess worker = _worker ??= Start();
        worker.ResetError();

        WatchResult watch = worker.TrySend(input)
            ? _watchdog.Watch(worker, worker.BaselineMemory)
            : new WatchResult(WatchdogVerdict.Ended, null, TimeSpan.Zero, 0);

        if (watch.Verdict == WatchdogVerdict.Responded)
        {
            try
            {
                return WorkerProtocol.DecodeExecution(watch.Response!);
            }
            catch (InvalidDataException exception)
            {
                (int code, string error, _) = Discard(kill: true);
                var observation = new RunObservation { Fault = WorkerFault.Crash, StackTraceText = error, Elapsed = watch.Elapsed };
                return Judge(observation, WorkerEvent.Ended, "w:protocol", FindingKind.WorkerCrash, string.Create(CultureInfo.InvariantCulture, $"The worker sent an invalid result frame (exit code {code}): {exception.Message}"));
            }
        }

        if (watch.Verdict == WatchdogVerdict.Ended)
        {
            // A worker that broke the protocol may still run; one that ended gets the time to write its crash report and exit.
            (int code, string error, bool limited) = Discard(kill: worker.ProtocolBroken);
            if (limited)
            {
                // The operating system ended the worker at its limit: it is the processor-time limit, because memory past the limit is a
                // failed allocation, not a termination.
                // A worker that used its whole processor-time allowance has overrun the run's time budget however short the wall-clock time
                // was (a limit below the budget, a machine that is busy), so the observation counts as at least over the budget.
                TimeSpan elapsed = watch.Elapsed > _oracle.Options.TimeBudget ? watch.Elapsed : _oracle.Options.TimeBudget + TimeSpan.FromTicks(1);
                var limit = new RunObservation { Elapsed = elapsed, MemoryBytes = watch.MemoryGrowth };
                return Judge(limit, WorkerEvent.KilledByLimit, "w:os-limit", FindingKind.TimeBudgetExceeded, string.Create(
                    CultureInfo.InvariantCulture,
                    $"The operating system ended the worker at its processor-time limit of {_limits.CpuTime.TotalSeconds:F3} s (exit code {code}); the budget of a run is {_oracle.Options.TimeBudget.TotalSeconds:F3} s."));
            }

            WorkerFault fault = CrashReport.Classify(code, error);
            var observation = new RunObservation
            {
                Fault = fault,
                ExceptionTypeName = CrashReport.FindExceptionType(error),
                StackTraceText = error,
                Elapsed = watch.Elapsed,
                MemoryBytes = watch.MemoryGrowth,
            };
            FindingKind kind = fault == WorkerFault.StackOverflow ? FindingKind.StackOverflow : FindingKind.WorkerCrash;
            return Judge(observation, WorkerEvent.Ended, fault == WorkerFault.StackOverflow ? "w:stack-overflow" : "w:crash", kind, CrashReport.Describe(fault, code, error));
        }

        _ = Discard(kill: true);
        if (watch.Verdict == WatchdogVerdict.Hang)
        {
            var observation = new RunObservation { Elapsed = watch.Elapsed, MemoryBytes = watch.MemoryGrowth };
            return Judge(observation, WorkerEvent.KilledForHang, "w:hang", FindingKind.TimeBudgetExceeded, string.Create(
                CultureInfo.InvariantCulture,
                $"The run did not end within {Deadline.TotalSeconds:F3} s (the budget is {_oracle.Options.TimeBudget.TotalSeconds:F3} s); the watchdog killed the worker."));
        }

        var memory = new RunObservation { Elapsed = watch.Elapsed, MemoryBytes = watch.MemoryGrowth };
        return Judge(memory, WorkerEvent.KilledForMemory, "w:memory", FindingKind.MemoryBudgetExceeded, string.Create(
            CultureInfo.InvariantCulture,
            $"The worker's memory grew by {watch.MemoryGrowth} bytes; the budget is {_oracle.Options.MemoryBudgetBytes} bytes; the watchdog killed the worker."));
    }

    /// <summary>Stops the worker: closes its input, waits briefly for it to end and kills it otherwise.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _worker?.Dispose();
        _worker = null;
        _watchdog.Dispose();
    }

    private static TimeSpan DeadlineOf(TimeSpan budget, int runs, TimeSpan grace)
    {
        try
        {
            return (budget * runs) + grace;
        }
        catch (OverflowException)
        {
            return TimeSpan.MaxValue;
        }
    }

    private FuzzExecution Judge(RunObservation observation, WorkerEvent workerEvent, string behaviour, FindingKind kind, string message)
    {
        OracleVerdict verdict = _oracle.Evaluate(observation);
        if (verdict.Primary is { } primary && primary.Kind == kind)
        {
            // The oracle's own message does not know about the worker: say what the parent saw.
            verdict = new OracleVerdict([primary with { Message = message }, .. verdict.Violations.Skip(1)], null);
        }

        return new FuzzExecution(observation, verdict, default, behaviour, workerEvent);
    }

    private WorkerProcess Start()
    {
        var worker = WorkerProcess.Start(_command, WorkerServer.Arguments(_name, _options.Registry, _oracle.Options, Environment.ProcessId), _limits);
        bool started = false;
        try
        {
            WatchResult ready = _watchdog.Watch(worker, 0, _options.StartupTimeout, checkMemory: false);
            if (ready.Verdict != WatchdogVerdict.Responded)
            {
                (int code, string error) = worker.End(kill: true, s_endTimeout);
                string why = ready.Verdict == WatchdogVerdict.Hang ? "did not answer within the start-up timeout" : "did not start";
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The worker for target '{_name}' {why} (exit code {code}): {error.Trim()}"));
            }

            (string loaded, _) = WorkerProtocol.DecodeReady(ready.Response!);
            if (!string.Equals(loaded, _name, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The worker loaded the target '{loaded}' instead of '{_name}'.");
            }

            worker.MeasureBaseline();
            WorkersStarted++;
            if (_replacing)
            {
                Restarts++;
                _replacing = false;
            }

            started = true;
            return worker;
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException($"The worker for target '{_name}' did not answer with a valid ready frame.", exception);
        }
        finally
        {
            if (!started)
            {
                worker.Dispose();
            }
        }
    }

    /// <summary>
    /// Replaces a worker that has run inputs and has used so much processor time that the next input, which the watchdog may let run for
    /// its whole deadline, could meet the operating system's limit; a fresh worker always runs its first input.
    /// </summary>
    private void RecycleWhenWorn()
    {
        if (_worker is { InputsRun: > 0 } worker && worker.CpuTime + _watchdog.Deadline + _watchdog.Deadline > _limits.CpuTime)
        {
            _worker = null;
            Recycles++;
            worker.Dispose();
        }
    }

    private (int ExitCode, string Error, bool LimitKill) Discard(bool kill)
    {
        WorkerProcess worker = _worker!;
        _worker = null;
        _replacing = true;
        try
        {
            (int code, string error) = worker.End(kill, s_endTimeout);
            return (code, error, worker.EndedAtLimit(code, _limits));
        }
        finally
        {
            worker.Dispose();
        }
    }
}


/// <summary>
/// One worker process with its pipes. The caller reads result frames from standard output on its own thread (through the
/// <see cref="Watchdog"/>); a background thread keeps standard error, which must be drained so the worker never blocks on it.
/// </summary>
internal sealed class WorkerProcess : IWatchedWorker, IDisposable
{
    /// <summary>The most standard error kept per input.</summary>
    public const int MaxErrorChars = 64 * 1024;

    private static readonly TimeSpan s_stopTimeout = TimeSpan.FromSeconds(2);

    private readonly Process _process;
    private readonly Stream _input;
    private readonly Stream _output;
    private readonly StringBuilder _error = new();
    private readonly Lock _errorLock = new();
    private readonly Thread _errorReader;
    private readonly WindowsJobObject? _job;
    private bool _disposed;

    private WorkerProcess(Process process, WindowsJobObject? job)
    {
        _process = process;
        _job = job;
        _input = process.StandardInput.BaseStream;
        _output = process.StandardOutput.BaseStream;
        ProcessId = process.Id;
        _errorReader = new Thread(ReadError) { IsBackground = true, Name = "PowerSharp.Fuzz worker error" };
        _errorReader.Start();
    }

    /// <summary>Gets the process ID.</summary>
    public int ProcessId { get; }

    /// <summary>Gets the number of inputs sent to the worker.</summary>
    public int InputsRun { get; private set; }

    /// <summary>Gets the processor time the worker has used so far (user and kernel time), or zero when it has ended.</summary>
    public TimeSpan CpuTime
    {
        get
        {
            try
            {
                return _process.TotalProcessorTime;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException or Win32Exception or NotSupportedException)
            {
                return TimeSpan.Zero;
            }
        }
    }

    /// <summary>Gets the memory after start-up, the baseline of the watchdog.</summary>
    public long BaselineMemory { get; private set; }

    /// <summary>Gets a value indicating whether the worker wrote something that is not a frame of the protocol.</summary>
    public bool ProtocolBroken { get; private set; }

    /// <inheritdoc/>
    public long MemoryBytes
    {
        get
        {
            try
            {
                _process.Refresh();
                return OperatingSystem.IsWindows() ? _process.PrivateMemorySize64 : _process.WorkingSet64;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException or Win32Exception)
            {
                // The process has ended or is being released.
                return 0;
            }
        }
    }

    /// <summary>Starts a worker.</summary>
    /// <param name="command">The program.</param>
    /// <param name="arguments">The arguments of the <c>worker</c> command.</param>
    /// <param name="limits">The limits that the operating system enforces on the process (FR-TST-501).</param>
    /// <returns>The worker.</returns>
    /// <exception cref="InvalidOperationException">The process could not be started or could not be put under the limits.</exception>
    public static WorkerProcess Start(WorkerCommand command, IReadOnlyList<string> arguments, ResolvedWorkerLimits limits)
    {
        var info = new ProcessStartInfo(command.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in command.Arguments.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        // A crashing worker must not stop to write a dump: crashes are expected here, and the finding keeps the input instead.
        info.Environment["DOTNET_DbgEnableMiniDump"] = "0";
        limits.Wrap(info);
        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException($"The worker '{command.FileName}' did not start.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException($"The worker '{command.FileName}' could not be started: {exception.Message}", exception);
        }

        WindowsJobObject? job = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                job = WindowsJobObject.Create(process.Handle, limits.MemoryBytes, limits.CpuTime);
            }

            return new WorkerProcess(process, job);
        }
        catch
        {
            // A worker that the operating system cannot limit must not run: FR-TST-501 has no unlimited mode.
            job?.Dispose();
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // It has ended already.
            }

            process.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Decides whether the operating system ended the worker at its processor-time limit. Called after the worker has ended and before
    /// <see cref="Dispose"/>.
    /// </summary>
    /// <param name="exitCode">The exit code of the worker.</param>
    /// <param name="limits">The limits of the worker.</param>
    /// <returns><see langword="true"/> when the operating system ended the worker for the time it used.</returns>
    public bool EndedAtLimit(int exitCode, ResolvedWorkerLimits limits)
    {
        if (_job is not null)
        {
            return _job.TerminatedByLimit;
        }

        // On Unix the kernel signals SIGXCPU at the soft limit and SIGKILL at the hard one, both set by ulimit; the shell reports a signal
        // as 128 plus its number. A process killed from outside (the watchdog) is never asked here: it has its own verdict.
        const int SigXcpu = 24;
        const int SigKill = 9;
        return !OperatingSystem.IsWindows()
            && (exitCode == 128 + SigXcpu || (exitCode == 128 + SigKill && CpuTime >= limits.CpuTime - TimeSpan.FromSeconds(1)));
    }

    /// <summary>Records the memory now as the baseline.</summary>
    public void MeasureBaseline()
    {
        BaselineMemory = MemoryBytes;
    }

    /// <summary>Forgets the standard error written so far, so that a crash report holds only what the current input caused.</summary>
    public void ResetError()
    {
        lock (_errorLock)
        {
            _ = _error.Clear();
        }
    }

    /// <summary>Sends one input.</summary>
    /// <param name="input">The input.</param>
    /// <returns><see langword="false"/> when the worker's input pipe is closed: the worker has ended.</returns>
    public bool TrySend(ReadOnlySpan<byte> input)
    {
        InputsRun++;
        try
        {
            WorkerProtocol.WriteFrame(_input, input);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public byte[]? Receive()
    {
        try
        {
            return WorkerProtocol.ReadFrame(_output);
        }
        catch (InvalidDataException)
        {
            ProtocolBroken = true;
            return null;
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The pipe broke: the worker has ended or was killed.
            return null;
        }
    }

    /// <inheritdoc/>
    public void Kill()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // It has ended already, or is ending.
        }
    }

    /// <summary>Waits for the worker to end, killing it first when asked, and returns its exit code and standard error.</summary>
    /// <param name="kill">Whether to kill the worker instead of waiting for it to end by itself.</param>
    /// <param name="timeout">The longest wait for the end, after which the worker is killed anyway.</param>
    /// <returns>The exit code and the standard error since the last <see cref="ResetError"/>.</returns>
    public (int ExitCode, string Error) End(bool kill, TimeSpan timeout)
    {
        if (kill || !_process.WaitForExit(timeout))
        {
            Kill();
        }

        _ = _process.WaitForExit(timeout);
        _ = _errorReader.Join(timeout);
        int code = _process.HasExited ? _process.ExitCode : -1;
        lock (_errorLock)
        {
            return (code, _error.ToString());
        }
    }

    /// <summary>Closes the worker's input so it ends, kills it if it does not, and releases the process.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The pipe broke: the worker has ended.
        }

        if (!_process.WaitForExit(s_stopTimeout))
        {
            Kill();
            _ = _process.WaitForExit(s_stopTimeout);
        }

        _ = _errorReader.Join(s_stopTimeout);
        _process.Dispose();
        _job?.Dispose();
    }

    private void ReadError()
    {
        char[] buffer = new char[4096];
        try
        {
            StreamReader error = _process.StandardError;
            int read;
            while ((read = error.Read(buffer, 0, buffer.Length)) > 0)
            {
                lock (_errorLock)
                {
                    int room = MaxErrorChars - _error.Length;
                    if (room > 0)
                    {
                        _ = _error.Append(buffer, 0, Math.Min(room, read));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The pipe broke: nothing more to keep.
        }
    }
}
