// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents.A2A;

/// <summary>A task as the door sees it: a run of the host (FR-AGT-253), or a request that the host refused before there was a run.</summary>
/// <param name="Id">The ID, which is that of the run.</param>
/// <param name="ContextId">The ID of the thread.</param>
/// <param name="State">The state, in the words of A2A.</param>
/// <param name="ChangedAt">When the task got to the state.</param>
internal sealed record A2ATask(string Id, string ContextId, string State, DateTimeOffset ChangedAt)
{
    /// <summary>Gets the run, or <see langword="null"/> for a request that was refused.</summary>
    internal RunRecord? Run { get; init; }

    /// <summary>Gets why the request was refused.</summary>
    internal AgentHostException? Refusal { get; init; }

    internal bool IsTerminal => TaskStates.IsTerminal(State);
}
