// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>How a run, or a segment of it, came to its end without an error (<see cref="RunFinished"/>).</summary>
public enum RunOutcome
{
    /// <summary>The agent finished.</summary>
    Completed = 0,

    /// <summary>The run waits for the answer of a person and goes on after it.</summary>
    Waiting = 1,

    /// <summary>The run was cancelled. What it changed before stays.</summary>
    Cancelled = 2,
}
