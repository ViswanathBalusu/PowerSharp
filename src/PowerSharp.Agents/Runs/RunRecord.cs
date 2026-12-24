// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Agents;

/// <summary>
/// What the host remembers of a run (<see cref="AgentHost.FindRun"/>): where it is, or how it ended. It is a picture of one moment. The messages of the run are in its thread.
/// </summary>
/// <param name="Id">The ID of the run.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="ThreadId">The thread.</param>
/// <param name="Channel">The door that the run was started through.</param>
/// <param name="State">Where the run is.</param>
/// <param name="StartedAt">When it was started.</param>
/// <param name="ChangedAt">When it got to <paramref name="State"/>.</param>
public sealed record RunRecord(
    string Id, string WorkspaceId, string ThreadId, ChangeChannel Channel, RunState State, DateTimeOffset StartedAt, DateTimeOffset ChangedAt)
{
    /// <summary>
    /// Gets the number of the last event that is certainly in this picture. Who reads on after it with <see cref="AgentHost.AttachAsync"/> misses nothing, and may see something
    /// that is here already.
    /// </summary>
    public long Sequence { get; init; }

    /// <summary>Gets the questions that the run waits for.</summary>
    public IReadOnlyList<Interaction> Interactions { get; init; } = [];

    /// <summary>Gets the files that the run has made, in their order. A file can be gone from the store since then.</summary>
    public IReadOnlyList<ArtifactSummary> Artifacts { get; init; } = [];

    /// <summary>Gets why the run failed, or <see langword="null"/>.</summary>
    public RunFailed? Failure { get; init; }

    /// <summary>Gets whether the run goes on: it works, or it waits for a person.</summary>
    public bool IsActive => State is RunState.Running or RunState.Waiting;
}
