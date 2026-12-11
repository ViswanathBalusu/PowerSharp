// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Primitives.Operations;

/// <summary>
/// Everything that one operation needs from chapter 05, in one object: the diagnostics reporter, the resource budget with its buffer
/// pool and cancellation, the checkpoint source and the progress reporter, plus the registry of its temporary files and the list of
/// resources that must be released when it ends (spec 05 sections 3.3, 3.4 and 6.7, FR-DIA-045, FR-DIA-193, FR-DIA-194).
/// </summary>
/// <remarks>
/// <para>
/// Every load, save, render and export runs inside a scope. The usual shape is <see cref="Run{TResult}"/>, which completes the scope
/// when the work returns and runs the cleanup when it throws, and then rethrows the original exception. A scope that is used
/// directly follows the same rules: call <see cref="Complete"/> when the operation succeeded, or <see cref="Fail"/> with the exception
/// when it did not, and dispose the scope with <see langword="using"/>; disposing a scope that was neither completed nor failed
/// counts as a failure without an exception. Asynchronous work does the same with <c>try</c>, <c>catch</c> and <c>await</c> around
/// its own code, because the scope has no thread affinity.
/// </para>
/// <para>
/// Ending a scope runs the cleanup sequence of spec 05 section 6.7, in this order, whatever the outcome:
/// </para>
/// <list type="number">
/// <item><description>Stop accepting work: <see cref="IsClosed"/> becomes <see langword="true"/> (parallel workers check it before they start a unit of work), and a resource that is registered later is released at once.</description></item>
/// <item><description>Dispose the resources registered with <see cref="Register{T}"/> (open part and entry streams), newest first.</description></item>
/// <item><description>Return the pooled buffers that are still rented (<see cref="LeakedBuffers"/> lists them, FR-DIA-163).</description></item>
/// <item><description>Delete the temporary files of <see cref="TemporaryFiles"/>, except those that the operation handed on with <see cref="TemporaryFileRegistry.Detach"/>.</description></item>
/// <item><description>Run the release actions registered with <see cref="RegisterCleanup"/> (cache entries created by the operation).</description></item>
/// <item><description>Deliver the end-of-operation summaries: <see cref="DiagnosticsReporter.Complete"/> fills <see cref="Summary"/>.</description></item>
/// <item><description>Record the exception on the operation's activity (<see cref="DiagnosticsTelemetry.RecordException"/>, FR-DIA-073).</description></item>
/// </list>
/// <para>
/// The rethrow is the caller's: <see cref="Fail"/> returns so that the caller can write <c>throw;</c>, and <see cref="Run{TResult}"/>
/// does it. Cleanup never throws. An exception that one of its steps raises, a stream that fails to close or a file that cannot be
/// deleted, is a secondary exception: the step is skipped, the others still run, and the exception is added to
/// <see cref="CleanupFailures"/> and recorded as an activity event named <see cref="CleanupFailureEventName"/> that carries only the
/// exception type and the step (never the message, which can hold paths or document text, FR-DIA-072).
/// </para>
/// <para>
/// A scope is for one operation. A nested operation, for example a thumbnail that is rendered while a presentation is saved, calls
/// <see cref="BeginNested"/> and shares the budget, the reporter and the cancellation of the outer scope, so that its work counts
/// against the same totals (FR-DIA-167); it has resources, temporary files and a progress reporter of its own, which it releases when
/// it ends, without touching the shared <see cref="Budget"/> or finishing the shared diagnostics. The outer scope ends its nested
/// scopes that are still open. Pooled buffers belong to the shared budget, so a nested scope leaves them to the outer scope.
/// </para>
/// <para>
/// The scope is thread-safe: parallel workers of one operation can register resources concurrently. A scope does not stream data
/// itself, and it neither starts processes nor uses the network. Temporary files are made only through
/// <see cref="TemporaryFiles"/>, by code that the operation's options allow to (<c>AllowTemporaryFiles</c>).
/// </para>
/// <para>
/// After a failed or cancelled save to a stream, the content of the stream is undefined, and the scope neither disposes nor
/// truncates it: only resources that were registered are released, and a caller's stream is never registered (FR-DIA-194).
/// </para>
/// </remarks>
public sealed class OperationScope : IDisposable
{
    /// <summary>The name of the activity event that records a failure of a cleanup step (<c>powersharp.cleanup.failure</c>).</summary>
    public const string CleanupFailureEventName = "powersharp.cleanup.failure";

