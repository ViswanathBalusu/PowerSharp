// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// Turns the phases of a long-running operation into the monotonic, throttled <see cref="ProgressInfo"/> stream that the caller's
/// <see cref="IProgress{T}"/> receives (spec 05 section 3.4 and 6.5, FR-DIA-210 to FR-DIA-214).
/// </summary>
/// <remarks>
/// <para>
/// An operation declares its phases with <see cref="BeginPhase"/> and a weight each; the weights of the top-level phases are
/// shares of the whole operation and sum to at most 1 (for example reading parts 0.85 and resolving inheritance caches 0.15).
/// A <see cref="ProgressScope"/> subdivides its own span the same way with <see cref="ProgressScope.BeginPhase"/>, whose weights
/// are shares of that scope's span. The operation's fraction is the weight of the phases that came before, plus the current
/// phase's weight times its own completed share (spec 05 section 6.5, FR-DIA-213). When a phase does not know its total, it
/// advances by 1% of its weight per <see cref="ProgressScope.Advance"/> call and stops at 90% of its weight until
/// <see cref="ProgressScope.Complete"/> finishes it.
/// </para>
/// <para>
/// Delivery follows FR-DIA-211, FR-DIA-212 and FR-DIA-214:
/// </para>
/// <list type="bullet">
/// <item><description>The first report is <see cref="ProgressInfo.Fraction"/> 0 (the start of the first phase) and, when the operation succeeds, <see cref="Complete"/> makes the last one 1. The fraction never decreases and stays in [0, 1].</description></item>
/// <item><description>Beginning a phase is always reported. Everything else is reported only when the fraction has grown by at least 0.01 and at least 50 ms have passed on the <see cref="TimeProvider"/> since the previous report. The final report of <see cref="Complete"/> is never throttled.</description></item>
/// <item><description>Reports are delivered synchronously on the calling thread. An exception thrown by the handler propagates out of the call that caused the report, so the operation aborts and its cleanup runs (spec 05 section 6.7); the reporter does not catch it.</description></item>
/// </list>
/// <para>
/// With no sink the reporter only validates its arguments and the weights, and every report is skipped, so an operation that was
/// not given a handler pays an argument check per call (NFR-DIA-005). The reporter is thread-safe: calls from several threads are
/// serialized under one lock and the handler sees one report at a time, in non-decreasing fraction order, which is what aggregated
/// parallel progress builds on (FR-DIA-217). The handler runs under that lock, so it must not wait for another thread that reports
/// progress.
/// </para>
/// <para>
/// An operation that never begins a phase reports nothing: a report names its phase, and there is none to name.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ProgressReporter
{
    // The two throttling thresholds of FR-DIA-212.
    internal const double MinFractionDelta = 0.01;

    internal static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(50);

    // Tolerance for the sum of sibling weights and for comparisons of fractions that were computed with floating-point sums.
    private const double Epsilon = 1e-9;

    private readonly Lock _gate = new();
    private readonly IProgress<ProgressInfo>? _sink;
    private readonly TimeProvider _time;
    private double _nextOffset;
    private double _highest;
    private long _lastTimestamp;
    private bool _hasReported;
    private bool _isComplete;
    private ProgressScope? _current;
    private ProgressInfo _lastInfo;

    /// <summary>Initializes a reporter.</summary>
    /// <param name="sink">The caller's handler, or <see langword="null"/> when the operation was given none; the reporter then delivers nothing.</param>
    /// <param name="time">The operation's clock; the throttle measures the 50 ms interval with it, so a test clock makes the reports deterministic.</param>
    /// <exception cref="ArgumentNullException"><paramref name="time"/> is <see langword="null"/>.</exception>
    public ProgressReporter(IProgress<ProgressInfo>? sink, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _sink = sink;
        _time = time;
    }

    /// <summary>Begins the next top-level phase of the operation and reports it (a change of phase is never throttled).</summary>
    /// <param name="phase">The kind of work.</param>
    /// <param name="weight">The phase's share of the whole operation, in [0, 1]; the weights of all top-level phases sum to at most 1.</param>
    /// <param name="total">How many <paramref name="unit"/> the phase has in all, or <see langword="null"/> when that is not known.</param>
    /// <param name="unit">What the phase counts.</param>
    /// <returns>The scope of the phase; call <see cref="ProgressScope.Complete"/> when it succeeded and dispose it in any case.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weight"/> is not in [0, 1] or exceeds the weight that is left, <paramref name="total"/> is negative, or <paramref name="phase"/> or <paramref name="unit"/> is undefined.</exception>
    /// <exception cref="InvalidOperationException">The reporter was completed.</exception>
    public ProgressScope BeginPhase(ProgressPhase phase, double weight, long? total, ProgressUnit unit)
    {
        return BeginChild(null, phase, weight, total, unit);
    }

    /// <summary>
    /// Ends the operation successfully: delivers the last report with <see cref="ProgressInfo.Fraction"/> 1 (never throttled, and not
    /// repeated when the previous report already said exactly that). Open scopes need not be completed first. Calling it again does nothing.
    /// </summary>
    /// <exception cref="Exception">Anything the handler throws.</exception>
    public void Complete()
    {
        lock (_gate)
        {
            if (_isComplete)
            {
                return;
            }

            _isComplete = true;
            if (_sink is null || _current is not { } scope)
            {
                return;
            }

            long completed = scope.Total ?? scope.CompletedCore;
            var info = new ProgressInfo(scope.Phase, 1, completed, scope.Total, scope.Unit, scope.CurrentItemCore, scope.SlideIndexCore);
            if (!(_hasReported && _highest >= 1 && info == _lastInfo))
            {
                Deliver(info);
            }
        }
    }

    internal ProgressScope BeginChild(ProgressScope? parent, ProgressPhase phase, double weight, long? total, ProgressUnit unit)
    {
        if (!Enum.IsDefined(phase))
        {
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "The phase is not defined.");
        }

        if (!Enum.IsDefined(unit))
        {
            throw new ArgumentOutOfRangeException(nameof(unit), unit, "The unit is not defined.");
        }

        if (!(weight >= 0 && weight <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "The weight must be in [0, 1].");
        }

        if (total is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(total), total, "The total must not be negative.");
        }

        lock (_gate)
        {
            ThrowIfComplete();
            double parentStart = 0;
            double parentWidth = 1;
            double offset = _nextOffset;
            if (parent is not null)
            {
                parent.ThrowIfClosed();
                parentStart = parent.Start;
                parentWidth = parent.Width;
                offset = parent.NextOffset;
            }

            if (offset + weight > 1 + Epsilon)
            {
                throw new ArgumentOutOfRangeException(nameof(weight), weight, "The weight exceeds the weight that is left in the enclosing span.");
            }

            if (parent is null)
            {
                _nextOffset = offset + weight;
            }
            else
            {
                parent.NextOffset = offset + weight;
            }

            var scope = new ProgressScope(this, phase, total, unit, parentStart + (parentWidth * offset), parentWidth * weight);
            _current = scope;
            Emit(scope, force: true);
            return scope;
        }
    }

    internal void Advance(ProgressScope scope, long delta, long? absolute, string? currentItem, int? slideIndex)
    {
        if (_sink is null)
        {
            return;
        }

        lock (_gate)
        {
            ThrowIfComplete();
            scope.ThrowIfClosed();
            scope.Step(delta, absolute, currentItem, slideIndex);
            _current = scope;
            Emit(scope, force: false);
        }
    }

    internal void CompleteScope(ProgressScope scope)
    {
        lock (_gate)
        {
            scope.ThrowIfDisposed();
            if (scope.IsCompleted)
            {
                return;
            }

            scope.MarkCompleted();
            if (_sink is null || _isComplete)
            {
                return;
            }

            _current = scope;
            Emit(scope, force: false);
        }
    }

    internal void CloseScope(ProgressScope scope)
    {
        lock (_gate)
        {
            scope.MarkDisposed();
        }
    }

    internal long ReadCompleted(ProgressScope scope)
    {
        lock (_gate)
        {
            return scope.CompletedCore;
        }
    }

    private void ThrowIfComplete()
    {
        if (_isComplete)
        {
            throw new InvalidOperationException("The progress reporter was completed; no phase can begin or advance.");
        }
    }

    // Must hold _gate. Builds the report of the scope and delivers it when it is forced, the first one, or past the throttle.
    private void Emit(ProgressScope scope, bool force)
    {
        if (_sink is null)
        {
            return;
        }

        // Never decrease: a phase that advances on its own after a nested phase reported must not pull the fraction back.
        double fraction = Math.Max(scope.Fraction(), _highest);
        if (!force && _hasReported)
        {
            bool grown = fraction - _highest + Epsilon >= MinFractionDelta;
            if (!grown || _time.GetElapsedTime(_lastTimestamp) < MinInterval)
            {
                return;
            }
        }

        Deliver(new ProgressInfo(scope.Phase, fraction, scope.CompletedCore, scope.Total, scope.Unit, scope.CurrentItemCore, scope.SlideIndexCore));
    }

    // Must hold _gate. The state is updated before the handler runs, so a handler that throws leaves the reporter consistent.
    private void Deliver(ProgressInfo info)
    {
        _highest = info.Fraction;
        _lastInfo = info;
        _lastTimestamp = _time.GetTimestamp();
        _hasReported = true;
        _sink!.Report(info);
    }
}
