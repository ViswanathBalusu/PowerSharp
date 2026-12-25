// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Lets a run, or a door without runs, undo only what it did itself, and only as long as nobody else changed the deck after it (FR-AGT-515, FR-AGT-365). It follows the changes of the deck, not what anybody
/// says about them.
/// </summary>
internal sealed class RunUndoGuard
{
    private readonly Lock _lock = new();
    private readonly HashSet<long> _own = [];
    private long _lastForeign = -1;
    private bool _hasUndone;

    /// <summary>
    /// Gets whether the latest change was an undo of the run. Another one would take back a second batch, which a person decides about however many calls it is made in (D-166).
    /// </summary>
    internal bool HasUndone
    {
        get
        {
            lock (_lock)
            {
                return _hasUndone;
            }
        }
    }

    /// <summary>Notes a change of the deck.</summary>
    /// <param name="commit">The change.</param>
    /// <param name="isOwn">Whether the run made it.</param>
    internal void OnCommit(SessionCommit commit, bool isOwn)
    {
        lock (_lock)
        {
            _hasUndone = isOwn && commit.Kind == SessionCommitKind.Undo;
            if (!isOwn)
            {
                // What was done before cannot be the latest change any more.
                _lastForeign = commit.VersionAfter;
                _own.Clear();
            }
            else if (commit.Kind == SessionCommitKind.Apply)
            {
                _ = _own.Add(commit.VersionAfter);
            }
        }
    }

    /// <summary>Tells whether the run may take back the newest changes.</summary>
    /// <param name="sets">The changes that the history can undo, the oldest first.</param>
    /// <param name="steps">How many of them.</param>
    internal bool MayUndo(IReadOnlyList<ChangeSet> sets, int steps)
    {
        lock (_lock)
        {
            for (int i = sets.Count - 1; i >= Math.Max(0, sets.Count - steps); i--)
            {
                // The change of somebody else may have left the history again by an undo. What the run did before is not the latest change then either.
                if (!_own.Contains(sets[i].VersionAfter) || sets[i].VersionAfter <= _lastForeign)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
