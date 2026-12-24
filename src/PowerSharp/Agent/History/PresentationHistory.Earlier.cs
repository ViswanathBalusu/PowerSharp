// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.History;

/// <content>Reads the presentation as it was before its newest changes (FR-AGT-171).</content>
public sealed partial class PresentationHistory
{
    /// <summary>Finds out how many of the newest change sets lie between a version and the present state.</summary>
    /// <param name="version">A version that the presentation had before or after one of <see cref="ChangeSets"/>.</param>
    /// <returns>The number of change sets, or <see langword="null"/> when undo does not lead to that version, or not over every set on the way.</returns>
    internal int? CountSince(long version)
    {
        if (version == Presentation.Version)
        {
            return 0;
        }

        for (int i = _sets.Count - 1; i >= 0; i--)
        {
            // The state after a set is the same as the state before the next one, but an undo in between has left the two with different numbers.
            if (_sets[i].VersionAfter == version)
            {
                return _sets.Count - 1 - i;
            }

            if (!_sets[i].IsReversible)
            {
                return null;
            }

            if (_sets[i].VersionBefore == version)
            {
                return _sets.Count - i;
            }
        }

        return null;
    }

    /// <summary>
    /// Lets the caller read the presentation as it was before the newest change sets. The changes are undone, and made again when the caller has read. Afterwards the model, the
    /// version, the change sets and what a save copies from the source are as before, and nobody was told of a change of the version. The caller makes sure that nobody else reads
    /// the presentation meanwhile.
    /// </summary>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="count">The number of change sets, from <see cref="CountSince"/>.</param>
    /// <param name="read">Reads the presentation. A change that it makes, such as an ID that is handed out on the first use, is taken back.</param>
    /// <returns>What <paramref name="read"/> returned.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative or greater than the number of change sets.</exception>
    /// <exception cref="InvalidOperationException">A change cannot be undone, or a transaction or a scope is open.</exception>
    internal TResult ReadEarlier<TResult>(int count, Func<Presentation, TResult> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _sets.Count);
        ThrowIfCannotReplay("read an earlier state");
        for (int i = _sets.Count - count; i < _sets.Count; i++)
        {
            if (!_sets[i].IsReversible)
            {
                throw new InvalidOperationException("One of the change sets holds a change that did not describe itself to the journal, so it cannot be undone.");
            }
        }

        long version = _stamp.Current;
        SourcePartTracker.Point parts = DeckTransaction.PartsNow(Presentation);
        var undone = new List<ChangeSet>(count);
        DiagnosticsReporter? diagnostics = Presentation.EditDiagnostics;
        Presentation.EditDiagnostics = null;
        try
        {
            for (int i = _sets.Count - 1; undone.Count < count; i--)
            {
                Replay(_sets[i], "Undoing");
                undone.Add(_sets[i]);
            }

            using var reading = DeckTransaction.Begin(Presentation);
            return read(Presentation);
        }
        finally
        {
            for (int i = undone.Count - 1; i >= 0; i--)
            {
                Replay(undone[i], "Redoing");
            }

            Presentation.EditDiagnostics = diagnostics;

            // A replay that failed has cleared the history, and the exception is on its way to the caller.
            if (undone.Count == count)
            {
                Presentation.SourcePackage?.Content.Tracker?.Restore(parts);
                _stamp.RestoreAfterExactRollback(version);
            }
        }
    }
}
