// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// Adapters from the <see cref="IProgress{T}"/> of <see cref="ProgressInfo"/> that every long-running operation accepts to the
/// shapes of older progress APIs (spec 05 section 3.4, FR-DIA-216).
/// </summary>
/// <remarks>
/// New code passes its own <see cref="IProgress{T}"/> in the operation's options (FR-DIA-210). The adapters exist for callers that
/// are migrating from a callback that took a percentage.
/// </remarks>
public static class ProgressAdapters
{
    /// <summary>
    /// Creates a progress handler that turns every <see cref="ProgressInfo"/> into one call of a percentage callback, so code that
    /// migrates from a percentage callback keeps its handler (FR-DIA-216).
    /// </summary>
    /// <param name="percentCallback">
    /// Receives the percentage of the whole operation, a number in [0, 100] that never decreases between calls of this handler:
    /// <see cref="ProgressInfo.Fraction"/> times 100, clamped into [0, 100] and never below a value that was passed before. The
    /// first call is 0 and, when the operation succeeds, the last is 100 (FR-DIA-211); a report that does not advance the
    /// operation, such as the start of the next phase, calls it again with the same percentage.
    /// </param>
    /// <returns>
    /// A handler for the progress option of an operation. It is thread-safe: the percentage is decided and the callback runs under
    /// one lock, so even concurrent reports reach the callback in non-decreasing order, which means the callback must not wait for
    /// another thread that reports progress to this handler. An exception thrown by the callback propagates to the operation
    /// (FR-DIA-214) and does not change the percentages that follow. A handler belongs to one operation: reuse after an operation
    /// finished would never report below the percentage of the last one, so create a new handler per operation.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="percentCallback"/> is <see langword="null"/>.</exception>
    public static IProgress<ProgressInfo> FromPercent(Action<double> percentCallback)
    {
        ArgumentNullException.ThrowIfNull(percentCallback);
        return new PercentProgress(percentCallback);
    }

    private sealed class PercentProgress : IProgress<ProgressInfo>
    {
        private readonly Lock _gate = new();
        private readonly Action<double> _callback;
        private double _highest;

        public PercentProgress(Action<double> callback)
        {
            _callback = callback;
        }

        public void Report(ProgressInfo value)
        {
            // A fraction outside [0, 1] or not a number (a hand-made ProgressInfo; the reporter never produces one) must not
            // break the contract of the callback: NaN counts as "no progress" and the rest is clamped.
            double percent = double.IsNaN(value.Fraction) ? 0 : Math.Clamp(value.Fraction * 100, 0, 100);

            lock (_gate)
            {
                // The state changes before the callback runs, so a callback that throws leaves the adapter consistent.
                if (percent > _highest)
                {
                    _highest = percent;
                }

                _callback(_highest);
            }
        }
    }
}
