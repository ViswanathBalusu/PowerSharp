// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents;

/// <summary>What a direct edit of a person did.</summary>
/// <param name="VersionBefore">The version of the deck before.</param>
/// <param name="VersionAfter">The version after; the same one when nothing changed.</param>
public sealed record UserEditResult(long VersionBefore, long VersionAfter)
{
    /// <summary>Gets the result of the batch, or <see langword="null"/> after an undo or a redo.</summary>
    public ApplyResult? Apply { get; init; }

    /// <summary>Gets how many changes an undo has taken back or a redo has made again. It is 0 when there was none.</summary>
    public int Steps { get; init; }

    /// <summary>
    /// Gets why nothing was done, or <see langword="null"/>: <c>PSA3801</c> when the deck has another version than the person saw, or the first error of a batch that was rejected.
    /// </summary>
    public string? ErrorCode { get; init; }
}

/// <summary>A named state of a deck that an undo can go back to. It lasts as long as the deck stays in memory and the history reaches back to it.</summary>
/// <param name="Name">The name.</param>
/// <param name="Version">The version of the deck when the checkpoint was made.</param>
public sealed record WorkspaceCheckpoint(string Name, long Version);
