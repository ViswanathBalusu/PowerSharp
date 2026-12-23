// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// What <see cref="AgentHost.WatchAsync"/> delivers: a <see cref="WorkspaceReset"/> with the whole state, or a <see cref="WorkspaceUpdate"/> with what changed
/// (FR-AGT-052).
/// </summary>
[ModelHierarchy]
public abstract record WorkspaceEvent
{
    private protected WorkspaceEvent(long sequence, DateTimeOffset time)
    {
        Sequence = sequence;
        Time = time;
    }

    /// <summary>
    /// Gets the number of the event, which is the <see cref="AgentUiState.Seq"/> of the state after it. The numbers of one stream have no gaps. Whoever comes back gives
    /// the last one that it has.
    /// </summary>
    public long Sequence { get; }

    /// <summary>Gets when the event was made.</summary>
    public DateTimeOffset Time { get; }
}

/// <summary>The beginning of a stream that cannot go on where the subscriber was: the subscriber forgets what it has and takes the state.</summary>
public sealed record WorkspaceReset : WorkspaceEvent
{
    internal WorkspaceReset(AgentUiState state, DateTimeOffset time)
        : base(state.Seq, time)
    {
        State = state;
    }

    /// <summary>Gets the whole state.</summary>
    public AgentUiState State { get; }
}

/// <summary>
/// An update of the state, together with the change of the deck that led to it, if one did. The two come in one event, so that nobody sees a change that the state
/// does not have yet (FR-AGT-074).
/// </summary>
public sealed record WorkspaceUpdate : WorkspaceEvent
{
    // About what the numbers, the times and the origin of a change take.
    private const int ChangeOverhead = 256;

    internal WorkspaceUpdate(long sequence, DateTimeOffset time, DeckChange? change, StatePatch? patch, AgentUiState? snapshot, int snapshotLength)
        : base(sequence, time)
    {
        Change = change;
        Patch = patch;
        Snapshot = snapshot;
        Size = (patch?.Utf8Json.Length ?? snapshotLength) + SizeOf(change);
    }

    /// <summary>Gets the change of the deck, or <see langword="null"/> when something else in the state changed.</summary>
    public DeckChange? Change { get; }

    /// <summary>Gets the patch from the state before to this one, or <see langword="null"/> when there is a <see cref="Snapshot"/>.</summary>
    public StatePatch? Patch { get; }

    /// <summary>Gets the whole state when a patch would be larger than half of it, or <see langword="null"/>.</summary>
    public AgentUiState? Snapshot { get; }

    /// <summary>Gets about how many bytes the event takes when it is sent, for the bounds of queues.</summary>
    internal int Size { get; }

    private static int SizeOf(DeckChange? change)
    {
        if (change is null)
        {
            return 0;
        }

        int size = ChangeOverhead;
        foreach (IReadOnlyList<ElementRef> list in new[] { change.Created, change.Changed, change.Deleted, change.Slides })
        {
            foreach (ElementRef item in list)
            {
                size += item.ToString().Length + 3;
            }
        }

        return size;
    }
}
