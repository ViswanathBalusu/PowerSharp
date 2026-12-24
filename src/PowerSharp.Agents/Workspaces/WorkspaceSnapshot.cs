// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>Why a snapshot was taken.</summary>
public enum SnapshotReason
{
    /// <summary>A run of the agent began.</summary>
    Run = 0,

    /// <summary>A person gave the state of the deck a name.</summary>
    Checkpoint = 1,
}

/// <summary>
/// A deck as it was saved at some time, which can be restored also after the workspace has left the memory (FR-AGT-030). The deck itself is in the store.
/// </summary>
/// <param name="Number">The number of the snapshot in its workspace, from 1 on. A later one has a greater number, and no number is used twice.</param>
/// <param name="CreatedAt">When it was taken.</param>
/// <param name="Reason">Why it was taken.</param>
/// <param name="SlideCount">How many slides the deck had.</param>
public sealed record WorkspaceSnapshot(int Number, DateTimeOffset CreatedAt, SnapshotReason Reason, int SlideCount)
{
    /// <summary>Gets the name of the checkpoint, which is text of a person, or <see langword="null"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the run that began, or <see langword="null"/>.</summary>
    public string? RunId { get; init; }
}
