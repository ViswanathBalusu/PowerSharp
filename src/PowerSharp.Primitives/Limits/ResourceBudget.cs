// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The limits, the running totals and the cancellation of one operation (spec 05 section 3.3, section 4.9 and section 6.2,
/// FR-DIA-160, FR-DIA-161, FR-DIA-167). Parsers and renderers ask it whether an observed value is within a limit
/// (<see cref="Check"/>) and account for cumulative amounts such as unpacked bytes (<see cref="Charge"/> and
/// <see cref="Release"/>).
/// </summary>
/// <remarks>
/// <para>
/// A budget belongs to one operation and is thread-safe, so the workers of that operation share it. It is not shared between
/// operations (FR-DIA-167): an operation that runs inside another one, for example rendering a thumbnail while saving, takes the
/// outer budget with <see cref="ForNested"/> instead of creating its own, so that the nested work counts against the same
/// totals.
/// </para>
/// <para>
/// Every failure is reported before it is thrown: PS0511 is delivered through the diagnostics of the operation (PS0512 for
/// <see cref="LimitIds.MaxDuration"/>) and then <see cref="ResourceLimitExceededException"/> is thrown. Reporting a clamp
/// delivers PS0510.
/// </para>
/// <para>
/// The budget also carries the other resources of the operation: depth counters (<see cref="EnterDepth"/>, FR-DIA-162), the buffer
/// pool (<see cref="Buffers"/>, FR-DIA-163) and the <c>MaxDuration</c> timer that is linked into <see cref="Cancellation"/>
/// (FR-DIA-166). The timer makes the budget disposable: the operation that created the budget disposes it when it ends.
/// </para>
/// </remarks>
public sealed class ResourceBudget : IDisposable
{
    private readonly ConcurrentDictionary<LimitId, Counter> _totals = new();
    private readonly TimeBudget _time;
    private BudgetedBufferPool? _buffers;

    /// <summary>Initializes a new instance whose <c>MaxDuration</c> timer runs on <see cref="TimeProvider.System"/>.</summary>
    /// <param name="limits">The limits of the operation. The instance is immutable, so the budget keeps it without copying.</param>
    /// <param name="diagnostics">The reporter of the operation, which receives PS0510, PS0511 and PS0512.</param>
    /// <param name="cancellation">The cancellation token of the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    public ResourceBudget(ResourceLimits limits, DiagnosticsReporter diagnostics, CancellationToken cancellation)
        : this(limits, diagnostics, null, cancellation)
    {
    }