    /// <summary>The attribute of <see cref="CleanupFailureEventName"/> that names the step that failed (<c>powersharp.cleanup.step</c>).</summary>
    public const string CleanupStepAttribute = "powersharp.cleanup.step";

    /// <summary>The name of the activity event that records buffers that were still rented at the end (<c>powersharp.buffers.leaked</c>).</summary>
    public const string BuffersLeakedEventName = "powersharp.buffers.leaked";

    /// <summary>The attribute of <see cref="BuffersLeakedEventName"/> that holds the number of buffers (<c>powersharp.buffers.count</c>).</summary>
    public const string BufferCountAttribute = "powersharp.buffers.count";

    /// <summary>The attribute of <see cref="BuffersLeakedEventName"/> that holds their bytes (<c>powersharp.buffers.bytes</c>).</summary>
    public const string BufferBytesAttribute = "powersharp.buffers.bytes";

    private const string ExceptionTypeAttribute = "exception.type";

    private const string StepStreams = "streams";
    private const string StepBuffers = "buffers";
    private const string StepTemporaryFiles = "temporary-files";
    private const string StepCaches = "caches";
    private const string StepSummary = "summary";
    private const string StepBudget = "budget";
    private const string StepNested = "nested-scope";

    private readonly Lock _gate = new();
    private readonly OperationScope? _parent;
    private readonly ResourceBudget _budget;
    private readonly List<IDisposable> _resources = [];
    private readonly List<Action> _releases = [];
    private readonly List<Exception> _failures = [];
    private State _state;
    private bool _succeeded;
    private Exception? _failure;
    private DiagnosticSummary? _summary;
    private IReadOnlyList<OutstandingBuffer> _leakedBuffers = [];

    /// <summary>Initializes the scope of a top-level operation, which owns its budget.</summary>
    /// <param name="limits">The limits of the operation.</param>
    /// <param name="diagnostics">The reporter of the operation; the scope completes it when the operation ends.</param>
    /// <param name="progress">The caller's progress handler, or <see langword="null"/> when it gave none.</param>
    /// <param name="timeProvider">The operation's clock, which times <c>MaxDuration</c> and the progress throttle; <see langword="null"/> means <see cref="TimeProvider.System"/>.</param>
    /// <param name="temporaryDirectory">
    /// The directory of the temporary files (<c>TemporaryDirectory</c> of the blob options), or <see langword="null"/> for the temporary
    /// directory of the system.
    /// </param>
    /// <param name="activity">
    /// The activity (span) of the operation that receives the failure and cleanup events, or <see langword="null"/> for
    /// <see cref="Activity.Current"/> at this moment. The scope never starts, stops or disposes it.
    /// </param>
    /// <param name="cancellation">The cancellation token of the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="temporaryDirectory"/> is empty or contains only white space.</exception>
    public OperationScope(
        ResourceLimits limits,
        DiagnosticsReporter diagnostics,
        IProgress<ProgressInfo>? progress = null,
        TimeProvider? timeProvider = null,
        string? temporaryDirectory = null,
        Activity? activity = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(diagnostics);
        TemporaryFiles = new TemporaryFileRegistry(temporaryDirectory) { LateFailureHandler = RecordLateFailure };
        _budget = new ResourceBudget(limits, diagnostics, timeProvider, cancellation);
        Progress = new ProgressReporter(progress, _budget.TimeProvider);
        Activity = activity ?? Activity.Current;
    }

