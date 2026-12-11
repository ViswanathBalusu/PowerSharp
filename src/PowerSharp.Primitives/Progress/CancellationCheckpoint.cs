// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// The amortized check of cancellation, time budget and abort requests that hot loops call (spec 05 section 3.4 and 6.4,
/// FR-DIA-190, FR-DIA-192, FR-DIA-198).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Tick"/> counts a call and looks at the signals only on every <c>interval</c>-th call, so a loop that ticks once per
/// XML node or per scan line pays an increment and a comparison on all the other iterations; <see cref="Check"/> looks at once. A
/// checkpoint is a mutable struct that belongs to one loop on one thread: keep it in a local or a private field that is not
/// <see langword="readonly"/>, and do not copy it, because a copy counts on its own.
/// </para>
/// <para>
/// A look at the signals finds one of three conditions, tested in this order, and throws for it (spec 05 section 6.4):
/// </para>
/// <list type="number">
/// <item><description>
/// The caller's token is cancelled: <see cref="OperationCanceledException"/> whose <see cref="OperationCanceledException.CancellationToken"/>
/// is the caller's token (FR-DIA-192).
/// </description></item>
/// <item><description>
/// The budget token is cancelled while the caller's is not, which means the <c>MaxDuration</c> timer fired:
/// <see cref="ResourceLimitExceededException"/> with PS0512, not an <see cref="OperationCanceledException"/> (FR-DIA-166). The
/// diagnostic is delivered through the reporter first (FR-DIA-112). When no maximum duration was given there is no time limit to
/// report, and the cancelled budget token surfaces as <see cref="OperationCanceledException"/> with that token.
/// </description></item>
/// <item><description>
/// The operation's reporter was asked to abort (<see cref="DiagnosticsReporter.IsAborted"/>): <see cref="DiagnosticAbortedException"/>,
/// after PS0504 was delivered (<see cref="DiagnosticsReporter.ThrowIfAborted"/>, FR-DIA-045).
/// </description></item>
/// </list>
/// <para>
/// Cleanup is not the checkpoint's business: the operation scope that owns the loop disposes streams, returns buffers and deletes
/// temporary files while the exception propagates (spec 05 section 6.7).
/// </para>
/// </remarks>
public struct CancellationCheckpoint
{
    /// <summary>The number of <see cref="Tick"/> calls between two looks at the signals when no interval is given (spec 05 section 3.4).</summary>
    public const int DefaultInterval = 1024;

    private readonly CancellationToken _callerToken;
    private readonly CancellationToken _budgetToken;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly TimeSpan? _maxDuration;
    private readonly TimeProvider? _time;
    private readonly long _startTimestamp;
    private readonly int _interval;
    private int _count;

