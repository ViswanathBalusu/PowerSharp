// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents;

/// <summary>What a store keeps about a workspace next to its deck.</summary>
/// <param name="Id">The ID, which the host made.</param>
/// <param name="Title">The title. It is text of a person and never part of a path or a message.</param>
/// <param name="CreatedAt">When the workspace was created.</param>
/// <param name="UpdatedAt">When the workspace was last renamed or its deck saved after a change.</param>
/// <param name="DeckVersion">The version that the deck had when it was saved.</param>
/// <param name="SlideCount">The number of slides that the deck had when it was saved.</param>
public sealed record WorkspaceRecord(string Id, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, long DeckVersion, int SlideCount = 0)
{
    /// <summary>
    /// Gets the run that is active, or <see langword="null"/>. A host that finds one when it loads the workspace knows that the run was broken off, because a run lives no longer
    /// than its host.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StoredRun? Run { get; init; }
}

/// <summary>What a store keeps of a run while it is active.</summary>
/// <param name="Id">The ID.</param>
/// <param name="ThreadId">The thread.</param>
/// <param name="Channel">The door through which it was started.</param>
/// <param name="StartedAt">When it was started.</param>
public sealed record StoredRun(string Id, string ThreadId, ChangeChannel Channel, DateTimeOffset StartedAt);