    private OperationScope(OperationScope parent, IProgress<ProgressInfo>? progress)
    {
        _parent = parent;
        _budget = ResourceBudget.ForNested(parent._budget, parent.Limits, parent.Diagnostics, parent.CallerCancellation);
        TemporaryFiles = new TemporaryFileRegistry(parent.TemporaryFiles.Directory) { LateFailureHandler = RecordLateFailure };
        Progress = new ProgressReporter(progress, _budget.TimeProvider);
        Activity = parent.Activity;
    }

    private enum State
    {
        Running,
        Closing,
        Closed,
    }

    /// <summary>Gets the scope that this one is nested in, or <see langword="null"/> for the scope of a top-level operation.</summary>
    public OperationScope? Parent => _parent;

    /// <summary>Gets the resource budget: the limits, the totals, depth counters, the buffer pool and the cancellation of the operation.</summary>
    public ResourceBudget Budget => _budget;

    /// <summary>Gets the limits of the operation.</summary>
    public ResourceLimits Limits => _budget.Limits;

    /// <summary>Gets the reporter that receives the diagnostics of the operation.</summary>
    public DiagnosticsReporter Diagnostics => _budget.Diagnostics;

    /// <summary>Gets the cancellation token of the operation: the caller's token linked with the <c>MaxDuration</c> timer.</summary>
    public CancellationToken Cancellation => _budget.Cancellation;

    /// <summary>Gets the cancellation token that the caller passed in.</summary>
    public CancellationToken CallerCancellation => _budget.CallerCancellation;

    /// <summary>Gets the clock of the operation.</summary>
    public TimeProvider TimeProvider => _budget.TimeProvider;

    /// <summary>Gets the buffer pool of the operation (the pool of <see cref="Budget"/>).</summary>
    public BudgetedBufferPool Buffers => _budget.Buffers;

    /// <summary>Gets the progress reporter of the operation. It delivers nothing when the caller gave no handler.</summary>
    public ProgressReporter Progress { get; }

    /// <summary>Gets the registry of the temporary files that this scope deletes when it ends.</summary>
    public TemporaryFileRegistry TemporaryFiles { get; }

    /// <summary>Gets the activity that receives the failure and cleanup events, or <see langword="null"/> when there is none.</summary>
    public Activity? Activity { get; }

    /// <summary>
    /// Gets a value indicating whether the scope stopped accepting work, which is the case from the moment it ends, whatever the
    /// outcome. Parallel workers check it before they start a unit of work (spec 05 section 6.7, step 1).
    /// </summary>
    public bool IsClosed
    {
        get
        {
            lock (_gate)
            {
                return _state != State.Running;
            }
        }
    }

    /// <summary>Gets a value indicating whether the scope ended with <see cref="Complete"/>.</summary>
    public bool Succeeded
    {
        get
        {
            lock (_gate)
            {
                return _succeeded;
            }
        }
    }

    /// <summary>Gets the exception that ended the scope through <see cref="Fail"/> or <see cref="Run{TResult}"/>, or <see langword="null"/>.</summary>
    public Exception? Failure
    {
        get
        {
            lock (_gate)
            {
                return _failure;
            }
        }
    }

    /// <summary>
    /// Gets the diagnostics summary that the end of a top-level operation froze, or <see langword="null"/> before it ended and for a
    /// nested scope, whose summary is the outer scope's.
    /// </summary>
    public DiagnosticSummary? Summary
    {
        get
        {
            lock (_gate)
            {
                return _summary;
            }
        }
    }

    /// <summary>
    /// Gets the exceptions that cleanup steps raised and that were recorded instead of thrown, in the order they occurred. The messages
    /// can hold paths, so a host should not forward them as they are.
    /// </summary>
    public IReadOnlyList<Exception> CleanupFailures
    {
        get
        {
            lock (_gate)
            {
                return [.. _failures];
            }
        }
    }

    /// <summary>
    /// Gets the buffers that were still rented when the scope ended and that the cleanup returned to the pool (FR-DIA-163): normally
    /// empty after a success, where a non-empty list points at a missing dispose. Always empty for a nested scope.
    /// </summary>
    public IReadOnlyList<OutstandingBuffer> LeakedBuffers
    {
        get
        {
            lock (_gate)
            {
                return _leakedBuffers;
            }
        }
    }