    /// <summary>Initializes a checkpoint that watches one token, which is the caller's token.</summary>
    /// <param name="token">The caller's token. A cancelled token makes <see cref="Tick"/> and <see cref="Check"/> throw <see cref="OperationCanceledException"/>.</param>
    /// <param name="interval">The number of <see cref="Tick"/> calls between two looks at the token; at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is less than 1.</exception>
    public CancellationCheckpoint(CancellationToken token, int interval = DefaultInterval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, 1);
        _callerToken = token;
        _budgetToken = token;
        _interval = interval;
    }

    private CancellationCheckpoint(
        int interval,
        DiagnosticsReporter? diagnostics,
        TimeSpan? maxDuration,
        TimeProvider? timeProvider,
        CancellationToken callerToken,
        CancellationToken budgetToken,
        long? startTimestamp = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, 1);
        if (maxDuration is { } duration)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero, nameof(maxDuration));
        }

        _callerToken = callerToken;
        _budgetToken = budgetToken;
        _interval = interval;
        _diagnostics = diagnostics;
        _maxDuration = maxDuration;
        if (maxDuration is not null)
        {
            _time = timeProvider ?? TimeProvider.System;
            _startTimestamp = startTimestamp ?? _time.GetTimestamp();
        }
    }

    /// <summary>Creates a checkpoint for an operation with a budget: the caller's token, the budget token and the reporter's abort flag.</summary>
    /// <param name="diagnostics">
    /// The operation's reporter, or <see langword="null"/>. The reporter receives PS0512 before the time-limit exception is thrown, and its abort flag is one of the signals.
    /// </param>
    /// <param name="maxDuration">The configured <c>MaxDuration</c>, or <see langword="null"/> when the operation has no time limit.</param>
    /// <param name="timeProvider">The operation's clock, used to measure the observed duration; <see langword="null"/> means <see cref="TimeProvider.System"/>.</param>
    /// <param name="interval">The number of <see cref="Tick"/> calls between two looks at the signals (<see cref="DefaultInterval"/> by default); at least 1.</param>
    /// <param name="callerToken">The caller's token; the exception for a cancellation carries it.</param>
    /// <param name="budgetToken">
    /// The budget's token: the caller's token linked with the <c>MaxDuration</c> timer. It is cancelled when either fires.
    /// </param>
    /// <returns>The checkpoint.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is less than 1, or <paramref name="maxDuration"/> is negative.</exception>
    public static CancellationCheckpoint ForBudget(
        DiagnosticsReporter? diagnostics,
        TimeSpan? maxDuration,
        TimeProvider? timeProvider,
        int interval,
        CancellationToken callerToken,
        CancellationToken budgetToken)
    {
        return new CancellationCheckpoint(interval, diagnostics, maxDuration, timeProvider, callerToken, budgetToken);
    }

    /// <summary>
    /// Creates a checkpoint whose observed duration is measured from the start of the time budget instead of from the creation of
    /// the checkpoint (T05.02.07).
    /// </summary>
    internal static CancellationCheckpoint ForBudget(
        DiagnosticsReporter? diagnostics,
        TimeSpan? maxDuration,
        TimeProvider? timeProvider,
        long startTimestamp,
        int interval,
        CancellationToken callerToken,
        CancellationToken budgetToken)
    {
        return new CancellationCheckpoint(interval, diagnostics, maxDuration, timeProvider, callerToken, budgetToken, startTimestamp);
    }

    /// <summary>
    /// Counts one unit of work and, on every <c>interval</c>-th call, looks at the signals like <see cref="Check"/>. On the other
    /// calls it costs an increment and a comparison (FR-DIA-198).
    /// </summary>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled; the exception carries it.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget is spent (PS0512).</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Tick()
    {
        if (++_count >= _interval)
        {
            _count = 0;
            Check();
        }
    }

    /// <summary>Looks at the signals now, without counting.</summary>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled; the exception carries it.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget is spent (PS0512).</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    public readonly void Check()
    {
        if (_callerToken.IsCancellationRequested
            || _budgetToken.IsCancellationRequested
            || (_diagnostics is { IsAborted: true }))
        {
            ThrowForSignal();
        }
    }

    [DoesNotReturn]
    private readonly void ThrowForSignal()
    {
        _callerToken.ThrowIfCancellationRequested();
        if (_budgetToken.IsCancellationRequested)
        {
            ThrowTimeLimit();
        }

        // The only remaining signal is the abort flag; ThrowIfAborted delivers PS0504 and throws.
        _diagnostics!.ThrowIfAborted();
        throw new InvalidOperationException("The abort flag was cleared while the checkpoint looked at it.");
    }

    [DoesNotReturn]
    private readonly void ThrowTimeLimit()
    {
        if (_maxDuration is not { } limit)
        {
            throw new OperationCanceledException(_budgetToken);
        }

        long configured = (long)limit.TotalMilliseconds;
        long observed = (long)_time!.GetElapsedTime(_startTimestamp).TotalMilliseconds;
        var exception = new ResourceLimitExceededException(LimitIds.MaxDuration, configured, Math.Max(observed, configured));
        if (_diagnostics is null)
        {
            throw exception;
        }

        _diagnostics.ReportAndThrow(
            DiagnosticDescriptors.TimeLimitExceeded,
            exception,
            arguments: [new KeyValuePair<string, string>("maxDuration", MessageText.Invariant(limit))]);
    }
}