    /// <summary>Initializes a new instance whose <c>MaxDuration</c> timer runs on the given clock (FR-DIA-166).</summary>
    /// <param name="limits">The limits of the operation. The instance is immutable, so the budget keeps it without copying.</param>
    /// <param name="diagnostics">The reporter of the operation, which receives PS0510, PS0511 and PS0512.</param>
    /// <param name="timeProvider">The operation's clock, which tests replace; <see langword="null"/> means <see cref="TimeProvider.System"/>.</param>
    /// <param name="cancellation">The cancellation token of the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    public ResourceBudget(ResourceLimits limits, DiagnosticsReporter diagnostics, TimeProvider? timeProvider, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(diagnostics);
        Limits = limits;
        Diagnostics = diagnostics;
        _time = new TimeBudget(limits.MaxDuration, timeProvider, cancellation);
    }

    /// <summary>Gets the limits of the operation.</summary>
    public ResourceLimits Limits { get; }

    /// <summary>Gets the reporter that receives the diagnostics of limit checks.</summary>
    public DiagnosticsReporter Diagnostics { get; }

    /// <summary>
    /// Gets the cancellation token of the operation: the caller's token linked with the <c>MaxDuration</c> timer (FR-DIA-166). It is
    /// the caller's token itself when the limits have no maximum duration. A token that was cancelled does not say whether the
    /// caller or the timer did it; <see cref="CreateCheckpoint"/> tells the two apart.
    /// </summary>
    public CancellationToken Cancellation => _time.Token;

    /// <summary>Gets the cancellation token that the caller passed in.</summary>
    public CancellationToken CallerCancellation => _time.CallerToken;

    /// <summary>Gets the clock of the operation, the one that times <c>MaxDuration</c>.</summary>
    public TimeProvider TimeProvider => _time.TimeProvider;

    /// <summary>Gets the buffer pool of the operation, which charges <see cref="LimitIds.MemoryBudgetBytes"/> (FR-DIA-163).</summary>
    public BudgetedBufferPool Buffers
    {
        get
        {
            BudgetedBufferPool? pool = Volatile.Read(ref _buffers);
            if (pool is not null)
            {
                return pool;
            }

            var created = new BudgetedBufferPool(this);
            return Interlocked.CompareExchange(ref _buffers, created, null) ?? created;
        }
    }

    /// <summary>
    /// Stops the <c>MaxDuration</c> timer and releases the linked token source. Call it when the operation ends, on the budget that
    /// the operation created; a nested operation that took the budget of an outer one with <see cref="ForNested"/> does not dispose
    /// it. The call is idempotent, and <see cref="Cancellation"/> stays usable.
    /// </summary>
    public void Dispose()
    {
        _time.Dispose();
    }

    /// <summary>
    /// Creates a checkpoint for a hot loop of the operation. It watches the caller's token, the <c>MaxDuration</c> timer and the abort
    /// flag of <see cref="Diagnostics"/>, and translates what it finds as spec 05 section 6.4 says: the caller's cancellation is an
    /// <see cref="OperationCanceledException"/>, an expired time budget is a <see cref="ResourceLimitExceededException"/> with PS0512
    /// (FR-DIA-166).
    /// </summary>
    /// <param name="interval">The number of <see cref="CancellationCheckpoint.Tick"/> calls between two looks at the signals; at least 1.</param>
    /// <returns>The checkpoint.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is less than 1.</exception>
    public CancellationCheckpoint CreateCheckpoint(int interval = CancellationCheckpoint.DefaultInterval)
    {
        return _time.CreateCheckpoint(Diagnostics, interval);
    }

    /// <summary>
    /// Enters one level of nesting for a depth limit such as <see cref="LimitIds.MaxXmlDepth"/> and returns the scope that leaves it
    /// again (FR-DIA-162). The depth counter is per thread, budget and limit.
    /// </summary>
    /// <param name="id">The depth limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="location">Where the nesting was entered, or <see langword="null"/>.</param>
    /// <returns>The scope; dispose it when the level ends, with <see langword="using"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The new depth is above the limit, after PS0511 was delivered; the depth counter is unchanged. A depth cannot be reduced, so the
    /// failure does not depend on the action of the limit.
    /// </exception>
    public DepthScope EnterDepth(LimitId id, DiagnosticLocation? location = null)
    {
        return DepthCounters.Enter(this, id, 0, location);
    }

    /// <summary>
    /// Enters the first level of work that was handed over from another thread, which continues at the depth of the thread that handed
    /// it over (spec 05 section 6.2).
    /// </summary>
    /// <param name="id">The depth limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="inheritedDepth">The depth of the handing-over thread, from <see cref="GetDepth"/> or <see cref="DepthScope.Depth"/>.</param>
    /// <param name="location">Where the nesting was entered, or <see langword="null"/>.</param>
    /// <returns>The scope, whose <see cref="DepthScope.Depth"/> is one more than <paramref name="inheritedDepth"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="inheritedDepth"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">The new depth is above the limit, after PS0511 was delivered.</exception>
    public DepthScope EnterInheritedDepth(LimitId id, int inheritedDepth, DiagnosticLocation? location = null)
    {
        return DepthCounters.Enter(this, id, inheritedDepth, location);
    }

    /// <summary>Gets the depth that the calling thread has entered for a limit of this budget.</summary>
    /// <param name="id">The depth limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <returns>The depth; 0 when the calling thread has no open scope for the limit.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    public int GetDepth(LimitId id)
    {
        _ = Limits.Get(id);
        return DepthCounters.Get(this, id);
    }

    /// <summary>
    /// Gives the budget that an operation uses: the budget of the operation it is nested in, or a new one when it is not nested
    /// (FR-DIA-167).
    /// </summary>
    /// <param name="outer">The budget of the enclosing operation, or <see langword="null"/> when the operation is not nested.</param>
    /// <param name="limits">The limits for a new budget; ignored when <paramref name="outer"/> is used.</param>
    /// <param name="diagnostics">The reporter for a new budget; ignored when <paramref name="outer"/> is used.</param>
    /// <param name="cancellation">The cancellation token for a new budget; ignored when <paramref name="outer"/> is used.</param>
    /// <returns><paramref name="outer"/> itself when it is not <see langword="null"/>, otherwise a new budget.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="outer"/> is <see langword="null"/> and <paramref name="limits"/> or <paramref name="diagnostics"/> is
    /// <see langword="null"/>.
    /// </exception>
    public static ResourceBudget ForNested(
        ResourceBudget? outer,
        ResourceLimits limits,
        DiagnosticsReporter diagnostics,
        CancellationToken cancellation)
    {
        return outer ?? new ResourceBudget(limits, diagnostics, cancellation);
    }

    /// <summary>
    /// Compares the observed value of one item with the limit (FR-DIA-160): the size of one entry, the nesting depth of one
    /// element, the pixels of one image.
    /// </summary>
    /// <param name="id">The limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="observed">The observed value, in the unit of the limit. A ratio is compared as a whole number.</param>
    /// <param name="location">Where the value was observed, or <see langword="null"/>.</param>
    /// <returns>
    /// <see cref="LimitDecision.WithinLimit"/> when <paramref name="observed"/> is at most the limit; <see cref="LimitDecision.Clamp"/>
    /// when it is above the limit and the action of the limit is <see cref="LimitAction.Clamp"/>, after PS0510 was delivered.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// <paramref name="observed"/> is above the limit and the action is <see cref="LimitAction.Fail"/>, after PS0511 was delivered.
    /// </exception>
    public LimitDecision Check(LimitId id, long observed, DiagnosticLocation? location = null)
    {
        long configured = Limits.Get(id);
        if (observed <= configured)
        {
            return LimitDecision.WithinLimit;
        }

        if (Limits.GetAction(id) == LimitAction.Clamp)
        {
            Diagnostics.Report(
                DiagnosticDescriptors.LimitClamped,
                location,
                LimitArguments(id, configured, observed));
            return LimitDecision.Clamp;
        }

        ThrowExceeded(id, configured, observed, location);
        return LimitDecision.WithinLimit;
    }

    /// <summary>
    /// Adds an amount to the cumulative total of a limit, for example the bytes that all entries of a package expanded to
    /// (FR-DIA-161). The total is updated with a compare-exchange loop and changes only when the new total is within the limit.
    /// </summary>
    /// <remarks>
    /// A cumulative total has no content that could be reduced, so a charge that does not fit always fails, whatever the action
    /// of the limit is.
    /// </remarks>
    /// <param name="id">The limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="amount">The amount to add, in the unit of the limit; zero or more.</param>
    /// <param name="location">Where the amount arose, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The total including <paramref name="amount"/> would be above the limit, after PS0511 was delivered; the total is unchanged.
    /// </exception>
    public void Charge(LimitId id, long amount, DiagnosticLocation? location = null)
    {
        long configured = Limits.Get(id);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (amount == 0)
        {
            return;
        }

        Counter counter = _totals.GetOrAdd(id, static _ => new Counter());
        long current = Volatile.Read(ref counter.Value);
        while (true)
        {
            // current never exceeds configured, because only charges that fit are committed; so the subtraction cannot overflow.
            if (amount > configured - current)
            {
                ThrowExceeded(id, configured, SaturatingAdd(current, amount), location);
            }

            long previous = Interlocked.CompareExchange(ref counter.Value, current + amount, current);
            if (previous == current)
            {
                return;
            }

            current = previous;
        }
    }

    /// <summary>
    /// Subtracts an amount from the cumulative total of a limit, for example when a buffer is returned. A release of more than
    /// the total leaves the total at zero, so a double release cannot make the budget negative.
    /// </summary>
    /// <param name="id">The limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="amount">The amount to subtract, in the unit of the limit; zero or more.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is negative.</exception>
    public void Release(LimitId id, long amount)
    {
        _ = Limits.Get(id);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (amount == 0 || !_totals.TryGetValue(id, out Counter? counter))
        {
            return;
        }

        long current = Volatile.Read(ref counter.Value);
        while (true)
        {
            long previous = Interlocked.CompareExchange(ref counter.Value, current > amount ? current - amount : 0, current);
            if (previous == current)
            {
                return;
            }

            current = previous;
        }
    }

    /// <summary>Gets the amount that is currently charged against a limit.</summary>
    /// <param name="id">The limit, one of the members of <see cref="LimitIds"/>.</param>
    /// <returns>The charged total, in the unit of the limit; zero when nothing was charged.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
    public long GetCharged(LimitId id)
    {
        _ = Limits.Get(id);
        return _totals.TryGetValue(id, out Counter? counter) ? Volatile.Read(ref counter.Value) : 0;
    }

    private static long SaturatingAdd(long left, long right)
    {
        long sum = unchecked(left + right);
        return sum < left ? long.MaxValue : sum;
    }

    private static KeyValuePair<string, string>[] LimitArguments(LimitId id, long configured, long observed)
    {
        return
        [
            new KeyValuePair<string, string>("limit", id.Name),
            new KeyValuePair<string, string>("configured", MessageText.Invariant(configured)),
            new KeyValuePair<string, string>("observed", MessageText.Invariant(observed)),
        ];
    }

    /// <summary>
    /// Reports PS0511 (PS0512 for <see cref="LimitIds.MaxDuration"/>) and throws <see cref="ResourceLimitExceededException"/>
    /// (FR-DIA-110, FR-DIA-160).
    /// </summary>
    [DoesNotReturn]
    private void ThrowExceeded(LimitId id, long configured, long observed, DiagnosticLocation? location)
    {
        Diagnostics.ThrowLimitExceeded(id, configured, observed, location);
    }

    /// <summary>The cumulative total of one limit.</summary>
    private sealed class Counter
    {
        public long Value;
    }
}