    /// <summary>
    /// Creates a checkpoint for a hot loop of the operation. It watches the caller's token, the <c>MaxDuration</c> timer and the abort
    /// flag of <see cref="Diagnostics"/> and throws as spec 05 section 6.4 says (<see cref="ResourceBudget.CreateCheckpoint"/>).
    /// </summary>
    /// <param name="interval">The number of <see cref="CancellationCheckpoint.Tick"/> calls between two looks at the signals; at least 1.</param>
    /// <returns>The checkpoint.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is less than 1.</exception>
    public CancellationCheckpoint CreateCheckpoint(int interval = CancellationCheckpoint.DefaultInterval)
    {
        return _budget.CreateCheckpoint(interval);
    }

    /// <summary>
    /// Begins a nested operation that shares this scope's budget, diagnostics and cancellation (FR-DIA-167). Its temporary files and
    /// registered resources are its own and are released when it ends; this scope ends it if it is still open when this scope ends.
    /// </summary>
    /// <param name="progress">
    /// The handler that receives the nested operation's progress, or <see langword="null"/> for none. The nested scope has its own
    /// phases, which are not part of this scope's; a caller that wants them inside one of its own phases passes an adapter.
    /// </param>
    /// <returns>The nested scope; call <see cref="Complete"/> or <see cref="Fail"/> on it and dispose it.</returns>
    /// <exception cref="ObjectDisposedException">This scope has ended.</exception>
    public OperationScope BeginNested(IProgress<ProgressInfo>? progress = null)
    {
        var nested = new OperationScope(this, progress);
        if (!TryRegister(nested))
        {
            nested.Dispose();
            throw new ObjectDisposedException(nameof(OperationScope));
        }

        return nested;
    }

    /// <summary>
    /// Registers a resource, such as an open part stream, that the scope disposes when it ends. Resources are disposed newest first.
    /// A resource that the caller owns, such as a stream it passed in, must not be registered (FR-DIA-194).
    /// </summary>
    /// <typeparam name="T">The type of the resource.</typeparam>
    /// <param name="resource">The resource.</param>
    /// <returns><paramref name="resource"/>, so that registration can be part of its creation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// When the scope has already stopped accepting work, the resource is disposed at once, so that a worker that races with the
    /// cleanup does not leak it.
    /// </remarks>
    public T Register<T>(T resource)
        where T : class, IDisposable
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (!TryRegister(resource))
        {
            DisposeLate(resource);
        }

