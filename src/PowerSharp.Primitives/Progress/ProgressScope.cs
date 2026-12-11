// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// One phase of an operation that a <see cref="ProgressReporter"/> tracks (spec 05 section 3.4 and 6.5, FR-DIA-211 to FR-DIA-213):
/// the owner of the phase advances it, may subdivide it into nested phases, completes it when it succeeded, and disposes it in any case.
/// </summary>
/// <remarks>
/// <para>
/// A phase either counts its own work (<see cref="Advance"/>, <see cref="SetCompleted"/>) or is subdivided into nested phases
/// (<see cref="BeginPhase"/>); the report names the phase that last did something. Advancing is throttled by the reporter and a
/// call that does not reach the threshold costs a lock and a few comparisons. With no sink, <see cref="Advance"/> and
/// <see cref="SetCompleted"/> only check their arguments.
/// </para>
/// <para>
/// <see cref="Dispose"/> closes the scope without reporting and never throws, so it is safe in cleanup while an exception
/// propagates: a failed phase does not report completion, and the last report of a failed operation stays below 1.
/// <see cref="Complete"/> is what reports the phase as done. Use the scope with <c>using</c> and call <see cref="Complete"/> as the last
/// statement of the successful path; a scope that is never disposed holds no resources.
/// </para>
/// <para>
/// <b>Never pass document text as <c>currentItem</c></b> (FR-DIA-215): only part names, file names or slide numbers.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ProgressScope : IDisposable
{
    private readonly ProgressReporter _reporter;
    private long _completed;
    private long _steps;
    private string? _currentItem;
    private int? _slideIndex;
    private bool _isCompleted;
    private bool _isDisposed;

    internal ProgressScope(ProgressReporter reporter, ProgressPhase phase, long? total, ProgressUnit unit, double start, double width)
    {
        _reporter = reporter;
        Phase = phase;
        Total = total;
        Unit = unit;
        Start = start;
        Width = width;
    }

    /// <summary>Gets the kind of work of this phase.</summary>
    public ProgressPhase Phase { get; }

    /// <summary>Gets how many <see cref="Unit"/> the phase has in all, or <see langword="null"/> when that is not known.</summary>
    public long? Total { get; }

    /// <summary>Gets what <see cref="Completed"/> and <see cref="Total"/> count.</summary>
    public ProgressUnit Unit { get; }

    /// <summary>Gets how many <see cref="Unit"/> are done; never more than <see cref="Total"/> when that is known.</summary>
    public long Completed => _reporter.ReadCompleted(this);

    internal double Start { get; }

    internal double Width { get; }

    internal double NextOffset { get; set; }

    internal bool IsCompleted => _isCompleted;

    internal long CompletedCore => _completed;

    internal string? CurrentItemCore => _currentItem;

    internal int? SlideIndexCore => _slideIndex;

    /// <summary>Begins a nested phase that takes a share of this phase's span and reports it (a change of phase is never throttled).</summary>
    /// <param name="phase">The kind of work.</param>
    /// <param name="weight">The nested phase's share of this phase, in [0, 1]; the weights of the nested phases of one scope sum to at most 1.</param>
    /// <param name="total">How many <paramref name="unit"/> the nested phase has in all, or <see langword="null"/> when that is not known.</param>
    /// <param name="unit">What the nested phase counts.</param>
    /// <returns>The nested scope.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weight"/> is not in [0, 1] or exceeds the weight that is left, <paramref name="total"/> is negative, or <paramref name="phase"/> or <paramref name="unit"/> is undefined.</exception>
    /// <exception cref="ObjectDisposedException">This scope was disposed.</exception>
    /// <exception cref="InvalidOperationException">The reporter was completed.</exception>
    public ProgressScope BeginPhase(ProgressPhase phase, double weight, long? total, ProgressUnit unit)
    {
        return _reporter.BeginChild(this, phase, weight, total, unit);
    }

    /// <summary>
    /// Counts finished work. With a known <see cref="Total"/> the phase's share is <c>Completed / Total</c>; without one it
    /// advances by 1% of the phase's weight per call, to at most 90% until <see cref="Complete"/> (spec 05 section 6.5).
    /// </summary>
    /// <param name="delta">How many <see cref="Unit"/> were finished since the previous call; not negative.</param>
    /// <param name="currentItem">The part name, file name or slide number in progress, or <see langword="null"/>; never document text.</param>
    /// <param name="slideIndex">The zero-based index of the slide in progress, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delta"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">This scope was disposed.</exception>
    /// <exception cref="InvalidOperationException">This scope or the reporter was completed.</exception>
    /// <exception cref="Exception">Anything the handler throws.</exception>
    public void Advance(long delta = 1, string? currentItem = null, int? slideIndex = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(delta);
        _reporter.Advance(this, delta, null, currentItem, slideIndex);
    }

    /// <summary>Sets the finished work to an absolute count, such as a stream position; a value below the current count is ignored but still counts as one step of an unknown-total phase.</summary>
    /// <param name="completed">How many <see cref="Unit"/> are done in all; not negative.</param>
    /// <param name="currentItem">The part name, file name or slide number in progress, or <see langword="null"/>; never document text.</param>
    /// <param name="slideIndex">The zero-based index of the slide in progress, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="completed"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">This scope was disposed.</exception>
    /// <exception cref="InvalidOperationException">This scope or the reporter was completed.</exception>
    /// <exception cref="Exception">Anything the handler throws.</exception>
    public void SetCompleted(long completed, string? currentItem = null, int? slideIndex = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(completed);
        _reporter.Advance(this, 0, completed, currentItem, slideIndex);
    }

    /// <summary>Finishes the phase: its whole span counts as done, and the report goes through the throttle like an advance. Calling it again does nothing.</summary>
    /// <exception cref="ObjectDisposedException">This scope was disposed.</exception>
    /// <exception cref="Exception">Anything the handler throws.</exception>
    public void Complete()
    {
        _reporter.CompleteScope(this);
    }

    /// <summary>Closes the scope without reporting. It never throws and may be called repeatedly.</summary>
    public void Dispose()
    {
        _reporter.CloseScope(this);
    }

    // The members below run under the reporter's lock.

    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
    }

    internal void ThrowIfClosed()
    {
        ThrowIfDisposed();
        if (_isCompleted)
        {
            throw new InvalidOperationException("The progress phase was completed.");
        }
    }

    internal void MarkCompleted()
    {
        _isCompleted = true;
        if (Total is { } total)
        {
            _completed = total;
        }
    }

    internal void MarkDisposed()
    {
        _isDisposed = true;
    }

    internal void Step(long delta, long? absolute, string? currentItem, int? slideIndex)
    {
        long next = absolute is { } value
            ? Math.Max(value, _completed)
            : (_completed > long.MaxValue - delta ? long.MaxValue : _completed + delta);
        _completed = Total is { } total ? Math.Min(next, total) : next;
        if (_steps < long.MaxValue)
        {
            _steps++;
        }

        _currentItem = currentItem;
        _slideIndex = slideIndex;
    }

    // The phase's own fraction of the whole operation, in [0, 1].
    internal double Fraction()
    {
        double share;
        if (_isCompleted)
        {
            share = 1;
        }
        else if (Total is { } total)
        {
            share = total > 0 ? Math.Min(1.0, (double)_completed / total) : 0;
        }
        else
        {
            share = Math.Min(0.9, _steps * 0.01);
        }

        double value = Start + (Width * share);
        return value >= 1 - 1e-12 ? 1 : value;
    }
}
