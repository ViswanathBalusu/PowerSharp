// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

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
/// </remarks>
public sealed class ResourceBudget
{
    private readonly ConcurrentDictionary<LimitId, Counter> _totals = new();

    /// <summary>Initializes a new instance.</summary>
    /// <param name="limits">The limits of the operation. The instance is immutable, so the budget keeps it without copying.</param>
    /// <param name="diagnostics">The reporter of the operation, which receives PS0510, PS0511 and PS0512.</param>
    /// <param name="cancellation">The cancellation token of the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    public ResourceBudget(ResourceLimits limits, DiagnosticsReporter diagnostics, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(diagnostics);
        Limits = limits;
        Diagnostics = diagnostics;
        Cancellation = cancellation;
    }

    /// <summary>Gets the limits of the operation.</summary>
    public ResourceLimits Limits { get; }

    /// <summary>Gets the reporter that receives the diagnostics of limit checks.</summary>
    public DiagnosticsReporter Diagnostics { get; }

    /// <summary>Gets the cancellation token of the operation.</summary>
    public CancellationToken Cancellation { get; }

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