        return resource;
    }

    /// <summary>
    /// Takes a resource back from the scope, for the result of the operation that is to own it from now on, for example a stream that
    /// a presentation keeps open.
    /// </summary>
    /// <param name="resource">The resource that was registered.</param>
    /// <returns><see langword="true"/> when it was registered and is no longer; <see langword="false"/> when it was not, or was already disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    public bool Unregister(IDisposable resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        lock (_gate)
        {
            for (int i = _resources.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_resources[i], resource))
                {
                    _resources.RemoveAt(i);
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Registers an action that releases something the operation created, such as its cache entries (spec 05 section 6.7). The actions
    /// run, newest first, after the temporary files were deleted. An action that throws is recorded, not thrown.
    /// </summary>
    /// <param name="release">The action.</param>
    /// <exception cref="ArgumentNullException"><paramref name="release"/> is <see langword="null"/>.</exception>
    /// <remarks>When the scope has already stopped accepting work, the action runs at once.</remarks>
    public void RegisterCleanup(Action release)
    {
        ArgumentNullException.ThrowIfNull(release);
        lock (_gate)
        {
            if (_state == State.Running)
            {
                _releases.Add(release);
                return;
            }
        }

        RunRelease(release);
    }

    /// <summary>
    /// Ends the operation successfully: delivers the final progress report, then releases everything that is still registered and
    /// freezes <see cref="Summary"/>. Files and resources that the result keeps must have been taken over first
    /// (<see cref="TemporaryFileRegistry.Detach"/>, <see cref="Unregister"/>). Calling it again does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scope already ended with a failure.</exception>
    /// <exception cref="Exception">
    /// Anything the progress handler throws for the final report; the scope then ends as failed with that exception, after the cleanup
    /// (FR-DIA-214).
    /// </exception>
    public void Complete()
    {
        lock (_gate)
        {
            if (_state != State.Running)
            {
                if (_succeeded)
                {
                    return;
                }

                throw new InvalidOperationException("The operation scope already ended without success.");
            }
        }

        try
        {
            Progress.Complete();
        }
        catch (Exception exception)
        {
            Close(exception, succeeded: false);
            throw;
        }

        Close(null, succeeded: true);
    }

    /// <summary>
    /// Ends the operation as failed, cancelled or aborted: runs the cleanup of spec 05 section 6.7 and records the exception. It
    /// returns, so that the caller rethrows with <c>throw;</c> and the exception keeps its stack. Calling it on a scope that has
    /// ended does nothing.
    /// </summary>
    /// <param name="exception">The exception that ends the operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    public void Fail(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Close(exception, succeeded: false);
    }

    /// <summary>Runs an operation inside the scope: completes the scope when it returns, and fails it and rethrows when it throws.</summary>
    /// <typeparam name="TResult">The result of the operation.</typeparam>
    /// <param name="operation">The operation, which gets this scope.</param>
    /// <returns>The result of <paramref name="operation"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exception">The exception of <paramref name="operation"/>, after the cleanup.</exception>
    public TResult Run<TResult>(Func<OperationScope, TResult> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        TResult result;
        try
        {
            result = operation(this);
        }
        catch (Exception exception)
        {
            Fail(exception);
            throw;
        }

        Complete();
        return result;
    }

    /// <summary>Runs an operation without a result inside the scope; see <see cref="Run{TResult}"/>.</summary>
    /// <param name="operation">The operation, which gets this scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exception">The exception of <paramref name="operation"/>, after the cleanup.</exception>
    public void Run(Action<OperationScope> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            operation(this);
        }
        catch (Exception exception)
        {
            Fail(exception);
            throw;
        }

        Complete();
    }

    /// <summary>
    /// Ends the scope if it is still running, as a failure without an exception: a scope that was neither completed nor failed was
    /// abandoned, and its resources are released. After <see cref="Complete"/> or <see cref="Fail"/> it does nothing.
    /// </summary>
    public void Dispose()
    {
        Close(null, succeeded: false);
    }

    /// <summary>Adds a resource to the list unless the scope stopped accepting work.</summary>
    private bool TryRegister(IDisposable resource)
    {
        lock (_gate)
        {
            if (_state != State.Running)
            {
                return false;
            }

            _resources.Add(resource);
            return true;
        }
    }

    /// <summary>The cleanup sequence of spec 05 section 6.7; the first call wins, later calls and calls from other threads return at once.</summary>
    private void Close(Exception? failure, bool succeeded)
    {
        List<IDisposable> resources;
        List<Action> releases;
        lock (_gate)
        {
            if (_state != State.Running)
            {
                return;
            }

            // Step 1: stop accepting work. Registrations from now on release their resource at once.
            _state = State.Closing;
            _failure = failure;
            _succeeded = succeeded;
            resources = [.. _resources];
            releases = [.. _releases];
            _resources.Clear();
            _releases.Clear();
        }

        // Step 2: open streams and nested scopes, newest first.
        for (int i = resources.Count - 1; i >= 0; i--)
        {
            DisposeResource(resources[i], resources[i] is OperationScope ? StepNested : StepStreams);
        }

        // Step 3: pooled buffers. They belong to the budget, so only the scope that owns the budget returns them.
        if (_parent is null)
        {
            ReturnBuffers();
        }

        // Step 4: temporary files.
        foreach (Exception exception in TemporaryFiles.DeleteAll())
        {
            RecordCleanupFailure(StepTemporaryFiles, exception);
        }

        // Step 5: caches and other things the operation created.
        for (int i = releases.Count - 1; i >= 0; i--)
        {
            RunRelease(releases[i]);
        }

        // Step 6: end-of-operation summaries, once per operation.
        DiagnosticSummary? summary = null;
        if (_parent is null)
        {
            summary = CompleteDiagnostics();
        }

        // Step 7: the exception goes on the activity. The caller rethrows.
        if (failure is not null)
        {
            DiagnosticsTelemetry.RecordException(Activity, failure, (failure as PowerSharpException)?.Code);
        }

        // The budget's timer and linked token end with the operation that created it; a nested scope leaves it to the outer one.
        if (_parent is null)
        {
            DisposeBudget();
        }
        else
        {
            _ = _parent.Unregister(this);
        }

        lock (_gate)
        {
            _summary = summary;
            _state = State.Closed;
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; the exception is recorded.")]
    private void DisposeResource(IDisposable resource, string step)
    {
        try
        {
            resource.Dispose();
        }
        catch (Exception exception)
        {
            RecordCleanupFailure(step, exception);
        }
    }

    /// <summary>Disposes a resource that arrived after the scope stopped accepting work.</summary>
    private void DisposeLate(IDisposable resource)
    {
        DisposeResource(resource, StepStreams);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; the exception is recorded.")]
    private void RunRelease(Action release)
    {
        try
        {
            release();
        }
        catch (Exception exception)
        {
            RecordCleanupFailure(StepCaches, exception);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; the exception is recorded.")]
    private void ReturnBuffers()
    {
        try
        {
            BudgetedBufferPool pool = _budget.Buffers;
            if (pool.OutstandingCount == 0)
            {
                return;
            }

            IReadOnlyList<OutstandingBuffer> leaked = pool.GetOutstanding();
            long bytes = 0;
            foreach (OutstandingBuffer buffer in leaked)
            {
                bytes += buffer.Bytes;
            }

            lock (_gate)
            {
                _leakedBuffers = leaked;
            }

            RecordBuffersLeaked(leaked.Count, bytes);
            _ = pool.ReturnOutstanding();
        }
        catch (Exception exception)
        {
            RecordCleanupFailure(StepBuffers, exception);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; the exception is recorded.")]
    private DiagnosticSummary? CompleteDiagnostics()
    {
        try
        {
            return Diagnostics.Complete();
        }
        catch (Exception exception)
        {
            RecordCleanupFailure(StepSummary, exception);
            return null;
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; the exception is recorded.")]
    private void DisposeBudget()
    {
        try
        {
            _budget.Dispose();
        }
        catch (Exception exception)
        {
            RecordCleanupFailure(StepBudget, exception);
        }
    }

    private void RecordLateFailure(Exception exception)
    {
        RecordCleanupFailure(StepTemporaryFiles, exception);
    }

    /// <summary>Records a secondary exception: in <see cref="CleanupFailures"/> and as an activity event, never thrown.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry never replaces the failure it describes.")]
    private void RecordCleanupFailure(string step, Exception exception)
    {
        lock (_gate)
        {
            _failures.Add(exception);
        }

        if (Activity is not { IsAllDataRequested: true } activity)
        {
            return;
        }

        try
        {
            activity.AddEvent(
                new ActivityEvent(
                    CleanupFailureEventName,
                    tags: new ActivityTagsCollection
                    {
                        [ExceptionTypeAttribute] = exception.GetType().FullName,
                        [CleanupStepAttribute] = step,
                    }));
        }
        catch (Exception)
        {
            // A listener that throws must not turn a cleanup into a failure.
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry never replaces the failure it describes.")]
    private void RecordBuffersLeaked(int count, long bytes)
    {
        if (Activity is not { IsAllDataRequested: true } activity)
        {
            return;
        }

        try
        {
            activity.AddEvent(
                new ActivityEvent(
                    BuffersLeakedEventName,
                    tags: new ActivityTagsCollection
                    {
                        [BufferCountAttribute] = count,
                        [BufferBytesAttribute] = bytes,
                    }));
        }
        catch (Exception)
        {
            // A listener that throws must not turn a cleanup into a failure.
        }
    }
}
