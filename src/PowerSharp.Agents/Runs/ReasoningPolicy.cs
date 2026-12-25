// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>
/// Whether the readers of a run see what its model writes about its own reasoning (FR-AGT-217). It can repeat what the deck, the instructions and other people wrote, and nobody has checked it. The
/// thread never keeps it, whatever the setting is, and a later run never gets it. Within the run the model gets its own reasoning back with the results of its tools, because services ask for that.
/// </summary>
public enum ReasoningPolicy
{
    /// <summary>Nobody sees it.</summary>
    Hidden = 0,

    /// <summary>The run tells it by <see cref="ReasoningStarted"/>, <see cref="ReasoningDelta"/> and <see cref="ReasoningEnded"/>. What a service has encrypted is not told.</summary>
    Forwarded = 1,
}
