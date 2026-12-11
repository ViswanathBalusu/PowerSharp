// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The <c>MaxDuration</c> timer of one operation, linked into the cancellation token of its budget (spec 05 section 3.3 and
/// section 6.4, FR-DIA-166).
/// </summary>
/// <remarks>
/// <para>
/// When a maximum duration is given, the time budget arms a timer of the operation's <see cref="TimeProvider"/> and exposes a
/// <see cref="Token"/> that is cancelled when the caller's token is cancelled or the timer fires, whichever comes first. Without a
/// maximum duration no timer and no linked source exist: <see cref="Token"/> is the caller's token itself.
/// </para>
/// <para>
/// The token alone cannot say why it is cancelled. The checkpoints that <see cref="CreateCheckpoint"/> creates tell the two apart,
/// as spec 05 section 6.4 requires: a cancelled caller token (tested first, so the caller's cancellation wins when both happened)
/// is an <see cref="OperationCanceledException"/> that carries the caller's token, and a fired timer is a
/// <see cref="ResourceLimitExceededException"/> with PS0512, delivered through the diagnostics first (FR-DIA-166).
/// </para>
/// <para>
/// The instance owns a timer and must be disposed when the operation ends. <see cref="Token"/> stays valid after that, but the timer
/// no longer fires. All members are thread-safe.
/// </para>
/// </remarks>
public sealed class TimeBudget : IDisposable
{
    /// <summary>The longest delay that a <see cref="CancellationTokenSource"/> timer supports, 2^32 - 2 milliseconds (about 49.7 days).</summary>
    private const long MaxTimerMilliseconds = uint.MaxValue - 1;

    private readonly CancellationTokenSource? _linked;
    private readonly ITimer? _timer;
    private readonly TimeProvider _time;
    private readonly long _startTimestamp;

    /// <summary>Initializes a time budget and, when a maximum duration is given, starts its timer.</summary>
    /// <param name="maxDuration">
    /// The longest time the operation may take, or <see langword="null"/> for no time limit (no timer is created). A duration of
    /// about 49.7 days or more is treated as no time limit, because the timer of a <see cref="CancellationTokenSource"/> cannot be
    /// armed for longer.
    /// </param>
    /// <param name="timeProvider">The operation's clock, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    /// <param name="callerToken">The caller's cancellation token.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDuration"/> is negative.</exception>
    public TimeBudget(TimeSpan? maxDuration, TimeProvider? timeProvider, CancellationToken callerToken)
    {
        if (maxDuration is { } duration)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero, nameof(maxDuration));
        }

        _time = timeProvider ?? TimeProvider.System;
        CallerToken = callerToken;
        MaxDuration = maxDuration;
        _startTimestamp = _time.GetTimestamp();

        if (maxDuration is { } delay && delay.TotalMilliseconds < MaxTimerMilliseconds)
        {
            _linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
            Token = _linked.Token;
            try
            {
                _timer = _time.CreateTimer(static state => Fire((CancellationTokenSource)state!), _linked, delay, Timeout.InfiniteTimeSpan);
            }
            catch
            {
                _linked.Dispose();
                throw;
            }
        }
        else
        {
            Token = callerToken;
        }
    }

    /// <summary>Gets the configured maximum duration, or <see langword="null"/> when the operation has no time limit.</summary>
    public TimeSpan? MaxDuration { get; }

    /// <summary>Gets the caller's cancellation token.</summary>
    public CancellationToken CallerToken { get; }

    /// <summary>
    /// Gets the token of the operation: the caller's token linked with the timer, or the caller's token itself when
    /// <see cref="HasTimer"/> is <see langword="false"/>.
    /// </summary>
    public CancellationToken Token { get; }

    /// <summary>Gets a value that tells whether a timer was armed, that is, whether a limit shorter than about 49.7 days applies.</summary>
    public bool HasTimer => _linked is not null;

    /// <summary>Gets the clock of the operation.</summary>
    public TimeProvider TimeProvider => _time;

    /// <summary>Gets the time that has passed since the budget was created, measured with <see cref="TimeProvider"/>.</summary>
    public TimeSpan Elapsed => _time.GetElapsedTime(_startTimestamp);

    /// <summary>
    /// Gets a value that tells whether the timer has fired while the caller has not cancelled: the condition under which a checkpoint
    /// throws <see cref="ResourceLimitExceededException"/> instead of <see cref="OperationCanceledException"/>.
    /// </summary>
    public bool IsExpired => HasTimer && Token.IsCancellationRequested && !CallerToken.IsCancellationRequested;

    /// <summary>
    /// Creates a checkpoint for a loop of the operation. It watches the caller's token, this budget's token and the abort flag of
    /// <paramref name="diagnostics"/>, and reports the observed duration as the time since this budget was created.
    /// </summary>
    /// <param name="diagnostics">
    /// The operation's reporter, which receives PS0512 before the exception is thrown, or <see langword="null"/>.
    /// </param>
    /// <param name="interval">The number of <see cref="CancellationCheckpoint.Tick"/> calls between two looks at the signals; at least 1.</param>
    /// <returns>The checkpoint.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is less than 1.</exception>
    public CancellationCheckpoint CreateCheckpoint(DiagnosticsReporter? diagnostics, int interval = CancellationCheckpoint.DefaultInterval)
    {
        return CancellationCheckpoint.ForBudget(
            diagnostics,
            HasTimer ? MaxDuration : null,
            _time,
            _startTimestamp,
            interval,
            CallerToken,
            Token);
    }

    /// <summary>Stops the timer and releases the linked token source. The call is idempotent.</summary>
    public void Dispose()
    {
        _timer?.Dispose();
        _linked?.Dispose();
    }

    private static void Fire(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The operation ended while the timer was being delivered; nobody waits for the signal any more.
        }
        catch (AggregateException)
        {
            // A registration of the token threw. The timer thread has no caller to tell, and the token is cancelled in any case.
        }
    }
}
