// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The progress of one batch (FR-AIX-143, FR-DIA-210 to FR-DIA-215): one phase, <see cref="ProgressPhase.Applying"/>, that counts operations and
/// takes <see cref="ApplyWeight"/> of the whole, with lint (<see cref="ProgressPhase.Linting"/>) and the commit as the rest; a long operation fills
/// its share of the phase with its own phases.
/// </summary>
/// <remarks>
/// <para>
/// Each operation has a <see cref="ProgressReporter"/> of its own in its scope, so the reports of the batch and of its operations meet here: this
/// class maps them to the fraction of the batch and applies the throttle of FR-DIA-212 to the joined stream, so that the caller sees one monotonic
/// sequence.
/// </para>
/// <para>
/// An exception of the caller's handler must end the batch and reach the caller (FR-DIA-214), also when it was thrown inside an operation, whose
/// exceptions otherwise become <c>PSA3809</c>: <see cref="Fault"/> keeps it, nothing is delivered after it, and the engine calls
/// <see cref="ThrowIfFaulted"/> wherever an operation returns or throws.
/// </para>
/// </remarks>
internal sealed class BatchProgress
{
    /// <summary>The share of the operations in the whole batch.</summary>
    internal const double ApplyWeight = 0.95;

    private const double MinFractionDelta = 0.01;

    // Tolerance for fractions that were computed with floating-point arithmetic.
    private const double Epsilon = 1e-9;

    private static readonly TimeSpan s_minInterval = TimeSpan.FromMilliseconds(50);

    private readonly Lock _gate = new();
    private readonly IProgress<ProgressInfo>? _sink;
    private readonly TimeProvider _time;
    private readonly int _count;
    private bool _hasReported;
    private double _highest;
    private long _lastTimestamp;
    private ProgressPhase _lastPhase;
    private ExceptionDispatchInfo? _fault;

    // The operation whose reports are accepted; -1 between operations, so that a late report of a finished one is ignored.
    private int _current = -1;

    /// <summary>Creates the progress of a batch.</summary>
    /// <param name="sink">The handler of the caller, or <see langword="null"/>.</param>
    /// <param name="timeProvider">The clock of the throttle, or <see langword="null"/> for the system clock.</param>
    /// <param name="count">The number of operations.</param>
    internal BatchProgress(IProgress<ProgressInfo>? sink, TimeProvider? timeProvider, int count)
    {
        _sink = sink;
        _time = timeProvider ?? TimeProvider.System;
        _count = count;
    }

    /// <summary>Gets the exception that the handler threw, or <see langword="null"/>.</summary>
    internal Exception? Fault
    {
        get
        {
            lock (_gate)
            {
                return _fault?.SourceException;
            }
        }
    }

    /// <summary>Reports the start: fraction 0.</summary>
    internal void Begin()
    {
        Deliver(new ProgressInfo(ProgressPhase.Applying, 0, 0, _count, ProgressUnit.Operations), force: true);
    }

    /// <summary>Reports that operations are done.</summary>
    /// <param name="completed">How many are done in all.</param>
    internal void Advance(int completed)
    {
        Deliver(new ProgressInfo(ProgressPhase.Applying, ApplyWeight * completed / _count, completed, _count, ProgressUnit.Operations), force: false);
    }

    /// <summary>Reports that lint starts: a phase change, which the throttle never drops, so that the end of the operations is not lost in it.</summary>
    internal void BeginLint()
    {
        Deliver(new ProgressInfo(ProgressPhase.Linting, ApplyWeight, _count, _count, ProgressUnit.Operations), force: false);
    }

    /// <summary>Reports the end of a batch that succeeded: fraction 1.</summary>
    internal void Complete()
    {
        Deliver(new ProgressInfo(ProgressPhase.Applying, 1, _count, _count, ProgressUnit.Operations), force: true);
    }

    /// <summary>Starts taking reports of an operation.</summary>
    /// <param name="index">The index of the operation.</param>
    /// <returns>The handler to give to the operation, or <see langword="null"/> when nobody listens.</returns>
    internal IProgress<ProgressInfo>? BeginOperation(int index)
    {
        if (_sink is null)
        {
            return null;
        }

        lock (_gate)
        {
            _current = index;
        }

        return new OperationProgress(this, index);
    }

    /// <summary>Stops taking reports of the current operation.</summary>
    internal void EndOperation()
    {
        lock (_gate)
        {
            _current = -1;
        }
    }

    /// <summary>Throws the exception of the handler again, with its stack, when it threw one.</summary>
    internal void ThrowIfFaulted()
    {
        ExceptionDispatchInfo? fault;
        lock (_gate)
        {
            fault = _fault;
        }

        fault?.Throw();
    }

    private void Report(int index, ProgressInfo info)
    {
        lock (_gate)
        {
            if (index != _current)
            {
                return;
            }

            double share = double.IsNaN(info.Fraction) ? 0 : Math.Clamp(info.Fraction, 0, 1);
            Deliver(info with { Fraction = ApplyWeight * (index + share) / _count }, force: false);
        }
    }

    // The lock is held while the handler runs, like that of ProgressReporter: the handler sees one report at a time, in order.
    private void Deliver(ProgressInfo info, bool force)
    {
        if (_sink is null)
        {
            return;
        }

        lock (_gate)
        {
            if (_fault is not null)
            {
                return;
            }

            double fraction = Math.Max(info.Fraction, _highest);
            if (!force && info.Phase == _lastPhase && _hasReported
                && (fraction - _highest + Epsilon < MinFractionDelta || _time.GetElapsedTime(_lastTimestamp) < s_minInterval))
            {
                return;
            }

            _hasReported = true;
            _highest = fraction;
            _lastPhase = info.Phase;
            _lastTimestamp = _time.GetTimestamp();
            try
            {
                _sink.Report(info with { Fraction = fraction });
            }
            catch (Exception exception)
            {
                _fault = ExceptionDispatchInfo.Capture(exception);
                throw;
            }
        }
    }

    private sealed class OperationProgress(BatchProgress batch, int index) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            batch.Report(index, value);
        }
    }
}
